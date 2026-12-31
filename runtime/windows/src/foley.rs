//! Procedural contact sounds. Exactly match SurfaceSound.Make's excitation,
//! filtering, frequency sweep and normalization in the Windows Framework build.
const HZ: u32 = 24_000;
const BIG: i32 = i32::MAX;

// Legacy seeded System.Random. Its subtractive stream shapes each species' noise.
struct Noise {
    state: [i32; 56],
    cursor: usize,
    partner: usize,
}

impl Noise {
    fn new(seed: i32) -> Self {
        let mut state = [0; 56];
        let mut previous = 161_803_398 - seed.saturating_abs();
        state[55] = previous;
        let mut next = 1;
        for i in 1..55 {
            let slot = (21 * i) % 55;
            state[slot] = next;
            next = previous.wrapping_sub(next);
            if next < 0 {
                next += BIG;
            }
            previous = state[slot];
        }
        for _ in 0..4 {
            for i in 1..56 {
                let value = state[i].wrapping_sub(state[1 + (i + 30) % 55]);
                state[i] = if value < 0 { value + BIG } else { value };
            }
        }
        Self {
            state,
            cursor: 0,
            partner: 21,
        }
    }

    fn sample(&mut self) -> f64 {
        self.cursor = if self.cursor == 55 {
            1
        } else {
            self.cursor + 1
        };
        self.partner = if self.partner == 55 {
            1
        } else {
            self.partner + 1
        };
        let mut n = self.state[self.cursor] - self.state[self.partner];
        if n == BIG {
            n -= 1;
        }
        if n < 0 {
            n += BIG;
        }
        self.state[self.cursor] = n;
        n as f64 * (1.0 / BIG as f64)
    }
}

// Framework's Math.Sin on Win64 uses fsin. CRT sin can differ by one ULP;
// after peak normalization and truncation that changes some PCM samples.
#[cfg(target_arch = "x86_64")]
#[inline]
fn sine(mut x: f64) -> f64 {
    // SAFETY: the bounded phases are in fsin range. The scratch cell remains
    // live through the asm, which pops its one temporary x87 stack entry.
    unsafe {
        core::arch::asm!(
            "fld qword ptr [{cell}]",
            "fsin",
            "fstp qword ptr [{cell}]",
            cell=in(reg) &mut x, options(nostack)
        );
    }
    x
}

#[cfg(not(target_arch = "x86_64"))]
fn sine(x: f64) -> f64 {
    x.sin()
}

fn duration(form: i32, decay: f64) -> f64 {
    decay
        * match form {
            3 => 3.65,
            2 => 2.7,
            1 => 1.43,
            _ => 0.93,
        }
        + if form >= 2 { 0.036 } else { 0.0 }
}

