use super::{win::*, Command, Options, Point};
use std::cell::{Cell, RefCell};
use std::collections::VecDeque;
use std::mem::{size_of, zeroed};
use std::time::{Duration, Instant};

const TRAY: u32 = 0x8000 + 28;
const ICON_ID: u32 = 1;
const GWLP_USERDATA: i32 = -21;

/// Window callbacks may be reentrant. They never borrow Desktop or touch a
/// frame buffer. Only scalar mailbox state and a bounded command queue are shared.
#[derive(Default)]
pub(super) struct Mailbox {
    commands: RefCell<VecDeque<Command>>,
    pub quitting: Cell<bool>,
    pub locked: Cell<bool>,
    pub sleeping: Cell<bool>,
    disconnected: Cell<bool>,
    pub boundary: Cell<bool>,
    pub changed: Cell<bool>,
    pub renew_capture: Cell<bool>,
    taskbar: u32,
    pub restore_tray: Cell<bool>,
    pub modern: Cell<bool>,
    last_tray: Cell<Option<Instant>>,
    pub options: Cell<Options>,
    pub fullscreen: Cell<bool>,
    pub game: Cell<bool>,
    pub pressed: Cell<i32>,
    pub wheel: Cell<i32>,
    pub motion: Cell<bool>,
    pub hidden_pressed: Cell<i32>,
    pub ignore_until: Cell<Option<Instant>>,
}
impl Mailbox {
    pub fn new(options: Options) -> Self {
        Self {
            options: Cell::new(options),
            taskbar: unsafe { RegisterWindowMessageW(wide("TaskbarCreated").as_ptr()) },
            ..Default::default()
        }
    }
    pub fn suspended(&self) -> bool {
        self.sleeping.get() || self.locked.get() || self.disconnected.get()
    }
    pub fn push(&self, cmd: Command) {
        if cmd == Command::Quit {
            self.quitting.set(true);
        }
        let mut q = self.commands.borrow_mut();
        if q.len() < 128 {
            q.push_back(cmd);
        }
    }
    pub fn pop(&self) -> Option<Command> {
        self.commands.borrow_mut().pop_front()
    }
    pub fn queued(&self) -> bool {
        !self.commands.borrow().is_empty()
    }
    pub fn inactive(&self) -> bool {
        let o = self.options.get();
        o.paused || o.panel_open || o.menu_open || self.fullscreen.get() || self.suspended()
    }
    pub fn clear(&self) {
        self.pressed.set(0);
        self.wheel.set(0);
        self.motion.set(false);
        self.hidden_pressed.set(0);
    }
    fn suspend(&self, reason: &Cell<bool>, set: bool) {
        let was = self.suspended();
        reason.set(set);
        if was != self.suspended() {
            self.boundary.set(true);
            if was {
                // A session may resume on a different set of monitors even
                // when the shell sent no WM_DISPLAYCHANGE to the old session.
                self.changed.set(true);
                self.renew_capture.set(true);
            }
            self.clear();
            self.push(if was {
                Command::Resume
            } else {
                Command::Suspend
            });
        }
    }
    fn tray(&self, hwnd: Handle, w: usize, l: isize) {
        let code = (l & 0xffff) as u32;
        if self.modern.get() {
            if (l >> 16) as u16 != ICON_ID as u16 {
                return;
            }
            match code {
                0x400 => self.open_tray(),           // NIN_SELECT
                0x401 => self.push(Command::Studio), // NIN_KEYSELECT
                0x405 => self.push(Command::Update), // NIN_BALLOONUSERCLICK
                0x7b => {
                    let p = Point {
                        x: w as i16 as i32,
                        y: (w >> 16) as i16 as i32,
                    };
                    // Keyboard context requests have no mouse coordinates.
                    // Anchor the menu to the icon, even on another display.
                    self.push(Command::Menu(if p.x == -1 && p.y == -1 {
                        let id = IconId {
                            size: size_of::<IconId>() as u32,
                            window: hwnd,
                            id: ICON_ID,
                            guid: [0; 4],
                        };
                        let mut r = super::Rect::default();
                        if unsafe { Shell_NotifyIconGetRect(&id, &mut r) } >= 0
                            && r.width() > 0
                            && r.height() > 0
                        {
                            Point {
                                x: r.left + r.width() / 2,
                                y: r.top + r.height() / 2,
                            }
                        } else {
                            pos()
                        }
                    } else {
                        p
                    }));
                }
                _ => {}
            }
        } else if w == ICON_ID as usize {
            match code {
                0x202 => self.open_tray(),
                0x205 => self.push(Command::Menu(pos())),
                0x405 => self.push(Command::Update),
                _ => {}
            }
        }
    }
    fn open_tray(&self) {
        let now = Instant::now();
        let double = Duration::from_millis(unsafe { GetDoubleClickTime() } as u64);
        if self
            .last_tray
            .get()
            .is_some_and(|last| now.duration_since(last) < double)
        {
            self.last_tray.set(None);
            return;
        }
        self.last_tray.set(Some(now));
        self.push(Command::Studio);
    }
    fn read_mouse(&self, handle: Handle) {
        let opts = self.options.get();
        if !opts.input || self.suspended() || opts.menu_open || self.inactive() && !opts.middle_key
        {
            return;
        }
        const HEADER: usize = 8 + 2 * size_of::<usize>();
        let mut buf = [0u32; 16];
        let mut size = 64u32;
        let n = unsafe {
            GetRawInputData(
                handle,
                0x10000003,
                buf.as_mut_ptr().cast(),
                &mut size,
                HEADER as u32,
            )
        };
        if n == u32::MAX || n < (HEADER + 8) as u32 || size > 64 || buf[0] != 0 {
            return;
        }
        let data = buf[HEADER / 4 + 1];
        let (pressed, delta) = decode_mouse(data);
        if opts.middle_key && pressed & 4 != 0 && down(0x12) {
            self.push(Command::Studio);
            return;
        }
        if self.inactive() || self.ignore_until.get().is_some_and(|t| Instant::now() < t) {
            return;
        }
        if self.game.get() {
            if pressed == 0 && delta == 0 {
                return;
            }
            if !cursor().is_some_and(|c| c.flags == 1 && c.cursor != 0) {
                self.hidden_pressed.set(self.hidden_pressed.get() | pressed);
                return;
            }
        }
        self.pressed.set(self.pressed.get() | pressed);
        self.wheel.set(self.wheel.get().saturating_sub(delta));
        self.motion.set(true);
    }
}

