//! PCM mixing is synchronous with the model callback. No source, pin or
//! normalization buffer survives a cue. Keep sample order stable so envelopes
//! and peak normalization stay bit-for-bit compatible with the original bank.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Track {
    pub data: *const u8,
    pub size: i32,
    pub rate: f64,
    pub gain: f64,
    pub delay: f64,
}

const HZ: usize = 24_000;
const BLOCK: usize = 2048;
const LAYERS: usize = 16;
const MAX_BYTES: usize = 1_048_576;

/// # Safety
/// Each pointer must be a readable, immutable wave for its declared size
/// throughout the call. The model contract pins them until the callback ends.
pub unsafe fn mix(tracks: &[Track]) -> Option<Vec<u8>> {
    if tracks.is_empty() || tracks.len() > LAYERS {
        return None;
    }
    let mut count = 0;
    let mut clips = [&[][..]; LAYERS];
    let mut delays = [0; LAYERS];
    for (k, t) in tracks.iter().enumerate() {
        if t.data.is_null()
            || !(48..=MAX_BYTES as i32).contains(&t.size)
            || t.size % 2 != 0
            || !(0.01..=32.0).contains(&t.rate)
            || !(0.0..=20.0).contains(&t.delay)
            || !(-64.0..=64.0).contains(&t.gain)
        {
            return None;
        }
        let w = std::slice::from_raw_parts(t.data, t.size as usize);
        if !w.starts_with(b"RIFF") || &w[8..16] != b"WAVEfmt " || &w[36..40] != b"data" {
            return None;
        }
        clips[k] = w;
        delays[k] = (t.delay * HZ as f64) as usize;
        let samples = ((w.len() - 44) / 2 - 1) as f64;
        count = count.max(delays[k] + (samples / t.rate).ceil() as usize + 1);
    }
    if count > (MAX_BYTES - 44) / 2 {
        return None;
    }
    let mut result = vec![0u8; 44 + count * 2];
    result[..44].copy_from_slice(&clips[0][..44]);
    for (i, n) in [
        (4, result.len() - 8),
        (24, HZ),
        (28, HZ * 2),
        (40, count * 2),
    ] {
        result[i..i + 4].copy_from_slice(&(n as u32).to_le_bytes());
    }
    let mut work = [0.0f64; BLOCK];
    let mut top = 1.0f64;
    for pass in 0..2 {
        let norm = (28200.0 / top).min(1.0);
        let mut phases = [0.0f64; LAYERS];
        for start in (0..count).step_by(BLOCK) {
            let size = BLOCK.min(count - start);
            work[..size].fill(0.0);
            for (k, t) in tracks.iter().enumerate() {
                let head = delays[k].saturating_sub(start);
                if head >= size {
                    continue;
                }
                let w = &clips[k][44..];
                let end = (w.len() / 2 - 1) as f64;
                let mut phase = phases[k];
                for sample in &mut work[head..size] {
                    if phase >= end {
                        break;
                    }
                    let idx = phase as usize;
                    let off = idx * 2;
                    let a = i16::from_le_bytes([w[off], w[off + 1]]) as f64;
                    let b = i16::from_le_bytes([w[off + 2], w[off + 3]]) as f64;
                    *sample += (a + (b - a) * (phase - idx as f64)) * t.gain;
                    phase += t.rate;
                }
                phases[k] = phase;
            }
            if pass == 0 {
                for v in &work[..size] {
                    top = top.max(v.abs());
                }
            } else {
                for (i, v) in work[..size].iter().enumerate() {
                    let j = start + i;
                    let ramp = (j.min(count - 1 - j) as f64 / 54.0).min(1.0);
                    let value = (v * norm * ramp) as i16;
                    result[44 + 2 * j..46 + 2 * j].copy_from_slice(&value.to_le_bytes());
                }
            }
        }
    }
    Some(result)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn block_boundary_normalization_delay_and_ramp() {
        let mut data = vec![0u8; 44 + 4096 * 2];
        data[..4].copy_from_slice(b"RIFF");
        data[8..16].copy_from_slice(b"WAVEfmt ");
        data[36..40].copy_from_slice(b"data");
        for p in data[44..].chunks_exact_mut(2) {
            p.copy_from_slice(&30000i16.to_le_bytes());
        }
        let t = Track {
            data: data.as_ptr(),
            size: data.len() as i32,
            rate: 1.,
            gain: 1.,
            delay: 0.,
        };
        let mut t2 = t;
        t2.delay = 2048.0 / HZ as f64;
        let out = unsafe { mix(&[t, t2]) }.unwrap();
        let sample = |i: usize| i16::from_le_bytes([out[44 + i * 2], out[45 + i * 2]]);
        assert_eq!(out.len(), 44 + 6144 * 2);
        assert_eq!(sample(0), 0);
        assert_eq!(sample(2047), 14100);
        assert_eq!(sample(2048), 28200);
        assert_eq!(sample(4095), 14100);
        assert_eq!(sample(6143), 0);
        for rate in [0., f64::NAN, f64::INFINITY] {
            assert!(unsafe { mix(&[Track { rate, ..t }]) }.is_none());
        }
    }
}
