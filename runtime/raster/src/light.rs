//! Compute the light term in f32, then let the material shader subtract
//! the original f64 bias. Using approximate reciprocal square roots here
//! changes pixel colours at rounding boundaries.

#[inline(always)]
unsafe fn single(ids: *const u8, z: *const f32, stride: isize, nz: f32) -> f32 {
    let center = *z;
    let neighbour = |offset: isize| {
        let value = *z.offset(offset);
        if *ids.offset(offset) != 0 && (value - center).abs() < 4.5 {
            value
        } else {
            center
        }
    };
    let x = neighbour(1) - neighbour(-1);
    let y = neighbour(stride) - neighbour(-stride);
    let inv = 1.0 / (x * x + y * y + nz * nz).sqrt();
    (0.24 * x + 0.62 * y + 0.74 * nz) * inv
}

/// # Safety
/// ids and z point to the top-left sample, with at least one guard sample
/// on all four sides. Output is disjoint from both and writable for width
/// samples on each of height rows. All three buffers use the same stride.
#[no_mangle]
pub unsafe extern "C" fn paw_light_v1(
    ids: *const u8,
    z: *const f32,
    out: *mut f32,
    stride: i32,
    width: i32,
    height: i32,
    nz: f32,
) {
    let stride = stride as isize;
    #[cfg(target_arch = "x86_64")]
    if crate::use_avx2() {
        return wide(ids, z, out, stride, width, height, nz);
    }
    for y in 0..height {
        for x in 0..width {
            let i = y as isize * stride + x as isize;
            if *ids.offset(i) != 0 {
                *out.offset(i) = single(ids.offset(i), z.offset(i), stride, nz);
            }
        }
    }
}

#[cfg(target_arch = "x86_64")]
#[target_feature(enable = "avx2")]
unsafe fn wide(
    ids: *const u8,
    z: *const f32,
    out: *mut f32,
    stride: isize,
    width: i32,
    height: i32,
    nz: f32,
) {
    use std::arch::x86_64::*;
    let vz = _mm256_set1_ps(nz * nz);
    let lum = _mm256_set1_ps(0.74 * nz);
    for y in 0..height {
        let mut x = 0;
        let row = y as isize * stride;
        while x + 8 <= width {
            let i = row + x as isize;
            x += 8;
            if ids.offset(i).cast::<u64>().read_unaligned() == 0 {
                continue;
            }
            let center = _mm256_loadu_ps(z.offset(i));
            let neighbour = |offset: isize| {
                let values = _mm256_loadu_ps(z.offset(i + offset));
                let diff = _mm256_andnot_ps(_mm256_set1_ps(-0.0), _mm256_sub_ps(values, center));
                let tags = _mm_loadl_epi64(ids.offset(i + offset).cast::<__m128i>());
                let empty = _mm256_castsi256_ps(_mm256_cmpeq_epi32(
                    _mm256_cvtepu8_epi32(tags),
                    _mm256_setzero_si256(),
                ));
                let accept = _mm256_andnot_ps(
                    empty,
                    _mm256_cmp_ps::<_CMP_LT_OQ>(diff, _mm256_set1_ps(4.5)),
                );
                _mm256_blendv_ps(center, values, accept)
            };
            let dx = _mm256_sub_ps(neighbour(1), neighbour(-1));
            let dy = _mm256_sub_ps(neighbour(stride), neighbour(-stride));
            let norm = _mm256_add_ps(
                _mm256_add_ps(_mm256_mul_ps(dx, dx), _mm256_mul_ps(dy, dy)),
                vz,
            );
            let inv = _mm256_div_ps(_mm256_set1_ps(1.), _mm256_sqrt_ps(norm));
            let light = _mm256_add_ps(
                _mm256_add_ps(
                    _mm256_mul_ps(dx, _mm256_set1_ps(0.24)),
                    _mm256_mul_ps(dy, _mm256_set1_ps(0.62)),
                ),
                lum,
            );
            // With a compact scene the light plane doubles as the final
            // color plane. Leave outline and transparent samples untouched.
            let ids8 = _mm_loadl_epi64(ids.offset(i).cast::<__m128i>());
            let live = _mm256_cmpgt_epi32(_mm256_cvtepu8_epi32(ids8), _mm256_setzero_si256());
            _mm256_maskstore_ps(out.offset(i), live, _mm256_mul_ps(light, inv));
        }
        for xx in x..width {
            let i = row + xx as isize;
            if *ids.offset(i) != 0 {
                *out.offset(i) = single(ids.offset(i), z.offset(i), stride, nz);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn light_matches_per_sample_shading_including_cliffs_and_guard_rows() {
        let (w, h) = (53, 41);
        let ids: Vec<u8> = (0..w * h)
            .map(|i| if (i / 7) % 4 == 0 { 0 } else { 1 })
            .collect();
        let z: Vec<f32> = (0..w * h).map(|i| (i % 37) as f32 * 0.75).collect();
        let mut out = vec![f32::NAN; w * h];
        unsafe {
            paw_light_v1(
                ids.as_ptr().add(w + 1),
                z.as_ptr().add(w + 1),
                out.as_mut_ptr().add(w + 1),
                w as i32,
                (w - 2) as i32,
                (h - 2) as i32,
                2.0 / 3.0,
            );
            for i in 0..w * h {
                if i < w || i >= w * (h - 1) || i % w == 0 || i % w == w - 1 {
                    assert!(out[i].is_nan());
                } else if ids[i] == 0 {
                    assert!(out[i].is_nan(), "overwrote an outline sample at {i}");
                } else {
                    let want = single(
                        ids.as_ptr().add(i),
                        z.as_ptr().add(i),
                        w as isize,
                        2.0 / 3.0,
                    );
                    assert_eq!(out[i].to_bits(), want.to_bits(), "light at {i}");
                }
            }
        }
    }
}
