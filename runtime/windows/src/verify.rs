//! Offline checks use a fresh throwaway profile, a screen outside the virtual
//! desktop, no shell registration and a counting sink instead of an audio device.
use crate::{
    platform::{Desktop, Input, Monitor, Point, Rect},
    scene::{Role, Scene, Tick},
    settings::{Fade, Settings},
    storage::{invalid, token, Result},
};
use std::{
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
    time::Duration,
};

#[repr(C)]
#[derive(Default)]
struct Counters {
    cb: u32,
    faults: u32,
    peak: usize,
    working: usize,
    peak_paged: usize,
    paged: usize,
    peak_nonpaged: usize,
    nonpaged: usize,
    pagefile: usize,
    peak_pagefile: usize,
    private: usize,
    private_ws: usize,
    shared_commit: u64,
}
#[link(name = "psapi")]
extern "system" {
    fn GetProcessMemoryInfo(h: isize, c: *mut Counters, n: u32) -> i32;
    fn QueryWorkingSet(h: isize, buffer: *mut usize, size: u32) -> i32;
}
#[link(name = "user32")]
extern "system" {
    fn GetGuiResources(h: isize, kind: u32) -> u32;
}
pub fn mark(out: &mut dyn Write, label: &str) -> Result<()> {
    let mut c = Counters {
        cb: std::mem::size_of::<Counters>() as u32,
        ..Default::default()
    };
    let ok = unsafe { GetProcessMemoryInfo(-1, &mut c, c.cb) };
    let private = if ok != 0 && c.private_ws > 0 {
        c.private_ws
    } else {
        c.cb = std::mem::offset_of!(Counters, private_ws) as u32;
        if unsafe { GetProcessMemoryInfo(-1, &mut c, c.cb) } == 0 {
            return Err(io::Error::last_os_error());
        }
        // Older Windows builds may not provide EX2. QueryWorkingSet can touch
        // the entire capacity before filling a prefix; only reserve what we need.
        let mut buf = Vec::<usize>::with_capacity(c.working / 4096 + 768);
        if unsafe { QueryWorkingSet(-1, buf.as_mut_ptr(), (buf.capacity() * 8) as u32) } == 0 {
            return Err(io::Error::last_os_error());
        }
        unsafe {
            let n = buf.as_ptr().read();
            if n >= buf.capacity() {
                return Err(invalid("Working set too large for measurement"));
            }
            buf.set_len(n + 1);
        }
        buf[1..=buf[0]].iter().filter(|e| **e & 0x100 == 0).count() * 4096
    };
    writeln!(
        out,
        "{label},private_kib={},commit_kib={},working_kib={},gdi={},user={}",
        private / 1024,
        c.private / 1024,
        c.working / 1024,
        unsafe { GetGuiResources(-1, 0) },
        unsafe { GetGuiResources(-1, 1) }
    )?;
    out.flush()
}

