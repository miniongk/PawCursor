//! The original Studio only runs during an editing session. A frame/status
//! page is one-way: the resident creates it, updates it, and never consumes
//! data from other processes. Requests are fixed commands, not shell strings.
use crate::{
    clock::Clock,
    platform::{Desktop, Point, Rect},
    session::Event,
    storage::{invalid, lock_component, wide, Result},
};
use std::{
    ffi::c_void,
    fs::File,
    io,
    os::windows::process::CommandExt,
    path::{Path, PathBuf},
    process::{Child, Command, Stdio},
    ptr::{null, null_mut},
    sync::atomic::{AtomicI32, Ordering},
    time::{Duration, Instant},
};

#[link(name = "kernel32")]
extern "system" {
    fn CreateFileMappingW(
        file: isize,
        security: *const c_void,
        flags: u32,
        hi: u32,
        lo: u32,
        name: *const u16,
    ) -> isize;
    fn MapViewOfFile(h: isize, access: u32, hi: u32, lo: u32, size: usize) -> *mut c_void;
    fn UnmapViewOfFile(ptr: *mut c_void) -> i32;
    fn CloseHandle(h: isize) -> i32;
    fn GetLastError() -> u32;
    fn LocalFree(data: *mut c_void) -> *mut c_void;
}
#[link(name = "advapi32")]
extern "system" {
    fn ConvertStringSecurityDescriptorToSecurityDescriptorW(
        text: *const u16,
        revision: u32,
        security: *mut *mut c_void,
        size: *mut u32,
    ) -> i32;
    fn SetKernelObjectSecurity(h: isize, info: u32, security: *const c_void) -> i32;
}
#[link(name = "user32")]
extern "system" {
    fn AllowSetForegroundWindow(pid: u32) -> i32;
}
fn label(s: &str) -> String {
    format!(r"Local\PawCursor.Studio.{}.{s}", std::process::id())
}

pub struct Page<const N: usize = 11> {
    h: isize,
    view: *mut AtomicI32,
}
impl<const N: usize> Page<N> {
    pub fn new(s: &str) -> Result<Self> {
        let name = wide(label(s));
        let size = ((N + 1) * std::mem::size_of::<i32>()) as u32;
        unsafe {
            let h = CreateFileMappingW(-1, null(), 4, 0, size, name.as_ptr());
            let exists = GetLastError() == 183;
            if h == 0 {
                return Err(io::Error::last_os_error());
            }
            if exists {
                CloseHandle(h);
                return Err(invalid("IPC name already in use"));
            }
            let view = MapViewOfFile(h, 2, 0, 0, size as usize);
            if view.is_null() {
                let e = io::Error::last_os_error();
                CloseHandle(h);
                return Err(e);
            }
            let page = Page {
                h,
                view: view.cast(),
            };
            // Keep this already-created writable view. Further opens by the
            // owner or system may query/read, never write or change the ACL.
            let mut sd = null_mut();
            let sddl = wide("D:P(A;;0x00020005;;;OW)(A;;0x00020005;;;SY)");
            if ConvertStringSecurityDescriptorToSecurityDescriptorW(
                sddl.as_ptr(),
                1,
                &mut sd,
                null_mut(),
            ) == 0
            {
                return Err(io::Error::last_os_error());
            }
            let ok = SetKernelObjectSecurity(h, 4, sd);
            let e = io::Error::last_os_error();
            LocalFree(sd);
            if ok == 0 {
                return Err(e);
            }
            Ok(page)
        }
    }
    pub fn put(&mut self, values: [i32; N]) {
        unsafe {
            (*self.view).fetch_add(1, Ordering::SeqCst);
            for (i, v) in values.into_iter().enumerate() {
                (*self.view.add(1 + i)).store(v, Ordering::Relaxed);
            }
            (*self.view).fetch_add(1, Ordering::Release);
        }
    }
}
impl<const N: usize> Drop for Page<N> {
    fn drop(&mut self) {
        unsafe {
            UnmapViewOfFile(self.view.cast());
            CloseHandle(self.h);
        }
    }
}

#[derive(Debug, Copy, Clone, PartialEq, Eq)]
pub enum Action {
    Studio,
    Menu(Point),
    Drop,
    Rotate,
    Updates,
    PackUpdates,
    Sync,
}
impl Action {
    fn name(self) -> &'static str {
        match self {
            Self::Studio => "studio",
            Self::Menu(_) => "menu",
            Self::Drop => "drop",
            Self::Rotate => "rotate",
            Self::Updates => "updates",
            Self::PackUpdates => "pack-updates",
            Self::Sync => "sync",
        }
    }
    fn user(self) -> bool {
        matches!(
            self,
            Self::Studio | Self::Menu(_) | Self::Updates | Self::PackUpdates
        )
    }
}

