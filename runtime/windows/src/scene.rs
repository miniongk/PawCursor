//! Narrow boundary for the existing offline model definitions, compiled
//! ahead of time. The resident Windows runtime owns all windows and devices.
//! The mutable borrow of Scene bounds the lifetime of a rendered frame.
use crate::{
    audio::Player,
    platform::{self, Desktop, Input, Monitor, Point, Rect, SpaceMap},
    settings::{Fade, Settings},
    storage::{invalid, lock_component, wide, Result},
};
use std::{
    ffi::{c_char, c_void, CStr},
    io,
    marker::PhantomData,
    mem::size_of,
    path::Path,
    ptr::{null, null_mut, NonNull},
};

#[derive(Default, Debug, Copy, Clone, PartialEq, Eq)]
#[repr(C)]
pub struct Role {
    pub kind: i32,
    pub id: i32,
    pub size: i32,
    pub spot: i32,
    pub pin_x: i32,
    pub pin_y: i32,
}
impl Role {
    pub fn pin(self) -> Option<Point> {
        (0..=4).contains(&self.spot).then_some(Point {
            x: self.pin_x,
            y: self.pin_y,
        })
    }
    pub fn classic(self) -> bool {
        self.spot == -3
    }
    pub fn smart(self) -> bool {
        self.spot == -1
    }
    pub fn duo(self) -> bool {
        self.kind == 3
    }
    pub fn group(self) -> bool {
        self.kind == 2 && self.id == 40
    }
}

#[repr(C)]
struct WireInput {
    time: f64,
    dt: f64,
    work: Rect,
    caret: Rect,
    x: i32,
    y: i32,
    press: i32,
    scroll: i32,
    volume_key: i32,
    toy: i32,
    flags: u32,
    distance: i32,
    policy: i32,
    dpi: f32,
    nearby: *const SpaceMap,
    monitors: *const Monitor,
    monitor_count: i32,
    volume: i32,
    demo: *const c_char,
}
pub struct Tick<'a> {
    pub time: f64,
    pub dt: f64,
    pub paint: bool,
    pub reset: bool,
    pub input: &'a Input,
    pub settings: &'a Settings,
    pub nearby: Option<&'a SpaceMap>,
    pub monitors: &'a [Monitor],
    pub demo: Option<&'a CStr>,
}
impl Tick<'_> {
    fn wire(&self, role: Role) -> WireInput {
        let i = self.input;
        let s = self.settings;
        let mut flags = 0;
        let mut set = |cond: bool, bit: u32| {
            if cond {
                flags |= bit
            }
        };
        set(self.paint, 1);
        set(self.reset || i.reset, 2);
        set(i.dragging, 4);
        set(i.precision, 8);
        set(i.text_pointer, 16);
        set(i.menu, 32);
        set(i.no_pointer, 64);
        set(i.left_held, 128);
        set(i.obscured, 256);
        set(i.busy, 512);
        set(i.dragging && s.yarn, 1024);
        set(s.yarn, 2048);
        set(s.react, 4096);
        set(s.reduced, 8192);
        set(s.keep_clear, 16384);
        set(s.outline, 32768);
        WireInput {
            time: self.time,
            dt: self.dt,
            work: i.work,
            caret: i.caret.unwrap_or_default(),
            x: i.pointer.x,
            y: i.pointer.y,
            press: i.raw,
            scroll: i.scroll,
            volume_key: i.volume,
            toy: s.toy,
            flags,
            distance: s.distance,
            policy: s.policy,
            dpi: i.dpi,
            nearby: self.nearby.map_or(null(), |p| p),
            monitors: self.monitors.as_ptr(),
            monitor_count: self.monitors.len().min(128) as i32,
            volume: s.volume(role.kind),
            demo: self.demo.map_or(null(), |s| s.as_ptr()),
        }
    }
}
#[repr(C)]
#[derive(Default)]
struct Surface {
    pixels: *const u8,
    x: i32,
    y: i32,
    w: i32,
    h: i32,
    stride: i32,
    alpha: i32,
    hdc: isize,
}
impl Surface {
    fn visible(&self) -> bool {
        !self.pixels.is_null() && self.alpha > 0
    }
    fn validate(&self) -> Result<()> {
        if self.w < 1
            || self.h < 1
            || self.w > 32768
            || self.h > 32768
            || self.pixels.is_null()
            || self.stride < self.w * 4
            || self.stride as i64 * self.h as i64 > 268435456
            || self.stride % 4 != 0
            || self.pixels.align_offset(4) != 0
        {
            return Err(invalid("Invalid scene layer"));
        }
        Ok(())
    }
    fn copy(&self, dest: &mut [u32]) {
        for (row, chunk) in dest.chunks_exact_mut(self.w as usize).enumerate() {
            unsafe {
                let start = self.pixels.add(row * self.stride as usize).cast::<u32>();
                chunk.copy_from_slice(std::slice::from_raw_parts(start, self.w as usize));
            }
        }
    }
    fn show(&self, d: &mut Desktop, layer: Option<usize>, alpha: u8) -> Result<()> {
        if !self.visible() || alpha == 0 {
            if let Some(k) = layer {
                d.hide_layer(k);
            } else {
                d.hide();
            }
            return Ok(());
        }
        self.validate()?;
        if let Some(k) = layer {
            let l = d.layer(k)?;
            if self.hdc != 0 {
                return l.present_dc(self.hdc, self.x, self.y, self.w, self.h, alpha);
            }
            self.copy(l.pixels(self.w as u32, self.h as u32)?);
            l.present(self.x, self.y, alpha)
        } else {
            if self.hdc != 0 {
                return d.present_dc(self.hdc, self.x, self.y, self.w, self.h, alpha);
            }
            self.copy(d.pixels(self.w as u32, self.h as u32)?);
            d.present(self.x, self.y, alpha)
        }
    }
}

