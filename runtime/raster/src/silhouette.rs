use std::slice;

/// # Safety
/// Each disjoint image plane contains width*height elements. When integral
/// is null (compact desktop path only), pixels must start clear in the
/// requested rectangle plus its filter radius. It temporarily holds the
/// prefilter, then the stroke and finally the material light at live IDs.
/// rim contains radius+1 nonnegative offsets no greater than radius.
/// The optional keep table contains 256 entries. Coordinates are inclusive.
#[no_mangle]
pub unsafe extern "C" fn paw_prepare_v1(
    parts: *mut u8,
    depth: *mut f32,
    pixels: *mut u32,
    integral: *mut i32,
    width: i32,
    height: i32,
    x0: i32,
    x1: i32,
    y0: i32,
    y1: i32,
    d: i32,
    radius: i32,
    rim: *const i32,
    color: u32,
    keep: *const u8,
) {
    if !(0..=32).contains(&d) || !(0..=64).contains(&radius) || width <= 0 || height <= 0 {
        return;
    }
    let margin = (d + 1).max(radius);
    if x0 < margin
        || y0 < margin
        || x1 >= width - margin
        || y1 >= height - margin
        || x0 > x1
        || y0 > y1
    {
        return;
    }
    let (w, h) = (width as usize, height as usize);
    let parts = slice::from_raw_parts_mut(parts, w * h);
    let depth = slice::from_raw_parts_mut(depth, w * h);
    // Reborrow the output only after the filter scratch has gone out of
    // scope. The v1 API still accepts a dedicated plane for older callers.
    let compact = integral.is_null();
    let scratch = if compact {
        pixels.cast::<i32>()
    } else {
        integral
    };
    let keep = if keep.is_null() {
        &[][..]
    } else {
        slice::from_raw_parts(keep, 256)
    };
    let (x0, x1, y0, y1, d) = (
        x0 as usize,
        x1 as usize,
        y0 as usize,
        y1 as usize,
        d as usize,
    );

    // The normal desktop render densities use a 9x9 or 13x13 mask,
    // small enough for the exact sums to fit in unsigned byte lanes.
    #[cfg(target_arch = "x86_64")]
    let vectorized = if x1 - x0 + 1 >= 32 && (d == 4 || d == 6) && crate::use_avx2() {
        let stride = if compact { w * 4 } else { w };
        let offset = if compact { x0 * 3 } else { 0 };
        let scratch = slice::from_raw_parts_mut(scratch.cast::<u8>(), stride * h);
        let bounds = Bounds {
            w,
            x0,
            x1,
            y0,
            y1,
            stride,
            offset,
        };
        if d == 4 {
            wide::<4>(parts, depth, keep, scratch, bounds);
        } else {
            wide::<6>(parts, depth, keep, scratch, bounds);
        }
        if compact {
            for y in y0 - d..=y1 + d {
                let start = y * stride + offset;
                scratch[start + x0..=start + x1].fill(0);
            }
        }
        true
    } else {
        false
    };
    #[cfg(not(target_arch = "x86_64"))]
    let vectorized = false;
    if !vectorized {
        let sums = slice::from_raw_parts_mut(scratch, w * h);
        // Read the complete unfiltered mask before doing any in-place repairs.
        let left = x0 - d - 1;
        let right = x1 + d;
        let top = (y0 - d - 1) * w;
        sums[top + left..=top + right].fill(0);
        for y in y0 - d..=y1 + d {
            let row = y * w;
            let mut n = 0;
            let (above, here) = sums.split_at_mut(row);
            here[left] = 0;
            for ((value, prev), &id) in here[left + 1..=right]
                .iter_mut()
                .zip(&above[row - w + left + 1..=row - w + right])
                .zip(&parts[row + left + 1..=row + right])
            {
                n += (id != 0) as i32;
                *value = *prev + n;
            }
        }
        let threshold = (0.472 * ((2 * d + 1) * (2 * d + 1)) as f64) as i32;
        // Preserve row-major order: left and upper neighbours may already have
        // been repaired. Their part and depth have to travel together.
        for y in y0..=y1 {
            let above = (y - d - 1) * w;
            let below = (y + d) * w;
            for x in x0..=x1 {
                let i = y * w + x;
                let score = sums[below + x + d] - sums[below + x - d - 1] - sums[above + x + d]
                    + sums[above + x - d - 1];
                if (score < threshold) != (parts[i] == 0) {
                    repair(parts, depth, keep, i, w, d);
                }
            }
        }
        if compact {
            for y in y0 - d - 1..=y1 + d {
                sums[y * w + left..=y * w + right].fill(0);
            }
        }
    }
    if rim.is_null() {
        return;
    }
    let pixels = slice::from_raw_parts_mut(pixels, w * h);
    let radius = radius as usize;
    let rim = slice::from_raw_parts(rim, radius + 1);
    for y in y0..=y1 {
        let row = &parts[y * w..(y + 1) * w];
        let mut x = x0;
        while x <= x1 {
            if row[x] == 0 {
                x += 1;
                continue;
            }
            let lo = x;
            while x <= x1 && row[x] != 0 {
                x += 1;
            }
            for yy in y - radius..=y + radius {
                let reach = rim[y.abs_diff(yy)] as usize;
                pixels[yy * w + lo - reach..yy * w + x + reach].fill(color);
            }
        }
    }
}

