use crate::{
    platform::{Input, Options, Point},
    storage::read_text,
};
use std::{
    os::windows::fs::MetadataExt,
    path::{Component, Path, PathBuf, Prefix},
};

const LEVELS: [i32; 5] = [0, 15, 35, 65, 100];

#[derive(Debug, Clone, PartialEq)]
pub struct Settings {
    pub lang: i32,
    pub yarn: bool,
    pub capture: bool,
    pub toy: i32,
    pub custom: Option<PathBuf>,
    pub laser: bool,
    pub react: bool,
    pub pause_key: i32,
    pub middle: bool,
    pub reduced: bool,
    pub fullscreen: bool,
    pub studio_key: bool,
    pub distance: i32,
    pub find_space: bool,
    pub outline: bool,
    pub policy: i32,
    pub keep_clear: bool,
    pub rate: Option<u32>,
    pub transparency: i32,
    pub fade_delay: i32,
    pub muted: bool,
    pub levels: [i32; 4],
}
#[link(name = "kernel32")]
extern "system" {
    fn GetUserDefaultUILanguage() -> u16;
    fn GetDriveTypeW(root: *const u16) -> u32;
}

fn plain_entry(path: &Path) -> Option<std::fs::Metadata> {
    std::fs::symlink_metadata(path)
        .ok()
        .filter(|m| m.file_attributes() & 0x400 == 0) // FILE_ATTRIBUTE_REPARSE_POINT
}

// Match Studio's NativeCursorExists. Never probe an inherited or test
// cursor on a network share. Check the path before the first metadata call.
fn cursor_root(path: &Path, sandbox: Option<&Path>) -> Option<[u16; 4]> {
    let mut parts = path.components();
    let Some(Component::Prefix(prefix)) = parts.next() else {
        return None;
    };
    let Prefix::Disk(drive) = prefix.kind() else {
        return None;
    };
    if parts.next() != Some(Component::RootDir)
        || parts.any(|part| part == Component::ParentDir)
        || sandbox.is_some_and(|root| !path.starts_with(root))
    {
        return None;
    }
    Some([drive as u16, b':' as u16, b'\\' as u16, 0])
}

fn local_cursor(path: &Path, sandbox: Option<&Path>) -> bool {
    let Some(root) = cursor_root(path, sandbox) else {
        return false;
    };
    if !matches!(unsafe { GetDriveTypeW(root.as_ptr()) }, 2 | 3 | 5 | 6) {
        return false;
    }
    // Do not follow a local junction into a share or out of the sandbox.
    let mut at = PathBuf::new();
    for part in path.components() {
        at.push(part);
        if matches!(part, Component::Normal(_)) {
            let Some(m) = plain_entry(&at) else {
                return false;
            };
            if at == path {
                return m.is_file();
            }
        }
    }
    false
}

