//! Orthographic projection and lighting of a Pocket body. The print itself
//! is still painted by the platform graphics layer at its original resolution.

use std::slice;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Sample {
    x: f32,
    y: f32,
    z: f32,
    nz: f32,
    nx: f32,
    ny: f32,
    shade: f32,
    offset: i32,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Params {
    count: i32,
    w: i32,
    h: i32,
    fw: i32,
    fh: i32,
    flags: i32,
    cp: f32,
    sp: f32,
    cy: f32,
    sy: f32,
    mr: f32,
    mc: f32,
    row0: f32,
    ry: f32,
    cs: f32,
    sn: f32,
    floor: f32,
}

struct Print<'a> {
    p: &'a Params,
    ring: &'a [f32],
    left: &'a [i32],
    right: &'a [i32],
    tex: &'a [u32],
    top: f32,
    bottom: f32,
}

const RELIGHT: i32 = 1;
const REINDEX: i32 = 2;

// A bilinear tap can cross both the next row and the next column. Search
// transparent margins eight pixels at a time, only when the artwork changed.
fn index_print(tex: &[u32], width: usize, left: &mut [i32], right: &mut [i32]) {
    for (y, (lo, hi)) in left.iter_mut().zip(right.iter_mut()).enumerate() {
        let (row, below) = tex[y * width..(y + 2) * width].split_at(width);
        let empty = |i: usize| (0..8).fold(0, |v, j| v | row[i + j] | below[i + j]) == 0;
        let mut start = 0;
        while start + 8 <= width && empty(start) {
            start += 8;
        }
        while start < width && row[start] | below[start] == 0 {
            start += 1;
        }
        *lo = start.saturating_sub(1) as i32;
        *hi = if start == width {
            -1
        } else {
            let mut end = width;
            while end >= start + 8 && empty(end - 8) {
                end -= 8;
            }
            while row[end - 1] | below[end - 1] == 0 {
                end -= 1;
            }
            end.min(width - 1) as i32
        };
    }
}

// The v2 mesh has 32 bytes per covered pixel. The native Windows scene
// can instead supply exact latitudes and dense pigments. The radius, slope
// and mask are computed once from the original artwork, without quantization.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct ScanRow {
    offset: i32,
    len: i32,
    x: f32,
    center: f32,
    y: f32,
    radius: f32,
    band: f32,
    cos: f32,
    ny: f32,
    occlusion: f32,
}
const SPROUT: i32 = 4;
const HOOD: i32 = 8;

unsafe fn prepare_print<'a>(
    p: &'a Params,
    ring: *const f32,
    left: *mut i32,
    right: *mut i32,
    tex: *const u32,
) -> Print<'a> {
    let tex = slice::from_raw_parts(tex, (p.fw * p.fh) as usize);
    let left = slice::from_raw_parts_mut(left, (p.fh - 1) as usize);
    let right = slice::from_raw_parts_mut(right, left.len());
    if p.flags & REINDEX != 0 {
        index_print(tex, p.fw as usize, left, right);
    }
    Print {
        p,
        ring: slice::from_raw_parts(ring, p.h as usize + 1),
        top: right.iter().position(|&x| x >= 0).unwrap_or(right.len()) as f32,
        bottom: right.iter().rposition(|&x| x >= 0).map_or(0, |x| x + 1) as f32,
        left,
        right,
        tex,
    }
}

#[inline]
fn row_sample(r: &ScanRow, j: usize, flags: i32) -> Sample {
    let t = ((r.x + j as f32 - r.center) / r.radius).clamp(-1., 1.);
    let z = (1. - t * t).max(0.).sqrt();
    let x = t * r.band;
    let nz = z * r.cos;
    let shade = if flags & SPROUT != 0 {
        let c = x / 0.46;
        0.104 * ((1. - c * c).max(0.) * r.occlusion)
    } else if flags & HOOD != 0 {
        (1. - nz) * 0.068 + r.occlusion
    } else {
        0.
    };
    Sample {
        x,
        y: r.y,
        z: z * r.band,
        nz,
        nx: t * r.cos,
        ny: r.ny,
        shade,
        offset: r.offset + j as i32,
    }
}

const BAND_HEIGHT: usize = 24;