#[repr(C)]
struct Output {
    trail: Surface,
    cat: Surface,
    figures: Surface,
    footprint: Rect,
    ball_x: f32,
    ball_y: f32,
    flags: u32,
    alpha: i32,
    hit: i32,
    voice: i32,
    figure_cue: i32,
    interval_ms: i32,
    state: [u8; 48],
    motion_cue: [u8; 48],
}
const _: () = {
    assert!(size_of::<Output>() == 264);
    assert!(size_of::<Surface>() == 40);
    assert!(size_of::<WireInput>() == 120);
    assert!(size_of::<Role>() == 24);
    assert!(size_of::<Monitor>() == 20);
    assert!(size_of::<SpaceMap>() == 1136);
};

type AudioSink = unsafe extern "C" fn(*mut c_void, *const u8, i32);
type CreateDib = unsafe extern "C" fn(i32, i32, *mut *mut u8, *mut isize) -> isize;
type ReleaseDib = unsafe extern "C" fn(isize);

#[link(name = "kernel32")]
extern "system" {
    fn LoadLibraryExW(name: *const u16, file: isize, flags: u32) -> isize;
    fn GetProcAddress(module: isize, name: *const u8) -> *mut c_void;
}
#[link(name = "user32")]
extern "system" {
    fn SetSystemCursor(cursor: isize, id: u32) -> i32;
    fn DestroyCursor(cursor: isize) -> i32;
    fn SystemParametersInfoW(action: u32, param: u32, value: *mut c_void, flags: u32) -> i32;
}

