//! GUI tests run on a private UI thread. No tray icon, global shortcuts, raw
//! input registration, desktop capture or synthetic system input are used.
use super::*;
#[link(name = "kernel32")]
extern "system" {
    fn CreateEventW(
        attrs: *const std::ffi::c_void,
        manual: i32,
        initial: i32,
        name: *const u16,
    ) -> Handle;
    fn SetEvent(event: Handle) -> i32;
    fn GetCurrentProcess() -> Handle;
}
#[link(name = "user32")]
extern "system" {
    fn IsWindow(hwnd: Handle) -> i32;
    fn IsWindowVisible(hwnd: Handle) -> i32;
    fn PostMessageW(hwnd: Handle, msg: u32, w: usize, l: isize) -> i32;
    fn GetGuiResources(process: Handle, kind: u32) -> u32;
}
fn detached() -> Desktop {
    let d = Desktop::new(Options {
        input: false,
        tray: false,
        ..Default::default()
    })
    .unwrap();
    assert!(!d.raw_available());
    assert_eq!(d.hotkeys(), (false, false));
    d
}
#[test]
fn x64_layout() {
    if size_of::<usize>() == 8 {
        assert_eq!(size_of::<Msg>(), 48);
        assert_eq!(size_of::<WindowClass>(), 72);
        assert_eq!(size_of::<NotifyIcon>(), 976);
        assert_eq!(size_of::<IconId>(), 40);
        assert_eq!(size_of::<MonitorInfo>(), 104);
        assert_eq!(size_of::<Device>(), 16);
        assert_eq!(size_of::<Gui>(), 72);
        assert_eq!(size_of::<Cursor>(), 24);
        assert_eq!(size_of::<BitmapHeader>(), 40);
        assert_eq!(size_of::<Monitor>(), 20);
        assert_eq!(size_of::<SpaceMap>(), 1136);
    }
}
#[test]
fn isolated_native_host() {
    let mut d = detached();
    let hwnd = d.hwnd();
    let sample = d.sample(None);
    assert!(
        sample.work.width() > 0 && sample.work.height() > 0 && sample.hz > 0 && sample.dpi > 0.
    );
    assert!(!d.monitors().is_empty());
    assert_eq!(unsafe { IsWindowVisible(hwnd) }, 0);
    assert_eq!(unsafe { host::window_proc(hwnd, 0x84, 0, 0) }, -1);
    assert_eq!(unsafe { host::window_proc(hwnd, 0x21, 0, 0) }, 3);
    assert_eq!(
        unsafe { GetWindowLongPtrW(hwnd, -20) } & 0x0808_00a8,
        0x0808_00a8
    );
    let (x, y) = unsafe { (GetSystemMetrics(76) - 300, GetSystemMetrics(77) - 300) };
    assert!(d.pixels(0, 0).is_err());
    assert!(d.pixels(u32::MAX, 32).is_err());
    let pixels = d.pixels(128, 128).unwrap();
    pixels.fill(0x44112233);
    let first = pixels.as_ptr();
    d.present(x, y, 210).unwrap();
    assert_ne!(unsafe { IsWindowVisible(hwnd) }, 0);
    assert_ne!(unsafe { GetForegroundWindow() }, hwnd);
    assert_eq!(d.pixels(128, 128).unwrap().as_ptr(), first);
    assert_eq!(d.pixels(128, 128).unwrap()[0], 0x44112233);
    let overlay = d.layer(3).unwrap();
    overlay.pixels(12, 17).unwrap().fill(0x88112233);
    overlay.present(x, y, 200).unwrap();
    let secondary = overlay.hwnd();
    d.hide_layers();
    assert_eq!(unsafe { IsWindowVisible(secondary) }, 0);
    d.present(x, y, 0).unwrap();
    assert_eq!(unsafe { IsWindowVisible(hwnd) }, 0);
    let gdi = || unsafe { GetGuiResources(GetCurrentProcess(), 0) };
    let before = gdi();
    for i in 0..128 {
        d.pixels(60 + (i % 17), 56).unwrap().fill(0x44001122);
        d.present(x, y, 199).unwrap();
    }
    assert!(gdi() <= before + 2);
    d.release_pixels();
    assert!(d.present(x, y, 100).is_err());
    drop(d);
    assert_eq!(unsafe { IsWindow(hwnd) }, 0);
    assert_eq!(unsafe { IsWindow(secondary) }, 0);
}
#[test]
fn isolated_messages_and_wake_handles() {
    let mut d = detached();
    let hwnd = d.hwnd();
    let post = |msg, w, l| assert_ne!(unsafe { PostMessageW(hwnd, msg, w, l) }, 0);
    let events = [0; 2].map(|_| unsafe { CreateEventW(ptr::null(), 0, 0, ptr::null()) });
    for (n, &h) in events.iter().enumerate() {
        assert_ne!(h, 0);
        assert_eq!(d.add_wake(h), n);
    }
    assert_eq!(d.add_wake(0), usize::MAX);
    assert_eq!(d.add_wake(events[0]), 0);
    let commands = |d: &mut Desktop| {
        let mut v = Vec::new();
        while let Some(c) = d.command() {
            if c != Command::Display {
                v.push(c);
            }
        }
        v
    };
    d.wait(Duration::ZERO);
    let _ = commands(&mut d);
    post(0x8064, 11, -33);
    post(0x806e, 97, 101);
    assert!(d.wait(Duration::from_secs(1)));
    assert_eq!(
        commands(&mut d),
        [Command::App(0x8064, 11, -33), Command::App(0x806e, 97, 101)]
    );
    post(0x2b1, 7, 0);
    post(0x218, 4, 0);
    post(0x2b1, 8, 0);
    assert!(d.wait(Duration::from_millis(500)));
    assert_eq!(commands(&mut d), [Command::Suspend]);
    assert!(d.sample(None).suspended);
    post(0x218, 18, 0);
    d.wait(Duration::from_millis(100));
    assert_eq!(commands(&mut d), [Command::Resume]);
    assert!(!d.sample(None).suspended);
    // Signal after the high-resolution wait is armed, not before entering it.
    let h = events[1];
    let sender = std::thread::spawn(move || {
        std::thread::sleep(Duration::from_millis(15));
        assert_ne!(unsafe { SetEvent(h) }, 0);
    });
    assert!(d.wait(Duration::from_secs(2)));
    sender.join().unwrap();
    assert_eq!(commands(&mut d), [Command::Wake(1)]);
    assert_ne!(unsafe { SetEvent(events[0]) }, 0);
    assert!(d.wait(Duration::ZERO));
    assert_eq!(commands(&mut d), [Command::Wake(0)]);
    let start = Instant::now();
    assert!(d.wait(Duration::from_millis(9)));
    assert!(start.elapsed() >= Duration::from_millis(7));
    assert_eq!(commands(&mut d), []);
    post(0x10, 0, 0);
    assert!(!d.wait(Duration::from_secs(1)));
    assert_eq!(commands(&mut d), [Command::Quit]);
    drop(d);
    for h in events {
        assert_ne!(unsafe { SetEvent(h) }, 0); // borrowed handles remain caller-owned
        unsafe {
            CloseHandle(h);
        }
    }
}