#[derive(Clone, Copy)]
struct Ink<'a> {
    colors: &'a [u32],
    indices: Option<&'a [u8]>,
}
impl Ink<'_> {
    #[inline(always)]
    fn row(self, r: &ScanRow, pos: usize, width: i32) -> Self {
        let end = pos + r.len as usize;
        match self.indices {
            Some(ids) => {
                let base = (r.offset / width) as usize / BAND_HEIGHT * 256;
                Self {
                    colors: &self.colors[base..base + 256],
                    indices: Some(&ids[pos..end]),
                }
            }
            None => Self {
                colors: &self.colors[pos..end],
                indices: None,
            },
        }
    }
}
fn scalar_row(r: &ScanRow, from: usize, ink: Ink<'_>, dst: &mut [u32], art: &Print<'_>) {
    for (j, out) in dst.iter_mut().enumerate().skip(from) {
        let s = row_sample(r, j, art.p.flags);
        let code = ink.indices.map_or(j, |ids| ids[j] as usize);
        *out = art.project(&s, shade(&s, ink.colors[code], art.p));
    }
}

/// Choose a projection once, before the host allocates the model. Without
/// AVX2, keep the faster v2 cached mesh. The host and raster library can
/// have different compile-time SIMD baselines (notably under NativeAOT).
#[no_mangle]
pub extern "C" fn paw_pocket_bind_rows_v2() -> *const () {
    #[cfg(target_arch = "x86_64")]
    let fast = crate::use_avx2();
    #[cfg(not(target_arch = "x86_64"))]
    let fast = false;
    if fast {
        project_rows as *const ()
    } else {
        std::ptr::null()
    }
}

/// Compute the visible hemisphere directly in registers. Consecutive pixels
/// share a scanline and can be written without a scatter or a lighting cache.
///
/// # Safety
/// The caller supplies n rows and either count packed pigments or (for
/// non-null indices) count bytes plus ceil(h/24) full 256-entry palettes.
/// All edge colours retain their exact premultiplied RGBA values. Offsets
/// address the writable w*h image. The radii, bounds and texture use the same
/// layout and aliasing contract as paw_pocket_v2.
unsafe extern "C" fn project_rows(
    rows: *const ScanRow,
    n: i32,
    colors: *const u32,
    ring: *const f32,
    left: *mut i32,
    right: *mut i32,
    dst: *mut u32,
    tex: *const u32,
    params: *const Params,
    indices: *const u8,
) {
    let p = &*params;
    let art = prepare_print(p, ring, left, right, tex);
    let rows = slice::from_raw_parts(rows, n as usize);
    let target = slice::from_raw_parts_mut(dst, (p.w * p.h) as usize);
    let pigments = if indices.is_null() {
        Ink {
            colors: slice::from_raw_parts(colors, p.count as usize),
            indices: None,
        }
    } else {
        Ink {
            colors: slice::from_raw_parts(colors, (p.h as usize).div_ceil(BAND_HEIGHT) * 256),
            indices: Some(slice::from_raw_parts(indices, p.count as usize)),
        }
    };
    #[cfg(target_arch = "x86_64")]
    if crate::use_avx2() {
        return wide::render_rows(rows, pigments, target, &art);
    }
    let mut pos = 0;
    for r in rows {
        let begin = r.offset as usize;
        let len = r.len as usize;
        scalar_row(
            r,
            0,
            pigments.row(r, pos, p.w),
            &mut target[begin..begin + len],
            &art,
        );
        pos += len;
    }
}

/// # Safety
/// The caller pins count geometry samples, count base colours and count
/// writable lighting values. Geometry may be shared, but all buffers in this
/// call are disjoint. Also pin h+1 radii, fh pairs of UV bounds, w*h writable
/// pixels and fw*fh print pixels.
#[no_mangle]
pub unsafe extern "C" fn paw_pocket_v2(
    front: *const Sample,
    colors: *const u32,
    cache: *mut u32,
    ring: *const f32,
    left: *mut i32,
    right: *mut i32,
    dst: *mut u32,
    tex: *const u32,
    params: *const Params,
) {
    let p = &*params;
    let samples = slice::from_raw_parts(front, p.count as usize);
    let colors = slice::from_raw_parts(colors, samples.len());
    let cache = slice::from_raw_parts_mut(cache, samples.len());
    let target = slice::from_raw_parts_mut(dst, (p.w * p.h) as usize);
    let art = prepare_print(p, ring, left, right, tex);
    #[cfg(target_arch = "x86_64")]
    if crate::use_avx2() {
        if p.flags & RELIGHT != 0 {
            return wide::render::<true>(samples, colors, cache, target, &art);
        }
        return wide::render::<false>(samples, colors, cache, target, &art);
    }
    if p.flags & RELIGHT != 0 {
        scalar::<true>(samples, colors, cache, target, &art);
    } else {
        scalar::<false>(samples, colors, cache, target, &art);
    }
}