struct Api {
    create: unsafe extern "C" fn(*const u16, *mut Role) -> isize,
    retry: unsafe extern "C" fn(isize, *mut Role) -> i32,
    park: Option<unsafe extern "C" fn(isize) -> i32>,
    reload_packs: unsafe extern "C" fn(isize, *mut Role) -> i32,
    reload: unsafe extern "C" fn(isize, *mut Role) -> i32,
    config: unsafe extern "C" fn(isize, i32, i32, i32, i32, i32, i32, i32, *const c_char) -> i32,
    step: unsafe extern "C" fn(isize, *const WireInput, *mut Output) -> i32,
    destroy: unsafe extern "C" fn(isize),
    error: unsafe extern "C" fn() -> *const c_char,
    foley: unsafe extern "C" fn(
        Option<unsafe extern "C" fn(i32, i32, i32, f64, f64, f64, *mut u8, i32) -> i32>,
    ),
    mixer: unsafe extern "C" fn(
        Option<unsafe extern "C" fn(*mut c_void, *const crate::mixer::Track, i32) -> i32>,
    ),
    audio: unsafe extern "C" fn(Option<AudioSink>, *mut c_void),
    dib: unsafe extern "C" fn(Option<CreateDib>, Option<ReleaseDib>),
    talk_anchor: unsafe extern "C" fn(isize, i32, *mut i32, *mut i32) -> i32,
    cursor: unsafe extern "C" fn(i32, *const u16) -> isize,
    name: unsafe extern "C" fn(*const Role, i32, i32, *mut u16, i32) -> i32,
    laser: unsafe extern "C" fn(i32, i32, f64, f32, *mut Surface) -> i32,
}
impl Api {
    fn load(root: &Path) -> Result<Self> {
        let (path, _read_guard) =
            lock_component(root, "paw_scene.dll", option_env!("PAW_SCENE_SHA256"))?;
        // Never search the current directory or a companion folder. NativeAOT
        // libraries stay mapped until process exit: no unsafe FreeLibrary.
        let m = unsafe { LoadLibraryExW(wide(path).as_ptr(), 0, 0x100 | 0x800) };
        if m == 0 {
            return Err(io::Error::last_os_error());
        }
        macro_rules! entry {
            ($name:literal) => {{
                let p = unsafe {
                    GetProcAddress(m, concat!("paw_scene_", $name, "\0").as_ptr().cast())
                };
                if p.is_null() {
                    return Err(invalid(concat!("Missing scene export ", $name)));
                }
                // The constant symbol name and C signatures mirror paw_scene.h.
                #[allow(clippy::missing_transmute_annotations)]
                unsafe {
                    std::mem::transmute(p)
                }
            }};
        }
        let park = unsafe {
            std::mem::transmute::<*mut c_void, Option<unsafe extern "C" fn(isize) -> i32>>(
                GetProcAddress(m, c"paw_scene_park".as_ptr().cast()),
            )
        };
        Ok(Self {
            park,
            create: entry!("create"),
            reload: entry!("reload"),
            reload_packs: entry!("reload_packs"),
            retry: entry!("retry"),
            mixer: entry!("mixer"),
            foley: entry!("foley"),
            config: entry!("config"),
            step: entry!("step"),
            destroy: entry!("destroy"),
            error: entry!("error"),
            audio: entry!("audio"),
            dib: entry!("set_dib"),
            talk_anchor: entry!("talk_anchor"),
            cursor: entry!("cursor"),
            name: entry!("name"),
            laser: entry!("laser"),
        })
    }
    fn failure(&self) -> io::Error {
        let p = unsafe { (self.error)() };
        if p.is_null() {
            return invalid("Unable to start desktop scene");
        }
        invalid(unsafe { CStr::from_ptr(p) }.to_string_lossy().into_owned())
    }
}