#[test]
fn refresh_shell_and_resume_on_private_window() {
    let mut d = detached();
    let hwnd = d.hwnd();
    let post = |msg, w| assert_ne!(unsafe { PostMessageW(hwnd, msg, w, 0) }, 0);
    let taskbar = unsafe { RegisterWindowMessageW(wide("TaskbarCreated").as_ptr()) };
    assert_ne!(taskbar, 0);
    d.wait(Duration::ZERO);
    while d.command().is_some() {}
    d.mail.changed.set(false);
    post(taskbar, 0);
    d.wait(Duration::ZERO);
    assert!(d.mail.restore_tray.get() && d.mail.changed.get());
    let mut opts = d.mail.options.get();
    opts.hide_capture = true;
    d.configure(opts);
    let _ = d.layer(1).unwrap();
    post(0x031e, 0);
    post(0x2b1, 2); // disconnected
    post(0x2b1, 3); // remote connect
    d.wait(Duration::ZERO);
    assert!(!d.mail.renew_capture.get() && !d.mail.suspended());
    assert_eq!(d.command(), Some(Command::Suspend));
    assert_eq!(d.command(), Some(Command::Resume));
    let input = d.sample(None);
    assert!(input.no_pointer && input.reset && !d.raw_available());
    assert!(d
        .space_map(&input, true, false, false, false, None)
        .is_none());
    assert_eq!(d.space_stats().count, 0);
    opts.hide_capture = false;
    d.configure(opts);
    assert!(d.privacy_ready());
}

