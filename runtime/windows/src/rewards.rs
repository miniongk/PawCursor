//! Background rewards and rotation share the existing Studio file formats.
//! The two processes never run a ledger concurrently. The host checkpoints
//! and hands off the profile, then discards its snapshot on return.
use crate::storage::{self, atomic, decode, encode, hmac, invalid, read_text, Result};
use std::{
    fs::File,
    io::{BufRead, BufReader, ErrorKind, Read},
    path::{Path, PathBuf},
};

pub const MIN: u64 = 60_000;
pub const IDLE: u64 = 10 * MIN;
const GAP: u64 = 15_000;
const STEPS: [u64; 4] = [0, 20 * MIN, 60 * MIN, 120 * MIN];
const OLD: [u64; 4] = [0, 60 * MIN, 180 * MIN, 360 * MIN];
const JOURNAL: &str = "companion-packs.v1";
const RECEIPT: &str = "companion-packs.receipt";
const NOTICE: &str = "companion-offer.v1";
const ROTATION: &str = "rotation.v1";
const ZERO_DAY: u32 = 10101;

#[derive(Copy, Clone, Debug, Eq, PartialEq)]
pub struct Day {
    pub ymd: u32,
    pub ms: u64,
}

pub fn valid_date(ymd: u32) -> bool {
    let (y, m, d) = (ymd / 10_000, ymd / 100 % 100, ymd % 100);
    let leap = y % 4 == 0 && (y % 100 != 0 || y % 400 == 0);
    y > 0
        && y <= 9999
        && d > 0
        && d <= match m {
            1 | 3 | 5 | 7 | 8 | 10 | 12 => 31,
            4 | 6 | 9 | 11 => 30,
            2 => 28 + leap as u32,
            _ => 0,
        }
}
fn date(s: &str) -> Option<u32> {
    if s.len() != 8 || !s.as_bytes().iter().all(u8::is_ascii_digit) {
        return None;
    }
    let ymd = s.parse().ok()?;
    valid_date(ymd).then_some(ymd)
}

#[derive(Clone, Copy, Debug)]
struct Row {
    day: u32,
    ms: u64,
    earned: usize,
    issued: u32,
    prompts: bool,
    old: bool,
}
impl Row {
    fn first(total: u32) -> Self {
        Self {
            day: 0,
            ms: 0,
            earned: 0,
            issued: total,
            prompts: true,
            old: false,
        }
    }
    fn parse(s: &str) -> Option<Self> {
        let mut p = s.split('|');
        let old = match p.next()? {
            "PCD1" => true,
            "PCD2" => false,
            _ => return None,
        };
        let day = date(p.next()?)?;
        let ms = p.next()?.parse().ok()?;
        let earned = p.next()?.parse::<usize>().ok()?;
        let issued = p.next()?.parse::<u32>().ok()?;
        let prompts = match p.next()? {
            "0" => false,
            "1" => true,
            _ => return None,
        };
        let steps = if old { OLD } else { STEPS };
        if p.next().is_some()
            || !(1..=4).contains(&earned)
            || issued < earned as u32
            || issued > i32::MAX as u32 - 4
            || ms < steps[earned - 1]
            || ms > steps[3]
            || (earned < 4 && ms >= steps[earned])
        {
            return None;
        }
        Some(Self {
            day,
            ms,
            earned,
            issued,
            prompts,
            old,
        })
    }
    fn text(&self) -> String {
        format!(
            "PCD{}|{:08}|{}|{}|{}|{}",
            if self.old { 1 } else { 2 },
            self.day,
            self.ms,
            self.earned,
            self.issued,
            self.prompts as u8
        )
    }
}
fn legacy(dir: &Path) -> Result<u32> {
    for f in ["album.v2", "album.v2.bak", "album.v1", "album.v1.bak"] {
        let file = match File::open(dir.join(f)) {
            Ok(f) => f,
            Err(e) if e.kind() == ErrorKind::NotFound => continue,
            Err(e) => return Err(e),
        };
        let mut header = String::new();
        BufReader::new(file.take(4096)).read_line(&mut header)?;
        let mut p = header.trim_start_matches('\u{feff}').trim_end().split('|');
        if matches!(p.next(), Some("PC01" | "PC02")) {
            if let Some(n) = p
                .nth(2)
                .and_then(|n| n.parse::<u32>().ok())
                .filter(|n| *n <= i32::MAX as u32 && n % 5 == 0)
            {
                return Ok(n / 5);
            }
        }
    }
    Ok(0)
}
fn small(path: PathBuf) -> Result<Option<String>> {
    let data = read_text(&path, 1024)?;
    if data.as_ref().is_some_and(|s| s.trim().is_empty()) {
        return Err(invalid("Empty pack progress"));
    }
    Ok(data)
}

