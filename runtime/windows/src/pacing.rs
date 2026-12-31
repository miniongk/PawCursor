//! Single monotonic frame timeline. Input may wake idle animation, but a
//! high-polling mouse must never become the frame clock. Missed slots are
//! skipped, not replayed; manual 1–29 FPS still updates simulation at 30 Hz.
use crate::platform::Input;
use std::time::{Duration, Instant};

pub struct Cadence {
    started: Instant,
    last: Option<Instant>,
    deadline: Option<Instant>,
    previous: Option<crate::platform::Point>,
    motion_until: Instant,
    coalesce_until: Instant,
}
pub struct Sample {
    pub time: f64,
    pub dt: f64,
    pub paint: bool,
}
#[derive(Clone, Copy, Debug)]
pub struct Wait {
    deadline: Instant,
    active: bool,
    actions_only: bool,
}
impl Wait {
    pub fn idle(ms: u64) -> Self {
        Self {
            deadline: Instant::now() + Duration::from_millis(ms),
            active: false,
            actions_only: false,
        }
    }
    pub fn pump(self, desktop: &mut crate::platform::Desktop) -> bool {
        let remain = self.remaining();
        if self.active {
            desktop.wait_frame(remain)
        } else if self.actions_only {
            desktop.wait_actions(remain)
        } else {
            desktop.wait(remain)
        }
    }
    fn remaining(&self) -> Duration {
        self.deadline.saturating_duration_since(Instant::now())
    }
    pub fn limit(&mut self, ms: u64) {
        self.deadline = self
            .deadline
            .min(Instant::now() + Duration::from_millis(ms));
    }
}
fn advance(deadline: Option<Instant>, now: Instant, hz: u32) -> Instant {
    let step = 1_000_000_000 / hz.clamp(1, 200) as u64;
    let deadline = deadline.unwrap_or(now);
    if deadline > now {
        return deadline;
    }
    let overdue = now.duration_since(deadline).as_nanos() as u64;
    now + Duration::from_nanos(step - overdue % step)
}
impl Cadence {
    pub fn new(now: Instant) -> Self {
        Self {
            started: now,
            last: None,
            deadline: None,
            previous: None,
            motion_until: now,
            coalesce_until: now,
        }
    }
    pub fn reset(&mut self) {
        self.last = None;
        self.deadline = None;
        self.previous = None;
        self.motion_until = self.started;
        self.coalesce_until = self.started;
    }
    pub fn sample(
        &mut self,
        now: Instant,
        i: &Input,
        rate: Option<u32>,
        reduced: bool,
        reset: bool,
    ) -> Sample {
        if reset || i.reset {
            self.reset();
        }
        if !i.no_pointer
            && (self.previous != Some(i.pointer)
                || i.press != 0
                || i.raw != 0
                || i.scroll != 0
                || i.volume != 0)
        {
            self.motion_until = now + Duration::from_millis(84);
        }
        if i.raw_motion {
            self.coalesce_until = now + Duration::from_millis(334);
        }
        self.previous = Some(i.pointer);
        let dt = self.last.map_or(1. / 60., |previous| {
            now.saturating_duration_since(previous)
                .as_secs_f64()
                .clamp(0.001, 0.06)
        });
        self.last = Some(now);
        let paint = rate.is_none() || self.deadline.is_none_or(|d| now >= d);
        if let Some(hz) = rate {
            if paint {
                self.deadline = Some(advance(self.deadline, now, hz));
            }
        } else if reduced {
            self.deadline = None;
        }
        Sample {
            time: now.saturating_duration_since(self.started).as_secs_f64(),
            dt,
            paint,
        }
    }
    pub fn plan(
        &mut self,
        interval: u64,
        visible: bool,
        raw: bool,
        display_hz: u32,
        rate: Option<u32>,
        reduced: bool,
    ) -> Wait {
        let now = self.last.unwrap_or_else(Instant::now);
        let active = interval <= 12 || now < self.motion_until;
        // Invisible pets should be independent of display Hz and mouse
        // report rate. Clicks and the wheel are never discarded.
        if !visible {
            let quiet = raw
                && now >= self.coalesce_until
                && now.saturating_duration_since(self.motion_until) > Duration::from_millis(250);
            self.deadline = None;
            return Wait {
                deadline: now + Duration::from_millis(if quiet { 112 } else { 36 }),
                active: false,
                actions_only: !quiet,
            };
        }
        let base = interval;
        let deadline = if rate.is_some() {
            self.deadline.unwrap_or(now)
        } else if active && !reduced {
            let next = advance(self.deadline, now, display_hz);
            self.deadline = Some(next);
            next
        } else {
            self.deadline = None;
            return Wait {
                deadline: now + Duration::from_millis(base),
                active: false,
                actions_only: reduced || now < self.coalesce_until,
            };
        };
        let next = if active && !reduced {
            deadline.min(now + Duration::from_nanos(33_333_333))
        } else {
            deadline.min(now + Duration::from_millis(base))
        };
        Wait {
            deadline: next,
            active,
            actions_only: reduced || now < self.coalesce_until,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn skips_stalls_without_clock_drift() {
        let t = Instant::now();
        for hz in [1, 24, 60, 144, 165, 200] {
            let period = Duration::from_nanos(1_000_000_000 / hz);
            let after = t + Duration::from_millis(480);
            let due = advance(Some(t), after, hz as u32);
            assert!(due > after && due <= after + period);
            assert_eq!(due.duration_since(t).as_nanos() % period.as_nanos(), 0);
        }
    }
    #[test]
    fn invisible_ignores_pointer_reports_and_fast_manual_rates() {
        let t = Instant::now();
        for rate in [None, Some(1), Some(30), Some(200)] {
            let mut c = Cadence::new(t);
            let input = Input::default();
            c.sample(t, &input, rate, false, false);
            let blocked = c.plan(10, false, true, 240, rate, false);
            assert!(blocked.actions_only && !blocked.active);
            assert_eq!(blocked.deadline, t + Duration::from_millis(36));
            let later = t + Duration::from_millis(400);
            c.sample(later, &input, rate, false, false);
            let still = c.plan(10, false, true, 240, rate, false);
            assert!(!still.actions_only && !still.active);
            assert_eq!(still.deadline, later + Duration::from_millis(112));
            assert!(
                c.sample(later + Duration::from_millis(5), &input, rate, false, false)
                    .paint
            );
        }
    }
    #[test]
    fn reports_at_a_screen_edge_do_not_create_a_hot_loop() {
        let t = Instant::now();
        let mut c = Cadence::new(t);
        c.sample(t, &Input::default(), None, false, false);
        let edge = Input {
            raw_motion: true,
            ..Input::default()
        };
        for n in 0..128 {
            let now = t + Duration::from_millis(500 + n * 36);
            c.sample(now, &edge, None, false, false);
            let slow = c.plan(36, false, true, 144, None, false);
            assert!(slow.actions_only && !slow.active);
            assert_eq!(slow.deadline - now, Duration::from_millis(36));
            let calm = c.plan(22, true, true, 144, None, false);
            assert!(calm.actions_only && !calm.active);
        }
    }
    #[test]
    fn low_caps_keep_simulation_running() {
        let t = Instant::now();
        let mut c = Cadence::new(t);
        let mut paints = 0;
        for k in 0..60 {
            let f = c.sample(
                t + Duration::from_millis(33 * k),
                &Input::default(),
                Some(1),
                false,
                false,
            );
            paints += f.paint as i32;
            assert!(f.dt <= 0.06);
            let wait = c.plan(10, true, true, 144, Some(1), false);
            assert!(wait.deadline <= t + Duration::from_millis(33 * k + 34));
        }
        assert_eq!(paints, 2);
    }
}