#[test]
fn borrowed_scene_dib_and_layer_order() {
    #[link(name = "user32")]
    extern "system" {
        fn GetWindow(window: Handle, command: u32) -> Handle;
    }
    let mut d = detached();
    assert!(!d.balloon("test", "no icon", false));
    d.hide_layer(31);
    assert!(d.layers.is_empty());
    let mut pixels = ptr::null_mut();
    let mut dc = 0;
    for (w, h) in [(0, 1), (-3, 3), (7000, 7000), (i32::MAX, i32::MAX)] {
        assert_eq!(unsafe { create_dib(w, h, &mut pixels, &mut dc) }, 0);
        assert_eq!(dc, 0);
        assert!(pixels.is_null());
    }
    assert_eq!(unsafe { create_dib(5, 5, ptr::null_mut(), &mut dc) }, 0);
    assert_eq!(unsafe { create_dib(5, 5, &mut pixels, ptr::null_mut()) }, 0);
    let id = unsafe { create_dib(192, 128, &mut pixels, &mut dc) };
    assert!(id > 0);
    assert_ne!(dc, 0);
    assert!(!pixels.is_null());
    let (x, y) = unsafe { (GetSystemMetrics(76) - 300, GetSystemMetrics(77) - 300) };
    unsafe {
        pixels.cast::<u32>().write(0x44332211);
    }
    assert!(d.present_dc(dc, x, y, 193, 127, 255).is_err());
    assert!(d.present_dc(dc, x, y, 1, -1, 255).is_err());
    assert!(d.present_dc(0, x, y, 1, 1, 255).is_err());
    assert!(d.present_dc(d.hwnd(), x, y, 1, 1, 255).is_err());
    d.present_dc(dc, x, y, 180, 101, 239).unwrap();
    assert!(d.present(x, y, 239).is_err());
    assert_ne!(unsafe { GetForegroundWindow() }, d.hwnd());
    let mut rect = Rect::default();
    assert_ne!(unsafe { GetWindowRect(d.hwnd(), &mut rect) }, 0);
    assert_eq!((rect.width(), rect.height()), (180, 101));
    // Create in reverse order. The trail must not obscure the cat or figures.
    for n in [3, 2, 1, 0] {
        d.layer(n)
            .unwrap()
            .present_dc(dc, x, y, 56, 36, 255)
            .unwrap();
    }
    let lower = d.layer(0).unwrap().hwnd();
    let middle = d.hwnd();
    let upper = d.layer(1).unwrap().hwnd();
    let above = |start: Handle, target: Handle| {
        let mut h = start;
        for _ in 0..512 {
            h = unsafe { GetWindow(h, 3) };
            if h == target {
                return true;
            }
            if h == 0 {
                return false;
            }
        }
        false
    };
    assert!(above(lower, middle) && above(middle, upper));
    d.hide_layer(0);
    assert_eq!(unsafe { IsWindowVisible(lower) }, 0);
    d.layer(0)
        .unwrap()
        .present_dc(dc, x, y, 66, 66, 133)
        .unwrap();
    assert!(above(lower, middle) && above(middle, upper));
    d.release_pixels();
    assert_eq!(unsafe { pixels.cast::<u32>().read() }, 0x44332211);
    d.present_dc(dc, x, y, 192, 128, 255).unwrap();
    unsafe {
        release_dib(id);
        release_dib(id);
        release_dib(isize::MAX);
    }
    assert!(d.present_dc(dc, x, y, 192, 128, 255).is_err());
    let id2 = unsafe { create_dib(4, 3, &mut pixels, &mut dc) };
    assert!(id2 > 0 && id2 != id);
    unsafe {
        release_dib(id);
    }
    d.present_dc(dc, x, y, 4, 3, 255).unwrap();
    unsafe {
        release_dib(id2);
    }
}

