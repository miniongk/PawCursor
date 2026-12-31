//! An ABI lease is owned by the scene, not the window. A resize or a panel
//! transition may release Desktop's own pixel buffer without invalidating
//! GDI+ Bitmap objects still attached to leased memory.
use super::layer::Dib;
use std::{
    cell::RefCell,
    ptr,
    sync::atomic::{AtomicIsize, Ordering},
};

thread_local! {
    static LEASES:RefCell<Vec<(isize,Dib)>>=const{RefCell::new(Vec::new())};
}
static NEXT: AtomicIsize = AtomicIsize::new(1);

/// Allocate a top-down, premultiplied BGRA DIB on the scene thread.
/// The return value is an opaque lease ID, never a memory address.
/// # Safety
/// Both outputs must be distinct, writable locations. The caller must
/// dispose all graphics wrappers before releasing the lease. A lease
/// may not be used from another thread or past thread shutdown.
pub unsafe extern "C" fn create_dib(w: i32, h: i32, pixels: *mut *mut u8, dc: *mut isize) -> isize {
    if !pixels.is_null() {
        unsafe {
            pixels.write(ptr::null_mut());
        }
    }
    if !dc.is_null() {
        unsafe {
            dc.write(0);
        }
    }
    if pixels.is_null()
        || dc.is_null()
        || w < 1
        || h < 1
        || i64::from(w) * i64::from(h) > 16_777_216
    {
        return 0;
    }
    LEASES
        .try_with(|list| {
            let Ok(mut entries) = list.try_borrow_mut() else {
                return 0;
            };
            if entries.len() >= 64 || entries.try_reserve(1).is_err() {
                return 0;
            }
            let Ok(mut dib) = Dib::new(0, w as u32, h as u32) else {
                return 0;
            };
            let token = NEXT.fetch_add(1, Ordering::Relaxed);
            if token <= 0 {
                return 0;
            }
            unsafe {
                pixels.write(dib.pixels().as_mut_ptr().cast());
                dc.write(dib.dc);
            }
            entries.push((token, dib));
            token
        })
        .unwrap_or(0)
}

/// # Safety
/// All access to the corresponding pixels and DC must have ended. Dispose
/// on the creating thread. A stale or malformed token never gets dereferenced.
pub unsafe extern "C" fn release_dib(token: isize) {
    if token <= 0 {
        return;
    }
    let _ = LEASES.try_with(|list| {
        if let Ok(mut entries) = list.try_borrow_mut() {
            if let Some(n) = entries.iter().position(|(id, _)| *id == token) {
                entries.swap_remove(n);
            }
        }
    });
}

/// SceneCanvas keeps the selected bitmap fixed for the lifetime of a lease.
/// Check the crop in memory instead of issuing three GDI queries per frame.
/// Unrecognized DCs still take the full validation path in Layer.
pub(super) fn fits(dc: isize, w: i32, h: i32) -> Option<bool> {
    LEASES
        .try_with(|list| {
            let entries = list.try_borrow().ok()?;
            entries
                .iter()
                .find(|(_, d)| d.dc == dc)
                .map(|(_, d)| w <= d.w as i32 && h <= d.h as i32)
        })
        .ok()
        .flatten()
}
