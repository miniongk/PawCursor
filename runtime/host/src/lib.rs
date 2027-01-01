//! Cross-platform desktop kernel. See native/PawHost.h for the UI contract.
//! There is no global animation state or heap allocation in the clock / render
//! path. Host snapshots own their pixels independently of the scene lifetime.
#![deny(unsafe_op_in_unsafe_fn)]

mod pixels;
mod timeline;
use std::ffi::c_void;
use std::ptr;

// Keep these layouts coupled to the managed ABI and both platform adapters.
// No conversion of a Look, position, animation timestamp or audio sample.
#[repr(C)]
struct Request {
    dimensions: [f64; 8],
    selection: [i32; 14],
    appearance: [i32; 65],
}

#[repr(C)]
#[derive(Copy, Clone)]
struct Plane {
    pixels: *const u8,
    x: f64,
    y: f64,
    width: f64,
    height: f64,
    w: i32,
    h: i32,
    stride: i32,
}

#[repr(C)]
struct DisplayFrame {
    front: Plane,
    back: Plane,
    alpha: f64,
    sounds: i32,
    rest: i32,
    holding: i32,
    samples: [i32; 3],
    wave: *const u8,
    wave_len: i32,
}

const _: () = {
    assert!(size_of::<Request>() == 384);
    assert!(size_of::<Plane>() == 56);
    assert!(size_of::<DisplayFrame>() == 160);
    assert!(std::mem::offset_of!(Request, appearance) == 120);
    assert!(std::mem::offset_of!(DisplayFrame, wave) == 144);
};

impl Plane {
    fn valid(&self) -> bool {
        !self.pixels.is_null()
            && (1..=4096).contains(&self.w)
            && (1..=4096).contains(&self.h)
            && self.w * self.h <= 4_000_000
            && (self.w * 4..=65536).contains(&self.stride)
            && self.x.is_finite()
            && self.y.is_finite()
            && self.width.is_finite()
            && self.height.is_finite()
            && self.width > 0.
            && self.height > 0.
    }
}

impl DisplayFrame {
    fn valid(&self) -> bool {
        self.front.valid()
            && (self.back.pixels.is_null() || self.back.valid())
            && (0.0..=1.0).contains(&self.alpha)
            && (0..=2).contains(&self.rest)
            && (0..=4_004_096).contains(&self.wave_len)
            && (self.wave_len == 0 || !self.wave.is_null())
    }
}

type SceneStep = unsafe extern "C" fn(*const c_void, *mut c_void) -> i32;

/// Run a single animation update. All native clients observe the same frame
/// and lifetime rules. On failure never expose a stale partially written frame.
///
/// # Safety
/// `tick` and `frame` must be distinct, aligned, and valid for the C layouts.
/// The caller owns the scene exclusively until the synchronous callback ends.
#[no_mangle]
pub unsafe extern "C" fn paw_host_render(
    step: Option<SceneStep>,
    tick: *const c_void,
    frame: *mut c_void,
) -> i32 {
    let output = frame.cast::<DisplayFrame>();
    if frame.is_null() || !output.is_aligned() {
        return -2;
    }
    // A caller must never reuse a pointer from a failed call.
    unsafe { ptr::write_bytes(output, 0, 1) };
    let Some(step) = step else { return -2 };
    if !tick.cast::<Request>().is_aligned() {
        return -2;
    }
    let Some(input) = (unsafe { tick.cast::<Request>().as_ref() }) else {
        return -2;
    };
    if !input.dimensions.iter().all(|v| v.is_finite())
        || !(80.0..=65536.0).contains(&input.dimensions[0])
        || !(80.0..=65536.0).contains(&input.dimensions[1])
        || input.dimensions[2] <= 0.
    {
        return -2;
    }
    let result = unsafe { step(tick, frame) };
    if result != 0 || !unsafe { (*output).valid() } {
        unsafe { ptr::write_bytes(output, 0, 1) };
        return if result != 0 { result } else { -3 };
    }
    0
}

#[cfg(test)]
mod tests {
    use super::*;
    static PIXELS: [u8; 16] = [64; 16];
    unsafe extern "C" fn draw(input: *const c_void, out: *mut c_void) -> i32 {
        let tag = unsafe { &*input.cast::<Request>() }.selection[1];
        let frame = unsafe { &mut *out.cast::<DisplayFrame>() };
        frame.alpha = 1.;
        frame.front = Plane {
            pixels: PIXELS.as_ptr(),
            x: -5.,
            y: -6.,
            width: 1.,
            height: 1.,
            w: 2,
            h: 2,
            stride: 8,
        };
        match tag {
            1 => frame.back = frame.front,
            2 => frame.front.stride = 7,
            3 => frame.alpha = f64::NAN,
            4 => frame.wave_len = 44,
            5 => return -11,
            6 => frame.front.w = i32::MAX,
            7 => frame.back.pixels = PIXELS.as_ptr(),
            8 => frame.wave_len = i32::MAX,
            _ => (),
        }
        0
    }
    #[test]
    fn preserve_two_layers_and_negative_coordinates() {
        let mut tick: Request = unsafe { std::mem::zeroed() };
        let mut frame: DisplayFrame = unsafe { std::mem::zeroed() };
        tick.dimensions = [1024., 768., 2., -9., 9., 0.01, 0., 0.];
        for role in 0..=8 {
            tick.selection[1] = role;
            let r = unsafe {
                paw_host_render(
                    Some(draw),
                    ptr::from_ref(&tick).cast(),
                    ptr::from_mut(&mut frame).cast(),
                )
            };
            if role < 2 {
                assert_eq!(r, 0);
                assert_eq!(frame.front.x, -5.);
                assert_eq!(frame.back.pixels.is_null(), role == 0);
            } else {
                assert_eq!(r, if role == 5 { -11 } else { -3 });
                assert!(frame.front.pixels.is_null() && frame.back.pixels.is_null());
                assert_eq!(frame.wave_len, 0);
            }
        }
        tick.dimensions[5] = f64::NAN;
        assert_eq!(
            unsafe {
                paw_host_render(
                    Some(draw),
                    ptr::from_ref(&tick).cast(),
                    ptr::from_mut(&mut frame).cast(),
                )
            },
            -2
        );
    }
}
