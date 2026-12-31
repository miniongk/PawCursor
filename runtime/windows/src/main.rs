#![cfg_attr(not(test), windows_subsystem = "windows")]
mod audio;
mod bridge;
mod clock;
mod foley;
mod host;
mod mixer;
mod pacing;
mod platform;
mod rewards;
mod scene;
mod services;
mod session;
mod settings;
mod storage;
mod verify;

use std::{
    ffi::{OsStr, OsString},
    io::{Result, Write},
    path::Path,
};
fn launch(root: &Path, args: &[OsString]) -> Result<()> {
    let Some(launch) = session::Launch::parse(args) else {
        return Ok(());
    };
    let Some(instance) = session::Instance::enter(launch)? else {
        return Ok(());
    };
    let dir = session::profile()?;
    let mut app = host::Host::new(root, &dir, Some(&instance), launch)?;
    app.run()
}
fn main() {
    let args: Vec<_> = std::env::args_os().skip(1).collect();
    let single = if args.len() == 1 {
        args[0].as_os_str()
    } else {
        OsStr::new("")
    };
    if single == "--day-clock" {
        std::process::exit(if clock::worker() { 0 } else { 1 });
    }
    let Ok(path) = std::env::current_exe() else {
        return;
    };
    let Some(root) = path.parent() else {
        return;
    };
    if single == "--test-host" || single == "--test-long" || single == "--test-output" {
        let Ok(mut log) = std::fs::File::create(root.join("session.log")) else {
            std::process::exit(2);
        };
        if let Err(e) = verify::integration(
            root,
            &mut log,
            single == "--test-long",
            single == "--test-output",
        ) {
            let _ = writeln!(log, "ERROR {e}");
            std::process::exit(1);
        }
        return;
    }
    if single == "--test" {
        let Ok(mut log) = std::fs::File::create(root.join("checks.log")) else {
            std::process::exit(2);
        };
        if let Err(e) = verify::run(root, &mut log) {
            let _ = writeln!(log, "ERROR {e}");
            std::process::exit(1);
        }
        return;
    }
    if let Err(e) = launch(root, &args) {
        session::message(&format!("PawCursor 暂时无法继续运行。请完整解压程序文件后重试。\n\nPawCursor could not continue. Please check the extracted files.\n{e}"));
        std::process::exit(1);
    }
}
