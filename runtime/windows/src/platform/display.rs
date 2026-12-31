use super::{host::Mailbox, win::*, Input, Monitor, Options, Point, Rect};
use std::{
    mem::size_of,
    ptr,
    time::{Duration, Instant},
};

pub(super) fn init_dpi() {
    let func = user_proc(b"SetProcessDpiAwarenessContext\0");
    unsafe {
        if func.is_null() {
            SetProcessDPIAware();
        } else {
            let set: unsafe extern "system" fn(isize) -> i32 = std::mem::transmute(func);
            set(-4);
        }
    }
}

fn monitor_info(monitor: Handle) -> Option<MonitorInfo> {
    let mut info = MonitorInfo {
        size: size_of::<MonitorInfo>() as u32,
        ..Default::default()
    };
    (unsafe { GetMonitorInfoW(monitor, &mut info) } != 0).then_some(info)
}
fn scale(monitor: Handle) -> f32 {
    monitor_dpi(monitor)
}
unsafe extern "system" fn each_monitor(
    handle: Handle,
    _dc: Handle,
    _rect: *mut Rect,
    ctx: isize,
) -> i32 {
    if let Some(m) = monitor_info(handle) {
        let items = unsafe { &mut *(ctx as *mut Vec<Monitor>) };
        items.push(Monitor {
            work: m.work,
            dpi: scale(handle),
        });
    }
    1
}
fn rate(hz: u32) -> u32 {
    if !(24..=1000).contains(&hz) {
        60
    } else {
        hz / hz.div_ceil(144)
    }
}
fn monitor_rate(device: &[u16; 32]) -> u32 {
    // DEVMODEW is 220 bytes. dmSize is at 68, dmDisplayFrequency at 184.
    let mut mode = [0u32; 55];
    mode[17] = 220;
    if unsafe { EnumDisplaySettingsW(device.as_ptr(), u32::MAX, mode.as_mut_ptr().cast()) } != 0 {
        rate(mode[46])
    } else {
        60
    }
}

#[derive(Default)]
pub(super) struct Screens {
    pub all: Vec<Monitor>,
    handle: Handle,
    current: Monitor,
    bounds: Rect,
    hz: u32,
    poll: u32,
    candidate: Option<(Handle, Instant)>,
    pending: Option<(Handle, MonitorInfo, f32)>,
}
impl Screens {
    pub fn refresh(&mut self) {
        self.all.clear();
        unsafe {
            EnumDisplayMonitors(
                0,
                ptr::null(),
                each_monitor,
                &mut self.all as *mut Vec<Monitor> as isize,
            );
        }
        self.pending = None;
        self.candidate = None;
    }
    fn update(&mut self, i: &mut Input, p: Point, hold: bool, refresh: bool) {
        let monitor = unsafe { MonitorFromPoint(p, 2) };
        self.poll = self.poll.wrapping_add(1);
        let stable = monitor == self.handle && self.handle != 0;
        if stable || refresh {
            self.candidate = None;
            self.pending = None;
        }
        if !stable || refresh || self.poll.is_multiple_of(80) {
            if self.pending.as_ref().map(|c| c.0) != Some(monitor) {
                self.pending = monitor_info(monitor).map(|info| (monitor, info, scale(monitor)));
            }
            if let Some((_, info, dpi)) = &self.pending {
                let next = Monitor {
                    work: info.work,
                    dpi: *dpi,
                };
                let mut delay = false;
                if hold
                    && !refresh
                    && self.handle != 0
                    && next.dpi != self.current.dpi
                    && seam(self.current, next, p)
                {
                    let since = self
                        .candidate
                        .get_or_insert_with(|| (monitor, Instant::now()));
                    if since.0 != monitor {
                        *since = (monitor, Instant::now());
                    }
                    delay = since.1.elapsed() < Duration::from_millis(100);
                }
                if !delay {
                    i.reset = !stable || next != self.current || self.bounds != info.bounds;
                    if !stable || refresh {
                        self.hz = monitor_rate(&info.device);
                    }
                    self.current = next;
                    self.bounds = info.bounds;
                    self.handle = monitor;
                    self.pending = None;
                    self.candidate = None;
                }
            }
        }
        i.monitor = self.bounds;
        i.work = self.current.work;
        i.dpi = self.current.dpi;
        i.hz = self.hz;
        if self.handle == 0 {
            let fallback = Rect {
                left: 0,
                top: 0,
                right: unsafe { GetSystemMetrics(0) }.max(1),
                bottom: unsafe { GetSystemMetrics(1) }.max(1),
            };
            i.work = fallback;
            i.monitor = fallback;
            i.hz = 60;
            i.dpi = 1.;
        }
    }
}
fn seam(from: Monitor, to: Monitor, p: Point) -> bool {
    let (a, b) = (from.work, to.work);
    let band = (12. * from.dpi).ceil() as i32;
    if !b.contains(p) {
        return false;
    }
    (p.y >= a.top
        && p.y < a.bottom
        && ((b.right == a.left && p.x >= a.left - band)
            || (b.left == a.right && p.x < a.right + band)))
        || (p.x >= a.left
            && p.x < a.right
            && ((b.bottom == a.top && p.y >= a.top - band)
                || (b.top == a.bottom && p.y < a.bottom + band)))
}