pub struct Scene {
    api: Api,
    handle: isize,
    player: NonNull<Player>,
    role: Role,
    laser_active: bool,
    cursor_active: bool,
}
impl Scene {
    pub fn new(root: &Path, profile: &Path, silent: bool) -> Result<Self> {
        let api = Api::load(root)?;
        let mut role = Role::default();
        unsafe {
            (api.dib)(Some(platform::create_dib), Some(platform::release_dib));
            let handle = (api.create)(wide(profile).as_ptr(), &mut role);
            if handle == 0 {
                (api.dib)(None, None);
                return Err(api.failure());
            }
            let mut player = Box::<Player>::default();
            player.muted_device = silent;
            let player = NonNull::from(Box::leak(player));
            (api.audio)(Some(Player::submit), player.as_ptr().cast());
            (api.mixer)(Some(Player::composite));
            (api.foley)(Some(crate::foley::render));
            Ok(Scene {
                api,
                handle,
                player,
                role,
                laser_active: false,
                cursor_active: false,
            })
        }
    }
    pub fn role(&self) -> Role {
        self.role
    }
    pub fn clips(&self) -> u64 {
        unsafe { self.player.as_ref().clips }
    }
    pub fn configure(&mut self, r: Role, look: Option<&CStr>) -> Result<()> {
        if unsafe {
            (self.api.config)(
                self.handle,
                r.kind,
                r.id,
                r.size,
                r.spot,
                r.pin_x,
                r.pin_y,
                0,
                look.map_or(null(), |s| s.as_ptr()),
            )
        } != 1
        {
            return Err(self.api.failure());
        }
        self.role = r;
        Ok(())
    }
    pub fn needs_retry(&mut self) -> bool {
        let mut active = self.role;
        let status = unsafe { (self.api.retry)(self.handle, &mut active) };
        if status >= 0 {
            self.role = active;
        }
        status != 0
    }
    pub fn reload_packs(&mut self) -> Result<()> {
        let mut role = Role::default();
        if unsafe { (self.api.reload_packs)(self.handle, &mut role) } != 1 {
            return Err(self.api.failure());
        }
        self.role = role;
        Ok(())
    }
    pub fn reload(&mut self) -> Result<()> {
        let mut role = Role::default();
        if unsafe { (self.api.reload)(self.handle, &mut role) } != 1 {
            return Err(self.api.failure());
        }
        self.role = role;
        Ok(())
    }
    pub fn hint(&self, s: &Settings, paused: bool, hotkeys: (bool, bool)) -> String {
        let mut buf = [0; 96];
        let n = unsafe {
            (self.api.name)(
                &self.role,
                s.lang,
                paused as i32,
                buf.as_mut_ptr(),
                buf.len() as i32,
            )
        };
        let mut text = String::from("PawCursor");
        if n > 0 && n < buf.len() as i32 {
            text.push_str(" · ");
            text.push_str(&String::from_utf16_lossy(&buf[..n as usize]));
        }
        if hotkeys.1 {
            text.push_str(if s.pause_key == 1 {
                "   Alt + Shift + P"
            } else {
                "   Ctrl + Alt + P"
            });
        } else if hotkeys.0 {
            text.push_str("   Alt + P");
        }
        text
    }
    pub fn step<'a>(&'a mut self, sample: &Tick<'_>) -> Result<Frame<'a>> {
        let wire = sample.wire(self.role);
        let mut raw = std::mem::MaybeUninit::<Output>::zeroed();
        if unsafe { (self.api.step)(self.handle, &wire, raw.as_mut_ptr()) } != 1 {
            return Err(self.api.failure());
        }
        Ok(Frame {
            output: unsafe { raw.assume_init() },
            _scene: PhantomData,
        })
    }
    pub fn talk_anchor(&self, speaker: i32) -> Option<Point> {
        let mut p = Point::default();
        (unsafe { (self.api.talk_anchor)(self.handle, speaker, &mut p.x, &mut p.y) } == 1)
            .then_some(p)
    }
    pub fn set_cursor(&mut self, settings: &Settings, enabled: bool) -> bool {
        if !enabled || self.role.kind != 0 || settings.toy == 0 {
            self.restore_cursor();
            return true;
        }
        let custom = settings.custom.as_deref().map(wide);
        let image = unsafe {
            (self.api.cursor)(settings.toy, custom.as_ref().map_or(null(), |s| s.as_ptr()))
        };
        if image == 0 {
            self.restore_cursor();
            return false;
        }
        // Only apply the explicit preference. Windows takes ownership on success.
        if unsafe { SetSystemCursor(image, 32512) } == 0 {
            unsafe {
                DestroyCursor(image);
            }
            self.restore_cursor();
            return false;
        }
        self.cursor_active = true;
        true
    }
    pub fn restore_cursor(&mut self) {
        if self.cursor_active && unsafe { SystemParametersInfoW(0x57, 0, null_mut(), 0) } != 0 {
            self.cursor_active = false;
        }
    }
    pub fn laser(&mut self, d: &mut Desktop, sample: Option<(Point, f64, f32)>) -> Result<()> {
        if let Some((p, time, dpi)) = sample {
            let mut surface = Surface::default();
            self.laser_active = true;
            if unsafe { (self.api.laser)(p.x, p.y, time, dpi, &mut surface) } == 1 {
                return surface.show(d, Some(2), 255);
            }
        }
        if self.laser_active {
            unsafe {
                (self.api.laser)(0, 0, 0., 1., null_mut());
            }
            self.laser_active = false;
            d.hide_layer(2);
        }
        Ok(())
    }
    pub fn park(&mut self) -> Result<()> {
        if let Some(park) = self.api.park {
            if unsafe { park(self.handle) } != 1 {
                return Err(self.api.failure());
            }
        }
        Ok(())
    }
    pub fn stop(&mut self) {
        self.restore_cursor();
        unsafe {
            self.player.as_mut().stop();
        }
    }
}
impl Drop for Scene {
    fn drop(&mut self) {
        self.restore_cursor();
        unsafe {
            if self.laser_active {
                (self.api.laser)(0, 0, 0., 1., null_mut());
            }
            (self.api.foley)(None);
            (self.api.mixer)(None);
            (self.api.audio)(None, null_mut());
            (self.api.destroy)(self.handle);
            (self.api.dib)(None, None);
            drop(Box::from_raw(self.player.as_ptr()));
        }
    }
}