fn decode_mouse(data: u32) -> (i32, i32) {
    let flags = data as i32;
    let pressed = (flags & 1) | ((flags & 4) >> 1) | ((flags & 16) >> 2);
    (pressed, if flags & 0x400 != 0 { flags >> 16 } else { 0 })
}

pub(super) unsafe extern "system" fn window_proc(
    hwnd: Handle,
    msg: u32,
    w: usize,
    l: isize,
) -> isize {
    if msg == 0x84 {
        return -1;
    } // HTTRANSPARENT
    if msg == 0x21 {
        return 3;
    } // MA_NOACTIVATE
    if msg == 0x14 {
        return 1;
    }
    // Only the primary window holds a mailbox. It outlives the window and
    // is detached before DestroyWindow. A null pointer also covers creation.
    let state = unsafe { GetWindowLongPtrW(hwnd, GWLP_USERDATA) } as *const Mailbox;
    if !state.is_null() {
        let mail = unsafe { &*state };
        match msg {
            0x10 => {
                mail.push(Command::Quit);
                return 0;
            }
            0x16 if w != 0 => mail.push(Command::Quit),
            0x2b1 => match w {
                7 => mail.suspend(&mail.locked, true),
                8 => mail.suspend(&mail.locked, false),
                2 | 4 => mail.suspend(&mail.disconnected, true),
                1 | 3 => mail.suspend(&mail.disconnected, false),
                _ => {}
            },
            0x218 => match w {
                4 => mail.suspend(&mail.sleeping, true),
                6 | 7 | 18 => mail.suspend(&mail.sleeping, false),
                _ => {}
            },
            0x31e => mail.renew_capture.set(true), // WM_DWMCOMPOSITIONCHANGED
            0x7e | 0x1a | 0x2e0 if !mail.changed.replace(true) => {
                mail.push(Command::Display);
            }
            0xff => mail.read_mouse(l), // DefWindowProc must perform WM_INPUT cleanup
            0x312 => {
                if w == 1 {
                    mail.push(Command::Studio);
                }
                if w == 2 {
                    mail.push(Command::Pause);
                }
                return 0;
            }
            TRAY => {
                mail.tray(hwnd, w, l);
                return 0;
            }
            0x8064..=0x806e => {
                mail.push(Command::App(msg, w, l));
                return 0;
            }
            _ if msg >= 0xc000 && msg == mail.taskbar => {
                // Explorer recreates the notification area and may change
                // the work areas before its first click arrives.
                mail.restore_tray.set(true);
                mail.last_tray.set(None);
                mail.changed.set(true);
            }
            _ => {}
        }
    } else if msg == 0x10 {
        return 0;
    }
    unsafe { DefWindowProcW(hwnd, msg, w, l) }
}