#[inline(always)]
fn repair(parts: &mut [u8], depth: &mut [f32], keep: &[u8], i: usize, w: usize, d: usize) {
    let id = parts[i];
    if id != 0 {
        if keep.is_empty() || keep[id as usize] == 0 {
            parts[i] = 0;
        }
    } else {
        for n in 1..=d {
            let j = if parts[i + n] != 0 {
                i + n
            } else if parts[i + w * n] != 0 {
                i + w * n
            } else if parts[i - n] != 0 {
                i - n
            } else {
                i - w * n
            };
            if parts[j] != 0 {
                parts[i] = parts[j];
                depth[i] = depth[j];
                break;
            }
        }
    }
}

#[cfg(target_arch = "x86_64")]
struct Bounds {
    w: usize,
    x0: usize,
    x1: usize,
    y0: usize,
    y1: usize,
    stride: usize,
    offset: usize,
}

#[cfg(target_arch = "x86_64")]
#[target_feature(enable = "avx2")]
unsafe fn wide<const D: usize>(
    parts: &mut [u8],
    depth: &mut [f32],
    keep: &[u8],
    scratch: &mut [u8],
    bounds: Bounds,
) {
    use std::arch::x86_64::*;
    let Bounds {
        w,
        x0,
        x1,
        y0,
        y1,
        stride,
        offset,
    } = bounds;
    let zero = _mm256_setzero_si256();
    let one = _mm256_set1_epi8(1);
    let threshold = (0.472 * ((2 * D + 1) * (2 * D + 1)) as f64) as i8;
    let limit = _mm256_set1_epi8(threshold - 1);
    // The final vector overlaps its predecessor when the width isn't a
    // multiple of 32. Its last byte is always x1, even next to an edge.
    for y in y0 - D..=y1 + D {
        let mut x = x0;
        while x <= x1 {
            let i = y * w + x.min(x1 - 31);
            let mut horizontal = zero;
            for dx in 0..=D * 2 {
                let ids = _mm256_loadu_si256(parts.as_ptr().add(i - D + dx).cast());
                horizontal = _mm256_add_epi8(horizontal, _mm256_min_epu8(ids, one));
            }
            let index = y * stride + offset + x.min(x1 - 31);
            _mm256_storeu_si256(scratch.as_mut_ptr().add(index).cast(), horizontal);
            x += 32;
        }
    }
    // A missing part is filled from the already-filtered left/top or the
    // unfiltered right/bottom. Only visit changed bits, in ascending order.
    for y in y0..=y1 {
        let mut x = x0;
        while x <= x1 {
            let block = x.min(x1 - 31);
            let i = y * w + block;
            let mut area = zero;
            for dy in 0..=D * 2 {
                let index = (y - D + dy) * stride + offset + block;
                let row = _mm256_loadu_si256(scratch.as_ptr().add(index).cast());
                area = _mm256_add_epi8(area, row);
            }
            let below = _mm256_cmpeq_epi8(_mm256_subs_epu8(area, limit), zero);
            let ids = _mm256_loadu_si256(parts.as_ptr().add(i).cast());
            let empty = _mm256_cmpeq_epi8(ids, zero);
            let mask = _mm256_movemask_epi8(_mm256_xor_si256(below, empty)) as u32;
            let mut changed = mask & (u32::MAX << (x - block));
            while changed != 0 {
                let lane = changed.trailing_zeros() as usize;
                repair(parts, depth, keep, i + lane, w, D);
                changed &= changed - 1;
            }
            x += 32;
        }
    }
}

