// Use the Windows SDK shipped with the C++ toolchain. No SDK path from
// the build machine is baked into the binary.
use std::{env, fs, path::PathBuf, process::Command};

fn main() {
    for file in ["../../src/cat.ico", "PawCursor.rc", "desktop.manifest"] {
        println!("cargo:rerun-if-changed={file}");
    }
    if env::var_os("CARGO_CFG_WINDOWS").is_none() {
        return;
    }
    let tool = env::var_os("PAW_RC")
        .map(PathBuf::from)
        .or_else(|| {
            let sdk = PathBuf::from(env::var_os("ProgramFiles(x86)")?).join("Windows Kits/10/bin");
            fs::read_dir(sdk)
                .ok()?
                .filter_map(Result::ok)
                .map(|d| d.path().join("x64/rc.exe"))
                .filter(|p| p.is_file())
                .max()
        })
        .expect("Install Windows SDK or supply an absolute PAW_RC path");
    let resource = PathBuf::from(env::var_os("OUT_DIR").unwrap()).join("PawCursor.res");
    let status = Command::new(&tool)
        .args(["/nologo", "/fo"])
        .arg(&resource)
        .arg("PawCursor.rc")
        .status()
        .expect("run resource compiler");
    assert!(status.success(), "rc.exe failed");
    if env::var("CARGO_CFG_TARGET_ENV").unwrap() == "gnu" {
        let cvt = tool.with_file_name("cvtres.exe");
        let obj = resource.with_extension("o");
        let result = Command::new(if cvt.is_file() {
            cvt
        } else {
            PathBuf::from("cvtres.exe")
        })
        .args(["/NOLOGO", "/MACHINE:X64"])
        .arg(format!("/OUT:{}", obj.display()))
        .arg(resource)
        .status()
        .expect("add VC tools to PATH or build with stable-msvc");
        assert!(result.success());
        println!("cargo:rustc-link-arg-bin=PawCursor={}", obj.display());
    } else {
        println!("cargo:rustc-link-arg-bin=PawCursor={}", resource.display());
    }
}
