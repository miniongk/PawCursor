//! Compatibility with the existing launch, sign-in, update and exit signals.
use crate::{
    platform::Desktop,
    storage::{invalid, wide, Result},
};
use std::{
    ffi::{c_void, OsString},
    io,
    path::{Path, PathBuf},
    ptr::{null, null_mut},
};

#[link(name = "kernel32")]
extern "system" {
    fn CreateEventW(security: *const c_void, manual: i32, signaled: i32, name: *const u16)
        -> isize;
    fn OpenEventW(access: u32, inherit: i32, name: *const u16) -> isize;
    fn CloseHandle(h: isize) -> i32;
    fn SetEvent(h: isize) -> i32;
    fn ResetEvent(h: isize) -> i32;
    fn WaitForSingleObject(h: isize, delay: u32) -> u32;
    fn FindFirstChangeNotificationW(dir: *const u16, tree: i32, filter: u32) -> isize;
    fn FindNextChangeNotification(h: isize) -> i32;
    fn FindCloseChangeNotification(h: isize) -> i32;
    fn GetLastError() -> u32;
}
#[link(name = "user32")]
extern "system" {
    fn GetLastInputInfo(info: *mut u32) -> i32;
    fn MessageBoxW(parent: isize, text: *const u16, title: *const u16, flags: u32) -> i32;
}
#[link(name = "shell32")]
extern "system" {
    fn SHGetKnownFolderPath(id: *const u8, options: u32, user: isize, path: *mut *mut u16) -> i32;
}
#[link(name = "ole32")]
extern "system" {
    fn CoTaskMemFree(p: *mut c_void);
}
pub fn profile() -> Result<PathBuf> {
    use std::os::windows::ffi::OsStringExt;
    // FOLDERID_LocalAppData honors the OS folder redirection policy.
    let id = [0xF1B32785u32, 0x4FCF6FBA, 0x8E7B559D, 0x9170157F];
    let mut text = null_mut();
    let status = unsafe { SHGetKnownFolderPath(id.as_ptr().cast(), 0, 0, &mut text) };
    if status < 0 || text.is_null() {
        return Err(invalid("Cannot locate LocalAppData"));
    }
    let path = unsafe {
        let mut n = 0;
        while *text.add(n) != 0 {
            n += 1;
        }
        let s = OsString::from_wide(std::slice::from_raw_parts(text, n));
        CoTaskMemFree(text.cast());
        PathBuf::from(s)
    };
    if !path.is_absolute() {
        return Err(invalid("Relative profile directory"));
    }
    Ok(path.join("PawCursorFusion"))
}
pub fn message(s: &str) {
    unsafe {
        MessageBoxW(0, wide(s).as_ptr(), wide("PawCursor").as_ptr(), 0x00010030);
    }
}
pub fn idle_ms() -> Option<u64> {
    let mut record = [8u32, 0];
    if unsafe { GetLastInputInfo(record.as_mut_ptr()) } == 0 {
        return None;
    }
    Some((crate::clock::tick() as u32).wrapping_sub(record[1]) as u64)
}

pub struct Event(isize);
impl Drop for Event {
    fn drop(&mut self) {
        unsafe {
            CloseHandle(self.0);
        }
    }
}
impl Event {
    pub fn create(name: &str, manual: bool) -> Result<(Self, bool)> {
        let name = wide(name);
        let h = unsafe { CreateEventW(null(), manual as i32, 0, name.as_ptr()) };
        let already = unsafe { GetLastError() } == 183;
        if h == 0 {
            return Err(io::Error::last_os_error());
        }
        Ok((Self(h), !already))
    }
    fn existing(name: &str, access: u32) -> Option<Self> {
        let h = unsafe { OpenEventW(access, 0, wide(name).as_ptr()) };
        (h != 0).then(|| Self(h))
    }
    pub fn set(&self) {
        unsafe {
            SetEvent(self.0);
        }
    }
    pub fn clear(&self) {
        unsafe {
            ResetEvent(self.0);
        }
    }
    pub fn check(&self, delay: u32) -> bool {
        unsafe { WaitForSingleObject(self.0, delay) == 0 }
    }
}