pub(super) fn fullscreen(at: Option<Point>) -> bool {
    unsafe {
        let window = GetForegroundWindow();
        let mut r = Rect::default();
        if window == 0
            || window == GetShellWindow()
            || window == GetDesktopWindow()
            || GetWindowRect(window, &mut r) == 0
        {
            return false;
        }
        let monitor = match at {
            Some(p) => MonitorFromPoint(p, 2),
            None => MonitorFromWindow(window, 2),
        };
        let Some(info) = monitor_info(monitor) else {
            return false;
        };
        let b = info.bounds;
        if r.left > b.left || r.top > b.top || r.right < b.right || r.bottom < b.bottom {
            return false;
        }
        let mut cls = [0u16; 96];
        let n = GetClassNameW(window, cls.as_mut_ptr(), 96).max(0) as usize;
        ![
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
        ]
        .iter()
        .any(|s| cls[..n].iter().copied().eq(s.encode_utf16()))
    }
}
// A hold begun in Studio, during an ignored click or with a hidden
// cursor cannot start a fresh drag. Raw downs identify genuine re-presses
// even when both release and re-press occur between animation ticks.
#[derive(Default)]
struct Buttons {
    previous: i32,
    blocked: i32,
}
impl Buttons {
    fn suppress(&mut self, held: i32) {
        self.blocked = held;
        self.previous = 0;
    }
    fn read(&mut self, mut held: i32, raw: Option<i32>) -> (i32, i32) {
        self.blocked &= held;
        if let Some(down) = raw {
            // GetAsyncKeyState can show a new hold before its WM_INPUT
            // arrives. Wait for its anchor instead of dragging from (0, 0).
            self.blocked |= held & !self.previous;
            self.blocked &= !down;
        }
        held &= !self.blocked;
        let edge = raw.unwrap_or(held & !self.previous);
        self.previous = held;
        (edge, held)
    }
}