/// # Safety
/// The scene pins a unique writable buffer of exactly `size` bytes through
/// this call. Return zero without writing on invalid or mismatched inputs.
pub unsafe extern "C" fn render(
    seed: i32,
    form: i32,
    volume: i32,
    pitch: f64,
    decay: f64,
    air: f64,
    output: *mut u8,
    size: i32,
) -> i32 {
    if output.is_null()
        || !(0..=3).contains(&form)
        || !(0..=100).contains(&volume)
        || !(1.0..=12_000.0).contains(&pitch)
        || !(0.001..=1.0).contains(&decay)
        || !(0.0..=1.0).contains(&air)
    {
        return 0;
    }
    let brush = form >= 2;
    let decay = duration(form, decay);
    let count = (HZ as f64 * decay * 1.56) as usize;
    if size as usize != 44 + 2 * count {
        return 0;
    }
    let mut signal = Vec::new();
    if signal.try_reserve_exact(count).is_err() {
        return 0;
    }
    let mut rng = Noise::new(seed.wrapping_mul(539).wrapping_add(form * 103));
    let resin = pitch
        * if brush {
            0.55
        } else if form == 1 {
            0.65
        } else {
            1.0
        };
    let breath = if brush { 0.965 } else { air };
    let (mut phase, mut high, mut low, mut soft, mut grain) = (0.0, 0.0, 0.0, 0.0, 0.0);
    let mut peak = 1.0e-6f64;
    for i in 0..count {
        let t = i as f64 / HZ as f64;
        let u = t / decay;
        let a = rng.sample() * 2.0 - 1.0;
        high += 0.41 * (a - high);
        low += (if brush { 0.135 } else { 0.27 }) * (high - low);
        soft += (if brush { 0.11 } else { 0.34 }) * (low - soft);
        grain += 0.025 * (soft - grain);
        phase += std::f64::consts::TAU / HZ as f64
            * resin
            * (1.06 + 0.43 * (-13.0 * u).exp() - 0.25 * u);
        let mut envelope = (t / if brush { 0.021 } else { 0.0023 }).min(1.0)
            * ((if brush { -2.19 } else { -4.0 }) * u).exp();
        if brush {
            envelope *= 0.79 + 0.21 * sine(t * (57.0 + seed as f64 * 0.22));
        }
        let contact = 0.74 * sine(phase) + 0.19 * sine(phase * 1.88) + 0.07 * sine(phase * 3.42);
        let friction = if brush {
            0.78 * soft + 0.21 * grain + 0.055 * (high - soft)
        } else {
            0.68 * soft + 0.13 * low + 0.08 * (high - low)
        };
        let x = envelope * ((1.0 - breath) * contact + breath * friction);
        signal.push(x);
        peak = peak.max(x.abs());
    }

    let wav = std::slice::from_raw_parts_mut(output, size as usize);
    wav[..4].copy_from_slice(b"RIFF");
    wav[8..16].copy_from_slice(b"WAVEfmt ");
    wav[36..40].copy_from_slice(b"data");
    for (at, n) in [
        (4, size as u32 - 8),
        (16, 16),
        (24, HZ),
        (28, HZ * 2),
        (40, size as u32 - 44),
    ] {
        wav[at..at + 4].copy_from_slice(&n.to_le_bytes());
    }
    for (at, n) in [(20, 1u16), (22, 1), (32, 2), (34, 16)] {
        wav[at..at + 2].copy_from_slice(&n.to_le_bytes());
    }
    let scale = if brush { 64.0 } else { 105.0 };
    for (i, slot) in wav[44..].chunks_exact_mut(2).enumerate() {
        let tail = ((count - i - 1) as f64 / 88.0).min(1.0);
        let value = (signal[i] * scale * volume as f64 / peak * tail) as i16;
        slot.copy_from_slice(&value.to_le_bytes());
    }
    1
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn seeded_framework_stream() {
        let mut rng = Noise::new(1);
        for n in [534011718, 237820880, 1002897798] {
            assert_eq!(rng.sample(), n as f64 * (1.0 / BIG as f64));
        }
    }

    // Both legacy landing profiles land one unit below the integer peak
    // when converted to i16. A switch to CRT sin changes these by 1.
    #[cfg(target_arch = "x86_64")]
    #[test]
    fn tiny_peak_changes_preserved() {
        let count = (HZ as f64 * duration(1, 0.067) * 1.56) as usize;
        let mut wav = vec![0xaa; 44 + 2 * count];
        for seed in [3918, 2865] {
            for (level, peak) in [(35, 3674), (65, 6824)] {
                let result = unsafe {
                    render(
                        seed,
                        1,
                        level,
                        351.0,
                        0.067,
                        0.30,
                        wav.as_mut_ptr(),
                        wav.len() as i32,
                    )
                };
                assert_eq!(result, 1);
                assert_eq!(&wav[..4], b"RIFF");
                assert_eq!(&wav[wav.len() - 2..], &[0, 0]);
                assert_eq!(
                    wav[44..]
                        .chunks_exact(2)
                        .map(|s| i16::from_le_bytes([s[0], s[1]]))
                        .max(),
                    Some(peak)
                );
            }
        }
    }

    #[test]
    fn reject_before_writing() {
        let mut buf = [0x55; 128];
        for (form, pitch) in [(-1, 370.0), (4, 370.0), (1, f64::NAN), (1, 370.0)] {
            assert_eq!(
                unsafe { render(109, form, 100, pitch, 0.059, 0.46, buf.as_mut_ptr(), 128) },
                0
            );
        }
        assert_eq!(buf, [0x55; 128]);
    }
}