#[derive(Default)]
struct Journal {
    key: Option<[u8; 32]>,
    repair: bool,
}
impl Journal {
    fn verify(key: &[u8; 32], line: &str) -> Result<Row> {
        let (text, mac) = line
            .rsplit_once('|')
            .ok_or_else(|| invalid("Missing pack tag"))?;
        let expected = hmac(key, text)?;
        let actual = decode(mac)?;
        let different = expected
            .iter()
            .zip(&actual)
            .fold(0u8, |a, (&x, &y)| a | (x ^ y));
        if different != 0 || !text.starts_with("PCD2|") {
            return Err(invalid("Invalid pack tag"));
        }
        Row::parse(text).ok_or_else(|| invalid("Invalid pack progress"))
    }
    fn read(dir: &Path) -> Result<(Self, Row)> {
        let aux = small(dir.join(RECEIPT))?;
        let plain = small(dir.join(JOURNAL))?;
        let mut this = Self::default();
        let mut saved = None;
        if let Some(aux) = aux {
            let mut p = aux.trim().splitn(3, '|');
            if p.next() != Some("PCR1") {
                return Err(invalid("Invalid pack receipt"));
            }
            let key = decode(p.next().unwrap_or(""))?;
            this.key = Some(key);
            if let Some(text) = p.next().filter(|s| !s.is_empty()) {
                saved = Some(Self::verify(&key, text)?);
            }
        }
        let row = match plain {
            None => match saved {
                Some(r) => r,
                None => Row::first(legacy(dir)?),
            },
            Some(raw) if raw.trim().starts_with("PCD1|") => {
                if raw.trim().split('|').count() != 6 {
                    return Err(invalid("Malformed legacy data"));
                }
                saved
                    .or_else(|| Row::parse(raw.trim()))
                    .ok_or_else(|| invalid("Invalid legacy progress"))?
            }
            Some(raw) => {
                let key = this.key.ok_or_else(|| invalid("Missing pack receipt"))?;
                let main = Self::verify(&key, raw.trim())?;
                let previous = saved.map_or(0, |r| r.issued);
                this.repair = main.issued > previous;
                saved.filter(|r| main.issued < r.issued).unwrap_or(main)
            }
        };
        this.repair |= saved.is_none();
        Ok((this, row))
    }
    fn write(&mut self, dir: &Path, row: Row, grant: bool) -> Result<()> {
        if row.issued > i32::MAX as u32 - 4 {
            return Err(invalid("Too many packs"));
        }
        let mut text = row.text();
        if row.old {
            return atomic(&dir.join(JOURNAL), &text);
        }
        let key = match self.key {
            Some(k) => k,
            None => {
                let key = storage::random::<32>()?;
                atomic(&dir.join(RECEIPT), &format!("PCR1|{}|", encode(&key)?))?;
                self.key = Some(key);
                self.repair = true;
                key
            }
        };
        let mac = encode(&hmac(&key, &text)?)?;
        text.push('|');
        text.push_str(&mac);
        // Nothing fallible after the primary commit may retry a credit.
        let backup = if grant || self.repair {
            Some(format!("PCR1|{}|{text}", encode(&key)?))
        } else {
            None
        };
        atomic(&dir.join(JOURNAL), &text)?;
        if let Some(data) = backup {
            self.repair = atomic(&dir.join(RECEIPT), &data).is_err();
        }
        Ok(())
    }
}

