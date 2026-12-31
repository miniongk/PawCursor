use std::slice;

// Model part identifiers in Cat.cs. Only a leg and the trunk can fuse.
const TRUNK: u8 = 1;
const LEGS: std::ops::Range<u8> = 4..8;
const FUSE: f32 = 7.2;
const INV_FUSE: f32 = 1.0 / FUSE;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Shape {
    x0: i32,
    x1: i32,
    y0: i32,
    y1: i32,
    part: i32,
    cx: f32,
    cy: f32,
    cz: f32,
    xx: f32,
    yy: f32,
    xy: f32,
    zx: f32,
    zy: f32,
    zz: f32,
}

/// # Safety
/// The two image buffers must be disjoint, writable, and contain width*height
/// elements. Commands must point to count initialized C-layout Shape values.
#[no_mangle]
pub unsafe extern "C" fn paw_spans_v1(
    parts: *mut u8,
    depth: *mut f32,
    width: i32,
    height: i32,
    samples: i32,
    commands: *const Shape,
    count: i32,
) {
    paw_crop_spans_v1(parts, depth, width, height, samples, commands, count, 0, 0);
}

/// Preserve all ray intersections in the original model coordinates. Only
/// the integer buffer index changes. Re-centering f32 shapes changes both
/// chord endpoints and repeated-addition rounding at 3x supersampling.
///
/// # Safety
/// Same allocation contract as paw_spans_v1. Width and height describe
/// storage for the selected rectangle. Commands use full model coordinates.
#[no_mangle]
pub unsafe extern "C" fn paw_crop_spans_v1(
    parts: *mut u8,
    depth: *mut f32,
    width: i32,
    height: i32,
    samples: i32,
    commands: *const Shape,
    count: i32,
    left: i32,
    top: i32,
) {
    if width <= 0
        || height <= 0
        || left < 0
        || top < 0
        || left > i32::MAX - width
        || top > i32::MAX - height
        || count <= 0
    {
        return;
    }
    let bias = top as usize * width as usize + left as usize;
    let len = width as usize * height as usize;
    let parts = slice::from_raw_parts_mut(parts, len);
    let depth = slice::from_raw_parts_mut(depth, len);
    #[cfg(target_arch = "x86_64")]
    let avx2 = crate::use_avx2();
    for s in slice::from_raw_parts(commands, count as usize) {
        if s.x0 < left || s.y0 < top || s.x1 >= left + width || s.y1 >= top + height {
            continue;
        }
        let part = s.part as u8;
        let fuse = part == TRUNK || LEGS.contains(&part);
        #[cfg(target_arch = "x86_64")]
        if avx2 && s.x1 <= left + width - 8 {
            // There are seven addressable guard pixels past the last x.
            if fuse {
                wide::span::<true>(parts, depth, width as usize, bias, samples as f32, s);
            } else {
                wide::span::<false>(parts, depth, width as usize, bias, samples as f32, s);
            }
            continue;
        }
        if fuse {
            span::<true>(parts, depth, width as usize, bias, samples as f32, s);
        } else {
            span::<false>(parts, depth, width as usize, bias, samples as f32, s);
        }
    }
}

