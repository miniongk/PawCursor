//! Opt-in contrast sampling. Only the worker sees a downsampled patch. It
//! clears the private DIB before returning a small table of edge scores.
use super::{layer::Dib, win::*, Input, Point, Rect};
use std::sync::{
    atomic::{AtomicBool, Ordering},
    Arc,
};
use std::thread::{Builder, JoinHandle};
use std::time::{Duration, Instant};

const COLS: usize = 40;
const ROWS: usize = 28;
const TILE: usize = 8;
const WIDTH: usize = COLS * TILE;
const HEIGHT: usize = ROWS * TILE;

#[repr(C)]
#[derive(Clone, Debug)]
pub struct SpaceMap {
    pub region: Rect,
    pub edges: [u8; COLS * ROWS],
}
#[derive(Clone, Copy, Debug, Default)]
pub struct SpaceStats {
    pub count: u64,
    pub last_ms: f64,
    pub failed: bool,
    pub cooling: bool,
}

fn region(i: &Input, group: bool, duo: bool, large: bool) -> Rect {
    let scale = i.dpi;
    let w = i.work.width().min(1024).min(
        ((if group {
            640.
        } else if duo {
            590.
        } else {
            480.
        }) * scale)
            .ceil() as i32,
    );
    let h = i
        .work
        .height()
        .min(800)
        .min(((if large { 452. } else { 380. }) * scale).ceil() as i32);
    let left = (i.pointer.x - w / 2).clamp(i.work.left, i.work.right - w);
    let top = (i.pointer.y - h / 2).clamp(i.work.top, i.work.bottom - h);
    Rect {
        left,
        top,
        right: left + w,
        bottom: top + h,
    }
}
fn edge(a: u32, b: u32) -> i32 {
    if a == b {
        return 0;
    }
    let d = (a & 255)
        .abs_diff(b & 255)
        .max(((a >> 8) & 255).abs_diff((b >> 8) & 255))
        .max(((a >> 16) & 255).abs_diff((b >> 16) & 255));
    if d < 10 {
        0
    } else if d < 31 {
        1
    } else {
        3
    }
}
fn summarize(pixels: &[u32], r: Rect, mask: Option<Rect>) -> SpaceMap {
    let mut map = SpaceMap {
        region: r,
        edges: [0; COLS * ROWS],
    };
    let dx = r.width() as f32 / COLS as f32;
    let dy = r.height() as f32 / ROWS as f32;
    for (j, row) in map.edges.chunks_exact_mut(COLS).enumerate() {
        for (i, item) in row.iter_mut().enumerate() {
            let x = r.left as f32 + i as f32 * dx;
            let y = r.top as f32 + j as f32 * dy;
            if mask.is_some_and(|m| {
                m.width() > 0
                    && m.height() > 0
                    && x < m.right as f32
                    && x + dx > m.left as f32
                    && y < m.bottom as f32
                    && y + dy > m.top as f32
            }) {
                *item = 255;
                continue;
            }
            let mut score = 0;
            for y in j * TILE..(j + 1) * TILE {
                for x in i * TILE..(i + 1) * TILE {
                    let index = y * WIDTH + x;
                    let c = pixels[index];
                    if x > 0 {
                        score += edge(c, pixels[index - 1]);
                    }
                    if y > 0 {
                        score += edge(c, pixels[index - WIDTH]);
                    }
                }
                if score >= 32 {
                    break;
                }
            }
            *item = (score * 3).min(100) as u8;
        }
        if let Some(first) = row.iter().position(|&c| c == 255) {
            let last = row.iter().rposition(|&c| c == 255).unwrap();
            let mean = |s: &[u8]| s.iter().map(|&v| v as usize).sum::<usize>() / s.len().max(1);
            let a = mean(&row[first.saturating_sub(5)..first]);
            let b = mean(&row[last + 1..(last + 6).min(COLS)]);
            row[first..=last].fill(((2 * a.min(b) + a.max(b)) / 3) as u8);
        }
    }
    map
}
fn read(src: Handle, r: Rect, mask: Option<Rect>) -> Option<SpaceMap> {
    if src == 0 || r.width() == 0 || r.height() == 0 {
        return None;
    }
    let mut b = Dib::new(src, WIDTH as u32, HEIGHT as u32).ok()?;
    let success = unsafe {
        SetStretchBltMode(b.dc, 3) != 0
            && StretchBlt(
                b.dc,
                0,
                0,
                WIDTH as i32,
                HEIGHT as i32,
                src,
                r.left,
                r.top,
                r.width(),
                r.height(),
                0xcc0020,
            ) != 0
            && GdiFlush() != 0
    };
    let pixels = b.pixels();
    let result = success.then(|| summarize(pixels, r, mask));
    for p in pixels {
        unsafe {
            std::ptr::write_volatile(p, 0);
        }
    }
    result
}
fn desktop(r: Rect, mask: Option<Rect>) -> Option<SpaceMap> {
    let dc = unsafe { GetDC(0) };
    if dc == 0 {
        return None;
    }
    let result = read(dc, r, mask);
    unsafe {
        ReleaseDC(0, dc);
    }
    result
}