// Preserve both 8-bit rounding steps of the original bilinear filter.
const MASK: u64 = 0x00ff00ff00ff00ff;
#[inline(always)]
fn expand(c: u32) -> u64 {
    (c as u64 | (c as u64) << 24) & MASK
}
#[inline(always)]
fn mix(a: u64, b: u64, t: u64) -> u64 {
    ((a * (256 - t) + b * t + 0x0080008000800080) >> 8) & MASK
}

#[inline(always)]
fn over(color: u32, print: u32, nz: f32) -> u32 {
    let inv = (255 - (print >> 24)) as f32 * (1.0 / 255.0);
    let light = 0.89 + 0.11 * nz;
    let channel = |s: u32| {
        (((color >> s) & 255) as f32 * inv + ((print >> s) & 255) as f32 * light + 0.5) as u32
    };
    0xff000000 | (channel(16) << 16) | (channel(8) << 8) | channel(0)
}

impl Print<'_> {
    #[inline(always)]
    fn sample(&self, u: f32, v: f32) -> u32 {
        let (x, y) = (u as usize, v as usize);
        let tx = ((u - x as f32) * 256.0) as u64;
        let ty = ((v - y as f32) * 256.0) as u64;
        let w = self.p.fw as usize;
        let index = x + y * w;
        let (a, b, c, d) = (
            self.tex[index],
            self.tex[index + 1],
            self.tex[index + w],
            self.tex[index + w + 1],
        );
        if a | b | c | d == 0 {
            return 0;
        }
        let packed = mix(
            mix(expand(a), expand(b), tx),
            mix(expand(c), expand(d), tx),
            ty,
        );
        (packed | (packed >> 24)) as u32
    }

    #[inline(always)]
    fn project(&self, s: &Sample, lit: u32) -> u32 {
        let p = self.p;
        let dy = (p.cp * s.y - p.sp * s.z) * p.ry;
        let b = p.mr + dy;
        if b >= self.top && b < self.bottom && lit >= 0xff000000 {
            let line = b as usize;
            let right = self.right[line];
            if right < 0 {
                return lit;
            }
            let z = p.sp * s.y + p.cp * s.z;
            let az = p.sy * s.x + p.cy * z;
            let row = p.row0 + dy;
            if az > 0.0 && row >= 0.0 && row < (p.h - 1) as f32 {
                let j = row as usize;
                let radius = self.ring[j] + (self.ring[j + 1] - self.ring[j]) * (row - j as f32);
                let a = p.mc + (p.cy * s.x - p.sy * z) * radius;
                if a >= self.left[line] as f32 && a < right as f32 {
                    let ink = self.sample(a, b);
                    if ink >= 0x01000000 {
                        return over(lit, ink, s.nz);
                    }
                }
            }
        }
        lit
    }
}

#[inline(always)]
fn shade(s: &Sample, color: u32, p: &Params) -> u32 {
    let x = s.nx * p.cs - s.ny * p.sn;
    let y = s.nx * p.sn + s.ny * p.cs;
    let z = s.nz;
    let ndl = 0.63 * z - 0.47 * x - 0.62 * y;
    let mut d = 0.858 + 0.176 * ndl + 0.029 * z;
    let mut highlight = (0.801 * z - 0.378 * x - 0.46 * y).max(0.0);
    for _ in 0..4 {
        highlight *= highlight;
    }
    let spec = highlight * (11.0 + 17.0 * highlight * highlight);
    let edge = (1.0 - z) * (1.0 - z);
    let rim = edge * (29.0 - 12.0 * y);
    let below = if y > 0.0 { y * y } else { 0.0 };
    d -= p.floor * below * below * 0.076 + s.shade;
    let a = color >> 24;
    let k = a as f32 * (1.0 / 255.0);
    let gloss = k * (spec + rim);
    let bounce = edge * 7.0 + below * 3.8;
    let red = ((color >> 16) & 255) as f32 * d + gloss + k * (below * 20.0);
    let green = ((color >> 8) & 255) as f32 * d + gloss * 0.962 + k * bounce * 0.86;
    let blue = (color & 255) as f32 * d + gloss * 0.92 + k * bounce;
    (a << 24) | ((red as u32).min(a) << 16) | ((green as u32).min(a) << 8) | (blue as u32).min(a)
}

