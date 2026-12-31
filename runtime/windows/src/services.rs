//! Background checks use isolated, finite helpers. The Rust host never
//! reads API keys or AI content. No service is started by the test profile.
use crate::{
    bridge::{Action, Helper, Page},
    platform::{self, Desktop, Input},
    scene::Scene,
    session::idle_ms,
    storage::read_text,
};
use std::{
    path::Path,
    process::Child,
    time::{SystemTime, UNIX_EPOCH},
};
const DAY: u64 = 86_400_000;
const INTERVAL: [u64; 4] = [60_000, 300_000, 600_000, 1_800_000];
fn child_done(slot: &mut Option<Child>) -> Option<i32> {
    let child = slot.as_mut()?;
    let status = match child.try_wait() {
        Ok(None) => return None,
        Ok(Some(s)) => s.code().unwrap_or(67),
        Err(_) => 67,
    };
    *slot = None;
    Some(status)
}
fn next_check(previous: u64, now: u64, wait: u64) -> u64 {
    // Repeated menu opens must not keep restarting the initial grace period.
    // Changes to consent and a successful recent attempt still take priority.
    let due = now.saturating_add(wait);
    if wait == 45_000 && previous > 0 {
        previous.min(due)
    } else {
        due
    }
}
fn update_wait(dir: &Path) -> u64 {
    // Wall time is used for the existing updater's 24 h request budget only.
    // Reward time has a separate, network-verified clock.
    let data = match read_text(&dir.join("updates-v1.txt"), 1024) {
        Ok(None) => return 45_000,
        Ok(Some(data)) => data,
        _ => return u64::MAX,
    };
    let mut p = data.lines();
    if p.next() != Some("1") {
        return u64::MAX;
    }
    let Some(stamp) = p.nth(1).and_then(|s| s.parse::<u64>().ok()) else {
        return u64::MAX;
    };
    let now = 62_135_596_800_000
        + SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap_or_default()
            .as_millis() as u64;
    let last = stamp / 10_000;
    if last > now {
        return 45_000;
    }
    (last + DAY).saturating_sub(now).clamp(45_000, DAY)
}