impl Default for Settings {
    fn default() -> Self {
        let lang = match unsafe { GetUserDefaultUILanguage() } {
            0x0404 | 0x0c04 | 0x1404 => 1,
            id if id & 1023 == 4 => 0,
            id if id & 1023 == 17 => 3,
            id if id & 1023 == 18 => 4,
            _ => 2,
        };
        Self {
            lang,
            yarn: true,
            capture: true,
            toy: 0,
            custom: None,
            laser: true,
            react: true,
            pause_key: 1,
            middle: false,
            reduced: false,
            fullscreen: false,
            studio_key: true,
            distance: 0,
            find_space: false,
            outline: true,
            policy: 4,
            keep_clear: true,
            rate: None,
            transparency: 0,
            fade_delay: 0,
            muted: false,
            levels: [35; 4],
        }
    }
}
impl Settings {
    pub fn read(folder: &Path, isolated: bool) -> std::io::Result<Self> {
        let mut s = Self::default();
        let mut inherited = false;
        if let Some(text) = read_text(&folder.join("settings.txt"), 131072)? {
            s.parse(&text);
        } else if !isolated && folder.file_name().is_some_and(|n| n == "PawCursorFusion") {
            // Match Desktop.LoadOptions. The older single-pet profile never
            // grants screen sampling or consent to new background services.
            let old = folder.with_file_name("PawCursor");
            if plain_entry(&old).is_some_and(|m| m.is_dir()) {
                for name in ["settings.txt", "options-independent.txt", "options.txt"] {
                    let file = old.join(name);
                    if plain_entry(&file).is_some_and(|m| m.is_file() && m.len() <= 65536) {
                        if let Some(text) = read_text(&file, 65536)? {
                            inherited = true;
                            s.parse_fields(&text, if name == "settings.txt" { 9 } else { 4 });
                            break;
                        }
                    }
                }
            }
        }
        if let Some(path) = &s.custom {
            let available = if isolated || inherited {
                local_cursor(path, isolated.then_some(folder))
            } else {
                // Preserve explicit selections in the live profile.
                path.is_file()
            };
            if !available {
                s.custom = None;
                s.toy = 0;
            }
        }
        if let Some(text) = read_text(&folder.join("partners.txt"), 1024)? {
            if let Some(head) = text.lines().next() {
                let header: Vec<_> = head
                    .split(',')
                    .map(|f| f.trim().parse::<i32>().unwrap_or(-1))
                    .collect();
                if let [2, 0..=3, m @ 0..=1, levels @ ..] = header.as_slice() {
                    if levels.len() == 4 && levels.iter().all(|x| (0..5).contains(x)) {
                        s.muted = *m != 0;
                        for (n, k) in levels.iter().enumerate() {
                            s.levels[n] = LEVELS[*k as usize];
                        }
                    }
                }
            }
        }
        Ok(s)
    }
    pub fn options(&self, classic: bool, sandbox: bool) -> Options {
        Options {
            studio_key: self.studio_key,
            pause_key: self.pause_key,
            middle_key: self.middle,
            hide_fullscreen: self.fullscreen,
            hide_capture: self.capture,
            classic,
            tray: !sandbox,
            input: !sandbox,
            ..Default::default()
        }
    }
    pub fn volume(&self, kind: i32) -> i32 {
        if self.muted {
            0
        } else {
            self.levels.get(kind as usize).copied().unwrap_or(0)
        }
    }
    fn parse(&mut self, text: &str) {
        self.parse_fields(text, 24);
    }
    fn parse_fields(&mut self, text: &str, count: usize) {
        let mut lines = text.lines();
        let Some(line) = lines.next() else { return };
        let mut values = [i32::MIN; 24];
        let mut n = 0;
        for (i, f) in line.split(',').take(count.min(values.len())).enumerate() {
            values[i] = match f.trim().parse::<i32>() {
                Ok(v) => v,
                Err(_) if i >= 20 => i32::MIN,
                Err(_) => return,
            };
            n += 1;
        }
        let v = &values;
        if n < 4 || v[0] < 0 || !(0..=2).contains(&v[1]) || !LEVELS.contains(&v[2]) {
            return;
        }
        self.levels[0] = v[2];
        self.yarn = v[3] != 0;
        if (0..=4).contains(&v[4]) {
            self.lang = v[4];
        }
        if n >= 6 {
            self.capture = v[5] != 0;
        }
        if (0..=6).contains(&v[6]) {
            self.toy = v[6];
        }
        if self.toy == 6 {
            self.custom = lines
                .next()
                .map(|s| PathBuf::from(s.trim()))
                .filter(|p| p.is_absolute());
            if self.custom.is_none() {
                self.toy = 0;
            }
        }
        if n >= 8 {
            self.laser = v[7] != 0;
        }
        if n >= 9 {
            self.react = v[8] != 0;
        }
        if n < 14 {
            return;
        }
        if (0..=2).contains(&v[9]) {
            self.pause_key = v[9];
        }
        self.middle = v[10] != 0;
        self.reduced = v[11] != 0;
        self.fullscreen = n >= 15 && v[12] != 0;
        self.studio_key = v[13] != 0;
        if n < 17 || v[14] != 2 {
            return;
        }
        if (0..=2).contains(&v[15]) {
            self.distance = v[15];
        }
        // Contrast sampling is opt-in and belongs only to this profile.
        self.find_space = v[16] == 1;
        self.outline = n < 18 || v[17] != 0;
        if n < 19 {
            return;
        }
        self.policy = if (0..=15).contains(&v[18]) && v[18] & 6 != 6 {
            v[18]
        } else {
            0
        };
        if n == 19 && self.policy & 6 == 0 {
            self.policy |= 4;
        }
        if n >= 20 {
            self.keep_clear = v[19] != 0;
        }
        let hz = if n > 21 { v[21] } else { 160 };
        if v[20] == 1 && (1..=200).contains(&hz) {
            self.rate = Some(hz as u32);
        }
        let transparency = if n >= 23 {
            v[22]
        } else if n == 21 && v[20] > 1 {
            v[20]
        } else {
            0
        };
        if (0..=90).contains(&transparency) {
            self.transparency = transparency;
        }
        if matches!(v[23], 0 | 1 | 3 | 5 | 10) {
            self.fade_delay = v[23];
        }
    }
}

