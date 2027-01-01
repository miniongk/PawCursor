//! Rust entry point for both Unix desktops. The UI is loaded from the signed
//! app / extracted package, never by resolving modules from the current folder.
//! Short, secondary GTK commands (status, mute, pause...) never initialize the
//! animation library, scan the catalogue or create a second profile watcher.
#![deny(unsafe_op_in_unsafe_fn)]
use std::{
    env,
    ffi::{c_char, c_void, CStr, CString, OsString},
    fs,
    path::{Path, PathBuf},
    ptr,
    sync::{
        atomic::{AtomicBool, Ordering},
        OnceLock,
    },
};

type Step = unsafe extern "C" fn(*const c_void, *mut c_void) -> i32;
type Packs = unsafe extern "C" fn(i32, *const c_char, *mut c_char, i32) -> i32;
type Update = unsafe extern "C" fn(i32, i32, i32, i32, *mut u8, i32) -> i32;
type Studio = unsafe extern "C" fn(i32, *mut c_void) -> i32;
type Stop = unsafe extern "C" fn() -> i32;
type Start =
    unsafe extern "C" fn(*mut Api, i32, i32, *const c_char, *const c_char, *const c_char) -> i32;
#[repr(C)]
#[derive(Default)]
struct Api {
    abi: i32,
    tick: i32,
    frame: i32,
    studio_io: i32,
    step: Option<Step>,
    packs: Option<Packs>,
    update: Option<Update>,
    studio: Option<Studio>,
    stop: Option<Stop>,
}
impl Api {
    fn valid(&self) -> bool {
        self.abi == 1
            && self.tick == 384
            && self.frame == 160
            && self.studio_io == 8376
            && self.step.is_some()
            && self.packs.is_some()
            && self.update.is_some()
            && self.studio.is_some()
            && self.stop.is_some()
    }
}
const VERSION: &str = env!("CARGO_PKG_VERSION");
const _: () = assert!(size_of::<Api>() == 56);

#[cfg(unix)]
mod os {
    use super::*;
    #[cfg_attr(target_os = "linux", link(name = "dl"))]
    extern "C" {
        fn dlopen(path: *const c_char, flags: i32) -> *mut c_void;
        fn dlsym(lib: *mut c_void, name: *const c_char) -> *mut c_void;
        fn dlerror() -> *const c_char;
    }
    fn error() -> String {
        let s = unsafe { dlerror() };
        if s.is_null() {
            "loader error".into()
        } else {
            unsafe { CStr::from_ptr(s) }.to_string_lossy().into_owned()
        }
    }
    // NativeAOT cannot be unloaded safely during teardown. Keep both shared
    // images mapped until OS process exit. No dlclose, even after a failed init.
    pub fn symbol(path: &Path, name: &CStr) -> Result<*mut c_void, String> {
        let cs = to_c(path.as_os_str())?;
        #[cfg(target_os = "macos")]
        let flags = 2 | 4; // RTLD_NOW | RTLD_LOCAL
        #[cfg(not(target_os = "macos"))]
        let flags = 2; // RTLD_NOW, local is the default
        let lib = unsafe { dlopen(cs.as_ptr(), flags) };
        if lib.is_null() {
            return Err(error());
        }
        let address = unsafe { dlsym(lib, name.as_ptr()) };
        if address.is_null() {
            return Err(error());
        }
        Ok(address)
    }
}
#[cfg(windows)]
mod os {
    // Test the portable engine ABI against NativeAOT on a development machine.
    // Production Windows packaging uses runtime/windows instead.
    use super::*;
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    extern "system" {
        fn LoadLibraryExW(path: *const u16, file: isize, flags: u32) -> *mut c_void;
        fn GetProcAddress(handle: *mut c_void, name: *const c_char) -> *mut c_void;
    }
    pub fn symbol(path: &Path, name: &CStr) -> Result<*mut c_void, String> {
        let path: Vec<_> = path.as_os_str().encode_wide().chain(Some(0)).collect();
        let handle = unsafe { LoadLibraryExW(path.as_ptr(), 0, 0x900) };
        if !handle.is_null() {
            let ptr = unsafe { GetProcAddress(handle, name.as_ptr()) };
            if !ptr.is_null() {
                return Ok(ptr);
            }
        }
        Err(std::io::Error::last_os_error().to_string())
    }
}
fn to_c(text: &std::ffi::OsStr) -> Result<CString, String> {
    CString::new(text.to_str().ok_or("Expected a UTF-8 path")?)
        .map_err(|_| "Invalid argument".into())
}
fn module(root: &Path, stem: &str, entry: &CStr) -> Result<*mut c_void, String> {
    let file = root.join(format!("lib{stem}.{}", env::consts::DLL_EXTENSION));
    let attrs = fs::symlink_metadata(&file).map_err(|e| format!("{}: {e}", file.display()))?;
    if !attrs.is_file() {
        return Err(format!("Expected a regular file: {}", file.display()));
    }
    os::symbol(&file, entry)
}