pub struct Sandbox(pub PathBuf);
impl Sandbox {
    pub fn new() -> Result<Self> {
        let p = std::env::temp_dir().join(format!("PawCursor-NativeTest-{}", token()?));
        fs::create_dir(&p)?;
        Ok(Self(p))
    }
}
impl Drop for Sandbox {
    fn drop(&mut self) {
        if self.0.parent() == Some(std::env::temp_dir().as_path())
            && self
                .0
                .file_name()
                .is_some_and(|n| n.to_string_lossy().starts_with("PawCursor-NativeTest-"))
        {
            let _ = fs::remove_dir_all(&self.0);
        }
    }
}
pub fn run(root: &Path, out: &mut dyn Write) -> Result<()> {
    let profile = Sandbox::new()?;
    let mut s = Settings::default();
    let mut fade = Fade::default();
    mark(out, "start")?;
    let mut desktop = Desktop::new(s.options(false, true))?;
    mark(out, "windows")?;
    let mut scene = Scene::new(root, &profile.0, true)?;
    mark(out, "catalogue")?;
    let mut time = 0.0;
    let mut draws = 0;
    let mut covered = 0usize;
    let mut direct = 0;
    let mut i = Input {
        work: Rect {
            left: -90000,
            top: -90000,
            right: -86160,
            bottom: -87840,
        },
        pointer: Point {
            x: -88100,
            y: -89000,
        },
        dpi: 1.5,
        hz: 60,
        ..Default::default()
    };
    let mons = [Monitor {
        work: i.work,
        dpi: i.dpi,
    }];
    // Warm both the exact display path and the sound bank, without sending
    // audio to hardware or replacing the user's selected cursor.
    for n in 0..241 {
        time += 1. / 60.;
        i.raw = if n == 60 { 1 } else { 0 };
        i.left_held = i.raw != 0;
        if n > 80 && n < 150 {
            i.pointer.x += 10;
        }
        fade.step(&s, &i, time, 1. / 60.);
        let result = scene.step(&Tick {
            time,
            dt: 1. / 60.,
            paint: true,
            reset: n == 0,
            input: &i,
            settings: &s,
            nearby: None,
            monitors: &mons,
            demo: None,
        })?;
        if result.state().is_empty() || (result.is_sleeping() && result.state() != "sleep") {
            return Err(invalid("Invalid motion label"));
        }
        if !result.raster() || !result.drawn() || !result.shared() {
            return Err(invalid(format!("Missing raster or DIB at {n}")));
        }
        result.present(&mut desktop, &s, &fade, true)?;
        draws += 1;
        direct += 1;
        if n == 0 || n == 59 || n == 240 {
            mark(
                out,
                match n {
                    0 => "first_frame",
                    59 => "sitting",
                    _ => "interaction",
                },
            )?;
        }
        if n % 30 == 0 && !desktop.wait(Duration::ZERO) {
            return Err(invalid("Desktop closed"));
        }
    }
    if scene.clips() == 0 {
        return Err(invalid("No interaction sound cues"));
    }
    s.muted = true;
    for (kind, id) in (0..125)
        .map(|n| (0, n))
        .chain((0..25).filter(|k| !matches!(k, 2 | 3)).map(|n| (1, n)))
        .chain((25..=40).map(|n| (2, n)))
        .chain([(3, 0)])
    {
        let role = Role {
            kind,
            id,
            size: 1,
            spot: -1,
            ..Default::default()
        };
        scene.configure(role, None)?;
        let mut seen = false;
        for n in 0..4 {
            time += 0.025;
            let frame = scene.step(&Tick {
                time,
                dt: 0.025,
                paint: true,
                reset: n == 0,
                input: &i,
                settings: &s,
                nearby: None,
                monitors: &mons,
                demo: None,
            })?;
            if frame.drawn() {
                draws += 1;
                seen = true;
                if frame.shared() {
                    direct += 1;
                }
            }
            frame.present(&mut desktop, &s, &fade, true)?;
        }
        if !seen {
            return Err(invalid(format!("No visible output for {kind}/{id}")));
        }
        if matches!((kind, id), (0, 0) | (1, 0) | (2, 40) | (3, 0)) {
            scene.park()?;
            let frame = scene.step(&Tick {
                time: time + 0.010,
                dt: 0.010,
                paint: true,
                reset: true,
                input: &i,
                settings: &s,
                nearby: None,
                monitors: &mons,
                demo: None,
            })?;
            if !frame.shared() || !frame.drawn() {
                return Err(invalid("Resume after release failed"));
            }
            frame.present(&mut desktop, &s, &fade, true)?;
            draws += 1;
            direct += 1;
        }
        covered += 1;
        if !desktop.wait(Duration::ZERO) {
            return Err(invalid("Desktop closed"));
        }
    }
    if direct != draws || covered != 165 {
        return Err(invalid("Incomplete DIB coverage"));
    }
    mark(out, "after_all_models")?;
    scene.reload()?;
    if scene.role().kind != 0 || scene.role().id != 0 {
        return Err(invalid("Default companion not restored"));
    }
    scene.laser(&mut desktop, Some((i.pointer, time, i.dpi)))?;
    scene.laser(&mut desktop, None)?;
    let cues = scene.clips();
    drop(scene);
    drop(desktop);
    mark(out, "destroyed")?;
    writeln!(
        out,
        "PASS roles={covered} drawn={draws} shared={direct} cues={cues}"
    )?;
    Ok(())
}