// Keep IEEE f32 operation order, including repeated additions for dx. In
// particular, computing (x-cx)/samples would shift edges at 3x density.
fn span<const MAY_FUSE: bool>(
    parts: &mut [u8],
    depth: &mut [f32],
    w: usize,
    bias: usize,
    samples: f32,
    s: &Shape,
) {
    let k = 1.0 / samples;
    let rz = s.zz.sqrt();
    let inv_2xx = 0.5 / s.xx;
    let part = s.part as u8;
    for y in s.y0..=s.y1 {
        let Some((l, r, line, skew, z0)) = s.chord(y, samples, k, inv_2xx) else {
            continue;
        };
        let start = y as usize * w + l as usize - bias;
        let end = y as usize * w + r as usize + 1 - bias;
        let mut dx = (l as f32 - s.cx) * k;
        for (id, old) in parts[start..end].iter_mut().zip(&mut depth[start..end]) {
            let x = dx;
            dx += k;
            let inside = line - x * (s.xx * x + skew);
            if inside <= 0.0 {
                continue;
            }
            let base = z0 + x * s.zx;
            let fuse = MAY_FUSE
                && if part == TRUNK {
                    LEGS.contains(id)
                } else {
                    *id == TRUNK
                };
            if *id != 0 && base + rz <= if fuse { *old - FUSE } else { *old } {
                continue;
            }
            let z = base + (inside * s.zz).sqrt();
            if fuse {
                let diff = z - *old;
                if diff.abs() < FUSE {
                    let f = (FUSE - diff.abs()) * INV_FUSE;
                    if diff > 0.0 {
                        *id = part;
                        *old = z;
                    }
                    *old += f * f * (FUSE * 0.25);
                    continue;
                }
            }
            if *id == 0 || z > *old {
                *id = part;
                *old = z;
            }
        }
    }
}

impl Shape {
    #[inline(always)]
    fn chord(
        &self,
        y: i32,
        samples: f32,
        k: f32,
        inv_2xx: f32,
    ) -> Option<(i32, i32, f32, f32, f32)> {
        let dy = (y as f32 - self.cy) * k;
        let line = 1.0 - self.yy * dy * dy;
        let skew = dy * self.xy;
        let disc = skew * skew + (4.0 * self.xx) * line;
        if disc <= 0.0 {
            return None;
        }
        let half = disc.sqrt() * inv_2xx;
        let mid = -skew * inv_2xx;
        let l = (self.cx + (mid - half) * samples).ceil() as i32;
        let r = (self.cx + (mid + half) * samples).floor() as i32;
        let (l, r) = (l.max(self.x0), r.min(self.x1));
        if l > r {
            return None;
        }
        let z0 = self.cz + dy * self.zy;

        Some((l, r, line, skew, z0))
    }
}

#[cfg(target_arch = "x86_64")]
mod wide {
    use super::*;
    use std::arch::x86_64::*;

    // Eight part IDs travel in the low bytes of a 128-bit register. Avoid
    // shuffling them to 32-bit integers until we know which lanes need them.
    #[inline(always)]
    unsafe fn lanes(mask: __m128i) -> __m256 {
        _mm256_castsi256_ps(_mm256_cvtepi8_epi32(mask))
    }

