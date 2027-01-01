//! Premultiplied BGRA handoff for immediate Cairo targets and deferred AppKit
//! providers. No hash shortcuts. Equal rows are proven equal before reuse.
use std::{ffi::c_void, ptr, slice, sync::Arc};

#[derive(Clone, Copy)]
struct Grid {
    row: usize,
    height: usize,
    pitch: usize,
    len: usize,
}
impl Grid {
    fn new(width: i32, height: i32, stride: i32) -> Option<Self> {
        if !(1..=4320).contains(&width)
            || !(1..=4096).contains(&height)
            || width * height > 6_800_000
            || !(4 * width..=65536).contains(&stride)
        {
            return None;
        }
        let row = 4 * width as usize;
        let height = height as usize;
        let pitch = stride as usize;
        Some(Self {
            row,
            height,
            pitch,
            len: (height - 1) * pitch + row,
        })
    }
    unsafe fn line<'a>(&self, source: *const u8, y: usize) -> &'a [u8] {
        // Neither read padding nor overread the last row of a sub-surface.
        unsafe { slice::from_raw_parts(source.add(self.pitch * y), self.row) }
    }
}

#[derive(Default)]
struct Dirty {
    start: usize,
    end: usize,
}
impl Dirty {
    fn add(&mut self, y: usize) {
        if self.end == 0 {
            self.start = y;
        }
        self.end = y + 1;
    }
}

/// Copy changed scanlines into an already initialized presentation surface.
///
/// # Safety
/// Both buffers must be valid with at least `width*4` bytes per scanline and
/// no overlapping storage. If provided, rect must point to four writable i32s
/// outside both surfaces. A call does not take ownership of either buffer.
#[no_mangle]
pub unsafe extern "C" fn paw_pixels_update(
    dst: *mut c_void,
    dst_stride: i32,
    src: *const c_void,
    src_stride: i32,
    width: i32,
    height: i32,
    rect: *mut i32,
) -> i32 {
    if !rect.is_null() {
        unsafe {
            ptr::write_bytes(rect, 0, 4);
        }
    }
    let (Some(a), Some(b)) = (
        Grid::new(width, height, src_stride),
        Grid::new(width, height, dst_stride),
    ) else {
        return -1;
    };
    if src.is_null()
        || dst.is_null()
        || src.addr() < dst.addr().saturating_add(b.len)
            && dst.addr() < src.addr().saturating_add(a.len)
    {
        return -1;
    }
    let mut dirty = Dirty::default();
    for y in 0..a.height {
        let source = unsafe { a.line(src.cast(), y) };
        let target = unsafe { slice::from_raw_parts_mut(dst.cast::<u8>().add(b.pitch * y), b.row) };
        if source != target {
            target.copy_from_slice(source);
            dirty.add(y);
        }
    }
    if dirty.end == 0 {
        return 0;
    }
    if !rect.is_null() {
        let out = [
            0,
            dirty.start as i32,
            width,
            (dirty.end - dirty.start) as i32,
        ];
        unsafe {
            ptr::copy_nonoverlapping(out.as_ptr(), rect, 4);
        }
    }
    1
}

pub struct PawImage {
    row: usize,
    data: Vec<u8>,
}

impl PawImage {
    unsafe fn same(&self, g: Grid, src: *const u8) -> bool {
        if self.row != g.row || self.data.len() != g.row * g.height {
            return false;
        }
        if g.row == g.pitch {
            return self.data.as_slice() == unsafe { slice::from_raw_parts(src, g.len) };
        }
        self.data
            .chunks_exact(self.row)
            .enumerate()
            .all(|(y, old)| old == unsafe { g.line(src, y) })
    }
}