type WindowBand = unsafe extern "system" fn(Handle, *mut u32) -> i32;
pub(super) struct Pointer {
    pub screens: Screens,
    last: Option<Point>,
    shapes: [Handle; 11],
    reset_next: bool,
    foreground: Handle,
    inspect: Instant,
    check_fullscreen: Instant,
    check_band: Instant,
    at: Option<Point>,
    root: Handle,
    band: Option<WindowBand>,
    reserved: bool,
    menu: bool,
    caret: Option<Rect>,
    anchor: Point,
    drag: bool,
    buttons: Buttons,
    prior_volume: i32,
    held_volume: i32,
    volume_at: Instant,
    game_display: Point,
}
impl Pointer {
    pub fn new() -> Self {
        let addr = user_proc(b"GetWindowBand\0");
        let now = Instant::now();
        let mut obj = Self {
            screens: Screens::default(),
            last: None,
            shapes: Self::shapes(),
            reset_next: true,
            foreground: 0,
            inspect: now,
            check_fullscreen: now,
            check_band: now,
            at: None,
            root: 0,
            band: if addr.is_null() {
                None
            } else {
                Some(unsafe { std::mem::transmute::<*mut std::ffi::c_void, WindowBand>(addr) })
            },
            reserved: false,
            menu: false,
            caret: None,
            anchor: Point::default(),
            drag: false,
            buttons: Buttons::default(),
            prior_volume: 0,
            held_volume: 0,
            volume_at: now,
            game_display: Point::default(),
        };
        obj.screens.refresh();
        obj
    }
    pub fn flush(&mut self, input: bool) {
        self.buttons.suppress(if input { buttons() } else { 0 });
        self.held_volume = if input { volume() } else { 0 };
        self.prior_volume = 0;
        self.drag = false;
        self.reset_next = true;
        self.invalidate();
    }
    pub fn invalidate(&mut self) {
        let now = Instant::now();
        self.check_fullscreen = now;
        self.inspect = now;
        self.check_band = now;
    }
    fn shapes() -> [Handle; 11] {
        // arrow, hand, wait, app starting, text, cross, NS, WE, NESW, NWSE, move
        [
            32512usize, 32649, 32514, 32650, 32513, 32515, 32645, 32644, 32643, 32642, 32646,
        ]
        .map(|id| unsafe { LoadCursorW(0, id as *const u16) })
    }
    fn reserved(&mut self, p: Point, now: Instant, own: &[Handle]) -> bool {
        if now < self.check_band && self.at == Some(p) {
            return self.reserved;
        }
        self.at = Some(p);
        let root = unsafe { GetAncestor(WindowFromPoint(p), 2) };
        if now < self.check_band && root == self.root {
            return self.reserved;
        }
        self.root = root;
        self.check_band = now + Duration::from_millis(120);
        let mut band = 0;
        self.reserved = root == 0
            || (!own.contains(&root)
                && self
                    .band
                    .is_some_and(|get| unsafe { get(root, &mut band) != 0 && band > 1 }));
        self.reserved
    }
    fn environment(&mut self, now: Instant) {
        if now < self.inspect {
            return;
        }
        self.inspect = now + Duration::from_millis(70);
        let mut state = Gui {
            size: size_of::<Gui>() as u32,
            ..Default::default()
        };
        self.foreground = unsafe { GetForegroundWindow() };
        let ok = unsafe { GetGUIThreadInfo(0, &mut state) } != 0;
        self.menu = ok && state.flags & 0x1e != 0;
        self.caret = None;
        if ok && state.caret != 0 && state.rect.bottom > state.rect.top {
            let r = state.rect;
            let mut p = Point {
                x: r.left,
                y: r.top,
            };
            if unsafe { ClientToScreen(state.caret, &mut p) } != 0 {
                self.caret = Some(Rect {
                    left: p.x,
                    top: p.y,
                    right: p.x.saturating_add(r.width().max(1)),
                    bottom: p.y.saturating_add(r.height()),
                });
            }
        }
    }
    pub fn sample(
        &mut self,
        mail: &Mailbox,
        raw: bool,
        pin: Option<Point>,
        own: &[Handle],
    ) -> Input {
        let mut i = Input::default();
        let now = Instant::now();
        let opts = mail.options.get();
        i.suspended = mail.suspended();
        let enabled = opts.input && !i.suspended;
        let refresh = mail.changed.replace(false);
        if refresh {
            self.screens.refresh();
            self.invalidate();
            self.shapes = Self::shapes();
        }
        if now >= self.check_fullscreen || !opts.hide_fullscreen || opts.panel_open {
            self.check_fullscreen = now + Duration::from_millis(super::FULLSCREEN_POLL_MS);
            let hidden = opts.hide_fullscreen && !opts.panel_open && enabled && fullscreen(None);
            if mail.fullscreen.replace(hidden) != hidden {
                self.flush(enabled);
                mail.clear();
            }
        }
        i.fullscreen = mail.fullscreen.get();
        let c = if enabled { cursor() } else { None };
        let visible = c.as_ref().is_some_and(|c| c.flags == 1 && c.cursor != 0);
        let point = c.as_ref().map(|c| c.pt).or(self.last).unwrap_or_else(|| {
            if enabled {
                pos()
            } else {
                pin.unwrap_or_default()
            }
        });
        let shape = c.as_ref().map_or(0, |c| c.cursor);
        i.no_pointer = !visible;
        if visible {
            self.last = Some(point);
        }
        i.pointer = self.last.unwrap_or(point);
        if enabled && !visible && !mail.inactive() && (c.is_some() || mail.game.get()) {
            if c.is_some() {
                self.game_display = pin.unwrap_or(i.pointer);
            }
            i.game_hidden = fullscreen(Some(self.game_display));
        }
        mail.game.set(i.game_hidden);
        self.buttons.blocked |= mail.hidden_pressed.replace(0);
        // Text input may hide the pointer. Keep the caret exclusion active
        // while typing, but do not let an invisible press start a gesture.
        let active = enabled && !i.game_hidden && !mail.inactive();
        if active {
            self.environment(now);
            i.foreground = self.foreground;
            i.caret = self.caret;
            i.menu = self.menu;
        }
        if !visible || !active {
            self.buttons.suppress(if enabled { buttons() } else { 0 });
            self.held_volume = if enabled { volume() } else { 0 };
            self.drag = false;
            self.prior_volume = 0;
        } else {
            self.actions(&mut i, now, mail, raw, opts);
            i.text_pointer = shape == self.shapes[4];
            i.precision = self.shapes[5..].contains(&shape) || i.dragging && i.text_pointer;
            i.busy = self.shapes[2..4].contains(&shape);
            if opts.classic {
                i.obscured = self.reserved(point, now, own);
                i.precision |= !self.shapes[..4].contains(&shape);
            }
        }
        mail.clear();
        let hold = opts.classic
            && !self.reset_next
            && i.raw == 0
            && !i.left_held
            && !i.dragging
            && i.scroll == 0
            && i.volume == 0
            && !i.menu
            && visible;
        let reference = pin.unwrap_or(i.pointer);
        self.screens.update(&mut i, reference, hold, refresh);
        i.reset |= self.reset_next;
        self.reset_next = i.game_hidden || mail.inactive();
        i
    }
    fn actions(&mut self, i: &mut Input, now: Instant, mail: &Mailbox, raw: bool, opts: Options) {
        let held = buttons();
        let mut vol = volume();
        if mail.ignore_until.get().is_some_and(|t| now < t) {
            self.buttons.suppress(held);
            self.drag = false;
            self.held_volume = vol;
            self.prior_volume = 0;
            return;
        }
        let (edge, held) = self.buttons.read(held, raw.then(|| mail.pressed.get()));
        if self.held_volume == vol {
            vol = 0;
        } else {
            self.held_volume = 0;
        }
        let scroll = mail.wheel.get();
        if opts.middle_key && edge & 4 != 0 && down(0x12) {
            mail.push(super::Command::Studio);
            return;
        }
        if edge & 1 != 0 {
            self.anchor = i.pointer;
        }
        if held & 1 == 0 {
            self.drag = false;
        } else if i.pointer.distance(self.anchor) as f32 > 9. * self.screens.current.dpi.max(1.) {
            self.drag = true;
        }
        i.raw = edge;
        i.press = edge.min(3);
        i.left_held = held & 1 != 0;
        i.buttons = held;
        i.scroll = scroll;
        i.dragging = self.drag;
        if vol != 0
            && (vol != self.prior_volume || self.volume_at.elapsed() > Duration::from_millis(280))
        {
            self.volume_at = now;
            i.volume = vol;
        }
        self.prior_volume = vol;
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn holds_must_start_in_a_visible_frame() {
        let mut b = Buttons::default();
        b.suppress(1);
        assert_eq!(b.read(1, None), (0, 0));
        assert_eq!(b.read(3, None), (2, 2));
        assert_eq!(b.read(0, None), (0, 0));
        assert_eq!(b.read(1, None), (1, 1));
        b.suppress(1);
        assert_eq!(b.read(1, Some(0)), (0, 0));
        assert_eq!(b.read(1, Some(1)), (1, 1));
        assert_eq!(b.read(1, Some(0)), (0, 1));
        assert_eq!(b.read(0, Some(0)), (0, 0));
        // Async state can lead the raw down by a pump. Preserve short
        // clicks even when the release is already visible.
        assert_eq!(b.read(1, Some(0)), (0, 0));
        assert_eq!(b.read(0, Some(1)), (1, 0));
    }
    #[test]
    fn monitor_frequencies() {
        for (input, out) in [
            (1, 60),
            (120, 120),
            (144, 144),
            (165, 82),
            (240, 120),
            (360, 120),
            (1001, 60),
        ] {
            assert_eq!(rate(input), out);
        }
    }
    #[test]
    fn seam_across_negative_origin() {
        let a = Monitor {
            work: Rect {
                left: -1920,
                top: 0,
                right: 0,
                bottom: 1080,
            },
            dpi: 1.5,
        };
        let b = Monitor {
            work: Rect {
                left: 0,
                top: 0,
                right: 1920,
                bottom: 1080,
            },
            dpi: 1.,
        };
        assert!(seam(a, b, Point { x: 9, y: 5 }));
        assert!(!seam(a, b, Point { x: 24, y: 5 }));
        assert!(seam(b, a, Point { x: -12, y: 5 }));
    }
}
