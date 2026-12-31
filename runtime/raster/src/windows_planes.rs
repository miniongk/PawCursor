//! Demand-committed raster storage for the x64 Windows host. The depth,
//! colour/light and part-ID slices never move relative to their base. This
//! matters because the C# shader can have a pinned reference to each slice
//! when a new batch is sized. Only the owner resizes, between worker batches.
use std::ffi::c_void;

const GRAIN: usize = 8192; // 32 KiB float segment, 8 KiB part segment
const MEM_COMMIT: u32 = 0x1000;
const MEM_DECOMMIT: u32 = 0x4000;
const PAGE_READWRITE: u32 = 4;

#[link(name = "kernel32")]
extern "system" {
    fn VirtualAlloc(address: *mut c_void, size: usize, flags: u32, protect: u32) -> *mut c_void;
    fn VirtualFree(address: *mut c_void, size: usize, flags: u32) -> i32;
}

/// # Safety
/// base must be a VirtualAlloc reservation of capacity * 9 bytes on x64
/// Windows, dedicated to this model. The last returned capacity must be
/// passed as 'old'. No reader may be using an invalidated tail. Returns
/// the new committed sample count, or 0 on an invalid request or failure.
#[no_mangle]
pub unsafe extern "C" fn paw_plane_commit_v1(
    base: *mut u8,
    capacity: i32,
    old: i32,
    needed: i32,
) -> i32 {
    if base.is_null()
        || (base as usize) & 4095 != 0
        || !(1..=16_777_216).contains(&capacity)
        || !(0..=capacity).contains(&old)
        || !(1..=capacity).contains(&needed)
        || ((capacity | old) as usize) & (GRAIN - 1) != 0
    {
        return 0;
    }
    let max = capacity as usize;
    let from = old as usize;
    let to = (needed as usize).next_multiple_of(GRAIN);
    if from != to {
        for (offset, stride) in [(0, 4), (max * 4, 4), (max * 8, 1)] {
            let ptr = base.add(offset + from.min(to) * stride).cast();
            let size = from.abs_diff(to) * stride;
            if from < to {
                if VirtualAlloc(ptr, size, MEM_COMMIT, PAGE_READWRITE).is_null() {
                    // Already committed prefixes stay valid. A retry may
                    // commit a range again, which preserves existing data.
                    return 0;
                }
            } else {
                // A failed shrink still leaves a valid prefix. Recommitting
                // those pages later is safe, and release frees the reservation.
                VirtualFree(ptr, size, MEM_DECOMMIT);
            }
        }
    }
    to as i32
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn each_plane_retains_its_prefix_and_releases_its_tail() {
        let count = 5 * GRAIN;
        unsafe {
            let ptr = VirtualAlloc(std::ptr::null_mut(), count * 9, 0x2000, PAGE_READWRITE);
            assert!(!ptr.is_null());
            let bytes = ptr.cast::<u8>();
            let resize = |old, next| paw_plane_commit_v1(bytes, count as i32, old, next);
            assert_eq!(resize(0, count as i32 + 1), 0);
            assert_eq!(resize(0, 0), 0);
            assert_eq!(resize(3, 1), 0);
            let full = resize(0, count as i32);
            assert_eq!(full, count as i32);
            let heads = [0, count * 4, count * 8];
            let ends = [count * 4 - 1, count * 8 - 1, count * 9 - 1];
            for k in heads.into_iter().chain(ends) {
                *bytes.add(k) = 125;
            }
            let partial = resize(full, 89);
            assert_eq!(partial as usize, GRAIN);
            assert_eq!(resize(partial, count as i32), full);
            for k in heads {
                assert_eq!(*bytes.add(k), 125);
            }
            for k in ends {
                assert_eq!(*bytes.add(k), 0);
            }
            assert_ne!(VirtualFree(ptr, 0, 0x8000), 0);
        }
    }
}
