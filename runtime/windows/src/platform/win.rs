//! Bindings used by the Win32 host. No C runtime objects cross this boundary.
use super::{Point, Rect};
use std::ffi::c_void;

pub type Handle = isize;
pub type Proc = unsafe extern "system" fn(Handle, u32, usize, isize) -> isize;
#[repr(C)]
pub struct WindowClass {
    pub style: u32,
    pub procedure: Proc,
    pub cls_extra: i32,
    pub wnd_extra: i32,
    pub instance: Handle,
    pub icon: Handle,
    pub cursor: Handle,
    pub brush: Handle,
    pub menu: *const u16,
    pub name: *const u16,
}
#[derive(Default)]
#[repr(C)]
pub struct Msg {
    pub window: Handle,
    pub code: u32,
    pub w: usize,
    pub l: isize,
    pub time: u32,
    pub pt: Point,
    pub private: u32,
}
#[repr(C)]
pub struct Device {
    pub page: u16,
    pub usage: u16,
    pub flags: u32,
    pub target: Handle,
}
#[repr(C)]
#[derive(Default)]
pub struct Cursor {
    pub size: u32,
    pub flags: u32,
    pub cursor: Handle,
    pub pt: Point,
}
#[repr(C)]
#[derive(Default)]
pub struct Gui {
    pub size: u32,
    pub flags: u32,
    pub active: Handle,
    pub focus: Handle,
    pub capture: Handle,
    pub menu: Handle,
    pub moving: Handle,
    pub caret: Handle,
    pub rect: Rect,
}
#[repr(C)]
#[derive(Default)]
pub struct MonitorInfo {
    pub size: u32,
    pub bounds: Rect,
    pub work: Rect,
    pub flags: u32,
    pub device: [u16; 32],
}
#[repr(C)]
#[derive(Default)]
pub struct BitmapHeader {
    pub size: u32,
    pub width: i32,
    pub height: i32,
    pub planes: u16,
    pub depth: u16,
    pub compression: u32,
    pub bytes: u32,
    pub x: i32,
    pub y: i32,
    pub used: u32,
    pub important: u32,
}
#[repr(C)]
pub struct Blend {
    pub op: u8,
    pub flags: u8,
    pub opacity: u8,
    pub alpha: u8,
}
#[repr(C)]
#[derive(Default)]
pub struct Bitmap {
    pub kind: i32,
    pub width: i32,
    pub height: i32,
    pub row_bytes: i32,
    pub planes: u16,
    pub depth: u16,
    pub pixels: *mut c_void,
}
#[repr(C)]
pub struct NotifyIcon {
    pub size: u32,
    pub window: Handle,
    pub id: u32,
    pub flags: u32,
    pub message: u32,
    pub icon: Handle,
    pub tip: [u16; 128],
    pub state: u32,
    pub state_mask: u32,
    pub text: [u16; 256],
    pub version: u32,
    pub title: [u16; 64],
    pub info_flags: u32,
    pub guid: [u32; 4],
    pub balloon_icon: Handle,
}
#[link(name = "user32")]
extern "system" {
    pub fn RegisterClassW(class: *const WindowClass) -> u16;
    pub fn CreateWindowExW(
        ex: u32,
        class: *const u16,
        title: *const u16,
        style: u32,
        x: i32,
        y: i32,
        w: i32,
        h: i32,
        owner: Handle,
        menu: Handle,
        module: Handle,
        param: *mut c_void,
    ) -> Handle;
    pub fn DestroyWindow(window: Handle) -> i32;
    pub fn DefWindowProcW(window: Handle, msg: u32, w: usize, l: isize) -> isize;
    pub fn SetWindowLongPtrW(window: Handle, index: i32, value: isize) -> isize;
    pub fn GetWindowLongPtrW(window: Handle, index: i32) -> isize;
    pub fn ShowWindow(window: Handle, cmd: i32) -> i32;
    pub fn SetWindowPos(
        window: Handle,
        after: Handle,
        x: i32,
        y: i32,
        w: i32,
        h: i32,
        flags: u32,
    ) -> i32;
    pub fn UpdateLayeredWindow(
        window: Handle,
        dst: Handle,
        location: *const Point,
        size: *const Point,
        src: Handle,
        origin: *const Point,
        key: u32,
        blend: *const Blend,
        flags: u32,
    ) -> i32;
    pub fn SetWindowDisplayAffinity(window: Handle, flags: u32) -> i32;
    pub fn GetWindowDisplayAffinity(window: Handle, flags: *mut u32) -> i32;
    pub fn RegisterWindowMessageW(name: *const u16) -> u32;
    pub fn RegisterHotKey(window: Handle, id: i32, mods: u32, key: u32) -> i32;
    pub fn UnregisterHotKey(window: Handle, id: i32) -> i32;
    pub fn RegisterRawInputDevices(dev: *const Device, count: u32, size: u32) -> i32;
    pub fn GetRawInputData(
        input: Handle,
        cmd: u32,
        buf: *mut c_void,
        size: *mut u32,
        header: u32,
    ) -> u32;
    pub fn GetAsyncKeyState(key: i32) -> i16;
    pub fn GetCursorPos(pt: *mut Point) -> i32;
    pub fn GetCursorInfo(cursor: *mut Cursor) -> i32;
    pub fn LoadCursorW(module: Handle, name: *const u16) -> Handle;
    pub fn LoadImageW(
        module: Handle,
        name: *const u16,
        kind: u32,
        w: i32,
        h: i32,
        flags: u32,
    ) -> Handle;
    pub fn GetSystemMetrics(index: i32) -> i32;
    pub fn GetDoubleClickTime() -> u32;
    pub fn SetProcessDPIAware() -> i32;
    pub fn MonitorFromPoint(pt: Point, flags: u32) -> Handle;
    pub fn MonitorFromWindow(window: Handle, flags: u32) -> Handle;
    pub fn GetMonitorInfoW(monitor: Handle, info: *mut MonitorInfo) -> i32;
    pub fn EnumDisplayMonitors(
        dc: Handle,
        clip: *const Rect,
        callback: unsafe extern "system" fn(Handle, Handle, *mut Rect, isize) -> i32,
        ctx: isize,
    ) -> i32;
    pub fn EnumDisplaySettingsW(name: *const u16, index: u32, mode: *mut u16) -> i32;
    pub fn GetForegroundWindow() -> Handle;
    pub fn GetShellWindow() -> Handle;
    pub fn GetDesktopWindow() -> Handle;
    pub fn GetWindowRect(window: Handle, rect: *mut Rect) -> i32;
    pub fn GetClassNameW(window: Handle, buf: *mut u16, len: i32) -> i32;
    pub fn GetGUIThreadInfo(thread: u32, state: *mut Gui) -> i32;
    pub fn ClientToScreen(window: Handle, point: *mut Point) -> i32;
    pub fn WindowFromPoint(point: Point) -> Handle;
    pub fn GetAncestor(window: Handle, flags: u32) -> Handle;
    pub fn PeekMessageW(
        message: *mut Msg,
        window: Handle,
        first: u32,
        last: u32,
        flags: u32,
    ) -> i32;
    pub fn DispatchMessageW(message: *const Msg) -> isize;
    pub fn TranslateMessage(message: *const Msg) -> i32;
    pub fn MsgWaitForMultipleObjectsEx(
        n: u32,
        handles: *const Handle,
        ms: u32,
        mask: u32,
        flags: u32,
    ) -> u32;
    pub fn GetDC(window: Handle) -> Handle;
    pub fn ReleaseDC(window: Handle, dc: Handle) -> i32;
}
#[link(name = "kernel32")]
extern "system" {
    pub fn GetModuleHandleW(name: *const u16) -> Handle;
    fn LoadLibraryExW(name: *const u16, file: Handle, flags: u32) -> Handle;
    pub fn GetProcAddress(module: Handle, name: *const u8) -> *mut c_void;
    pub fn CreateWaitableTimerExW(
        attrs: *const c_void,
        name: *const u16,
        flags: u32,
        access: u32,
    ) -> Handle;
    pub fn SetWaitableTimer(
        timer: Handle,
        due: *const i64,
        period: i32,
        callback: *const c_void,
        argument: *mut c_void,
        resume: i32,
    ) -> i32;
    pub fn CancelWaitableTimer(timer: Handle) -> i32;
    pub fn CloseHandle(object: Handle) -> i32;
}
#[link(name = "gdi32")]
extern "system" {
    pub fn CreateCompatibleDC(dc: Handle) -> Handle;
    pub fn GetObjectW(handle: Handle, size: i32, object: *mut Bitmap) -> i32;
    pub fn GetCurrentObject(dc: Handle, kind: u32) -> Handle;
    pub fn GetObjectType(handle: Handle) -> u32;
    pub fn DeleteDC(dc: Handle) -> i32;
    pub fn CreateDIBSection(
        dc: Handle,
        header: *const BitmapHeader,
        usage: u32,
        bits: *mut *mut u32,
        section: Handle,
        offset: u32,
    ) -> Handle;
    pub fn SelectObject(dc: Handle, obj: Handle) -> Handle;
    pub fn DeleteObject(obj: Handle) -> i32;
    pub fn SetStretchBltMode(dc: Handle, mode: i32) -> i32;
    pub fn StretchBlt(
        dest: Handle,
        x: i32,
        y: i32,
        width: i32,
        height: i32,
        src: Handle,
        left: i32,
        top: i32,
        w: i32,
        h: i32,
        op: u32,
    ) -> i32;
    pub fn GdiFlush() -> i32;
}
#[repr(C)]
pub struct IconId {
    pub size: u32,
    pub window: Handle,
    pub id: u32,
    pub guid: [u32; 4],
}
#[link(name = "shell32")]
extern "system" {
    pub fn Shell_NotifyIconW(operation: u32, icon: *const NotifyIcon) -> i32;
    pub fn Shell_NotifyIconGetRect(icon: *const IconId, bounds: *mut Rect) -> i32;
}
// These optional imports are absent from Rust's self-contained GNU import
// library set. Keep each system module loaded exactly once for process life.
use std::sync::OnceLock;
static WTS: OnceLock<Handle> = OnceLock::new();
static DPI: OnceLock<Handle> = OnceLock::new();
fn optional(module: &'static OnceLock<Handle>, dll: &str, name: &'static [u8]) -> *mut c_void {
    let h = *module.get_or_init(|| unsafe { LoadLibraryExW(wide(dll).as_ptr(), 0, 0x800) });
    if h == 0 {
        std::ptr::null_mut()
    } else {
        unsafe { GetProcAddress(h, name.as_ptr()) }
    }
}
pub fn wts_register(window: Handle) -> bool {
    type Func = unsafe extern "system" fn(Handle, u32) -> i32;
    let p = optional(&WTS, "wtsapi32.dll", b"WTSRegisterSessionNotification\0");
    !p.is_null() && unsafe { std::mem::transmute::<*mut c_void, Func>(p)(window, 0) != 0 }
}
pub fn wts_unregister(window: Handle) {
    type Func = unsafe extern "system" fn(Handle) -> i32;
    let p = optional(&WTS, "wtsapi32.dll", b"WTSUnRegisterSessionNotification\0");
    if !p.is_null() {
        unsafe {
            std::mem::transmute::<*mut c_void, Func>(p)(window);
        }
    }
}
pub fn monitor_dpi(monitor: Handle) -> f32 {
    type Func = unsafe extern "system" fn(Handle, i32, *mut u32, *mut u32) -> i32;
    let p = optional(&DPI, "shcore.dll", b"GetDpiForMonitor\0");
    let (mut x, mut y) = (0, 0);
    if !p.is_null()
        && unsafe { std::mem::transmute::<*mut c_void, Func>(p)(monitor, 0, &mut x, &mut y) } == 0
        && x != 0
    {
        x as f32 / 96.
    } else {
        1.
    }
}

pub fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}
pub fn cursor() -> Option<Cursor> {
    let mut c = Cursor {
        size: std::mem::size_of::<Cursor>() as u32,
        ..Default::default()
    };
    (unsafe { GetCursorInfo(&mut c) } != 0).then_some(c)
}
pub fn pos() -> Point {
    let mut p = Point::default();
    unsafe {
        GetCursorPos(&mut p);
    }
    p
}
pub fn down(key: i32) -> bool {
    unsafe { GetAsyncKeyState(key) < 0 }
}
pub fn buttons() -> i32 {
    down(1) as i32 | ((down(2) as i32) << 1) | ((down(4) as i32) << 2)
}
pub fn volume() -> i32 {
    if down(0xaf) {
        1
    } else if down(0xae) {
        -1
    } else if down(0xad) {
        -2
    } else {
        0
    }
}
pub fn user_proc(name: &'static [u8]) -> *mut c_void {
    unsafe { GetProcAddress(GetModuleHandleW(wide("user32.dll").as_ptr()), name.as_ptr()) }
}