#[derive(Clone, Copy, Default, Debug)]
pub struct Launch {
    pub login: bool,
    pub studio: bool,
    pub exit: bool,
}
impl Launch {
    pub fn parse(args: &[OsString]) -> Option<Self> {
        let mut login = false;
        let mut desktop = false;
        let mut studio = false;
        let mut exit = false;
        for a in args {
            match a.to_str()? {
                "--login=PawCursorFusion" if !login => login = true,
                "--desktop" => desktop = true,
                "--studio" => studio = true,
                "--exit" => exit = true,
                _ => return None,
            }
        }
        Some(Self {
            login,
            studio: !login && (studio || !desktop),
            exit,
        })
    }
}
const CHANNEL: &str = r"Local\PawCursor.Fusion.";
const SYNCHRONIZE: u32 = 0x00100000;
pub fn legacy() -> bool {
    [
        "PawCursor.RuntimeLab",
        "PawCursor.CardLab",
        "PawCursor.AnimalLab",
        "PawCursor.RedPanda",
        "PawCursor.Nearby3",
        "PawPocketLive",
        "PawCursor.Desktop",
    ]
    .iter()
    .any(|name| Event::existing(&format!(r"Local\{name}.Exit"), SYNCHRONIZE).is_some())
}

pub struct Instance {
    events: Vec<Event>,
    closing: String,
}
impl Instance {
    pub fn enter(launch: Launch) -> Result<Option<Self>> {
        Self::claim(CHANNEL, launch)
    }
    fn claim(prefix: &str, launch: Launch) -> Result<Option<Self>> {
        let name = |suffix: &str| format!("{prefix}{suffix}");
        let open = Event::create(&name("Open"), false)?.0;
        let desktop = Event::create(&name("Desktop"), false)?.0;
        let closing = name("Closing");
        if let Some(old) = Event::existing(&closing, SYNCHRONIZE) {
            old.check(1800);
        }
        let (quit, owner) = Event::create(&name("Exit"), false)?;
        if !owner {
            if !launch.login {
                if launch.exit {
                    let wait = Event::create(&closing, true)?.0;
                    quit.set();
                    drop(quit);
                    wait.check(1800);
                } else if launch.studio {
                    if Event::existing(&name("Native"), SYNCHRONIZE).is_some() {
                        open.set();
                    } else {
                        message("已有另一版 PawCursor 正在运行。请先从系统托盘退出旧版，再启动 Rust 预览版。\n\nAnother edition is running. Quit it from the system tray, then open this preview.");
                    }
                } else {
                    desktop.set();
                }
            }
            return Ok(None);
        }
        if launch.exit {
            return Ok(None);
        }
        let native = Event::create(&name("Native"), true)?.0;
        Ok(Some(Self {
            events: vec![quit, open, desktop, native],
            closing,
        }))
    }
    /// The first three wait handles map to quit, open Studio and desktop.
    pub fn attach(&self, d: &mut Desktop) -> Result<()> {
        for (index, event) in self.events.iter().take(3).enumerate() {
            if d.add_wake(event.0) != index {
                return Err(invalid("Failed to register instance command"));
            }
        }
        Ok(())
    }
}
impl Drop for Instance {
    fn drop(&mut self) {
        self.events.clear();
        if let Some(ack) = Event::existing(&self.closing, 2) {
            ack.set();
        }
    }
}

/// Observe the top-level directory only. Validation caches under .verified
/// are written by the loader itself and must never start a rescan loop.
pub struct Watch {
    handle: isize,
    retry: u64,
    next: u64,
    changed: Option<u64>,
}
impl Watch {
    pub fn new() -> Self {
        Self {
            handle: 0,
            retry: 0,
            next: 0,
            changed: None,
        }
    }
    pub fn poll(&mut self, dir: &Path, t: u64, can_reload: bool) -> bool {
        if t < self.next {
            return false;
        }
        self.next = t + 200;
        if self.handle == 0 && t >= self.retry {
            let h = unsafe {
                FindFirstChangeNotificationW(wide(dir.join("Companions")).as_ptr(), 0, 1 | 8 | 16)
            };
            if h != -1 && h != 0 {
                self.handle = h;
                if self.retry != 0 {
                    self.changed = Some(t + 450);
                }
            } else {
                self.retry = t + 5000;
            }
        }
        for _ in 0..32 {
            if self.handle == 0 || unsafe { WaitForSingleObject(self.handle, 0) } != 0 {
                break;
            }
            self.changed = Some(t + 450);
            if unsafe { FindNextChangeNotification(self.handle) } == 0 {
                unsafe {
                    FindCloseChangeNotification(self.handle);
                }
                self.handle = 0;
                self.retry = t + 2000;
            }
        }
        if can_reload && self.changed.is_some_and(|ready| t >= ready) {
            self.changed = None;
            return true;
        }
        false
    }
}
impl Drop for Watch {
    fn drop(&mut self) {
        if self.handle != 0 {
            unsafe {
                FindCloseChangeNotification(self.handle);
            }
        }
    }
}