fn fill_wide(out: &mut [u16], text: &str) {
    let mut n = 0;
    for c in text.chars() {
        if c == '\0' || n + c.len_utf16() >= out.len() {
            break;
        }
        n += c.encode_utf16(&mut out[n..]).len();
    }
    out[n..].fill(0);
}
pub(super) struct Tray {
    data: NotifyIcon,
    added: bool,
    enabled: bool,
    retry: Option<Instant>,
}
impl Tray {
    pub fn new(hwnd: Handle) -> Self {
        let mut data: NotifyIcon = unsafe { zeroed() };
        data.size = size_of::<NotifyIcon>() as u32;
        data.window = hwnd;
        data.id = ICON_ID;
        data.flags = 1 | 2 | 4 | 0x80;
        data.message = TRAY;
        let mut tray = Self {
            data,
            added: false,
            enabled: false,
            retry: None,
        };
        tray.set_tip("PawCursor");
        tray
    }
    pub fn set_tip(&mut self, text: &str) {
        let mut tip = [0u16; 128];
        fill_wide(&mut tip, text);
        if tip == self.data.tip {
            return;
        }
        self.data.tip = tip;
        if self.added && unsafe { Shell_NotifyIconW(1, &self.data) } == 0 {
            self.retry = Some(Instant::now() + Duration::from_secs(2));
            self.added = false;
        }
    }
    pub fn enable(&mut self, enabled: bool, mail: &Mailbox) {
        self.enabled = enabled;
        if !enabled {
            self.remove();
            return;
        }
        if self.added {
            return;
        }
        unsafe {
            if self.data.icon == 0 {
                let module = GetModuleHandleW(std::ptr::null());
                let w = GetSystemMetrics(49);
                let h = GetSystemMetrics(50);
                // MAKEINTRESOURCEW(1) encodes an integer icon ID, not a string.
                self.data.icon =
                    LoadImageW(module, std::ptr::without_provenance(1), 1, w, h, 0x8000);
                if self.data.icon == 0 {
                    self.data.icon = LoadImageW(0, 32512usize as *const u16, 1, w, h, 0x8000);
                }
            }
            self.added =
                Shell_NotifyIconW(0, &self.data) != 0 || Shell_NotifyIconW(1, &self.data) != 0;
            if self.added {
                self.retry = None;
                self.data.version = 4;
                mail.modern.set(Shell_NotifyIconW(4, &self.data) != 0);
            } else {
                self.retry = Some(Instant::now() + Duration::from_secs(3));
            }
        }
    }
    pub fn poll(&mut self, mail: &Mailbox) {
        if !self.enabled {
            return;
        }
        if mail.restore_tray.replace(false) || self.retry.is_some_and(|t| Instant::now() >= t) {
            self.added = false;
            self.enable(true, mail);
        }
    }
    pub fn balloon(&self, title: &str, text: &str, warning: bool) -> bool {
        if !self.enabled || !self.added {
            return false;
        }
        let mut n: NotifyIcon = unsafe { zeroed() };
        n.size = self.data.size;
        n.window = self.data.window;
        n.id = ICON_ID;
        n.flags = 0x10; // NIF_INFO
        n.info_flags = if warning { 2 } else { 1 };
        fill_wide(&mut n.title, title);
        fill_wide(&mut n.text, text);
        unsafe { Shell_NotifyIconW(1, &n) != 0 }
    }
    pub fn remove(&mut self) {
        // A transient NIM_MODIFY failure can leave the old icon visible.
        if self.added || self.retry.take().is_some() {
            unsafe {
                Shell_NotifyIconW(2, &self.data);
            }
            self.added = false;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn raw_button_and_signed_wheel_bits() {
        assert_eq!(decode_mouse(1 | 4 | 16), (7, 0));
        assert_eq!(decode_mouse(2 | 8 | 32), (0, 0));
        assert_eq!(decode_mouse(0x400 | (120 << 16)), (0, 120));
        assert_eq!(
            decode_mouse(0x404 | ((-120i16 as u16 as u32) << 16)),
            (2, -120)
        );
    }
    #[test]
    fn tray_keyboard_and_signed_context_position() {
        let b = Mailbox::default();
        b.modern.set(true);
        b.tray(0, 0, (2 << 16) | 0x401); // stale icon id
        assert_eq!(b.pop(), None);
        b.tray(0, 0, (1 << 16) | 0x401);
        assert_eq!(b.pop(), Some(Command::Studio));
        b.tray(0, 0, (1 << 16) | 0x405);
        assert_eq!(b.pop(), Some(Command::Update));
        b.tray(0, 0xffe0_ffa0, (1 << 16) | 0x7b);
        assert_eq!(b.pop(), Some(Command::Menu(Point { x: -96, y: -32 })));
        let mut tip = [0u16; 4];
        fill_wide(&mut tip, "猫🐾x");
        assert_eq!(String::from_utf16(&tip[..3]).unwrap(), "猫🐾");
        assert_eq!(tip[3], 0);
    }
    #[test]
    fn lock_and_sleep_overlap() {
        let b = Mailbox::default();
        b.pressed.set(7);
        b.suspend(&b.locked, true);
        b.suspend(&b.sleeping, true);
        b.suspend(&b.sleeping, false);
        b.suspend(&b.disconnected, true);
        b.suspend(&b.disconnected, false);
        assert!(b.suspended());
        assert_eq!(b.pressed.get(), 0);
        assert_eq!(b.pop(), Some(Command::Suspend));
        assert_eq!(b.pop(), None);
        b.suspend(&b.locked, false);
        assert_eq!(b.pop(), Some(Command::Resume));
        assert!(b.changed.get() && b.renew_capture.get());
    }
}