    #[target_feature(enable = "avx2")]
    pub(super) unsafe fn span<const MAY_FUSE: bool>(
        parts: &mut [u8],
        depth: &mut [f32],
        w: usize,
        bias: usize,
        samples: f32,
        s: &Shape,
    ) {
        let k = 1.0 / samples;
        let inv_2xx = 0.5 / s.xx;
        let part = s.part as u8;
        let tag = _mm_set1_epi8(part as i8);
        let zero = _mm256_setzero_ps();
        let xx = _mm256_set1_ps(s.xx);
        let zx = _mm256_set1_ps(s.zx);
        let zz = _mm256_set1_ps(s.zz);
        let rz = _mm256_set1_ps(s.zz.sqrt());
        let fuse_k = _mm256_set1_ps(FUSE);
        let offsets = _mm256_setr_ps(0., 1., 2., 3., 4., 5., 6., 7.);
        // For a power-of-two scale all offsets within [-cx,cx] are exact.
        // Otherwise repeat the original additions, including at 3x density.
        let exact = (samples as u32).is_power_of_two() && s.x1 as f32 <= s.cx * 2.0;
        for y in s.y0..=s.y1 {
            let Some((l, r, line, skew, z0)) = s.chord(y, samples, k, inv_2xx) else {
                continue;
            };
            let line = _mm256_set1_ps(line);
            let skew = _mm256_set1_ps(skew);
            let z0 = _mm256_set1_ps(z0);
            let first = (l as f32 - s.cx) * k;
            let step = _mm256_set1_ps(k);
            let mut dx = if exact {
                _mm256_add_ps(_mm256_set1_ps(first), _mm256_mul_ps(offsets, step))
            } else {
                let mut series = [first; 8];
                for i in 1..8 {
                    series[i] = series[i - 1] + k;
                }
                _mm256_loadu_ps(series.as_ptr())
            };
            let mut x = l;
            while x <= r {
                let i = y as usize * w + x as usize - bias;
                let bp = parts.as_mut_ptr().add(i).cast::<__m128i>();
                let dp = depth.as_mut_ptr().add(i);
                let ids = _mm_loadl_epi64(bp);
                let old = _mm256_loadu_ps(dp);
                let empty = lanes(_mm_cmpeq_epi8(ids, _mm_setzero_si128()));
                let inside = _mm256_sub_ps(
                    line,
                    _mm256_mul_ps(dx, _mm256_add_ps(_mm256_mul_ps(xx, dx), skew)),
                );
                let base = _mm256_add_ps(z0, _mm256_mul_ps(dx, zx));
                let in_row = _mm256_cmp_ps::<_CMP_LE_OQ>(offsets, _mm256_set1_ps((r - x) as f32));
                let valid = _mm256_and_ps(in_row, _mm256_cmp_ps::<_CMP_GT_OQ>(inside, zero));
                let fuse = if !MAY_FUSE {
                    zero
                } else if part == TRUNK {
                    lanes(_mm_cmpeq_epi8(
                        _mm_and_si128(ids, _mm_set1_epi8(-4)),
                        _mm_set1_epi8(4),
                    ))
                } else {
                    lanes(_mm_cmpeq_epi8(ids, _mm_set1_epi8(TRUNK as i8)))
                };
                let limit = _mm256_sub_ps(old, _mm256_and_ps(fuse, fuse_k));
                let visible = _mm256_or_ps(
                    empty,
                    _mm256_cmp_ps::<_CMP_GT_OQ>(_mm256_add_ps(base, rz), limit),
                );
                let hit = _mm256_and_ps(valid, visible);
                let z = _mm256_add_ps(
                    base,
                    _mm256_sqrt_ps(_mm256_mul_ps(_mm256_max_ps(inside, zero), zz)),
                );
                let front = _mm256_and_ps(
                    hit,
                    _mm256_or_ps(empty, _mm256_cmp_ps::<_CMP_GT_OQ>(z, old)),
                );
                let mut result = _mm256_blendv_ps(old, z, front);
                if MAY_FUSE && _mm256_movemask_ps(fuse) != 0 {
                    let diff = _mm256_andnot_ps(_mm256_set1_ps(-0.0), _mm256_sub_ps(z, old));
                    let smooth = _mm256_and_ps(
                        hit,
                        _mm256_and_ps(fuse, _mm256_cmp_ps::<_CMP_LT_OQ>(diff, fuse_k)),
                    );
                    let t = _mm256_mul_ps(_mm256_sub_ps(fuse_k, diff), _mm256_set1_ps(INV_FUSE));
                    let bump = _mm256_mul_ps(_mm256_mul_ps(t, t), _mm256_set1_ps(FUSE * 0.25));
                    result = _mm256_blendv_ps(result, _mm256_add_ps(result, bump), smooth);
                }
                _mm256_storeu_ps(dp, result);
                let mask = _mm256_castps_si256(front);
                let words = _mm_packs_epi32(
                    _mm256_castsi256_si128(mask),
                    _mm256_extracti128_si256::<1>(mask),
                );
                _mm_storel_epi64(bp, _mm_blendv_epi8(ids, tag, _mm_packs_epi16(words, words)));
                if exact {
                    dx = _mm256_add_ps(dx, _mm256_set1_ps(8.0 * k));
                } else {
                    for _ in 0..8 {
                        dx = _mm256_add_ps(dx, step);
                    }
                }
                x += 8;
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn crop_offsets_only_rebase_storage() {
        let (w, h) = (421usize, 495usize);
        let (left, top, pitch, rows) = (137usize, 211usize, 128usize, 150usize);
        for scale in [2, 3] {
            let mut ids = vec![0u8; w * h];
            let mut depth = vec![0f32; w * h];
            let mut target = vec![0u8; pitch * rows];
            let mut reduced = vec![0f32; pitch * rows];
            let shapes: Vec<Shape> = (0..40)
                .map(|n| Shape {
                    x0: 150 + n,
                    x1: 250,
                    y0: 230,
                    y1: 341 - n,
                    part: n % 9 + 1,
                    cx: 184.234 + n as f32 * 0.38,
                    cy: 288.753 - n as f32 * 0.83,
                    cz: n as f32 - 3.4,
                    xx: 0.00121,
                    yy: 0.00173,
                    xy: 0.00018,
                    zx: 0.19,
                    zy: -0.08,
                    zz: 981.34,
                })
                .collect();
            unsafe {
                paw_spans_v1(
                    ids.as_mut_ptr(),
                    depth.as_mut_ptr(),
                    w as i32,
                    h as i32,
                    scale,
                    shapes.as_ptr(),
                    shapes.len() as i32,
                );
                paw_crop_spans_v1(
                    target.as_mut_ptr(),
                    reduced.as_mut_ptr(),
                    pitch as i32,
                    rows as i32,
                    scale,
                    shapes.as_ptr(),
                    shapes.len() as i32,
                    left as i32,
                    top as i32,
                );
            }
            assert!(ids.iter().any(|&p| p != 0));
            for y in 0..rows {
                for x in 0..pitch {
                    let (i, j) = ((y + top) * w + x + left, y * pitch + x);
                    assert_eq!(ids[i], target[j]);
                    assert_eq!(depth[i].to_bits(), reduced[j].to_bits());
                }
            }
        }
    }

    #[test]
    fn batched_shapes_equal_scalar_even_at_edges_and_joints() {
        assert_eq!(std::mem::size_of::<Shape>(), 56);
        let (w, h) = (149, 107);
        for scale in 1..=4 {
            let mut ids = vec![0u8; w * h];
            let mut z: Vec<f32> = (0..w * h).map(|i| (i % 31) as f32 - 0.75).collect();
            let mut reference = ids.clone();
            let mut expected = z.clone();
            let mut commands = Vec::new();
            for j in 0..60 {
                let part = [1u8, 1, 5, 7, 4, 16, 33, 181, 2, 8][j % 10];
                let x = if j % 7 == 0 {
                    0.42
                } else {
                    ((j * 7) % 71) as f32 + 41.386
                };
                let y = ((j * 19) % 63) as f32 + 18.192;
                let r = 3.4 + (j % 9) as f32 * 1.7;
                let inv = 1.0 / (r * r);
                let shape = Shape {
                    x0: 3,
                    x1: if j % 11 == 0 {
                        w as i32 - 3
                    } else {
                        w as i32 - 8
                    },
                    y0: 3,
                    y1: h as i32 - 3,
                    part: part as i32,
                    cx: x,
                    cy: y,
                    cz: (j % 13) as f32 - 7.8,
                    xx: inv * 1.16,
                    yy: inv * 1.37,
                    xy: inv * 0.25,
                    zx: 0.19,
                    zy: -0.07,
                    zz: r * r,
                };
                if part == TRUNK || LEGS.contains(&part) {
                    span::<true>(&mut reference, &mut expected, w, 0, scale as f32, &shape);
                } else {
                    span::<false>(&mut reference, &mut expected, w, 0, scale as f32, &shape);
                }
                commands.push(shape);
            }
            unsafe {
                paw_spans_v1(
                    ids.as_mut_ptr(),
                    z.as_mut_ptr(),
                    w as i32,
                    h as i32,
                    scale,
                    commands.as_ptr(),
                    commands.len() as i32,
                );
            }
            for i in 0..w * h {
                assert_eq!(ids[i], reference[i], "part at {i}, scale {scale}");
                assert_eq!(
                    z[i].to_bits(),
                    expected[i].to_bits(),
                    "depth at {i}, scale {scale}"
                );
            }
        }
    }
}