struct Host {
    root: PathBuf,
    smoke: bool,
    engine: OnceLock<Result<Api, String>>,
    stopped: AtomicBool,
}
static HOST: OnceLock<Host> = OnceLock::new();

impl Host {
    fn start(&self, mode: i32, arg: Option<&OsString>) -> Result<Api, String> {
        let entry = module(&self.root, "PawEngine", c"paw_engine_start_v1")?;
        let start = unsafe { std::mem::transmute::<*mut c_void, Start>(entry) };
        let root = to_c(self.root.as_os_str())?;
        let version = concat!(env!("CARGO_PKG_VERSION"), "\0");
        let arg = arg.map(|s| to_c(s.as_os_str())).transpose()?;
        let mut api = Api::default();
        let code = unsafe {
            start(
                &mut api,
                size_of::<Api>() as i32,
                mode,
                root.as_ptr(),
                version.as_ptr().cast(),
                arg.as_ref().map_or(ptr::null(), |s| s.as_ptr()),
            )
        };
        if code != 0 {
            return Err(format!(
                "Native engine rejected launch ({code}). Check all files are version {VERSION}."
            ));
        }
        if mode < 2 && !api.valid() {
            return Err("Desktop/engine ABI mismatch".into());
        }
        Ok(api)
    }
    fn api(&self) -> Option<&Api> {
        if self.stopped.load(Ordering::Acquire) {
            return None;
        }
        self.engine
            .get_or_init(|| {
                let s = self.start(i32::from(self.smoke), None);
                if let Err(e) = &s {
                    eprintln!("PawCursor: {e}");
                }
                s
            })
            .as_ref()
            .ok()
    }
    fn shutdown(&self) -> i32 {
        if self.stopped.swap(true, Ordering::AcqRel) {
            return 0;
        }
        match self.engine.get() {
            Some(Ok(engine)) => engine.stop.map_or(0, |stop| unsafe { stop() }),
            Some(Err(_)) => 1,
            None => 0,
        }
    }
}
fn api() -> Option<&'static Api> {
    HOST.get()?.api()
}
unsafe extern "C" fn step(tick: *const c_void, out: *mut c_void) -> i32 {
    let Some(f) = api().and_then(|a| a.step) else {
        return -1;
    };
    unsafe { f(tick, out) }
}
unsafe extern "C" fn packs(op: i32, input: *const c_char, out: *mut c_char, capacity: i32) -> i32 {
    // NSApplication may terminate without unwinding its run loop. This signal
    // and the standard post-loop cleanup are idempotent.
    if op == 5 {
        return HOST.get().map_or(-1, Host::shutdown);
    }
    let Some(f) = api().and_then(|a| a.packs) else {
        return -1;
    };
    unsafe { f(op, input, out, capacity) }
}
unsafe extern "C" fn studio(op: i32, io: *mut c_void) -> i32 {
    let Some(f) = api().and_then(|a| a.studio) else {
        return -1;
    };
    unsafe { f(op, io) }
}
unsafe extern "C" fn update(
    op: i32,
    source: i32,
    format: i32,
    ticket: i32,
    out: *mut u8,
    len: i32,
) -> i32 {
    // Progress/cancellation on the utility queue must not start the runtime.
    let Some(host) = HOST.get() else {
        return -1;
    };
    if host.stopped.load(Ordering::Acquire) {
        return -1;
    }
    let Some(f) = host
        .engine
        .get()
        .and_then(|r| r.as_ref().ok())
        .and_then(|a| a.update)
    else {
        return -1;
    };
    unsafe { f(op, source, format, ticket, out, len) }
}