fn scalar<const RELIGHT: bool>(
    samples: &[Sample],
    colors: &[u32],
    cache: &mut [u32],
    dst: &mut [u32],
    art: &Print<'_>,
) {
    for ((sample, &color), lit) in samples.iter().zip(colors).zip(cache) {
        if RELIGHT {
            *lit = shade(sample, color, art.p);
        }
        dst[sample.offset as usize] = art.project(sample, *lit);
    }
}

#[cfg(target_arch = "x86_64")]
mod wide {
    use super::*;
    use std::arch::x86_64::*;

    // Transpose the two consecutive four-word groups of the shared mesh.
    #[inline(always)]
    unsafe fn columns(samples: *const Sample, word: usize) -> [__m256; 4] {
        let pair = |i: usize| {
            let lo = _mm_loadu_ps(samples.add(i).cast::<f32>().add(word));
            let hi = _mm_loadu_ps(samples.add(i + 4).cast::<f32>().add(word));
            _mm256_insertf128_ps::<1>(_mm256_castps128_ps256(lo), hi)
        };
        let (a, b, c, d) = (pair(0), pair(1), pair(2), pair(3));
        let ab = _mm256_unpacklo_ps(a, b);
        let cd = _mm256_unpacklo_ps(c, d);
        let ef = _mm256_unpackhi_ps(a, b);
        let gh = _mm256_unpackhi_ps(c, d);
        [
            _mm256_shuffle_ps::<0x44>(ab, cd),
            _mm256_shuffle_ps::<0xee>(ab, cd),
            _mm256_shuffle_ps::<0x44>(ef, gh),
            _mm256_shuffle_ps::<0xee>(ef, gh),
        ]
    }

    #[inline(always)]
    unsafe fn illuminate(
        p: &Params,
        nz: __m256,
        nx: __m256,
        ny: __m256,
        shade: __m256,
        color: __m256i,
    ) -> __m256i {
        let v = |x| _mm256_set1_ps(x);
        let mul = |a, b| _mm256_mul_ps(a, b);
        let add = |a, b| _mm256_add_ps(a, b);
        let sub = |a, b| _mm256_sub_ps(a, b);
        let x = sub(mul(nx, v(p.cs)), mul(ny, v(p.sn)));
        let y = add(mul(nx, v(p.sn)), mul(ny, v(p.cs)));
        let ndl = sub(sub(mul(v(0.63), nz), mul(v(0.47), x)), mul(v(0.62), y));
        let diffuse = add(add(v(0.858), mul(v(0.176), ndl)), mul(v(0.029), nz));
        let mut highlight = _mm256_max_ps(
            v(0.0),
            sub(sub(mul(v(0.801), nz), mul(v(0.378), x)), mul(v(0.46), y)),
        );
        for _ in 0..4 {
            highlight = mul(highlight, highlight);
        }
        let spec = mul(
            highlight,
            add(v(11.), mul(mul(v(17.), highlight), highlight)),
        );
        let edge = sub(v(1.), nz);
        let edge = mul(edge, edge);
        let rim = mul(edge, sub(v(29.), mul(v(12.), y)));
        let below = _mm256_max_ps(v(0.), y);
        let below = mul(below, below);
        let contact = mul(mul(v(p.floor), below), below);
        let diffuse = sub(diffuse, add(mul(contact, v(0.076)), shade));
        let a = _mm256_srli_epi32::<24>(color);
        let k = mul(_mm256_cvtepi32_ps(a), v(1.0 / 255.0));
        let gloss = mul(k, add(spec, rim));
        let bounce = mul(k, add(mul(edge, v(7.)), mul(below, v(3.8))));
        let base = |channel| {
            mul(
                _mm256_cvtepi32_ps(_mm256_and_si256(channel, _mm256_set1_epi32(255))),
                diffuse,
            )
        };
        let clamp = |channel| _mm256_min_epi32(a, _mm256_cvttps_epi32(channel));
        let r = clamp(add(
            add(base(_mm256_srli_epi32::<16>(color)), gloss),
            mul(k, mul(below, v(20.))),
        ));
        let g = clamp(add(
            add(base(_mm256_srli_epi32::<8>(color)), mul(gloss, v(0.962))),
            mul(bounce, v(0.86)),
        ));
        let b = clamp(add(add(base(color), mul(gloss, v(0.92))), bounce));
        _mm256_or_si256(
            _mm256_or_si256(_mm256_slli_epi32::<24>(a), _mm256_slli_epi32::<16>(r)),
            _mm256_or_si256(_mm256_slli_epi32::<8>(g), b),
        )
    }