// Treat an inaccessible marker as disabled. Check the disk on profile
// changes and immediately before each launch, never on the frame path.
fn blocked(dir: &Path, veto: bool) -> bool {
    veto || !std::fs::symlink_metadata(dir.join("talk-v1.off"))
        .is_err_and(|err| err.kind() == std::io::ErrorKind::NotFound)
}
#[derive(Default)]
pub struct Services {
    offline: bool,
    updater: Option<Child>,
    check_at: u64,
    offer: i32,
    click: Option<Action>,
    query: Option<Child>,
    talk: Option<Child>,
    position: Option<Page>,
    refresh: bool,
    consent: Option<(u64, SystemTime)>,
    cadence: u64,
    next_talk: u64,
    failures: i32,
    speaker: i32,
}
impl Services {
    pub fn new(dir: &Path, offline: bool, t: u64, veto: bool) -> Self {
        let mut s = Self::default();
        s.offline = offline;
        s.configure(dir, t, veto);
        s
    }
    pub fn configure(&mut self, dir: &Path, t: u64, veto: bool) {
        if self.offline {
            return;
        }
        let updated = if blocked(dir, veto) {
            None
        } else {
            std::fs::metadata(dir.join("talk-v1.dat"))
                .ok()
                .and_then(|m| Some((m.len(), m.modified().ok()?)))
        };
        if updated != self.consent {
            self.cancel();
            self.consent = updated;
            self.refresh = updated.is_some();
            self.cadence = 0;
            self.failures = 0;
        }
        if self.updater.is_none() {
            self.check_at = if std::env::var_os("PAWCURSOR_DISABLE_UPDATES").as_deref()
                == Some(std::ffi::OsStr::new("1"))
                || [
                    "PAW_DISABLE_UPDATES",
                    "PAWCURSOR_PACK_TEST_DIR",
                    "GITHUB_ACTIONS",
                ]
                .iter()
                .any(|k| std::env::var_os(k).is_some_and(|s| !s.is_empty()))
            {
                u64::MAX
            } else {
                next_check(self.check_at, t, update_wait(dir))
            };
        }
    }
    fn revoke(&mut self) {
        self.cancel();
        self.consent = None;
        self.refresh = false;
        self.cadence = 0;
        self.failures = 0;
    }
    pub fn cancel(&mut self) {
        // A canceled reply can never return after a quick pause, even if a
        // late network response arrives after the companion is visible again.
        if let Some(mut p) = self.position.take() {
            p.put([0; 11]);
        }
    }
    pub fn take_update(&mut self) -> Action {
        self.click.take().unwrap_or(Action::Studio)
    }
    fn schedule_talk(&mut self, code: i32, t: u64) {
        match code {
            40..=43 => {
                self.cadence = INTERVAL[(code - 40) as usize];
                self.next_talk = t + self.cadence;
                self.failures = 0;
            }
            45 => {
                self.failures = (self.failures + 1).min(2);
                self.next_talk = t + self.cadence.max(300_000 * self.failures as u64);
            }
            46 => self.next_talk = t + self.cadence,
            _ => self.cadence = 0,
        }
    }
    pub fn poll(&mut self, helper: &Helper, d: &mut Desktop, t: u64, lang: i32, available: bool) {
        if self.offline {
            return;
        }
        if self.consent.is_some() && helper.ai_off() {
            self.revoke();
        }
        if let Some(code) = child_done(&mut self.updater) {
            if (30..=32).contains(&code) {
                self.offer = code;
            }
        }
        if let Some(code) = child_done(&mut self.query) {
            if !self.refresh && self.consent.is_some() {
                self.schedule_talk(code, t);
            }
        }
        if let Some(code) = child_done(&mut self.talk) {
            self.position = None;
            if !self.refresh && self.consent.is_some() {
                self.schedule_talk(code, t);
            }
        }
        if !available {
            self.cancel();
            return;
        }
        if self.updater.is_none() && t >= self.check_at {
            self.updater = helper.child("auto-update").spawn().ok();
            self.check_at = t + DAY;
        }
        if self.refresh && self.query.is_none() && self.talk.is_none() {
            self.refresh = false;
            if blocked(helper.profile(), helper.ai_off()) {
                self.revoke();
            } else {
                self.query = helper.child("ai-status").spawn().ok();
            }
        }
        if self.offer != 0 {
            let i = (self.offer - 30) as usize;
            let messages = match lang {
                0 => [
                    "主程序有新版可用。点击查看更新。",
                    "有新的伙伴包。点击查看更新。",
                    "主程序和伙伴包都可以更新。点击查看。",
                ],
                1 => [
                    "主程式有新版本。點擊查看更新。",
                    "有新的夥伴包。點擊查看更新。",
                    "主程式和夥伴包皆有更新。點擊查看。",
                ],
                3 => [
                    "新しいバージョンがあります。",
                    "仲間のパックに更新があります。",
                    "アプリと仲間のパックを更新できます。",
                ],
                4 => [
                    "새 버전이 있습니다.",
                    "친구 팩 업데이트가 있습니다.",
                    "앱과 친구 팩을 업데이트할 수 있습니다.",
                ],
                _ => [
                    "A new version is available. Click to review.",
                    "Companion updates are available. Click to review.",
                    "App and companion updates are available. Click to review.",
                ],
            };
            if d.balloon("PawCursor", messages[i], false) {
                self.click = Some(if self.offer == 31 {
                    Action::PackUpdates
                } else {
                    Action::Updates
                });
            }
            self.offer = 0;
        }
    }
    #[allow(clippy::too_many_arguments)]
    pub fn follow(
        &mut self,
        helper: &Helper,
        t: u64,
        scene: &Scene,
        i: &Input,
        alpha: u8,
        original: u8,
        safe: bool,
    ) {
        if self.offline || self.cadence == 0 {
            return;
        }
        if !safe {
            self.cancel();
            return;
        }
        let ready = alpha > 0
            && original == 255
            && !i.obscured
            && !i.no_pointer
            && !i.text_pointer
            && !i.dragging
            && !i.menu
            && !i.precision
            && !i.left_held;
        let starting = self.talk.is_none();
        if starting {
            if t < self.next_talk || self.refresh || self.query.is_some() {
                return;
            }
            if !ready {
                return;
            }
            if blocked(helper.profile(), helper.ai_off()) {
                self.revoke();
                return;
            }
            self.next_talk = t + self.cadence;
            if idle_ms().is_none_or(|ms| ms > 300_000) {
                return;
            }
            self.speaker = if scene.role().duo() {
                1 - self.speaker
            } else {
                0
            };
        }
        if platform::interrupts_fullscreen(i.pointer) {
            self.cancel();
            return;
        }
        if starting {
            self.position = Page::new("Talk").ok();
        }
        let Some(page) = self.position.as_mut() else {
            return;
        };
        let head = scene.talk_anchor(self.speaker);
        let state = if ready && head.is_some() { 1 } else { 2 };
        let head = head.unwrap_or_default();
        page.put([
            state,
            head.x,
            head.y,
            i.pointer.x,
            i.pointer.y,
            i.work.left,
            i.work.top,
            i.work.width(),
            i.work.height(),
            (i.dpi * 96.).round() as i32,
            alpha as i32,
        ]);
        if starting {
            if state == 1 {
                self.talk = helper
                    .child("local-ai")
                    .arg("--speaker")
                    .arg(self.speaker.to_string())
                    .arg("--failures")
                    .arg(self.failures.to_string())
                    .spawn()
                    .ok();
            }
            if self.talk.is_none() {
                self.position = None;
            }
        }
    }
}
impl Drop for Services {
    fn drop(&mut self) {
        self.cancel();
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn revocation_survives_locked_credential_record_and_ui_restarts() {
        let d = crate::storage::Temp::new();
        let marker = d.0.join("talk-v1.off");
        std::fs::write(d.0.join("talk-v1.dat"), b"test-data").unwrap();
        let mut s = Services::new(&d.0, false, 100, false);
        assert!(s.refresh && s.consent.is_some());
        s.schedule_talk(40, 100);
        s.configure(&d.0, 200, true);
        assert!(!s.refresh && s.consent.is_none() && s.cadence == 0);
        std::fs::write(&marker, b"").unwrap();
        s.configure(&d.0, 300, false);
        assert!(s.consent.is_none());
        std::fs::remove_file(marker).unwrap();
        s.configure(&d.0, 400, false);
        assert!(s.refresh && s.consent.is_some());
        s.revoke();
        assert!(s.consent.is_none() && !s.refresh && s.position.is_none());
    }
    #[test]
    fn consent_and_backoff() {
        let mut s = Services::default();
        s.schedule_talk(40, 1000);
        assert_eq!(s.next_talk, 61000);
        s.schedule_talk(45, 2000);
        assert_eq!(s.next_talk, 302000);
        s.schedule_talk(45, 3000);
        assert_eq!(s.next_talk, 603000);
        s.schedule_talk(43, 4000);
        assert_eq!(s.next_talk, 1_804_000);
        assert_eq!(s.failures, 0);
        s.schedule_talk(44, 5000);
        assert_eq!(s.cadence, 0);
    }
    #[test]
    fn frequent_menu_opens_cannot_starve_update_checks() {
        let mut deadline = next_check(0, 1000, 45_000);
        for now in (10_000..=60_000).step_by(10_000) {
            deadline = next_check(deadline, now, 45_000);
            assert_eq!(deadline, 46_000);
        }
        assert_eq!(next_check(deadline, 61_000, u64::MAX), u64::MAX);
        assert_eq!(next_check(deadline, 61_000, DAY), 61_000 + DAY);
        assert_eq!(next_check(u64::MAX, 61_000, 45_000), 106_000);
    }
    #[test]
    fn update_budget_respects_disabled() {
        let d = crate::storage::Temp::new();
        let path = d.0.join("updates-v1.txt");
        assert_eq!(update_wait(&d.0), 45_000);
        std::fs::write(&path, "0\n0\n0\n").unwrap();
        assert_eq!(update_wait(&d.0), u64::MAX);
        std::fs::write(&path, "1\n1\n3155378975999999999\n").unwrap();
        assert_eq!(update_wait(&d.0), 45_000);
        std::fs::write(&path, "1\n1\n0\n").unwrap();
        assert_eq!(update_wait(&d.0), 45_000);
    }
}