/// ABI marker: v1 accepts a null scratch pointer, and SIMD lighting only
/// stores live lanes. Never request compact rendering from an older DLL.
#[no_mangle]
pub extern "C" fn paw_compact_v1() -> u32 {
    1
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn folded_coverage_and_outline_are_identical_to_four_plane_pass() {
        let (w, h) = (117usize, 84usize);
        for d in [2, 4, 6] {
            for width in [5, 31, 32, 33, 59, 65, 81, 85] {
                let (x0, x1, y0, y1) = (15usize, 14usize + width, 16usize, 68usize);
                let mut ids = vec![0u8; w * h];
                for y in y0..=y1 {
                    for x in x0..=x1 {
                        if (y * 11 + x * 3) % 17 < 10 {
                            ids[y * w + x] = 1 + ((x * y) % 29) as u8;
                        }
                    }
                }
                let mut z: Vec<f32> = (0..w * h).map(|n| (n % 8192) as f32 * 0.03125).collect();
                let mut shadow_ids = ids.clone();
                let mut shadow_z = z.clone();
                let mut expected = vec![0u32; w * h];
                let mut actual = expected.clone();
                let mut scratch = vec![0i32; w * h];
                let rim = [7, 7, 7, 6, 6, 5, 4, 0];
                for (parts, depth, colors, sums) in [
                    (&mut ids, &mut z, &mut expected, scratch.as_mut_ptr()),
                    (
                        &mut shadow_ids,
                        &mut shadow_z,
                        &mut actual,
                        std::ptr::null_mut(),
                    ),
                ] {
                    unsafe {
                        paw_prepare_v1(
                            parts.as_mut_ptr(),
                            depth.as_mut_ptr(),
                            colors.as_mut_ptr(),
                            sums,
                            w as i32,
                            h as i32,
                            x0 as i32,
                            x1 as i32,
                            y0 as i32,
                            y1 as i32,
                            d,
                            7,
                            rim.as_ptr(),
                            0xff902001,
                            std::ptr::null(),
                        );
                    }
                }
                assert_eq!(ids, shadow_ids);
                assert_eq!(z, shadow_z);
                assert_eq!(actual, expected);
            }
        }
    }

    #[test]
    fn repairs_preserve_order_and_fine_parts_for_partial_vectors() {
        let (w, h) = (92usize, 59usize);
        for d in [2, 4, 6] {
            for width in [19, 32, 33, 55, 64, 71] {
                let (x0, x1, y0, y1) = (9, width + 8, 10, 49);
                let mut ids = vec![0u8; w * h];
                let mut z: Vec<f32> = (0..w * h).map(|i| i as f32 * 0.125).collect();
                let mut keep = [0u8; 256];
                keep[71] = 1;
                for y in y0..=y1 {
                    for x in x0..=x1 {
                        let i = y * w + x;
                        if i % 47 == 0 {
                            ids[i] = 71;
                        } else if ((x * 3 + y * 5) % 21) < 11 {
                            ids[i] = 1 + (i % 9) as u8;
                        }
                    }
                }
                let mut reference = ids.clone();
                let mut depth = z.clone();
                let low = (0.472 * ((2 * d + 1) * (2 * d + 1)) as f64) as usize;
                for y in y0..=y1 {
                    for x in x0..=x1 {
                        let mut count = 0;
                        for yy in y - d..=y + d {
                            count += ids[yy * w + x - d..=yy * w + x + d]
                                .iter()
                                .filter(|&&id| id != 0)
                                .count();
                        }
                        let i = y * w + x;
                        if (count < low) != (reference[i] == 0) {
                            repair(&mut reference, &mut depth, &keep, i, w, d);
                        }
                    }
                }
                let mut sums = vec![0i32; w * h];
                let mut colors = vec![0u32; w * h];
                unsafe {
                    paw_prepare_v1(
                        ids.as_mut_ptr(),
                        z.as_mut_ptr(),
                        colors.as_mut_ptr(),
                        sums.as_mut_ptr(),
                        w as i32,
                        h as i32,
                        x0 as i32,
                        x1 as i32,
                        y0 as i32,
                        y1 as i32,
                        d as i32,
                        7,
                        std::ptr::null(),
                        0xff112233,
                        keep.as_ptr(),
                    );
                }
                for i in 0..w * h {
                    assert_eq!(ids[i], reference[i], "id at {i} width {width} d {d}");
                    assert_eq!(
                        z[i].to_bits(),
                        depth[i].to_bits(),
                        "z at {i} width {width} d {d}"
                    );
                    assert_eq!(colors[i], 0);
                }
            }
        }
    }
}