pub struct Frame<'a> {
    output: Output,
    _scene: PhantomData<&'a mut Scene>,
}
impl Frame<'_> {
    pub fn footprint(&self) -> Option<Rect> {
        let r = self.output.footprint;
        (r.width() > 0 && r.height() > 0).then_some(r)
    }
    pub fn interval_ms(&self) -> u64 {
        self.output.interval_ms.clamp(1, 500) as u64
    }
    pub fn alpha(&self) -> u8 {
        self.output.alpha.clamp(0, 255) as u8
    }
    pub fn raster(&self) -> bool {
        self.output.flags & 16 != 0
    }
    pub fn drawn(&self) -> bool {
        self.output.flags & 32 != 0
    }
    pub fn shared(&self) -> bool {
        self.output.cat.hdc != 0 || self.output.figures.hdc != 0
    }
    pub fn is_sleeping(&self) -> bool {
        self.output.flags & 4 != 0
    }
    pub fn state(&self) -> &str {
        let s = &self.output.state;
        std::str::from_utf8(&s[..s.iter().position(|&b| b == 0).unwrap_or(48)]).unwrap_or("")
    }
    pub fn present(
        &self,
        d: &mut Desktop,
        settings: &Settings,
        fade: &Fade,
        paint: bool,
    ) -> Result<()> {
        let o = &self.output;
        if o.alpha == 0 {
            d.hide();
            d.hide_layers();
            return Ok(());
        }
        if o.flags & 64 != 0 {
            d.hide_layer(0);
        }
        if !paint {
            return Ok(());
        }
        for (layer, surface) in [(Some(0), &o.trail), (None, &o.cat), (Some(1), &o.figures)] {
            let alpha = fade.apply(settings, surface.alpha.clamp(0, 255) as u8);
            surface.show(d, layer, alpha)?;
        }
        Ok(())
    }
}