    // Evaluate eight view rays together. Bound all gather indices even for
    // lanes later discarded by the visibility mask, including clipped edges.
    #[inline(always)]
    unsafe fn project(art: &Print<'_>, xyz: [__m256; 4], lit: __m256i) -> __m256i {
        let p = art.p;
        let [x, y, z, nz] = xyz;
        let v = |x| _mm256_set1_ps(x);
        let mul = |a, b| _mm256_mul_ps(a, b);
        let add = |a, b| _mm256_add_ps(a, b);
        let sub = |a, b| _mm256_sub_ps(a, b);
        let between = |a, b, c| {
            _mm256_and_ps(
                _mm256_cmp_ps::<_CMP_GE_OQ>(a, b),
                _mm256_cmp_ps::<_CMP_LT_OQ>(a, c),
            )
        };
        let dy = mul(sub(mul(v(p.cp), y), mul(v(p.sp), z)), v(p.ry));
        let b = add(v(p.mr), dy);
        let active = between(b, v(art.top), v(art.bottom));
        if _mm256_movemask_ps(active) == 0 {
            return lit;
        }
        let line = _mm256_cvttps_epi32(_mm256_and_ps(active, b));
        let right = _mm256_cvtepi32_ps(_mm256_i32gather_epi32::<4>(art.right.as_ptr(), line));
        if _mm256_movemask_ps(_mm256_cmp_ps::<_CMP_GT_OQ>(right, v(0.))) == 0 {
            return lit;
        }
        let depth = add(mul(v(p.sp), y), mul(v(p.cp), z));
        let az = add(mul(v(p.sy), x), mul(v(p.cy), depth));
        let row = add(v(p.row0), dy);
        let opaque = _mm256_cmpeq_epi32(_mm256_srli_epi32::<24>(lit), _mm256_set1_epi32(255));
        let valid = between(row, v(0.), v((p.h - 1) as f32));
        let front = _mm256_and_ps(
            _mm256_cmp_ps::<_CMP_GT_OQ>(az, v(0.)),
            _mm256_castsi256_ps(opaque),
        );
        let mask = _mm256_and_ps(active, _mm256_and_ps(valid, front));
        if _mm256_movemask_ps(mask) == 0 {
            return lit;
        }
        let j = _mm256_cvttps_epi32(_mm256_and_ps(valid, row));
        let r0 = _mm256_i32gather_ps::<4>(art.ring.as_ptr(), j);
        let r1 = _mm256_i32gather_ps::<4>(art.ring.as_ptr().add(1), j);
        let radius = add(r0, mul(sub(r1, r0), sub(row, _mm256_cvtepi32_ps(j))));
        let a = add(
            v(p.mc),
            mul(sub(mul(v(p.cy), x), mul(v(p.sy), depth)), radius),
        );
        let left = _mm256_cvtepi32_ps(_mm256_i32gather_epi32::<4>(art.left.as_ptr(), line));
        let hit = _mm256_and_ps(mask, between(a, left, right));
        let mut hits = _mm256_movemask_ps(hit) as u32;
        if hits == 0 {
            return lit;
        }
        let mut xs = [0f32; 8];
        let mut ys = [0f32; 8];
        let mut normals = [0f32; 8];
        let mut colors = [0u32; 8];
        _mm256_storeu_ps(xs.as_mut_ptr(), a);
        _mm256_storeu_ps(ys.as_mut_ptr(), b);
        _mm256_storeu_ps(normals.as_mut_ptr(), nz);
        _mm256_storeu_si256(colors.as_mut_ptr().cast(), lit);
        while hits != 0 {
            let i = hits.trailing_zeros() as usize;
            let print = art.sample(xs[i], ys[i]);
            if print >= 0x01000000 {
                colors[i] = over(colors[i], print, normals[i]);
            }
            hits &= hits - 1;
        }
        _mm256_loadu_si256(colors.as_ptr().cast())
    }