#[derive(Default)]
struct Rotation {
    mode: u64,
    stars: bool,
    seen: u32,
    ms: u64,
    dirty: bool,
    running: bool,
    due: bool,
    saved: u64,
}
impl Rotation {
    fn parse(text: &str) -> Option<Self> {
        let mut p = text.trim().split('|');
        if p.next() != Some("PCR1") {
            return None;
        }
        let mode = p.next()?.parse().ok()?;
        if !matches!(mode, 0 | 1 | 2 | 4) {
            return None;
        }
        let stars = match p.next()? {
            "0" => false,
            "1" => true,
            _ => return None,
        };
        let seen = date(p.next()?)?;
        let ms = p.next()?.parse().ok()?;
        if p.next().is_some() || ms > if mode <= 1 { 0 } else { mode * 60 * MIN } {
            return None;
        }
        Some(Self {
            mode,
            stars,
            seen,
            ms,
            ..Default::default()
        })
    }
    fn load(dir: &Path) -> Self {
        read_text(&dir.join(ROTATION), 256)
            .ok()
            .flatten()
            .and_then(|s| Self::parse(&s))
            .unwrap_or_default()
    }
    fn flush(&mut self, dir: &Path, t: u64) {
        if !self.dirty {
            return;
        }
        self.saved = t;
        let text = format!(
            "PCR1|{}|{}|{:08}|{}",
            self.mode, self.stars as u8, self.seen, self.ms
        );
        if atomic(&dir.join(ROTATION), &text).is_ok() {
            self.dirty = false;
        }
    }
    fn observe(
        &mut self,
        dir: &Path,
        day: Option<u32>,
        tick: u64,
        delta: u64,
        can: bool,
        resting: bool,
    ) {
        if self.mode == 0 {
            return;
        }
        let was = self.running;
        self.running = can;
        let period = self.mode * 60 * MIN;
        if self.mode == 1 {
            if can && self.seen == ZERO_DAY {
                if let Some(date) = day {
                    self.seen = date;
                    self.dirty = true;
                    self.flush(dir, tick);
                }
            }
            self.due =
                can && resting && self.seen != ZERO_DAY && day.is_some_and(|d| d > self.seen);
        } else {
            if was && can && delta > 0 && self.ms < period {
                self.ms = period.min(self.ms + delta);
                self.dirty = true;
            }
            self.due = can && resting && self.ms >= period;
        }
        if self.dirty && (tick.saturating_sub(self.saved) >= 5 * MIN || (!can && was)) {
            self.flush(dir, tick);
        }
    }
}

