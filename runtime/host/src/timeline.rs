//! Phase-locked frame deadlines in the native monotonic time domain.
//! A delayed wake skips elapsed slots, and never repays them with a burst.
//! No wall-clock sampling. The UI thread owns its small, resettable state.

#[repr(C)]
#[derive(Default, Debug)]
pub struct Timeline {
    last: f64,
    deadline: f64,
    period_us: i32,
    initialized: i32,
}

fn period(rest: i32) -> i32 {
    match rest {
        1 => 33_333,
        2 => 60_000,
        _ => 16_667,
    }
}
fn seconds(us: i32) -> f64 {
    match us {
        16_667 => 1. / 60.,
        33_333 => 1. / 30.,
        _ => 0.060,
    }
}
impl Timeline {
    fn due(&self, interval: i32) -> f64 {
        if self.period_us == interval {
            self.deadline
        } else {
            // A pose may change its preferred pace in the frame just delivered.
            self.last + seconds(interval)
        }
    }
    fn fresh(&self, now: f64) -> bool {
        self.initialized != 1
            || !self.last.is_finite()
            || !self.deadline.is_finite()
            || now < self.last
            || now - self.last > 0.25
    }
    fn wait_us(&self, now: f64, rest: i32) -> i32 {
        if !now.is_finite() || self.fresh(now) {
            return 0;
        }
        ((self.due(period(rest)) - now) * 1e6)
            .ceil()
            .clamp(0., 60_000.) as i32
    }
    fn tick(&mut self, now: f64, rest: i32, urgent: bool) -> f64 {
        if !now.is_finite() {
            return 0.;
        }
        let micros = period(rest);
        let span = seconds(micros);
        let fresh = self.fresh(now);
        let due = self.due(micros);
        // A native periodic timer scheduled 0.5 ms early should not cost an
        // entire display interval. Early samples do not move the phase.
        if !fresh && !urgent && now + 0.00075 < due {
            return 0.;
        }
        let dt = if fresh {
            1. / 60.
        } else {
            (now - self.last).clamp(0.001, 0.06)
        };
        self.last = now;
        self.initialized = 1;
        self.period_us = micros;
        self.deadline = if fresh || urgent {
            now + span
        } else {
            let skipped = ((now - due) / span).floor().max(0.);
            let next = due + (1. + skipped) * span;
            // Avoid immediate catch-up work if we just missed the deadline.
            if next - now < 0.00075 {
                next + span
            } else {
                next
            }
        };
        dt
    }
}

/// # Safety
/// Supply a null or aligned, initialized, exclusively owned PawTimeline.
#[no_mangle]
pub unsafe extern "C" fn paw_host_tick(
    clock: *mut Timeline,
    now: f64,
    rest: i32,
    urgent: i32,
) -> f64 {
    unsafe { clock.as_mut() }.map_or(0., |c| c.tick(now, rest, urgent != 0))
}

/// # Safety
/// Supply a null or aligned, initialized PawTimeline not concurrently modified.
#[no_mangle]
pub unsafe extern "C" fn paw_host_wait_us(clock: *const Timeline, now: f64, rest: i32) -> i32 {
    unsafe { clock.as_ref() }.map_or(0, |c| c.wait_us(now, rest))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn deadlines_with_no_drift_and_skipped_callbacks() {
        for (rest, hz) in [(0, 60), (1, 30)] {
            let mut t = Timeline::default();
            let count = (0..1200)
                .filter(|&i| t.tick(753_308.0 + f64::from(i) / 120.0, rest, false) > 0.)
                .count();
            assert_eq!(count, hz * 10);
        }
        let mut t = Timeline::default();
        let count = (0..6000)
            .filter(|&i| t.tick(f64::from(i) / 1000., 2, false) > 0.)
            .count();
        assert_eq!(count, 100);
    }
    #[test]
    fn interactive_wake_and_change_of_pose() {
        let mut t = Timeline::default();
        assert_eq!(t.wait_us(0., 2), 0);
        assert!(t.tick(0., 2, false) > 0.);
        assert_eq!(t.wait_us(0., 2), 60000);
        assert_eq!(t.tick(0.002, 2, false), 0.);
        assert_eq!(t.tick(0.003, 2, true), 0.003);
        assert_eq!(t.wait_us(0.003, 0), 16667);
        assert!(t.tick(0.020, 0, false) > 0.);
        assert_eq!(t.tick(0.020, 0, false), 0.);
    }
    #[test]
    fn no_burst_after_stall_sleep_or_clock_change() {
        let mut t = Timeline::default();
        t.tick(3., 0, false);
        assert_eq!(t.tick(f64::NAN, 0, false), 0.);
        assert_eq!(t.tick(3.1, 0, false), 0.06);
        assert!(t.wait_us(3.1, 0) >= 16666);
        assert_eq!(t.tick(6e4, 1, false), 1. / 60.);
        assert_eq!(t.tick(1., 0, false), 1. / 60.);
        assert_eq!(t.wait_us(1., 0), 16667);
    }
}