#[test]
fn idle_motion_can_wake_but_cannot_force_frames() {
    let mut d = detached();
    d.wait(Duration::ZERO);
    while d.command().is_some() {}
    d.mail.motion.set(true);
    let start = Instant::now();
    d.wait_frame(Duration::from_millis(23));
    assert!(start.elapsed() >= Duration::from_millis(21));
    let start = Instant::now();
    d.wait_actions(Duration::from_millis(36));
    assert!(start.elapsed() >= Duration::from_millis(34));
    let start = Instant::now();
    d.mail.pressed.set(1);
    d.wait_actions(Duration::from_millis(700));
    assert!(start.elapsed() < Duration::from_millis(400));
    assert_eq!(d.mail.pressed.replace(0), 1);
    let start = Instant::now();
    d.mail.wheel.set(120);
    d.wait_actions(Duration::from_millis(700));
    assert!(start.elapsed() < Duration::from_millis(400));
    assert_eq!(d.mail.wheel.replace(0), 120);
    let start = Instant::now();
    d.wait(Duration::from_millis(700));
    assert!(start.elapsed() < Duration::from_millis(400));
}

#[test]
fn negative_coordinates_and_layer_order_survive_hide_and_resize() {
    #[link(name = "user32")]
    extern "system" {
        fn GetWindow(hwnd: Handle, command: u32) -> Handle;
    }
    let mut d = detached();
    let mut bits = ptr::null_mut();
    let mut dc = 0;
    let id = unsafe { create_dib(307, 173, &mut bits, &mut dc) };
    assert!(id > 0);
    // Stay entirely off the virtual desktop, even with monitors to its left.
    let left = unsafe { GetSystemMetrics(76) }.min(0) - 1200;
    let top = unsafe { GetSystemMetrics(77) }.min(0) - 800;
    let z = [
        d.layer(0).unwrap().hwnd(), // trail
        d.hwnd(),
        d.layer(1).unwrap().hwnd(), // figures
        d.layer(2).unwrap().hwnd(), // laser
    ];
    let affinity = d.privacy_ready();
    for frame in 0..32 {
        let (x, y) = (left + frame * 12, top + frame * 7);
        let (w, h) = (103 + frame * 6, 132 + frame);
        unsafe {
            bits.cast::<u32>()
                .add(((h - 1) * 307 + w - 1) as usize)
                .write(0x01000000)
        };
        for slot in [3, 1, 2, 0] {
            let layer = match slot {
                0 => d.layer(0).unwrap(),
                1 => &mut d.main,
                n => d.layer(n - 1).unwrap(),
            };
            layer.present_dc(dc, x, y, w, h, 143).unwrap();
            let hwnd = z[slot];
            let mut r = Rect::default();
            assert_ne!(unsafe { GetWindowRect(hwnd, &mut r) }, 0);
            assert_eq!((r.left, r.top, r.width(), r.height()), (x, y, w, h));
            assert_ne!(unsafe { IsWindowVisible(hwnd) }, 0);
            assert_ne!(unsafe { GetWindowLongPtrW(hwnd, -20) } & 8, 0); // TOPMOST
            assert_eq!(unsafe { host::window_proc(hwnd, 0x84, 0, 0) }, -1); // click through
            if affinity {
                let mut flags = 0;
                assert_ne!(unsafe { GetWindowDisplayAffinity(hwnd, &mut flags) }, 0);
                assert_eq!(flags, 0x11);
            }
        }
        for pair in z.windows(2) {
            let mut hwnd = pair[0];
            for _ in 0..512 {
                hwnd = unsafe { GetWindow(hwnd, 3) }; // GW_HWNDPREV
                if hwnd == pair[1] || hwnd == 0 {
                    break;
                }
            }
            assert_eq!(hwnd, pair[1]);
        }
        if frame % 4 == 3 {
            d.hide();
            d.hide_layers();
            for hwnd in z {
                assert_eq!(unsafe { IsWindowVisible(hwnd) }, 0);
            }
        }
    }
    unsafe { release_dib(id) };
}