pub struct Rewards {
    dir: PathBuf,
    journal: Journal,
    row: Row,
    rotation: Rotation,
    seen: Option<u32>,
    presented: u32,
    last: Option<u64>,
    saved: u64,
    retry: u64,
    loaded: bool,
    fault: bool,
    dirty: bool,
    running: bool,
    confirmed: bool,
}
impl Rewards {
    pub fn load(dir: &Path) -> Self {
        let read = Journal::read(dir);
        let loaded = read.is_ok();
        let (journal, row) = read.unwrap_or_else(|_| (Journal::default(), Row::first(0)));
        Self {
            dir: dir.into(),
            journal,
            row,
            rotation: Rotation::load(dir),
            seen: None,
            presented: 0,
            last: None,
            saved: 0,
            retry: 0,
            loaded,
            fault: !loaded,
            dirty: false,
            running: false,
            confirmed: false,
        }
    }
    /// Reload all persistent state. An old, locked notice file must not
    /// turn a successful landing into a repeating pop-up. Only remember
    /// the issued count at launch. Later rewards still get their own turn.
    pub fn after_ui(&mut self, delivered: bool) {
        let mut next = Self::load(&self.dir);
        next.presented = if delivered {
            self.presented.max(self.row.issued)
        } else {
            self.presented
        };
        if next.loaded {
            next.presented = next.presented.min(next.row.issued);
        }
        *self = next;
    }
    fn commit(&mut self, next: Row, t: u64) -> bool {
        let grant =
            next.issued != self.row.issued || self.row.old || next.prompts != self.row.prompts;
        if self.journal.write(&self.dir, next, grant).is_err() {
            self.fault = true;
            self.retry = t + 5000;
            return false;
        }
        self.fault = false;
        self.dirty = false;
        self.saved = t;
        self.row = next;
        true
    }
    fn flush(&mut self, t: u64) {
        if self.dirty && self.loaded && self.row.earned > 0 {
            self.commit(self.row, t);
        }
    }
    /// A handoff or suspension breaks the active interval. Time spent away
    /// from the desktop cannot be redeemed on resume.
    pub fn stop(&mut self) {
        let t = self.last.take().unwrap_or(0);
        self.running = false;
        self.rotation.running = false;
        self.rotation.due = false;
        self.rotation.flush(&self.dir, t);
        self.flush(t);
        self.confirmed = false;
    }
    fn credit(
        &mut self,
        day: Option<Day>,
        t: u64,
        delta: u64,
        idle: Option<u64>,
        enabled: bool,
        greet: bool,
    ) -> u32 {
        if self.fault && t < self.retry {
            self.running = false;
            return 0;
        }
        if !self.loaded {
            match Journal::read(&self.dir) {
                Ok((journal, row)) => {
                    self.journal = journal;
                    self.row = row;
                    self.loaded = true;
                    self.fault = false;
                }
                Err(_) => {
                    self.retry = t + 5000;
                    self.running = false;
                    return 0;
                }
            }
        }
        let Some(day) = day else {
            self.running = false;
            self.flush(t);
            return 0;
        };
        let can = enabled && idle.is_some_and(|i| i < IDLE);
        if day.ymd != self.row.day {
            self.running = false;
            if day.ymd < self.row.day
                || !enabled
                || (!greet && (!can || idle.unwrap_or(u64::MAX) > day.ms))
            {
                return 0;
            }
            let row = Row {
                day: day.ymd,
                earned: 1,
                issued: self.row.issued + 1,
                prompts: self.row.prompts,
                ms: 0,
                old: false,
            };
            if self.commit(row, t) {
                self.running = can;
                return 1;
            }
            return 0;
        }
        let was = self.running;
        self.running = can;
        if self.row.old {
            let mut next = self.row;
            next.ms = next.ms.min(STEPS[3]);
            while next.earned < 4 && next.ms >= STEPS[next.earned] {
                next.earned += 1;
            }
            let owed = (next.earned - self.row.earned) as u32;
            next.issued += owed;
            next.old = false;
            if self.commit(next, t) {
                return owed;
            }
            self.running = false;
            return 0;
        }
        if self.row.earned >= 4 {
            if self.fault {
                self.commit(self.row, t);
            }
            return 0;
        }
        let add = if was && enabled {
            idle.map_or(0, |i| delta.saturating_sub(i.saturating_sub(IDLE)))
        } else {
            0
        };
        let ms = STEPS[3].min(self.row.ms + add);
        let goal = STEPS[self.row.earned];
        if ms >= goal {
            let next = Row {
                earned: self.row.earned + 1,
                issued: self.row.issued + 1,
                ms,
                ..self.row
            };
            if self.commit(next, t) {
                return 1;
            }
            self.row.ms = goal - 1;
            self.dirty = true;
        } else {
            self.dirty |= ms != self.row.ms;
            self.row.ms = ms;
            if self.fault || (self.dirty && (!can || t.saturating_sub(self.saved) >= 30_000)) {
                self.commit(self.row, t);
            }
        }
        0
    }
    pub fn pulse(
        &mut self,
        day: Option<Day>,
        tick: u64,
        idle: Option<u64>,
        enabled: bool,
        greeting: bool,
    ) -> u32 {
        let delta = self
            .last
            .replace(tick)
            .and_then(|t| tick.checked_sub(t))
            .filter(|d| *d <= GAP)
            .unwrap_or(0);
        let added = self.credit(day, tick, delta, idle, enabled, greeting);
        self.confirmed = self.loaded
            && !self.fault
            && self.row.earned > 0
            && day.is_some_and(|d| d.ymd == self.row.day);
        if added > 0 && !self.row.prompts {
            self.presented = self.row.issued;
            self.seen = Some(self.row.issued);
            let _ = atomic(&self.dir.join(NOTICE), &self.row.issued.to_string());
        }
        self.rotation.observe(
            &self.dir,
            self.confirmed.then_some(self.row.day),
            tick,
            delta,
            enabled && idle.is_some_and(|i| i < IDLE),
            idle.is_some_and(|i| i >= 500),
        );
        added
    }
    pub fn next_ms(&self) -> u64 {
        if self.running && self.confirmed && self.row.earned < 4 {
            1000 - self.row.ms % 1000
        } else {
            1000
        }
    }
    pub fn rotation_due(&mut self) -> bool {
        if !self.rotation.due {
            return false;
        }
        self.rotation
            .flush(&self.dir, self.last.unwrap_or_default());
        !self.rotation.dirty
    }
    pub fn offer(&mut self) -> bool {
        if !self.confirmed || !self.row.prompts {
            return false;
        }
        if self.seen.is_none() {
            let Ok(data) = read_text(&self.dir.join(NOTICE), 64) else {
                return false;
            };
            let Ok(spent) = legacy(&self.dir) else {
                return false;
            };
            let seen = data.and_then(|v| v.trim().parse::<u32>().ok()).unwrap_or(0);
            self.seen = Some(if self.row.issued <= spent {
                self.row.issued
            } else {
                seen.min(self.row.issued)
            });
        }
        self.row.issued > self.seen.unwrap_or(0).max(self.presented)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::storage::Temp;
    use std::{fs, os::windows::fs::OpenOptionsExt};
    const TODAY: Day = Day {
        ymd: 20261231,
        ms: 9 * 60 * MIN,
    };
    fn step(l: &mut Rewards, t: u64) -> u32 {
        l.pulse(Some(TODAY), t, Some(800), true, false)
    }
    #[test]
    fn only_a_landed_pack_is_acknowledged_when_notice_cannot_be_replaced() {
        let d = Temp::new();
        let notice = d.0.join(NOTICE);
        fs::write(&notice, "0").unwrap();
        let locked = fs::OpenOptions::new()
            .read(true)
            .share_mode(1)
            .open(&notice)
            .unwrap();
        let mut l = Rewards::load(&d.0);
        assert_eq!(step(&mut l, 0), 1);
        assert!(l.offer());
        l.stop();
        l.after_ui(false);
        assert_eq!(step(&mut l, 1000), 0);
        assert!(l.offer());
        l.stop();
        assert!(atomic(&notice, "1").is_err());
        l.after_ui(true);
        step(&mut l, 0);
        assert!(!l.offer());
        l.stop();
        l.after_ui(false);
        step(&mut l, 0);
        assert!(!l.offer());
        for t in (15_000..=20 * MIN).step_by(15_000) {
            step(&mut l, t);
        }
        assert_eq!(l.row.issued, 2);
        assert!(l.offer());
        assert_eq!(fs::read_to_string(&notice).unwrap(), "0");
        drop(locked);
    }
    #[test]
    fn four_credits_checkpoints_and_ack() {
        let d = Temp::new();
        let mut l = Rewards::load(&d.0);
        assert_eq!(step(&mut l, 0), 1);
        assert!(l.offer());
        atomic(&d.0.join(NOTICE), "1").unwrap();
        l.stop();
        l = Rewards::load(&d.0);
        assert_eq!(step(&mut l, 0), 0);
        assert!(!l.offer());
        for t in (15_000..=120 * MIN).step_by(15_000) {
            assert_eq!(step(&mut l, t), u32::from(STEPS.contains(&t)));
            if t == 60 * MIN {
                l.stop();
                l = Rewards::load(&d.0);
                assert_eq!(step(&mut l, t), 0);
            }
        }
        assert_eq!(l.row.issued, 4);
        assert_eq!(l.row.ms, STEPS[3]);
        assert!(l.offer());
        l.stop();
        let mut again = Rewards::load(&d.0);
        assert_eq!(step(&mut again, 125 * MIN), 0);
        assert_eq!(again.row.earned, 4);
        let later = Some(Day {
            ymd: 20270101,
            ms: 1000,
        });
        assert_eq!(again.pulse(later, 126 * MIN, Some(2000), true, false), 0);
        assert_eq!(
            again.pulse(later, 126 * MIN + 500, Some(450), true, false),
            1
        );
        assert_eq!(again.row.issued, 5);
        assert_eq!(step(&mut again, 127 * MIN), 0);
        assert!(!again.offer());
    }
    #[test]
    fn no_calendar_or_idle_credit() {
        let d = Temp::new();
        let mut l = Rewards::load(&d.0);
        assert_eq!(l.pulse(None, 0, Some(5), true, true), 0);
        assert!(!d.0.join(JOURNAL).exists());
        assert_eq!(step(&mut l, 100), 1);
        step(&mut l, MIN);
        l.pulse(Some(TODAY), MIN + 5000, Some(IDLE + 1500), true, false);
        assert_eq!(l.row.ms, 3500);
        step(&mut l, MIN + 6000);
        l.pulse(Some(TODAY), MIN + 7100, Some(300), false, false);
        step(&mut l, MIN + 8000);
        l.pulse(None, MIN + 8800, Some(5), true, false);
        assert_eq!(l.row.ms, 3500);
        assert!(!l.offer());
    }
    #[test]
    fn old_curve_and_albums_compatible() {
        let d = Temp::new();
        atomic(&d.0.join("album.v2"), "PC02|x|x|115|x\n").unwrap();
        let mut l = Rewards::load(&d.0);
        assert_eq!(l.row.issued, 23);
        atomic(&d.0.join(JOURNAL), "PCD1|20261231|7200000|2|25|0").unwrap();
        l = Rewards::load(&d.0);
        assert_eq!(step(&mut l, 0), 2);
        assert!(!l.offer());
        assert_eq!(l.row.issued, 27);
        assert_eq!(fs::read_to_string(d.0.join(NOTICE)).unwrap(), "27");
        let mut again = Rewards::load(&d.0);
        assert_eq!(step(&mut again, 100), 0);
        assert_eq!(again.row.issued, 27);
    }
    #[test]
    fn locked_files_never_create_an_extra_pack() {
        let d = Temp::new();
        let mut l = Rewards::load(&d.0);
        step(&mut l, 0);
        let main = d.0.join(JOURNAL);
        let receipt = d.0.join(RECEIPT);
        let first = fs::read_to_string(&main).unwrap();
        let lock = File::options()
            .read(true)
            .share_mode(0)
            .open(&main)
            .unwrap();
        l.row.ms = STEPS[1] - 1;
        assert_eq!(step(&mut l, 1000), 0);
        assert_eq!(l.row.issued, 1);
        assert!(!l.offer());
        drop(lock);
        let lock = File::options()
            .read(true)
            .share_mode(0)
            .open(&receipt)
            .unwrap();
        assert_eq!(step(&mut l, 7000), 1);
        assert_eq!(l.row.issued, 2);
        drop(lock);
        l = Rewards::load(&d.0);
        assert!(l.journal.repair);
        step(&mut l, 7000);
        step(&mut l, 8100);
        l.stop();
        assert!(!l.journal.repair);
        atomic(&main, &first).unwrap();
        l = Rewards::load(&d.0);
        assert_eq!(l.row.issued, 2);
        fs::remove_file(&main).unwrap();
        assert_eq!(Rewards::load(&d.0).row.issued, 2);
        atomic(&main, "PCD2|20261231|0|1|400|1|edited").unwrap();
        let mut bad = Rewards::load(&d.0);
        assert!(bad.fault);
        assert_eq!(step(&mut bad, 0), 0);
        assert_eq!(
            fs::read_to_string(main).unwrap(),
            "PCD2|20261231|0|1|400|1|edited"
        );
    }
    #[test]
    fn rotation_hourly_offline_and_daily_verified() {
        let d = Temp::new();
        let p = d.0.join(ROTATION);
        atomic(&p, "PCR1|2|1|00010101|7199000").unwrap();
        let mut l = Rewards::load(&d.0);
        l.pulse(None, 0, Some(700), true, false);
        l.pulse(None, 1000, Some(300), true, false);
        assert!(!l.rotation_due());
        l.pulse(None, 1400, Some(700), true, false);
        assert!(l.rotation_due());
        assert_eq!(fs::read_to_string(&p).unwrap(), "PCR1|2|1|00010101|7200000");
        atomic(&p, "PCR1|1|0|00010101|0").unwrap();
        l = Rewards::load(&d.0);
        step(&mut l, 0);
        assert!(!l.rotation_due());
        assert_eq!(fs::read_to_string(&p).unwrap(), "PCR1|1|0|20261231|0");
        l.pulse(
            Some(Day {
                ymd: 20270101,
                ms: 3000,
            }),
            1300,
            Some(700),
            true,
            false,
        );
        assert!(l.rotation_due());
    }
}