    #[target_feature(enable = "avx2")]
    pub(super) unsafe fn render_rows(
        rows: &[ScanRow],
        colors: Ink<'_>,
        dst: &mut [u32],
        art: &Print<'_>,
    ) {
        let v = |x| _mm256_set1_ps(x);
        let mul = |a, b| _mm256_mul_ps(a, b);
        let sub = |a, b| _mm256_sub_ps(a, b);
        let add = |a, b| _mm256_add_ps(a, b);
        let lanes = _mm256_setr_ps(0., 1., 2., 3., 4., 5., 6., 7.);
        let mut pos = 0;
        let p = art.p;
        for r in rows {
            let begin = r.offset as usize;
            let len = r.len as usize;
            let rgba = colors.row(r, pos, p.w);
            let out = &mut dst[begin..begin + len];
            pos += len;
            let mut i = 0;
            let mut column = add(v(r.x), lanes);
            while i + 8 <= len {
                let ratio = _mm256_div_ps(sub(column, v(r.center)), v(r.radius));
                let t = _mm256_max_ps(v(-1.), _mm256_min_ps(v(1.), ratio));
                let z = _mm256_sqrt_ps(_mm256_max_ps(v(0.), sub(v(1.), mul(t, t))));
                let x = mul(t, v(r.band));
                let nz = mul(z, v(r.cos));
                let mask = if p.flags & SPROUT != 0 {
                    let cone = _mm256_div_ps(x, v(0.46));
                    let fade = _mm256_max_ps(v(0.), sub(v(1.), mul(cone, cone)));
                    mul(v(0.104), mul(fade, v(r.occlusion)))
                } else if p.flags & HOOD != 0 {
                    add(mul(sub(v(1.), nz), v(0.068)), v(r.occlusion))
                } else {
                    v(0.)
                };
                let pigment = match rgba.indices {
                    Some(ids) => {
                        let bytes = _mm_loadl_epi64(ids.as_ptr().add(i).cast());
                        _mm256_i32gather_epi32::<4>(
                            rgba.colors.as_ptr().cast(),
                            _mm256_cvtepu8_epi32(bytes),
                        )
                    }
                    None => _mm256_loadu_si256(rgba.colors.as_ptr().add(i).cast()),
                };
                let light = illuminate(p, nz, mul(t, v(r.cos)), v(r.ny), mask, pigment);
                let pixels = project(art, [x, v(r.y), mul(z, v(r.band)), nz], light);
                _mm256_storeu_si256(out.as_mut_ptr().add(i).cast(), pixels);
                i += 8;
                column = add(column, v(8.));
                // A short tail can reuse the last eight lanes. The source
                // is immutable, so overlapping stores repeat identical pixels.
                if i < len && len - i < 8 {
                    i = len - 8;
                    column = add(v(r.x + i as f32), lanes);
                }
            }
            scalar_row(r, i, rgba, out, art);
        }
    }