#[cfg(target_os = "macos")]
fn launch(host: &Host, _args: &[OsString]) -> Result<i32, String> {
    type Launch = unsafe extern "C" fn(Step, i32, i32, i32, Packs, Update, Studio) -> i32;
    let entry = module(&host.root, "PawApp", c"PawLaunch")?;
    let run = unsafe { std::mem::transmute::<*mut c_void, Launch>(entry) };
    if host.api().is_none() {
        return Ok(1);
    }
    Ok(unsafe { run(step, 384, 160, i32::from(host.smoke), packs, update, studio) })
}
#[cfg(target_os = "linux")]
fn launch(host: &Host, args: &[OsString]) -> Result<i32, String> {
    type Launch =
        unsafe extern "C" fn(Step, i32, i32, i32, *mut *mut c_char, Packs, Update, Studio) -> i32;
    let entry = module(&host.root, "PawLinux", c"paw_run")?;
    let run = unsafe { std::mem::transmute::<*mut c_void, Launch>(entry) };
    let mut bytes: Vec<_> = args
        .iter()
        .map(|s| to_c(s.as_os_str()).map(CString::into_bytes_with_nul))
        .collect::<Result<_, _>>()?;
    let mut argv: Vec<_> = bytes
        .iter_mut()
        .map(|b| b.as_mut_ptr().cast::<c_char>())
        .collect();
    argv.push(ptr::null_mut());
    Ok(unsafe {
        run(
            step,
            384,
            160,
            args.len() as i32,
            argv.as_mut_ptr(),
            packs,
            update,
            studio,
        )
    })
}
#[cfg(windows)]
fn launch(_host: &Host, _args: &[OsString]) -> Result<i32, String> {
    Err("Use the native Windows build for interactive sessions.".into())
}

fn execute() -> Result<i32, String> {
    let args: Vec<_> = env::args_os().collect();
    let cmd = args.get(1).and_then(|s| s.to_str());
    let mode = match (cmd, args.len()) {
        (Some("--version"), 2) => {
            println!("PawCursor {VERSION}");
            return Ok(0);
        }
        (Some("--self-test"), 2) => 2,
        (Some("--stress-test"), 2) => 3,
        (Some("--export-resources"), 3) => 4,
        (Some("--check-packs"), 3) => 5,
        (Some("--check-studio"), 3) => 6,
        _ => 0,
    };
    let exe = fs::canonicalize(env::current_exe().map_err(|e| e.to_string())?)
        .map_err(|e| e.to_string())?;
    let host = HOST.get_or_init(|| Host {
        root: exe.parent().unwrap_or(Path::new("/")).into(),
        smoke: args
            .iter()
            .any(|s| s == "--smoke-test" || s == "--check-runtime"),
        engine: OnceLock::new(),
        stopped: AtomicBool::new(false),
    });
    if mode != 0 {
        host.start(mode, args.get(2))?;
        return Ok(0);
    }
    let status = if cmd == Some("--check-runtime") && args.len() == 2 {
        check(host)
    } else {
        launch(host, &args)
    };
    let cleanup = host.shutdown();
    let code = status?;
    if cleanup != 0 && code == 0 {
        return Err(format!("Scene shutdown failed ({cleanup})."));
    }
    Ok(code)
}

