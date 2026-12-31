//! Offline, cross-process checks of the actual host journal and Studio.
//! No profile argument. Every fixture is new and local to this test build.
#![allow(dead_code)]
#[path = "../../../../runtime/windows/src/rewards.rs"]
mod rewards;
#[path = "../../../../runtime/windows/src/storage.rs"]
mod storage;

use rewards::{Day, Rewards, MIN};
use std::{
    fs,
    os::windows::process::CommandExt,
    path::{Path, PathBuf},
    process::{self, Command},
    thread,
    time::{Duration, Instant},
};
use storage::{atomic, read_text, Result};

const FIRST: Day = Day {
    ymd: 20261231,
    ms: 12 * 60 * MIN,
};
const NEXT: Day = Day {
    ymd: 20270101,
    ..FIRST
};
const ALBUM: &str = "album.v2";
const JOURNAL: &str = "companion-packs.v1";
const RECEIPT: &str = "companion-packs.receipt";
const ROTATION: &str = "rotation.v1";

#[link(name = "kernel32")]
extern "system" {
    fn CreateFileMappingW(
        f: isize,
        attrs: isize,
        flags: u32,
        high: u32,
        size: u32,
        name: *const u16,
    ) -> isize;
    fn MapViewOfFile(h: isize, access: u32, high: u32, low: u32, size: usize) -> *mut i32;
    fn UnmapViewOfFile(p: *mut i32) -> i32;
    fn CloseHandle(h: isize) -> i32;
    fn GetTickCount64() -> u64;
    fn GetLastError() -> u32;
}

struct State(isize);
impl State {
    fn mock(day: Day, step: i32) -> Self {
        let key = storage::wide(format!(r"Local\PawCursor.Studio.{}.State", process::id()));
        unsafe {
            let handle = CreateFileMappingW(-1, 0, 4, 0, 68, key.as_ptr());
            assert!(
                handle != 0 && GetLastError() != 183,
                "State unavailable or already in use"
            );
            let view = MapViewOfFile(handle, 2, 0, 0, 68);
            assert!(!view.is_null());
            let stamp = GetTickCount64();
            let mut data = [0_i32; 17];
            data[0] = 2;
            data[4] = step; // Test-only scenario number in the unused sample count.
            data[8] = day.ymd as i32;
            data[9] = day.ms as i32;
            data[10] = stamp as i32;
            data[11] = (stamp >> 32) as i32;
            std::ptr::copy_nonoverlapping(data.as_ptr(), view, data.len());
            UnmapViewOfFile(view);
            Self(handle)
        }
    }
}
impl Drop for State {
    fn drop(&mut self) {
        unsafe {
            CloseHandle(self.0);
        }
    }
}

fn fixture(root: &Path) -> Result<PathBuf> {
    let path = root.join(storage::token()?);
    fs::create_dir(&path)?;
    Ok(path)
}
fn studio(dir: &Path, day: Day, step: i32) -> Result<()> {
    let _state = State::mock(day, step);
    let exe = std::env::current_exe()?.with_file_name("LedgerStudioChecks.exe");
    let mut editor = Command::new(exe)
        .args([
            "--native-ui",
            "studio",
            "--offline",
            "--parent",
            &process::id().to_string(),
            "--profile",
        ])
        .arg(dir)
        .creation_flags(0x08000000)
        .stderr(fs::File::create(dir.join(format!("step-{step}.log")))?)
        .spawn()?;
    let limit = Instant::now() + Duration::from_secs(20);
    loop {
        if let Some(status) = editor.try_wait()? {
            assert!(
                status.success(),
                "Studio step {step} failed, see {}\\step-{step}.log",
                dir.display()
            );
            break;
        }
        if Instant::now() > limit {
            let _ = editor.kill();
            let _ = editor.wait();
            panic!("Studio did not return the fixture in step {step}");
        }
        thread::sleep(Duration::from_millis(10));
    }
    assert!(
        dir.join(format!("check.ledger{step}")).is_file(),
        "fixture skipped"
    );
    Ok(())
}
fn text(dir: &Path, name: &str) -> String {
    read_text(&dir.join(name), 131_072).unwrap().unwrap()
}
fn row(dir: &Path, day: Day, ms: u64, earned: usize, issued: usize) {
    // Do not print any key material, even from an isolated fixture.
    let data = text(dir, JOURNAL);
    let tag = format!("PCD2|{}|{ms}|{earned}|{issued}|1|", day.ymd);
    assert!(data.starts_with(&tag), "missing expected {tag}");
    assert!(text(dir, RECEIPT).starts_with("PCR1|"), "missing backup");
}
fn advance(pace: &mut Rewards, day: Day, end: u64) -> u32 {
    let mut t = 0;
    let mut n = 0;
    loop {
        n += pace.pulse(Some(day), t, Some(800), true, false);
        if t == end {
            return n;
        }
        t = (t + 15_000).min(end);
    }
}
fn host(dir: &Path, day: Day, end: u64, credits: u32, offer: bool, due: bool) {
    let mut pace = Rewards::load(dir);
    assert_eq!(advance(&mut pace, day, end), credits);
    assert_eq!(pace.offer(), offer, "desktop presentation mismatch");
    assert_eq!(pace.rotation_due(), due, "rotation mismatch");
    pace.stop();
}