    #[target_feature(enable = "avx2")]
    pub(super) unsafe fn render<const RELIGHT: bool>(
        samples: &[Sample],
        colors: &[u32],
        cache: &mut [u32],
        dst: &mut [u32],
        art: &Print<'_>,
    ) {
        let mut chunks = samples.chunks_exact(8);
        let mut i = 0;
        for block in &mut chunks {
            let xyz = columns(block.as_ptr(), 0);
            let lit = if RELIGHT {
                let [nx, ny, shade, _] = columns(block.as_ptr(), 4);
                let color = _mm256_loadu_si256(colors.as_ptr().add(i).cast());
                let lighting = illuminate(art.p, xyz[3], nx, ny, shade, color);
                _mm256_storeu_si256(cache.as_mut_ptr().add(i).cast(), lighting);
                lighting
            } else {
                _mm256_loadu_si256(cache.as_ptr().add(i).cast())
            };
            i += 8;
            let pixels = project(art, xyz, lit);
            // Construction enumerates each signed offset in increasing
            // order. A contiguous run can use a single unaligned store.
            let start = block[0].offset as usize;
            if block[7].offset as usize == start + 7 {
                _mm256_storeu_si256(dst[start..start + 8].as_mut_ptr().cast(), pixels);
            } else {
                let mut colors = [0u32; 8];
                _mm256_storeu_si256(colors.as_mut_ptr().cast(), pixels);
                for (s, c) in block.iter().zip(colors) {
                    dst[s.offset as usize] = c;
                }
            }
        }
        scalar::<RELIGHT>(chunks.remainder(), &colors[i..], &mut cache[i..], dst, art);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn scanlines_match_original_mesh_at_mask_edges_and_short_runs() {
        assert_eq!(std::mem::size_of::<ScanRow>(), 40);
        #[cfg(target_arch = "x86_64")]
        assert_eq!(!paw_pocket_bind_rows_v2().is_null(), crate::use_avx2());
        const W: usize = 37;
        const H: usize = 26;
        const F: usize = 19;
        let ring = [13.; H + 1];
        let print: Vec<_> = (0..F * F)
            .map(|i| if i % 5 == 0 { 0xaa714005u32 } else { 0 })
            .collect();
        let mut left = [0; F - 1];
        let mut right = [0; F - 1];
        let mut rows = Vec::new();
        for (line, len) in [1, 8, 9, 14, 17, 24, 25, 31, 36].into_iter().enumerate() {
            let y = (line as f32 - 4.) / 4.25;
            let band = (1. - y * y).sqrt();
            rows.push(ScanRow {
                offset: (line * W + 1) as i32,
                len,
                x: 1.5,
                center: 17.8,
                y,
                radius: 15. * band,
                band,
                cos: band,
                ny: y,
                occlusion: 0.075,
            });
        }
        // A second run after a fully transparent gap.
        rows.insert(
            1,
            ScanRow {
                offset: 17,
                x: 17.5,
                len: 20,
                ..rows[0]
            },
        );
        // The next palette starts on absolute row 24 even across a transparent gap.
        rows.push(ScanRow {
            offset: (24 * W + 1) as i32,
            ..rows[8]
        });
        for shape in [0, SPROUT, HOOD] {
            let mut mesh = Vec::new();
            for r in &rows {
                for j in 0..r.len {
                    let t = ((r.x + j as f32 - r.center) / r.radius).clamp(-1., 1.);
                    let z = ((1. - t * t).max(0.) as f64).sqrt() as f32;
                    let nz = z * r.cos;
                    let cone = t * r.band / 0.46;
                    let shade = match shape {
                        SPROUT => 0.104 * ((1. - cone * cone).max(0.) * r.occlusion),
                        HOOD => (1. - nz) * 0.068 + r.occlusion,
                        _ => 0.,
                    };
                    mesh.push(Sample {
                        x: t * r.band,
                        y: r.y,
                        z: z * r.band,
                        nx: t * r.cos,
                        ny: r.ny,
                        nz,
                        shade,
                        offset: r.offset + j,
                    });
                }
            }
            let colors: Vec<u32> = (0..mesh.len())
                .map(|i| {
                    if i % 7 == 0 {
                        0x80224465
                    } else {
                        0xff846600 + i as u32
                    }
                })
                .collect();
            let mut expected = [0x12345678; W * H];
            let mut actual = expected;
            let mut cache = vec![0; mesh.len()];
            let mut p = Params {
                count: mesh.len() as i32,
                w: W as i32,
                h: H as i32,
                fw: F as i32,
                fh: F as i32,
                flags: RELIGHT | REINDEX,
                cp: 0.99,
                sp: -0.12,
                cy: 0.9,
                sy: 0.32,
                mr: 9.,
                mc: 9.,
                row0: 4.,
                ry: 4.25,
                cs: 0.96,
                sn: 0.28,
                floor: 0.89,
            };
            unsafe {
                paw_pocket_v2(
                    mesh.as_ptr(),
                    colors.as_ptr(),
                    cache.as_mut_ptr(),
                    ring.as_ptr(),
                    left.as_mut_ptr(),
                    right.as_mut_ptr(),
                    expected.as_mut_ptr(),
                    print.as_ptr(),
                    &p,
                );
                p.flags = shape | REINDEX;
                project_rows(
                    rows.as_ptr(),
                    rows.len() as i32,
                    colors.as_ptr(),
                    ring.as_ptr(),
                    left.as_mut_ptr(),
                    right.as_mut_ptr(),
                    actual.as_mut_ptr(),
                    print.as_ptr(),
                    &p,
                    std::ptr::null(),
                );
                assert_eq!(actual, expected);
                let mut swatch = [0u32; 512];
                let ids: Vec<u8> = (0..mesh.len()).map(|j| 255 - (j as u8)).collect();
                for (j, &v) in ids.iter().enumerate() {
                    swatch[(mesh[j].offset as usize / W / BAND_HEIGHT) * 256 + v as usize] =
                        colors[j];
                }
                actual.fill(0x12345678);
                project_rows(
                    rows.as_ptr(),
                    rows.len() as i32,
                    swatch.as_ptr(),
                    ring.as_ptr(),
                    left.as_mut_ptr(),
                    right.as_mut_ptr(),
                    actual.as_mut_ptr(),
                    print.as_ptr(),
                    &p,
                    ids.as_ptr(),
                );
            }
            assert_eq!(actual, expected);
        }
    }

    #[test]
    fn wire_layout_and_filter_rounding() {
        assert_eq!(std::mem::size_of::<Sample>(), 32);
        assert_eq!(std::mem::size_of::<Params>(), 68);
        for t in 0..256 {
            let (a, b) = (0xffff0001u32, 0x8800ff00u32);
            let packed = mix(expand(a), expand(b), t);
            let pixel = (packed | (packed >> 24)) as u32;
            for shift in [0, 8, 16, 24] {
                let channel = |c: u32| ((c >> shift) & 255) as u64;
                assert_eq!(
                    channel(pixel),
                    (channel(a) * (256 - t) + channel(b) * t + 128) >> 8
                );
            }
        }
    }

    #[test]
    fn projection_matches_scalar_with_sparse_rows_cached_light_and_tail() {
        const W: usize = 41;
        const H: usize = 21;
        const FW: usize = 27;
        const FH: usize = 14;
        let mut samples = Vec::new();
        let mut colors = Vec::new();
        for i in 0..W * H {
            let x = ((i % W) as f32 - 20.) / 20.;
            let y = ((i / W) as f32 - 10.) / 10.;
            if x * x + y * y > 1. {
                continue;
            }
            let z = (1. - x * x - y * y).max(0.).sqrt();
            samples.push(Sample {
                x,
                y,
                z,
                nx: x,
                ny: y,
                nz: z,
                offset: i as i32,
                shade: x * x * 0.1,
            });
            colors.push(if i % 13 == 0 { 0x80616214 } else { 0xffc94621 });
        }
        assert_ne!(samples.len() % 8, 0);
        let ring: Vec<f32> = (0..=H).map(|y| 13. + (y % 4) as f32 * 1.4).collect();
        let mut tex = [0u32; FW * FH];
        for i in [
            0,
            2 * FW + 14,
            2 * FW + 17,
            6 * FW + 1,
            7 * FW - 1,
            FW * FH - 1,
        ] {
            tex[i] = 0xa0613004;
        }
        let mut left = [0; FH - 1];
        let mut right = [0; FH - 1];
        let mut dst = [0x01234567u32; W * H];
        let mut expected = dst;
        let mut cache = vec![0; samples.len()];
        let mut reference = cache.clone();
        let mut p = Params {
            count: samples.len() as i32,
            w: W as i32,
            h: H as i32,
            fw: FW as i32,
            fh: FH as i32,
            flags: RELIGHT | REINDEX,
            cp: 0.98,
            sp: -0.2,
            cy: 0.95,
            sy: 0.31,
            mr: 6.5,
            mc: 13.,
            row0: 10.,
            ry: 11.,
            cs: 0.92,
            sn: 0.39,
            floor: 0.89,
        };
        for n in 0..6 {
            p.flags = if n == 0 || n == 5 {
                RELIGHT | REINDEX
            } else {
                0
            };
            p.sp += 0.073;
            p.sy -= 0.16;
            if n == 5 {
                tex.fill(0);
            }
            unsafe {
                paw_pocket_v2(
                    samples.as_ptr(),
                    colors.as_ptr(),
                    cache.as_mut_ptr(),
                    ring.as_ptr(),
                    left.as_mut_ptr(),
                    right.as_mut_ptr(),
                    dst.as_mut_ptr(),
                    tex.as_ptr(),
                    &p,
                );
            }
            for y in 0..FH - 1 {
                let visible = |&x: &usize| tex[y * FW + x] | tex[(y + 1) * FW + x] != 0;
                let a = (0..FW).find(visible).unwrap_or(FW);
                let b = (0..FW)
                    .rfind(visible)
                    .map_or(-1, |x| (x + 1).min(FW - 1) as i32);
                assert_eq!((left[y], right[y]), (a.saturating_sub(1) as i32, b));
            }
            let full = Print {
                p: &p,
                ring: &ring,
                left: &[0; FH - 1],
                right: &[FW as i32 - 1; FH - 1],
                tex: &tex,
                top: 0.,
                bottom: (FH - 1) as f32,
            };
            if p.flags & RELIGHT != 0 {
                scalar::<true>(&samples, &colors, &mut reference, &mut expected, &full);
            } else {
                scalar::<false>(&samples, &colors, &mut reference, &mut expected, &full);
            }
            assert_eq!(dst, expected);
            assert_eq!(cache, reference);
        }
    }
}