fn main() {
    match execute() {
        Ok(0) => {}
        Ok(code) => std::process::exit(code),
        Err(e) => {
            eprintln!("PawCursor: {e}");
            std::process::exit(1);
        }
    }
}

// Isolated process-level handshake exercised in every bundle after staging.
// Uses a disposable catalogue, no real pointer, taskbar, account or network.
fn check(host: &Host) -> Result<i32, String> {
    if !host.smoke || host.api().is_none() {
        return Err("Cannot initialize isolated scene".into());
    }
    let mut dir = [0 as c_char; 8192];
    let n = unsafe { packs(4, ptr::null(), dir.as_mut_ptr(), dir.len() as i32) };
    let folder = CStr::from_bytes_until_nul(unsafe {
        std::slice::from_raw_parts(dir.as_ptr().cast::<u8>(), dir.len())
    })
    .ok()
    .and_then(|s| s.to_str().ok())
    .map(PathBuf::from)
    .ok_or("Test path")?;
    if n != 1 || !folder.is_absolute() || !folder.is_dir() {
        return Err("Test pack folder".into());
    }
    if unsafe { update(4, 0, 0, 0, ptr::null_mut(), 0) } != -1
        || unsafe { studio(2, ptr::null_mut()) } != -2
    {
        return Err("Invalid command was not rejected".into());
    }
    #[repr(C, align(8))]
    struct Data<const N: usize>([u8; N]);
    let mut frame = Data([0u8; 160]);
    let mut request = Data([0u8; 384]);
    for (i, v) in [1920.0_f64, 1080., 1., 950., 520., 1. / 60., 0., 0.]
        .iter()
        .enumerate()
    {
        request.0[i * 8..i * 8 + 8].copy_from_slice(&v.to_ne_bytes());
    }
    for i in 0..60 {
        let x = 960. + 260. * (i as f64 * 0.09).sin();
        request.0[24..32].copy_from_slice(&x.to_ne_bytes());
        for (j, v) in [
            0_i32,
            0,
            1,
            -1,
            if i == 0 { 2 } else { 0 },
            i32::from(i == 15),
        ]
        .iter()
        .enumerate()
        {
            request.0[64 + j * 4..68 + j * 4].copy_from_slice(&v.to_ne_bytes());
        }
        if unsafe { step(request.0.as_ptr().cast(), frame.0.as_mut_ptr().cast()) } != 0
            || frame.0[..8].iter().all(|b| *b == 0)
        {
            return Err(format!("Scene handoff failed on frame {i}"));
        }
    }
    if unsafe { packs(5, ptr::null(), ptr::null_mut(), 0) } != 0
        || host.shutdown() != 0
        || folder.exists()
        || host.api().is_some()
    {
        return Err("Scene did not close its isolated catalogue".into());
    }
    println!("PASS PawCursor {VERSION} Rust host / ABI 1 / 60 frames / closed");
    Ok(0)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn callbacks_match_the_native_layout() {
        let mut a = Api {
            abi: 1,
            tick: 384,
            frame: 160,
            studio_io: 8376,
            step: Some(step),
            packs: Some(packs),
            studio: Some(studio),
            update: Some(update),
            stop: None,
        };
        assert!(!a.valid());
        unsafe extern "C" fn done() -> i32 {
            0
        }
        a.stop = Some(done);
        assert!(a.valid());
        a.frame -= 8;
        assert!(!a.valid());
    }
    #[test]
    fn secondary_shutdown_never_loads_an_engine() {
        let host = Host {
            root: PathBuf::new(),
            engine: OnceLock::new(),
            stopped: AtomicBool::new(false),
            smoke: true,
        };
        assert_eq!(host.shutdown(), 0);
        assert_eq!(host.shutdown(), 0);
        assert!(host.api().is_none());
        assert!(host.engine.get().is_none());
    }
}
