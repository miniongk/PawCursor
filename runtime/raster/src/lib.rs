//! CPU raster passes for Cat and Pocket.Art. The caller owns each buffer and
//! pins it only for the duration of a synchronous call. No global scene state.
//! The version suffix is part of the ABI shared with RasterNative.cs.

mod coverage;
mod light;
mod pocket;
mod silhouette;
mod spans;
#[cfg(all(windows, target_arch = "x86_64"))]
mod windows_planes;

#[cfg(target_arch = "x86_64")]
#[inline]
fn use_avx2() -> bool {
    !cfg!(feature = "force-scalar") && is_x86_feature_detected!("avx2")
}