/// # Safety
/// The optional previous handle must still own a reference. Source pixels
/// must be readable for all visible scanlines throughout this call.
#[no_mangle]
pub unsafe extern "C" fn paw_image_capture(
    previous: *const PawImage,
    pixels: *const c_void,
    width: i32,
    height: i32,
    stride: i32,
) -> *const PawImage {
    let Some(g) = Grid::new(width, height, stride) else {
        return ptr::null();
    };
    if pixels.is_null() {
        return ptr::null();
    }
    let src = pixels.cast::<u8>();
    if let Some(old) = unsafe { previous.as_ref() } {
        if unsafe { old.same(g, src) } {
            return unsafe { paw_image_retain(previous) };
        }
    }
    let mut data = Vec::<u8>::new();
    if data.try_reserve_exact(g.row * g.height).is_err() {
        return ptr::null();
    }
    if g.row == g.pitch {
        data.extend_from_slice(unsafe { slice::from_raw_parts(src, g.len) });
    } else {
        for y in 0..g.height {
            data.extend_from_slice(unsafe { g.line(src, y) });
        }
    }
    Arc::into_raw(Arc::new(PawImage { data, row: g.row }))
}

/// # Safety
/// image is either null or a live reference from this module.
#[no_mangle]
pub unsafe extern "C" fn paw_image_retain(image: *const PawImage) -> *const PawImage {
    if !image.is_null() {
        unsafe { Arc::increment_strong_count(image) };
    }
    image
}
/// # Safety
/// Consume one owned reference exactly once. Passing null is allowed.
#[no_mangle]
pub unsafe extern "C" fn paw_image_release(image: *const PawImage) {
    if !image.is_null() {
        unsafe { Arc::decrement_strong_count(image) };
    }
}
/// # Safety
/// A non-null handle must be kept alive for the entire borrow, including any
/// deferred reads on a drawing thread.
#[no_mangle]
pub unsafe extern "C" fn paw_image_pixels(image: *const PawImage) -> *const u8 {
    unsafe { image.as_ref() }.map_or(ptr::null(), |i| i.data.as_ptr())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn provider_outlives_engine_and_preserves_old_frames() {
        let mut bytes = [1u8, 2, 3, 4, 77, 88, 99, 66, 5, 6, 7, 8];
        unsafe {
            let a = paw_image_capture(ptr::null(), bytes.as_ptr().cast(), 1, 2, 8);
            assert!(!a.is_null());
            let b = paw_image_retain(a);
            bytes[5] = 0;
            let c = paw_image_capture(a, bytes.as_ptr().cast(), 1, 2, 8);
            assert_eq!(a, c);
            paw_image_release(a);
            bytes[11] = 44;
            let d = paw_image_capture(c, bytes.as_ptr().cast(), 1, 2, 8);
            assert_ne!(c, d);
            paw_image_release(c);
            assert_eq!(
                slice::from_raw_parts(paw_image_pixels(b), 8),
                [1, 2, 3, 4, 5, 6, 7, 8]
            );
            assert_eq!(*paw_image_pixels(d).add(7), 44);
            paw_image_release(b);
            paw_image_release(d);
            paw_image_release(ptr::null());
        }
    }
    #[test]
    fn scanline_updates_honor_padding_and_reject_aliasing() {
        let mut dst = [5u8; 40];
        let mut src = [5u8; 24];
        let mut rect = [-1; 4];
        unsafe {
            src[8] = 250;
            let out = dst.as_mut_ptr().cast();
            assert_eq!(
                paw_pixels_update(out, 16, src.as_ptr().cast(), 8, 2, 3, rect.as_mut_ptr()),
                1
            );
            assert_eq!(dst[16], 250);
            assert_eq!(dst[8], 5);
            assert_eq!(rect, [0, 1, 2, 1]);
            assert_eq!(
                paw_pixels_update(out, 16, src.as_ptr().cast(), 8, 2, 3, rect.as_mut_ptr()),
                0
            );
            assert_eq!(rect, [0; 4]);
            assert_eq!(
                paw_pixels_update(out, 16, out, 16, 2, 3, rect.as_mut_ptr()),
                -1
            );
            assert_eq!(
                paw_pixels_update(out, 2, src.as_ptr().cast(), 8, 2, 3, ptr::null_mut()),
                -1
            );
            assert!(paw_image_capture(ptr::null(), out, i32::MAX, 2, i32::MAX).is_null());
        }
    }
    #[test]
    fn empty_and_large_images_are_bounded() {
        assert!(Grid::new(4320, 1440, 17280).is_some());
        assert!(Grid::new(3000, 2400, 12000).is_none());
        assert!(Grid::new(-1, 30, 16).is_none());
        assert!(Grid::new(1, 4096, 4).is_some());
    }
}