struct Pending {
    handle: JoinHandle<Option<(Option<SpaceMap>, Duration)>>,
    cancelled: Arc<AtomicBool>,
}
impl Pending {
    fn cancel(&self) {
        self.cancelled.store(true, Ordering::Release);
    }
}
#[derive(Default)]
pub(super) struct Probe {
    focus: Option<Point>,
    observed: Option<Point>,
    dirty: bool,
    blocked: bool,
    stable: Option<Instant>,
    next: Option<Instant>,
    retry: Option<Instant>,
    menu_until: Option<Instant>,
    slow: bool,
    window: Handle,
    pending: Option<Pending>,
    stats: SpaceStats,
}
impl Probe {
    pub fn stop(&mut self) {
        if let Some(pending) = &self.pending {
            pending.cancel();
            if pending.handle.is_finished() {
                self.pending = None;
            }
        }
        self.focus = None;
        self.observed = None;
        self.dirty = false;
        self.blocked = false;
        self.menu_until = None;
    }
    pub fn stats(&self) -> SpaceStats {
        SpaceStats {
            cooling: self.retry.is_some_and(|t| Instant::now() < t),
            ..self.stats
        }
    }
    fn complete(&mut self, now: Instant, ms: f64, ok: bool) {
        self.stats.count += 1;
        self.stats.last_ms = ms;
        self.stats.failed = !ok;
        if !ok || ms >= 25. || ms >= 8. && self.slow {
            self.retry = Some(now + Duration::from_secs(60));
            self.slow = false;
        } else if ms >= 8. {
            self.retry = Some(now + Duration::from_secs(5));
            self.slow = true;
        } else {
            self.slow = false;
        }
    }
    pub fn update(
        &mut self,
        i: &Input,
        group: bool,
        duo: bool,
        large: bool,
        mask: Option<Rect>,
    ) -> Option<SpaceMap> {
        let now = Instant::now();
        let mouse = i.pointer;
        if i.raw & 2 != 0 {
            self.menu_until = Some(now + Duration::from_millis(1800));
        }
        let busy = i.no_pointer
            || i.menu
            || i.dragging
            || i.precision
            || i.busy
            || i.buttons != 0
            || i.scroll != 0
            || self.menu_until.is_some_and(|t| now < t);
        let changed = self.focus.is_some() && self.window != i.foreground || i.scroll != 0;
        self.window = i.foreground;
        if self.focus.is_none() {
            self.dirty = true;
        }
        if self
            .focus
            .is_none_or(|p| p.distance(mouse) as f32 > 5. * i.dpi)
        {
            self.focus = Some(mouse);
            self.stable = Some(now + Duration::from_millis(160));
        }
        if busy || changed {
            if changed || !self.blocked {
                self.dirty = true;
            }
            self.stable = Some(now + Duration::from_millis(500));
        }
        self.blocked = busy;
        let moved = self.observed.map_or(0., |p| p.distance(mouse) as f32);
        if moved > 61. * i.dpi {
            self.dirty = true;
        }
        let mut answer = None;
        if let Some(job) = &self.pending {
            if busy || changed || moved > 9. * i.dpi {
                // A move can invalidate a submitted patch before any result
                // was used. Request a replacement after the usual dwell and
                // rate limit, even for a move smaller than 61 logical pixels.
                self.dirty = true;
                job.cancel();
            }
            if !job.handle.is_finished() {
                return None;
            }
            let job = self.pending.take().unwrap();
            let cancelled = job.cancelled.load(Ordering::Acquire);
            match job.handle.join() {
                Ok(Some((result, elapsed))) => {
                    let ms = elapsed.as_secs_f64() * 1000.;
                    let valid = result.is_some() && ms < 100.;
                    self.complete(now, ms, valid);
                    if valid && !cancelled {
                        answer = result;
                    }
                }
                // This job expired in the queue or was cancelled before capture.
                Ok(None) => self.dirty = true,
                Err(_) => self.complete(now, 0., false),
            }
        }
        if busy
            || !self.dirty
            || [self.stable, self.next, self.retry]
                .into_iter()
                .flatten()
                .any(|t| now < t)
        {
            return answer;
        }
        self.observed = Some(mouse);
        self.dirty = false;
        self.next = Some(now + Duration::from_millis(1050));
        let patch = region(i, group, duo, large);
        let cancelled = Arc::new(AtomicBool::new(false));
        let token = cancelled.clone();
        let worker = Builder::new()
            .name("PawCursor.contrast".to_owned())
            .stack_size(512 * 1024)
            .spawn(move || {
                if token.load(Ordering::Acquire) || now.elapsed() > Duration::from_millis(200) {
                    return None;
                }
                let start = Instant::now();
                let map = desktop(patch, mask);
                Some((map, start.elapsed()))
            });
        match worker {
            Ok(handle) => self.pending = Some(Pending { handle, cancelled }),
            Err(_) => self.complete(now, 0., false),
        }
        answer
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn only_bounded_scores_leave_the_private_dib() {
        let mut b = Dib::new(0, WIDTH as u32, HEIGHT as u32).unwrap();
        let r = Rect {
            left: 0,
            top: 0,
            right: WIDTH as i32,
            bottom: HEIGHT as i32,
        };
        let flat = read(b.dc, r, None).unwrap();
        assert!(flat.edges.iter().all(|v| *v == 0));
        for (n, pixel) in b.pixels().iter_mut().enumerate() {
            *pixel = if n % 2 == 1 { 0xeeeeee } else { 0x111111 };
        }
        let map = read(
            b.dc,
            r,
            Some(Rect {
                left: 32,
                top: 24,
                right: 88,
                bottom: 164,
            }),
        )
        .unwrap();
        assert!(map.edges.iter().all(|v| *v >= 96 && *v <= 100));
        assert_eq!(size_of::<SpaceMap>(), 1136);
    }
    #[test]
    fn cancelled_patch_waits_for_fresh_dwell() {
        let token = Arc::new(AtomicBool::new(false));
        let mut probe = Probe {
            focus: Some(Point::default()),
            observed: Some(Point::default()),
            pending: Some(Pending {
                handle: std::thread::spawn(|| None),
                cancelled: token.clone(),
            }),
            ..Default::default()
        };
        let mut input = Input {
            pointer: Point { x: 14, y: 0 },
            dpi: 1.,
            ..Default::default()
        };
        let before = Instant::now();
        assert!(probe.update(&input, false, false, false, None).is_none());
        assert!(token.load(Ordering::Acquire) && probe.dirty);
        assert!(probe.stable.unwrap() >= before + Duration::from_millis(160));
        input.raw = 2;
        probe.update(&input, false, false, false, None);
        assert!(probe.blocked);
        input.raw = 0;
        probe.update(&input, false, false, false, None);
        assert!(probe.blocked && probe.stats().count == 0);
        probe.stop();
        assert!(probe.menu_until.is_none() && !probe.dirty);
    }
    #[test]
    fn slow_probes_back_off() {
        let now = Instant::now();
        let mut p = Probe::default();
        p.complete(now, 10., true);
        assert_eq!(p.retry.unwrap() - now, Duration::from_secs(5));
        p.complete(now, 10., true);
        assert_eq!(p.retry.unwrap() - now, Duration::from_secs(60));
        assert_eq!(p.stats.count, 2);
        assert!(!p.stats.failed);
    }
}