fn main() -> Result<()> {
    let root = std::env::current_exe()?.with_file_name("studio-probes");
    fs::create_dir(&root)?;
    let dir = fixture(&root)?;
    atomic(&dir.join(ROTATION), "PCR1|2|0|00010101|0")?;
    host(&dir, FIRST, 20 * MIN - 1000, 1, true, false);
    row(&dir, FIRST, 20 * MIN - 1000, 1, 1);
    assert_eq!(text(&dir, ROTATION), "PCR1|2|0|00010101|1199000");
    studio(&dir, FIRST, 1)?;
    row(&dir, FIRST, 20 * MIN, 2, 2);
    assert_eq!(text(&dir, "companion-offer.v1"), "1");
    assert_eq!(text(&dir, ROTATION), "PCR1|2|0|00010101|1200000");
    let stale = fixture(&root)?;
    fs::copy(dir.join(JOURNAL), stale.join(JOURNAL))?;
    println!("PASS host welcome, Studio stash, second credit at 20 minutes");

    host(&dir, FIRST, 40 * MIN - 1000, 0, true, false);
    studio(&dir, FIRST, 2)?;
    let partial = text(&dir, ALBUM);
    assert!(partial.starts_with("PC02|5|0|5|1"));
    host(&dir, FIRST, 0, 0, false, false);
    host(&dir, FIRST, 1000, 1, true, false);
    studio(&dir, FIRST, 3)?;
    row(&dir, FIRST, 60 * MIN + 15000, 3, 3);
    assert_eq!(text(&dir, ROTATION), "PCR1|2|0|00010101|3615000");
    let filed = text(&dir, ALBUM);
    assert!(filed.starts_with("PC02|-1|0|15|1"));
    assert!(
        partial.lines().skip(1).eq(filed.lines().skip(1).take(5)),
        "interrupted packet changed"
    );
    println!("PASS 60-minute credit, interrupted 2/5 reveal, unchanged cards, shutdown checkpoint");

    host(&dir, FIRST, 60 * MIN - 15000, 1, true, true);
    host(&dir, FIRST, 5 * MIN, 0, true, true);
    row(&dir, FIRST, 120 * MIN, 4, 4);
    fs::copy(dir.join(RECEIPT), stale.join(RECEIPT))?;
    studio(&dir, FIRST, 4)?;
    assert_eq!(text(&dir, ROTATION), "PCR1|1|0|20261231|0");
    assert!(text(&dir, ALBUM).starts_with("PC02|-1|0|20|1"));
    host(&dir, FIRST, 0, 0, false, false);
    host(&dir, Day { ms: 100, ..NEXT }, 0, 0, false, false);
    row(&dir, FIRST, 120 * MIN, 4, 4);
    println!("PASS four-pack cap, two-hour rotation, midnight without activity");

    studio(&dir, NEXT, 5)?;
    row(&dir, NEXT, 0, 1, 5);
    assert_eq!(text(&dir, ROTATION), "PCR1|1|0|20270101|0");
    host(&dir, FIRST, 0, 0, false, false);
    host(&dir, NEXT, 0, 0, false, false);
    studio(&dir, NEXT, 6)?;
    let original = text(&dir, ALBUM);
    assert!(original.starts_with("PC02|-1|0|25|1"));
    host(&dir, NEXT, 0, 0, false, false);
    println!("PASS year rollover, daily rotation, stale date rejected, no duplicate gift");

    let old = fixture(&root)?;
    fs::copy(dir.join(ALBUM), old.join(ALBUM))?;
    host(&old, FIRST, 0, 1, true, false);
    row(&old, FIRST, 0, 1, 6);
    studio(&old, FIRST, 7)?;
    assert!(original
        .lines()
        .skip(1)
        .eq(text(&old, ALBUM).lines().skip(1).take(25)));
    host(&old, FIRST, 0, 0, false, false);
    println!("PASS pre-schedule album retained all 25 cards and received exactly one packet");
    for step in [8, 9] {
        let old = fixture(&root)?;
        fs::copy(dir.join(ALBUM), old.join(ALBUM))?;
        atomic(&old.join(JOURNAL), "PCD1|20261231|7200000|2|7|1")?;
        if step == 9 {
            host(&old, FIRST, 0, 2, true, false);
        }
        studio(&old, FIRST, step)?;
        row(&old, FIRST, 120 * MIN, 4, 9);
        host(&old, FIRST, 0, 0, false, false);
        assert!(text(&old, ALBUM) == original);
    }
    println!("PASS PCD1 conversions in both orders, no repeated credit or spending");

    // Only genuine output files are used: a missing primary and an older
    // checkpoint paired with a more recent receipt from that same profile.
    let missing = fixture(&root)?;
    fs::copy(dir.join(ALBUM), missing.join(ALBUM))?;
    fs::copy(old.join(RECEIPT), missing.join(RECEIPT))?;
    for (profile, step) in [(&missing, 10), (&stale, 11)] {
        host(profile, FIRST, 0, 0, true, false);
        studio(profile, FIRST, step)?;
        host(profile, FIRST, 0, 0, false, false);
    }
    row(&missing, FIRST, 0, 1, 6);
    row(&stale, FIRST, 120 * MIN, 4, 4);
    assert!(text(&missing, ALBUM) == original);
    println!("PASS receipt recovery, missing and stale primary, no regrant or duplicate notice");
    Ok(())
}