#[link(name = "user32")]
extern "system" {
    fn EnumWindows(cb: unsafe extern "system" fn(isize, isize) -> i32, ctx: isize) -> i32;
    fn GetWindowThreadProcessId(h: isize, pid: *mut u32) -> u32;
    fn SetForegroundWindow(h: isize) -> i32;
    fn IsWindowVisible(h: isize) -> i32;
    fn IsIconic(h: isize) -> i32;
    fn ShowWindowAsync(h: isize, mode: i32) -> i32;
}
pub fn focus(pid: u32) {
    unsafe extern "system" fn visit(h: isize, wanted: isize) -> i32 {
        let mut pid = 0;
        if GetWindowThreadProcessId(h, &mut pid) != 0
            && pid == wanted as u32
            && IsWindowVisible(h) != 0
        {
            if IsIconic(h) != 0 {
                ShowWindowAsync(h, 9);
            }
            if SetForegroundWindow(h) != 0 {
                return 0;
            }
        }
        1
    }
    unsafe {
        EnumWindows(visit, pid as isize);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn parses_login_and_preserves_old_window_semantics() {
        assert!(Launch::parse(&[]).unwrap().studio);
        assert!(!Launch::parse(&["--desktop".into()]).unwrap().studio);
        assert!(Launch::parse(&["--login=Other".into()]).is_none());
        assert!(
            !Launch::parse(&["--login=PawCursorFusion".into(), "--studio".into()])
                .unwrap()
                .studio
        );
        let prefix = format!(r"Local\PawTest.{}.", crate::storage::token().unwrap());
        let first = Instance::claim(&prefix, Launch::default())
            .unwrap()
            .unwrap();
        for (login, studio, expected) in [(true, false, 0), (false, false, 2), (false, true, 1)] {
            let second = Instance::claim(
                &prefix,
                Launch {
                    login,
                    studio,
                    exit: false,
                },
            )
            .unwrap();
            assert!(second.is_none());
            assert_eq!(first.events[1].check(0), expected == 1);
            assert_eq!(first.events[2].check(0), expected == 2);
        }
    }
    #[test]
    fn real_folder_is_resolved_without_reading_profile() {
        assert_eq!(
            profile().unwrap(),
            PathBuf::from(std::env::var_os("LOCALAPPDATA").unwrap()).join("PawCursorFusion")
        );
    }
    #[test]
    fn watcher_debounces_and_ignores_verified() {
        let dir = crate::storage::Temp::new();
        let c = dir.0.join("Companions");
        std::fs::create_dir_all(c.join(".verified")).unwrap();
        let mut watcher = Watch::new();
        assert!(!watcher.poll(&dir.0, 0, true));
        std::fs::write(c.join(".verified/test"), b"x").unwrap();
        assert!(!watcher.poll(&dir.0, 500, true));
        assert!(!watcher.poll(&dir.0, 1100, true));
        std::fs::write(c.join("test.paw"), b"test").unwrap();
        assert!(!watcher.poll(&dir.0, 1600, true));
        assert!(!watcher.poll(&dir.0, 2400, false));
        // Arrival is asynchronous. The timer needs a quiet period after
        // the last FILE_ACTION_MODIFIED, not the first creation notice.
        let mut count = 0;
        for n in 0..12 {
            if watcher.poll(&dir.0, 2700 + 250 * n, true) {
                count += 1;
            }
        }
        assert_eq!(count, 1);
    }
}