/// The file remains read-locked while the host runs. Hash verification is
/// performed once and always precedes launching a helper with user settings.
pub struct Helper {
    path: PathBuf,
    _guard: File,
    profile: PathBuf,
    offline: bool,
    // This veto outlives the UI process. A failed disk write while disabling
    // speech must not reactivate it the next time Studio is opened.
    ai_off: Event,
}
impl Helper {
    pub fn new(root: &Path, profile: &Path, offline: bool) -> Result<Self> {
        let (path, guard) =
            lock_component(root, "PawStudio.exe", option_env!("PAW_STUDIO_SHA256"))?;
        Ok(Self {
            path,
            _guard: guard,
            profile: profile.into(),
            offline,
            ai_off: Event::create(&label("AiOff"), true)?.0,
        })
    }
    pub fn ai_off(&self) -> bool {
        self.ai_off.check(0)
    }
    pub fn profile(&self) -> &Path {
        &self.profile
    }
    pub fn child(&self, task: &str) -> Command {
        let mut cmd = Command::new(&self.path);
        cmd.current_dir(self.path.parent().unwrap())
            .arg("--native-ui")
            .arg(task)
            .arg("--profile")
            .arg(&self.profile)
            .arg("--parent")
            .arg(std::process::id().to_string())
            .creation_flags(0x0800_0000)
            .stdin(Stdio::null())
            .stdout(Stdio::null())
            .stderr(Stdio::null());
        if self.offline {
            cmd.arg("--offline");
        }
        cmd
    }
}

struct UiEvents {
    toggle: Event,
    menu: Event,
    pause: Event,
    exit: Event,
    visible: Event,
    settings: Event,
    retry_clock: Event,
    delivered: Event,
    paused: Event,
}

impl UiEvents {
    fn new() -> Result<Self> {
        let create = |s: &str, manual: bool| Event::create(&label(s), manual).map(|e| e.0);
        Ok(Self {
            toggle: create("Toggle", false)?,
            menu: create("Menu", false)?,
            pause: create("Pause", false)?,
            exit: create("Exit", false)?,
            visible: create("Visible", true)?,
            settings: create("Settings", false)?,
            retry_clock: create("RetryClock", false)?,
            delivered: create("Delivered", true)?,
            paused: create("Paused", true)?,
        })
    }
    fn begin(&self, paused: bool) {
        // Commands and acknowledgements are scoped to one UI. The parent's
        // independent speech veto must not be reset here.
        for e in [
            &self.toggle,
            &self.menu,
            &self.pause,
            &self.exit,
            &self.visible,
            &self.settings,
            &self.retry_clock,
            &self.delivered,
        ] {
            e.clear();
        }
        if paused {
            self.paused.set();
        } else {
            self.paused.clear();
        }
    }
}