#[derive(Default)]
pub struct Fade {
    last: Option<Point>,
    until: f64,
    amount: f64,
}
impl Fade {
    pub fn step(&mut self, settings: &Settings, input: &Input, time: f64, dt: f64) {
        if settings.transparency == 0 || settings.fade_delay == 0 {
            return;
        }
        let active = !input.no_pointer
            && (self.last.is_some_and(|p| p != input.pointer)
                || input.scroll != 0
                || input.press != 0
                || input.raw != 0
                || input.left_held
                || input.dragging);
        self.last = (!input.no_pointer).then_some(input.pointer);
        if active {
            self.until = time + settings.fade_delay as f64;
        }
        let fading = time < self.until;
        self.amount = if settings.reduced {
            if fading {
                1.
            } else {
                0.
            }
        } else if fading {
            (self.amount + dt / 0.12).min(1.)
        } else {
            (self.amount - dt / 0.28).max(0.)
        };
    }
    pub fn apply(&self, s: &Settings, alpha: u8) -> u8 {
        let factor = if s.fade_delay == 0 { 1.0 } else { self.amount };
        (alpha as f64 * (1. - s.transparency as f64 * factor / 100.)).round_ties_even() as u8
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn profile_versions() {
        let line = "0,1,35,1,2,1,0,1,1,1,0,0,1,1,2,2,1,0,3,0";
        let mut s = Settings::default();
        s.parse(&format!("{line},1,144,40,3"));
        assert_eq!(s.rate, Some(144));
        assert!(s.find_space && !s.outline && s.fullscreen && !s.keep_clear);
        assert_eq!(
            (s.transparency, s.fade_delay, s.policy, s.distance),
            (40, 3, 3, 2)
        );
        let mut s = Settings::default();
        s.parse(&format!("{line},35"));
        assert_eq!((s.rate, s.transparency), (None, 35));
        let mut s = Settings::default();
        s.parse(&format!("{line},1"));
        assert_eq!(s.rate, Some(160));
        let mut s = Settings::default();
        s.parse("0,1,35,1,0,0,6,0,0,2,1,1,1,0\nmissing");
        assert!(s.reduced && s.middle && !s.studio_key && !s.find_space && !s.fullscreen);
        assert_eq!(s.toy, 0);
    }
    #[test]
    fn isolated_and_legacy_preferences_are_separate() {
        let temp = crate::storage::Temp::new();
        let d = temp.0.join("PawCursorFusion");
        let old = temp.0.join("PawCursor");
        std::fs::create_dir(&d).unwrap();
        std::fs::create_dir(&old).unwrap();
        let text = "0,1,15,0,3,0,1,0,0,2,1,1,1,0,2,2,1,0,2,0";
        std::fs::write(old.join("options.txt"), text).unwrap();
        let s = Settings::read(&d, false).unwrap();
        assert!(s.capture && !s.yarn && s.levels[0] == 15 && s.toy == 0);
        std::fs::write(old.join("settings.txt"), text).unwrap();
        assert_eq!(Settings::read(&d, true).unwrap(), Settings::default());
        let s = Settings::read(&d, false).unwrap();
        assert!(
            !s.capture
                && !s.yarn
                && s.lang == 3
                && s.toy == 1
                && !s.middle
                && !s.reduced
                && !s.find_space
        );
        assert!(!d.join("settings.txt").exists());
        std::fs::write(d.join("settings.txt"), text).unwrap();
        assert!(Settings::read(&d, false).unwrap().find_space);
    }
    #[test]
    fn inherited_cursor_checks_are_lexical_before_drive_access() {
        for input in [
            r"\\example.invalid\share\pet.cur",
            r"\\?\UNC\example.invalid\share\pet.cur",
            r"\\.\pipe\pet.cur",
            r"C:relative.cur",
            r"\pet.cur",
        ] {
            assert!(cursor_root(Path::new(input), None).is_none());
        }
        assert!(cursor_root(Path::new(r"D:\pets\pet.cur"), None).is_some());
    }
    #[test]
    fn custom_cursor_respects_profile_origin() {
        let temp = crate::storage::Temp::new();
        let d = temp.0.join("PawCursorFusion");
        let old = temp.0.join("PawCursor");
        std::fs::create_dir(&d).unwrap();
        std::fs::create_dir(&old).unwrap();
        let inside = d.join("local.cur");
        let outside = temp.0.join("external.cur");
        let row = |p: &Path| format!("0,1,35,1,0,1,6,0,0\n{}", p.display());
        std::fs::write(&outside, b"fixture").unwrap();
        std::fs::write(&inside, b"fixture").unwrap();
        std::fs::write(old.join("settings.txt"), row(&outside)).unwrap();
        assert_eq!(
            Settings::read(&d, false).unwrap().custom.as_ref(),
            Some(&outside)
        );
        std::fs::write(d.join("settings.txt"), row(&outside)).unwrap();
        assert_eq!(
            Settings::read(&d, false).unwrap().custom.as_ref(),
            Some(&outside)
        );
        for path in [&outside, &d.join(r"..\external.cur")] {
            std::fs::write(d.join("settings.txt"), row(path)).unwrap();
            let s = Settings::read(&d, true).unwrap();
            assert_eq!((s.toy, s.custom), (0, None));
        }
        std::fs::write(d.join("settings.txt"), row(&inside)).unwrap();
        let s = Settings::read(&d, true).unwrap();
        assert_eq!((s.toy, s.custom), (6, Some(inside)));
        std::fs::write(d.join("settings.txt"), row(&d.join("missing.cur"))).unwrap();
        assert_eq!(Settings::read(&d, false).unwrap().toy, 0);
    }
    #[test]
    fn fade_does_not_lose_clicks() {
        let mut fade = Fade::default();
        let s = Settings {
            transparency: 50,
            fade_delay: 1,
            ..Default::default()
        };
        let mut i = Input::default();
        fade.step(&s, &i, 0., 0.01);
        assert_eq!(fade.apply(&s, 255), 255);
        i.raw = 1;
        fade.step(&s, &i, 0.1, 0.12);
        assert_eq!(fade.apply(&s, 255), 128);
        i.raw = 0;
        fade.step(&s, &i, 1.3, 0.28);
        assert_eq!(fade.apply(&s, 255), 255);
    }
}
