//! Native, single-threaded Windows shell for the desktop companion.
//! The renderer owns all behavior. This module owns the window handles,
//! input accumulator, message pump and frame timer. See USAGE.md.
mod display;
mod host;
mod layer;
mod lease;
pub use lease::{create_dib, release_dib};
mod space;
mod win;

use display::Pointer;
use host::{Mailbox, Tray};
pub use layer::Layer;
pub use space::{SpaceMap, SpaceStats};
pub const FULLSCREEN_POLL_MS: u64 = 240;
pub fn interrupts_fullscreen(p: Point) -> bool {
    display::fullscreen(None) || display::fullscreen(Some(p))
}
use std::{
    io,
    mem::size_of,
    ptr,
    rc::Rc,
    time::{Duration, Instant},
};
use win::*;

#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Point {
    pub x: i32,
    pub y: i32,
}
impl Point {
    fn distance(self, other: Point) -> u32 {
        self.x
            .abs_diff(other.x)
            .saturating_add(self.y.abs_diff(other.y))
    }
}
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Rect {
    pub left: i32,
    pub top: i32,
    pub right: i32,
    pub bottom: i32,
}
impl Rect {
    pub fn contains(self, p: Point) -> bool {
        p.x >= self.left && p.x < self.right && p.y >= self.top && p.y < self.bottom
    }
    pub fn width(self) -> i32 {
        self.right.saturating_sub(self.left).max(0)
    }
    pub fn height(self) -> i32 {
        self.bottom.saturating_sub(self.top).max(0)
    }
}
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Monitor {
    pub work: Rect,
    pub dpi: f32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Command {
    Studio,
    Update,
    Pause,
    Menu(Point),
    Suspend,
    Resume,
    Display,
    Quit,
    Wake(usize),
    App(u32, usize, isize),
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Options {
    pub studio_key: bool,
    pub pause_key: i32,
    pub middle_key: bool,
    pub paused: bool,
    pub panel_open: bool,
    pub menu_open: bool,
    pub hide_fullscreen: bool,
    pub hide_capture: bool,
    pub classic: bool,
    pub tray: bool,
    pub input: bool,
}
impl Default for Options {
    fn default() -> Self {
        Self {
            studio_key: true,
            pause_key: 1,
            middle_key: false,
            paused: false,
            panel_open: false,
            menu_open: false,
            hide_fullscreen: false,
            hide_capture: true,
            classic: false,
            tray: true,
            input: true,
        }
    }
}
#[derive(Clone, Copy, Debug, Default)]
pub struct Input {
    pub pointer: Point,
    pub monitor: Rect,
    pub work: Rect,
    pub dpi: f32,
    pub hz: u32,
    pub reset: bool,
    pub press: i32,
    pub raw: i32,
    pub raw_motion: bool,
    pub scroll: i32,
    pub volume: i32,
    pub buttons: i32,
    pub left_held: bool,
    pub dragging: bool,
    pub precision: bool,
    pub text_pointer: bool,
    pub menu: bool,
    pub busy: bool,
    pub no_pointer: bool,
    pub obscured: bool,
    pub game_hidden: bool,
    pub fullscreen: bool,
    pub suspended: bool,
    pub caret: Option<Rect>,
    pub foreground: isize,
}

pub struct Desktop {
    main: Layer,
    layers: Vec<Option<Layer>>,
    windows: Vec<Handle>,
    stack: Rc<layer::Stack>,
    mail: Rc<Mailbox>,
    tray: Tray,
    pointer: Pointer,
    probe: space::Probe,
    timer: Handle,
    handles: Vec<Handle>,
    wts: bool,
    retry_wts: Instant,
    listening: bool,
    retry_mouse: Instant,
    studio_key: bool,
    pause_key: bool,
    pinned: bool,
    closing: bool,
}
impl Desktop {
    pub fn new(options: Options) -> io::Result<Self> {
        display::init_dpi();
        let stack = layer::Stack::new();
        let main = Layer::new(options.hide_capture, 1, stack.clone())?;
        let h = main.hwnd();
        let mail = Rc::new(Mailbox::new(options));
        let now = Instant::now();
        let mut d = Self {
            main,
            stack,
            layers: Vec::new(),
            windows: vec![h],
            mail,
            tray: Tray::new(h),
            pointer: Pointer::new(),
            probe: space::Probe::default(),
            timer: 0,
            handles: Vec::new(),
            wts: false,
            retry_wts: now,
            listening: false,
            retry_mouse: now,
            studio_key: false,
            pause_key: false,
            pinned: false,
            closing: false,
        };
        unsafe {
            SetWindowLongPtrW(h, -21, Rc::as_ptr(&d.mail) as isize);
            if GetWindowLongPtrW(h, -21) != Rc::as_ptr(&d.mail) as isize {
                return Err(io::Error::last_os_error());
            }
            // One-shot, auto-reset. A fallback without CREATE_WAITABLE_TIMER_HIGH_RESOLUTION
            // supports machines where the flag is unavailable.
            for flags in [2, 0] {
                d.timer = CreateWaitableTimerExW(ptr::null(), ptr::null(), flags, 0x100002);
                if d.timer != 0 {
                    break;
                }
            }
        }
        d.sync_wts();
        d.register_hotkeys();
        d.sync_mouse();
        d.tray.enable(options.tray, &d.mail);
        Ok(d)
    }
    pub fn configure(&mut self, options: Options) {
        let old = self.mail.options.replace(options);
        if old == options {
            return;
        }
        if (old.studio_key, old.pause_key, old.input)
            != (options.studio_key, options.pause_key, options.input)
        {
            self.unregister_hotkeys();
            self.register_hotkeys();
        }
        if old.tray != options.tray {
            self.tray.enable(options.tray, &self.mail);
        }
        if old.hide_capture != options.hide_capture {
            self.capture(options.hide_capture);
        }
        if (old.paused, old.panel_open, old.menu_open, old.input)
            != (
                options.paused,
                options.panel_open,
                options.menu_open,
                options.input,
            )
        {
            self.flush_input();
        }
        if !options.hide_fullscreen {
            self.mail.fullscreen.set(false);
        }
        self.pointer.invalidate();
        self.sync_mouse();
        if self.mail.inactive() {
            self.probe.stop();
        }
    }
    pub fn tray_hint(&mut self, text: &str) {
        self.tray.set_tip(text);
    }
    pub fn hotkeys(&self) -> (bool, bool) {
        (self.studio_key, self.pause_key)
    }
    pub fn monitors(&self) -> &[Monitor] {
        &self.pointer.screens.all
    }
    pub fn hwnd(&self) -> isize {
        self.main.hwnd()
    }
    pub fn pixels(&mut self, w: u32, h: u32) -> io::Result<&mut [u32]> {
        self.main.pixels(w, h)
    }
    pub fn present(&mut self, x: i32, y: i32, alpha: u8) -> io::Result<()> {
        self.main.present(x, y, alpha)
    }
    pub fn present_dc(
        &mut self,
        dc: isize,
        x: i32,
        y: i32,
        w: i32,
        h: i32,
        alpha: u8,
    ) -> io::Result<()> {
        self.main.present_dc(dc, x, y, w, h, alpha)
    }
    pub fn hide(&mut self) {
        self.main.hide();
    }
    pub fn hide_layer(&mut self, n: usize) {
        if let Some(Some(layer)) = self.layers.get_mut(n) {
            layer.hide();
        }
    }
    pub fn balloon(&mut self, title: &str, text: &str, warning: bool) -> bool {
        self.tray.balloon(title, text, warning)
    }
    pub fn hide_layers(&mut self) {
        for layer in self.layers.iter_mut().flatten() {
            layer.hide();
        }
    }
    pub fn release_pixels(&mut self) {
        self.main.release_pixels();
        for layer in self.layers.iter_mut().flatten() {
            layer.release_pixels();
        }
    }
    pub fn layer(&mut self, n: usize) -> io::Result<&mut Layer> {
        if n > 63 {
            return Err(io::Error::new(
                io::ErrorKind::InvalidInput,
                "invalid layer index",
            ));
        }
        if self.layers.len() <= n {
            self.layers.resize_with(n + 1, || None);
        }
        if self.layers[n].is_none() {
            let slot = if n == 0 { 0 } else { n + 1 };
            let layer = Layer::new(
                self.mail.options.get().hide_capture,
                slot,
                self.stack.clone(),
            )?;
            self.windows.push(layer.hwnd());
            self.layers[n] = Some(layer);
        }
        Ok(self.layers[n].as_mut().unwrap())
    }
    fn capture(&mut self, exclude: bool) {
        self.main.capture(exclude);
        for layer in self.layers.iter_mut().flatten() {
            layer.capture(exclude);
        }
    }
    pub fn privacy_ready(&self) -> bool {
        self.main.privacy_ready() && self.layers.iter().flatten().all(Layer::privacy_ready)
    }
    pub fn flush_input(&mut self) {
        self.mail.clear();
        self.pointer
            .flush(self.mail.options.get().input && !self.mail.suspended());
        self.mail
            .ignore_until
            .set(Some(Instant::now() + Duration::from_millis(125)));
    }
    pub fn sample(&mut self, pin: Option<Point>) -> Input {
        self.pinned = pin.is_some();
        // WM_INPUT can keep arriving at an edge even when the OS cursor
        // position is unchanged. Save the report before sample clears it.
        let motion = self.mail.motion.get();
        let mut i = self
            .pointer
            .sample(&self.mail, self.listening, pin, &self.windows);
        i.raw_motion = motion;
        self.sync_mouse();
        if i.reset || self.mail.inactive() || i.game_hidden {
            self.probe.stop();
        }
        i
    }
    pub fn space_map(
        &mut self,
        i: &Input,
        enabled: bool,
        group: bool,
        duo: bool,
        large: bool,
        footprint: Option<Rect>,
    ) -> Option<SpaceMap> {
        if !enabled
            || !self.mail.options.get().input
            || self.mail.inactive()
            || i.game_hidden
            || i.suspended
            || i.fullscreen
            || !i.work.contains(i.pointer)
        {
            self.probe.stop();
            return None;
        }
        let mask = if i.reset || self.mail.options.get().hide_capture && self.privacy_ready() {
            None
        } else {
            footprint
        };
        self.probe.update(i, group, duo, large, mask)
    }
    pub fn space_stats(&self) -> SpaceStats {
        self.probe.stats()
    }
    pub fn command(&mut self) -> Option<Command> {
        self.mail.pop()
    }
    /// A previous edition or another application may release a requested
    /// key after startup. Keep registrations we already own while retrying.
    pub fn retry_hotkeys(&mut self) -> bool {
        let old = self.hotkeys();
        self.register_hotkeys();
        old != self.hotkeys()
    }
    fn register_hotkeys(&mut self) {
        let o = self.mail.options.get();
        if !o.input {
            return;
        }
        unsafe {
            self.studio_key = self.studio_key
                || o.studio_key && RegisterHotKey(self.hwnd(), 1, 0x4001, 0x50) != 0;
            self.pause_key = self.pause_key
                || matches!(o.pause_key, 1 | 2)
                    && RegisterHotKey(
                        self.hwnd(),
                        2,
                        if o.pause_key == 1 { 0x4005 } else { 0x4003 },
                        0x50,
                    ) != 0;
        }
    }
    fn unregister_hotkeys(&mut self) {
        unsafe {
            if self.studio_key {
                UnregisterHotKey(self.hwnd(), 1);
                self.studio_key = false;
            }
            if self.pause_key {
                UnregisterHotKey(self.hwnd(), 2);
                self.pause_key = false;
            }
        }
    }
    fn sync_wts(&mut self) {
        if !self.wts && Instant::now() >= self.retry_wts {
            self.wts = wts_register(self.hwnd());
            self.retry_wts = Instant::now() + Duration::from_secs(5);
        }
    }
    pub fn raw_available(&self) -> bool {
        self.listening
    }
    fn sync_mouse(&mut self) {
        let o = self.mail.options.get();
        let active = o.input && !self.mail.suspended() && (!self.mail.inactive() || o.middle_key);
        if active == self.listening || Instant::now() < self.retry_mouse {
            return;
        }
        let dev = Device {
            page: 1,
            usage: 2,
            flags: if active { 0x100 } else { 1 },
            target: if active { self.hwnd() } else { 0 },
        };
        if unsafe { RegisterRawInputDevices(&dev, 1, size_of::<Device>() as u32) } != 0 {
            self.listening = active;
        } else {
            self.retry_mouse = Instant::now() + Duration::from_secs(2);
        }
    }
    /// Borrow an auto-reset event until Desktop is dropped. Never closes the handle.
    /// Returns usize::MAX for a null/invalid handle or if the wait set is full.
    pub fn add_wake(&mut self, handle: isize) -> usize {
        if handle == 0 || handle == -1 || self.handles.len() >= 62 {
            return usize::MAX;
        }
        if let Some(id) = self.handles.iter().position(|h| *h == handle) {
            return id;
        }
        let id = self.handles.len();
        self.handles.push(handle);
        id
    }
    fn pump(&mut self) {
        let mut msg = Msg::default();
        for _ in 0..128 {
            unsafe {
                if PeekMessageW(&mut msg, 0, 0, 0, 1) == 0 {
                    break;
                }
                if msg.code == 0x12 {
                    self.mail.push(Command::Quit);
                    break;
                }
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
        }
        if self.mail.boundary.replace(false) {
            self.pointer
                .flush(self.mail.options.get().input && !self.mail.suspended());
            self.probe.stop();
        }
        if self.mail.renew_capture.replace(false) && self.mail.options.get().hide_capture {
            // Recheck every existing top-level surface before the next render.
            self.capture(true);
        }
        self.tray.poll(&self.mail);
        self.sync_wts();
        self.sync_mouse();
        if self.mail.suspended() {
            self.hide();
            self.hide_layers();
            self.probe.stop();
        }
    }
    /// Pump UI work and wait for a one-shot deadline or a borrowed event. An
    /// idle wait may be interrupted by real input. Short active waits coalesce
    /// motion so high-polling-rate mice cannot become the rendering clock.
    pub fn wait(&mut self, duration: Duration) -> bool {
        self.wait_inner(duration, true, false)
    }
    pub fn wait_frame(&mut self, duration: Duration) -> bool {
        self.wait_inner(duration, false, false)
    }
    pub fn wait_actions(&mut self, duration: Duration) -> bool {
        self.wait_inner(duration, true, true)
    }
    fn wait_inner(&mut self, duration: Duration, interruptible: bool, actions_only: bool) -> bool {
        if self.closing {
            return false;
        }
        let start = Instant::now();
        let mut armed = false;
        let mut polled = false;
        let event_count = self.handles.len();
        let mut timer_fired = false;
        loop {
            self.pump();
            if self.mail.quitting.get() {
                self.closing = true;
                break;
            }
            if self.mail.queued() {
                break;
            }
            let early = interruptible
                && duration > Duration::from_millis(12)
                && self.mail.motion.get()
                && ((!self.pinned && !actions_only)
                    || self.mail.pressed.get() != 0
                    || self.mail.wheel.get() != 0);
            let remaining = if early {
                Duration::ZERO
            } else {
                duration.saturating_sub(start.elapsed())
            };
            if remaining.is_zero() && (polled || self.handles.is_empty()) {
                break;
            }
            // Idle heartbeats need no high resolution clock and can use
            // the kernel's coalesced, message-aware timeout directly.
            let coarse = interruptible && duration >= Duration::from_millis(64);
            if !coarse && !armed && self.timer != 0 && !remaining.is_zero() {
                let units = remaining.as_nanos().div_ceil(100).min(i64::MAX as u128) as i64;
                armed = unsafe {
                    SetWaitableTimer(self.timer, &-units, 0, ptr::null(), ptr::null_mut(), 0)
                } != 0;
                if armed {
                    self.handles.push(self.timer);
                }
            }
            let timeout = if armed {
                u32::MAX
            } else {
                remaining.as_nanos().div_ceil(1_000_000).min(0xffff_fffe) as u32
            };
            let n = self.handles.len();
            let r = unsafe {
                MsgWaitForMultipleObjectsEx(n as u32, self.handles.as_ptr(), timeout, 0x04ff, 4)
            };
            polled = true;
            if r == u32::MAX {
                // A closed foreign handle must not create a hot spin.
                self.mail.push(Command::Quit);
                self.closing = true;
                break;
            }
            if r as usize == n {
                continue;
            }
            if r == 258 {
                break;
            }
            timer_fired = armed && r as usize == event_count;
            if (r as usize) < event_count {
                self.mail.push(Command::Wake(r as usize));
            }
            break;
        }
        if armed {
            self.handles.pop();
            if !timer_fired {
                unsafe {
                    CancelWaitableTimer(self.timer);
                }
            }
        }
        !self.closing
    }
}
impl Drop for Desktop {
    fn drop(&mut self) {
        self.tray.remove();
        self.unregister_hotkeys();
        self.probe.stop();
        unsafe {
            if self.listening {
                let dev = Device {
                    page: 1,
                    usage: 2,
                    flags: 1,
                    target: 0,
                };
                RegisterRawInputDevices(&dev, 1, size_of::<Device>() as u32);
            }
            if self.wts {
                wts_unregister(self.hwnd());
            }
            if self.timer != 0 {
                CloseHandle(self.timer);
            }
            SetWindowLongPtrW(self.hwnd(), -21, 0);
        }
    }
}

#[cfg(test)]
mod tests;