#[link(name = "kernel32")]
extern "system" {
    fn OpenProcess(rights: u32, inherit: i32, pid: u32) -> isize;
    fn CloseHandle(h: isize) -> i32;
    fn GetCurrentThreadId() -> u32;
}
#[link(name = "user32")]
extern "system" {
    fn GetThreadDesktop(tid: u32) -> isize;
    fn GetUserObjectInformationW(
        handle: isize,
        index: i32,
        data: *mut u16,
        size: u32,
        needed: *mut u32,
    ) -> i32;
}
fn private_desktop() -> bool {
    let mut value = [0u16; 128];
    let mut size = 0u32;
    unsafe {
        let desktop = GetThreadDesktop(GetCurrentThreadId());
        if desktop == 0
            || GetUserObjectInformationW(desktop, 2, value.as_mut_ptr(), 256, &mut size) == 0
        {
            return false;
        }
    }
    let text = String::from_utf16_lossy(&value);
    text.starts_with("PawCursor.Isolated.")
}
struct Probe(isize);
impl Probe {
    fn open(pid: u32) -> Result<Probe> {
        let h = unsafe { OpenProcess(0x410, 0, pid) };
        if h == 0 {
            return Err(io::Error::last_os_error());
        }
        Ok(Self(h))
    }
    fn private(h: isize) -> usize {
        let mut c = Counters {
            cb: std::mem::size_of::<Counters>() as u32,
            ..Default::default()
        };
        if unsafe { GetProcessMemoryInfo(h, &mut c, c.cb) } == 0 {
            return 0;
        }
        c.private_ws / 1024
    }
}
impl Drop for Probe {
    fn drop(&mut self) {
        unsafe {
            CloseHandle(self.0);
        }
    }
}

fn cpu_ms() -> Result<f64> {
    #[link(name = "kernel32")]
    extern "system" {
        fn GetProcessTimes(
            h: isize,
            created: *mut u64,
            exit: *mut u64,
            kernel: *mut u64,
            user: *mut u64,
        ) -> i32;
    }
    let (mut a, mut b, mut k, mut u) = (0, 0, 0, 0);
    if unsafe { GetProcessTimes(-1, &mut a, &mut b, &mut k, &mut u) } == 0 {
        return Err(io::Error::last_os_error());
    }
    Ok((k + u) as f64 / 10_000.)
}