pub struct Bridge {
    pub helper: Helper,
    child: Option<(Child, Action)>,
    request: Option<Action>,
    events: UiEvents,
    state: Page<16>,
    seen: bool,
}
impl Bridge {
    pub fn new(root: &Path, dir: &Path, offline: bool) -> Result<Self> {
        Ok(Self {
            helper: Helper::new(root, dir, offline)?,
            child: None,
            request: None,
            events: UiEvents::new()?,
            state: Page::new("State")?,
            seen: false,
        })
    }
    pub fn active(&self) -> bool {
        self.child.is_some()
    }
    pub fn action(&self) -> Option<Action> {
        self.child.as_ref().map(|(_, action)| *action)
    }
    pub fn pid(&self) -> Option<u32> {
        self.child.as_ref().map(|(child, _)| child.id())
    }
    pub fn write_state(
        &mut self,
        d: &Desktop,
        clock: &Clock,
        t: u64,
        offline: bool,
        footprint: Option<Rect>,
    ) {
        let (open, pause) = d.hotkeys();
        let r = footprint.unwrap_or_default();
        let space = d.space_stats();
        let (ymd, ms) = match clock.at(t) {
            Some(day) => (day.ymd as i32, day.ms as i32),
            None if !offline && clock.pending() => (0, 0),
            None => (-1, 0),
        };
        self.state.put([
            open as i32,
            pause as i32,
            d.privacy_ready() as i32,
            space.count.min(i32::MAX as u64) as i32,
            (space.last_ms * 1000.0).round() as i32,
            space.failed as i32,
            space.cooling as i32,
            ymd,
            ms,
            t as i32,
            (t >> 32) as i32,
            footprint.is_some() as i32,
            r.left,
            r.top,
            r.width(),
            r.height(),
        ]);
    }
    pub fn changed(&self) -> bool {
        self.events.settings.check(0)
    }
    pub fn retry_clock(&self) -> bool {
        self.events.retry_clock.check(0)
    }
    pub fn delivered(&self) -> bool {
        self.events.delivered.check(0)
    }
    pub fn paused(&self) -> bool {
        self.events.paused.check(0)
    }
    pub fn shown(&self) -> bool {
        self.events.visible.check(0)
    }
    pub fn visible(&mut self) -> bool {
        if self.child.is_none() {
            return false;
        }
        if self.events.visible.check(0) {
            self.seen = true;
            return true;
        }
        !self.seen && matches!(self.action(), Some(Action::Studio))
    }
    pub fn request(&mut self, action: Action) {
        if !self.active() {
            self.request = Some(action);
            return;
        }
        if matches!(self.action(), Some(Action::Sync | Action::Rotate)) {
            if action.user() {
                self.request = Some(action);
            }
            return;
        }
        if let Some(pid) = self.pid() {
            unsafe {
                AllowSetForegroundWindow(pid);
            }
        }
        match action {
            Action::Studio => self.events.toggle.set(),
            Action::Menu(_) => self.events.menu.set(),
            Action::Updates | Action::PackUpdates => self.request = Some(action),
            _ => {}
        }
    }
    pub fn pause(&self) {
        self.events.pause.set();
    }
    pub fn close(&self) {
        if self.active() {
            self.events.exit.set();
        }
    }
    pub fn requested(&self) -> bool {
        self.request.is_some()
    }
    pub fn start(&mut self, paused: bool) -> Result<()> {
        if self.active() {
            return Ok(());
        }
        let Some(action) = self.request.take() else {
            return Ok(());
        };
        self.seen = false;
        self.events.begin(paused);
        let mut cmd = self.helper.child(action.name());
        if paused {
            cmd.arg("--paused");
        }
        if let Action::Menu(p) = action {
            cmd.arg("--at").arg(p.x.to_string()).arg(p.y.to_string());
        }
        let child = cmd.spawn()?;
        if action.user() {
            unsafe {
                AllowSetForegroundWindow(child.id());
            }
        }
        self.child = Some((child, action));
        Ok(())
    }
    pub fn finished(&mut self) -> Option<(Action, i32)> {
        let (child, action) = self.child.as_mut()?;
        let status = match child.try_wait() {
            Ok(None) => return None,
            Ok(Some(s)) => s.code().unwrap_or(67),
            Err(_) => 67,
        };
        // A short-lived worker can exit between a user hotkey and its
        // final event poll. An auto-reset event is consumed exactly once.
        let status = if matches!(status, 0 | 10) && self.events.pause.check(0) {
            10 - status
        } else {
            status
        };
        if !matches!(status, 20) && self.events.toggle.check(0) && self.request.is_none() {
            self.request = Some(Action::Studio);
        }
        let reply = (*action, status);
        self.child = None;
        Some(reply)
    }
    pub fn shutdown(&mut self) {
        self.close();
        if let Some((mut child, _)) = self.child.take() {
            use std::os::windows::io::AsRawHandle;
            #[link(name = "kernel32")]
            extern "system" {
                fn WaitForSingleObject(h: isize, ms: u32) -> u32;
            }
            // Give the Studio its normal save path. A child also observes our
            // process handle if the parent terminates unexpectedly.
            let deadline = Instant::now() + Duration::from_millis(1750);
            if child.try_wait().ok().flatten().is_none() {
                unsafe {
                    WaitForSingleObject(
                        child.as_raw_handle() as isize,
                        deadline
                            .saturating_duration_since(Instant::now())
                            .as_millis() as u32,
                    );
                }
            }
        }
    }
}
impl Drop for Bridge {
    fn drop(&mut self) {
        self.shutdown();
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn ui_requests_and_persistent_status_have_independent_lifetimes() {
        let signals = UiEvents::new().unwrap();
        signals.begin(true);
        assert!(signals.paused.check(0) && signals.paused.check(0));
        assert!(!signals.pause.check(0));
        signals.pause.set();
        assert!(signals.pause.check(0) && !signals.pause.check(0));
        signals.delivered.set();
        assert!(signals.delivered.check(0) && signals.delivered.check(0));
        signals.begin(false);
        assert!(!signals.paused.check(0) && !signals.delivered.check(0));
    }
    #[test]
    fn only_host_writes_status() {
        #[link(name = "kernel32")]
        extern "system" {
            fn OpenFileMappingW(rights: u32, inherit: i32, name: *const u16) -> isize;
        }
        let name = "StateTest";
        let mut page = Page::new(name).unwrap();
        assert!(Page::<11>::new(name).is_err());
        page.put([27; 11]);
        unsafe {
            let key = wide(label(name));
            assert_eq!(OpenFileMappingW(2, 0, key.as_ptr()), 0);
            let reader = OpenFileMappingW(4, 0, key.as_ptr());
            assert_ne!(reader, 0);
            let data = MapViewOfFile(reader, 4, 0, 0, 48).cast::<i32>();
            assert!(!data.is_null());
            assert_eq!(*data, 2);
            assert_eq!(*data.add(11), 27);
            UnmapViewOfFile(data.cast());
            CloseHandle(reader);
        }
    }
}