pub fn integration(root: &Path, out: &mut dyn Write, long: bool, driver: bool) -> Result<()> {
    use crate::{bridge::Action, host::Host, platform::Command, session::Launch};
    use std::time::Instant;
    if !private_desktop() {
        return Err(invalid("Run the private desktop acceptance script"));
    }
    let sandbox = Sandbox::new()?;
    let mut app = Host::new(root, &sandbox.0, None, Launch::default())?;
    let mut i = Input {
        pointer: Point { x: 1950, y: 1160 },
        dpi: 1.5,
        hz: 60,
        work: Rect {
            left: 0,
            top: 0,
            right: 3840,
            bottom: 2160,
        },
        ..Default::default()
    };
    i.monitor = i.work;
    let frame = |app: &mut Host, i: Input| -> Result<()> {
        let wait = app
            .frame(Some(i))?
            .ok_or_else(|| invalid("Unexpected shutdown"))?;
        if !wait.pump(&mut app.desktop) {
            return Err(invalid("Window was closed"));
        }
        Ok(())
    };
    app.bridge.request(Action::Sync);
    let deadline = Instant::now() + Duration::from_secs(45);
    while app.last_child.is_none() {
        frame(&mut app, i)?;
        if Instant::now() > deadline {
            return Err(invalid("Preparations timed out"));
        }
    }
    if app.last_child != Some((Action::Sync, 0)) {
        return Err(invalid(format!("Sync failed {:?}", app.last_child)));
    }
    let packs = fs::read_dir(sandbox.0.join("Companions"))?
        .filter_map(|e| e.ok())
        .filter(|e| e.path().extension().is_some_and(|s| s == "paw"))
        .count();
    if packs != 36 {
        return Err(invalid(format!("Expected 36 starter packs, found {packs}")));
    }
    for _ in 0..12 {
        frame(&mut app, i)?;
    }
    let idle_begin = Instant::now();
    let idle_cpu = cpu_ms()?;
    let idle_drawn = app.drawn;
    for _ in 0..if long { 420 } else { 48 } {
        frame(&mut app, i)?;
    }
    writeln!(
        out,
        "idle,elapsed_s={:.3},cpu_ms={:.3},drawn={}",
        idle_begin.elapsed().as_secs_f64(),
        cpu_ms()? - idle_cpu,
        app.drawn - idle_drawn
    )?;
    if app.drawn == 0 {
        return Err(invalid("First frame was not drawn"));
    }
    mark(out, "desktop")?;
    let start = Instant::now();
    let mut peak = 0;
    let loops = if driver {
        0
    } else if long {
        60
    } else {
        10
    };
    for k in 1..=loops {
        let began = Instant::now();
        app.command(Command::Studio);
        frame(&mut app, i)?;
        let pid = app
            .bridge
            .pid()
            .ok_or_else(|| invalid("Studio did not start"))?;
        let probe = Probe::open(pid)?;
        let mut open = None;
        let mut local_peak = 0;
        let mut closing = false;
        // During one real Studio session, both sides must observe pause
        // and resume before the child exits and returns its final status.
        let mut check_pause = k == 2;
        let mut check_resume = false;
        while app.bridge.active() {
            if open.is_none() && app.bridge.shown() {
                open = Some(began.elapsed());
            }
            let current = Probe::private(-1) + Probe::private(probe.0);
            local_peak = local_peak.max(current);
            if check_pause && open.is_some() {
                app.command(Command::Pause);
                check_pause = false;
                check_resume = true;
            } else if check_resume && app.paused {
                app.command(Command::Pause);
                check_resume = false;
                writeln!(out, "studio_pause,child=visible,paused=1")?;
            }
            if !closing
                && !check_pause
                && !check_resume
                && !app.paused
                && open.is_some_and(|at| began.elapsed() > at + Duration::from_millis(400))
            {
                closing = true;
                if k % 2 == 0 {
                    app.command(Command::Studio);
                } else {
                    app.bridge.close();
                }
            }
            if began.elapsed() > Duration::from_secs(15) {
                return Err(invalid(format!(
                    "Studio {k} timed out, visible {:?}, close {closing}",
                    open
                )));
            }
            frame(&mut app, i)?;
        }
        drop(probe);
        if app.last_child != Some((Action::Studio, 0)) || !closing {
            return Err(invalid(format!(
                "Studio {k} failed {:?}, first frame {open:?}",
                app.last_child
            )));
        }
        peak = peak.max(local_peak);
        writeln!(
            out,
            "studio,{k},visible_ms={},roundtrip_ms={},combined_peak_kib={local_peak}",
            open.unwrap().as_millis(),
            began.elapsed().as_millis()
        )?;
        let until = Instant::now()
            + Duration::from_millis(if long || k == 1 || k == loops {
                3500
            } else {
                450
            });
        while Instant::now() < until {
            frame(&mut app, i)?;
        }
        mark(out, &format!("closed_{k}"))?;
    }
    if sandbox.0.join("companion-packs.v1").exists() {
        return Err(invalid("Offline reward was committed"));
    }
    app.command(Command::Pause);
    frame(&mut app, i)?;
    if !app.paused {
        return Err(invalid("Pause not honored"));
    }
    if !driver {
        let ready = Instant::now() + Duration::from_millis(2800);
        while Instant::now() < ready {
            frame(&mut app, i)?;
        }
        mark(out, "parked")?;
    }
    app.command(Command::Pause);
    frame(&mut app, i)?;
    if app.paused {
        return Err(invalid("Resume not honored"));
    }
    app.command(Command::Suspend);
    frame(&mut app, i)?;
    app.command(Command::Resume);
    frame(&mut app, i)?;
    let prior = app.drawn;
    i.game_hidden = true;
    frame(&mut app, i)?;
    i.game_hidden = false;
    i.fullscreen = true;
    frame(&mut app, i)?;
    if app.drawn != prior {
        return Err(invalid("Hidden frame drawn"));
    }
    i.fullscreen = false;
    let before = app.drawn;
    let begin = Instant::now();
    let motion_cpu = cpu_ms()?;
    for k in 0..if long { 3600 } else { 240 } {
        let angle = k as f64 * 0.085;
        i.pointer = Point {
            x: 1950 + (angle.sin() * 720.) as i32,
            y: 1160 + (angle.cos() * 370.) as i32,
        };
        i.press = if k % 45 == 20 { 1 } else { 0 };
        i.raw = i.press;
        i.left_held = i.raw != 0;
        i.scroll = if k % 180 == 100 { 120 } else { 0 };
        frame(&mut app, i)?;
    }
    let active = begin.elapsed().as_secs_f64();
    let fps = (app.drawn - before) as f64 / active;
    if fps < 5.0 {
        return Err(invalid("Active cadence missing"));
    }
    writeln!(
        out,
        "active,elapsed_s={active:.3},cpu_ms={:.3},drawn={}",
        cpu_ms()? - motion_cpu,
        app.drawn - before
    )?;
    mark(out, "moving")?;
    if driver {
        // This opt-in run never connects a scene callback to a real device.
        let mut player = crate::audio::Player::default();
        for rate in [24000, 22050] {
            let backend = player.silence_probe(rate);
            mark(out, &format!("silence_{rate}_{backend}"))?;
            for _ in 0..16 {
                frame(&mut app, i)?;
            }
        }
        let drain = Instant::now();
        while drain.elapsed() < Duration::from_millis(5200) {
            frame(&mut app, i)?;
        }
        mark(out, "device_retired")?;
    }
    i.press = 0;
    i.raw = 0;
    i.scroll = 0;
    i.left_held = false;
    for (scale, hz) in [(1., 60), (2., 144), (1.5, 60)] {
        i.dpi = scale;
        i.hz = hz;
        app.command(Command::Display);
        for _ in 0..30 {
            frame(&mut app, i)?;
        }
        mark(out, &format!("dpi_{scale}"))?;
    }
    app.command(Command::Menu(Point { x: 120, y: 180 }));
    frame(&mut app, i)?;
    let menu = Instant::now();
    while app.bridge.active() {
        if menu.elapsed() > Duration::from_millis(1000) {
            app.bridge.close();
        }
        if menu.elapsed() > Duration::from_secs(8) {
            return Err(invalid("Menu would not close"));
        }
        frame(&mut app, i)?;
    }
    if !matches!(app.last_child, Some((Action::Menu(_), 0))) {
        return Err(invalid(format!("Menu failed {:?}", app.last_child)));
    }
    mark(out, "resumed")?;
    app.command(Command::Quit);
    if app.frame(Some(i))?.is_some() {
        return Err(invalid("Quit ignored"));
    }
    let cues = app.scene.clips();
    let drawn = app.drawn;
    drop(app);
    mark(out, "released")?;
    writeln!(out,"PASS session loops={loops} active_fps={fps:.2} combined_peak_kib={peak} packs={packs} drawn={drawn} silent_cues={cues} elapsed_s={:.1}",start.elapsed().as_secs_f64())?;
    Ok(())
}
