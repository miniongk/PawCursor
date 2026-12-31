//! Only the short-lived clock worker loads WinHTTP. The parent trusts a
//! fresh Date header from the project hosts until the next UTC+8 midnight.
//! There is intentionally no fallback to a local calendar or stored date.
use crate::{
    rewards::{valid_date, Day},
    storage::{token, wide},
};
use std::{
    ffi::c_void,
    io::{Read, Write},
    os::windows::process::CommandExt,
    process::{Child, Command, Stdio},
    ptr::{null, null_mut},
};
const DAY: u64 = 86_400_000;
const RETRIES: [u64; 5] = [10_000, 30_000, 60_000, 120_000, 300_000];
const LIMIT: u64 = 4_000;
const HEADER_NOT_FOUND: i32 = 12150;

#[link(name = "kernel32")]
extern "system" {
    fn GetTickCount64() -> u64;
    fn GetLocaleInfoEx(name: *const u16, kind: u32, output: *mut u16, n: i32) -> i32;
    fn LoadLibraryExW(name: *const u16, file: isize, flags: u32) -> isize;
    fn GetProcAddress(module: isize, name: *const u8) -> *mut c_void;
    fn FreeLibrary(module: isize) -> i32;
}
pub fn tick() -> u64 {
    unsafe { GetTickCount64() }
}

fn next_day(d: u32) -> u32 {
    if valid_date(d + 1) {
        d + 1
    } else if d / 100 % 100 < 12 {
        d / 100 * 100 + 101
    } else {
        (d / 10000 + 1) * 10000 + 101
    }
}
fn parse(status: u32, header: &str, age: &str, rtt: u64) -> Option<Day> {
    if status != 200
        || !matches!(age, "" | "0")
        || rtt > LIMIT
        || !header.is_ascii()
        || header.len() != 29
    {
        return None;
    }
    let names = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    let months = [
        "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
    ];
    if &header[3..5] != ", "
        || &header[7..8] != " "
        || &header[11..12] != " "
        || &header[16..17] != " "
        || &header[19..20] != ":"
        || &header[22..23] != ":"
        || &header[25..] != " GMT"
    {
        return None;
    }
    let number = |s: &str| {
        s.bytes()
            .all(|b| b.is_ascii_digit())
            .then(|| s.parse::<u32>().ok())
            .flatten()
    };
    let y = number(&header[12..16])?;
    let m = months.iter().position(|&name| name == &header[8..11])? as u32 + 1;
    let d = number(&header[5..7])?;
    let h = number(&header[17..19])?;
    let min = number(&header[20..22])?;
    let s = number(&header[23..25])?;
    let ymd = y * 10000 + m * 100 + d;
    if !(2026..9999).contains(&y) || !valid_date(ymd) || h >= 24 || min >= 60 || s >= 60 {
        return None;
    }
    let a = y - u32::from(m < 3);
    let dow =
        (a + a / 4 - a / 100 + a / 400 + [0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4][m as usize - 1] + d)
            % 7;
    if names[dow as usize] != &header[..3] {
        return None;
    }
    let ms = (((h + 8) * 60 + min) * 60 + s) as u64 * 1000;
    Some(Day {
        ymd: if ms >= DAY { next_day(ymd) } else { ymd },
        ms: ms % DAY,
    })
}

type Handle = isize;
type Close = unsafe extern "system" fn(Handle) -> i32;
type Query =
    unsafe extern "system" fn(Handle, u32, *const u16, *mut c_void, *mut u32, *mut u32) -> i32;
struct Request(Handle, Close);
impl Drop for Request {
    fn drop(&mut self) {
        unsafe {
            (self.1)(self.0);
        }
    }
}
struct Http(isize);
impl Drop for Http {
    fn drop(&mut self) {
        unsafe {
            FreeLibrary(self.0);
        }
    }
}
unsafe fn header(f: Query, r: Handle, key: &str) -> Option<String> {
    let mut index = 0;
    let key = wide(key);
    let mut buffer = [0u16; 128];
    let mut bytes = 256;
    if f(
        r,
        65535,
        key.as_ptr(),
        buffer.as_mut_ptr().cast(),
        &mut bytes,
        &mut index,
    ) == 0
    {
        return (std::io::Error::last_os_error().raw_os_error() == Some(HEADER_NOT_FOUND))
            .then(String::new);
    }
    if bytes % 2 != 0 || bytes > 256 {
        return None;
    }
    let value = String::from_utf16(&buffer[..bytes as usize / 2]).ok()?;
    bytes = 256;
    if f(
        r,
        65535,
        key.as_ptr(),
        buffer.as_mut_ptr().cast(),
        &mut bytes,
        &mut index,
    ) != 0
        || std::io::Error::last_os_error().raw_os_error() != Some(HEADER_NOT_FOUND)
    {
        return None;
    }
    Some(value)
}

unsafe fn fetch(gitee: bool) -> Option<(Day, u64)> {
    let lib = LoadLibraryExW(wide("winhttp.dll").as_ptr(), 0, 0x800);
    if lib == 0 {
        return None;
    }
    let _guard = Http(lib);
    macro_rules! proc {
        ($name:literal,$ty:ty) => {{
            let p = GetProcAddress(lib, concat!("WinHttp", $name, "\0").as_ptr());
            if p.is_null() {
                return None;
            }
            std::mem::transmute::<*mut c_void, $ty>(p)
        }};
    }
    let close = proc!("CloseHandle", Close);
    let open = proc!(
        "Open",
        unsafe extern "system" fn(*const u16, u32, *const u16, *const u16, u32) -> Handle
    );
    let timeouts = proc!(
        "SetTimeouts",
        unsafe extern "system" fn(Handle, i32, i32, i32, i32) -> i32
    );
    let connect = proc!(
        "Connect",
        unsafe extern "system" fn(Handle, *const u16, u16, u32) -> Handle
    );
    let begin = proc!(
        "OpenRequest",
        unsafe extern "system" fn(
            Handle,
            *const u16,
            *const u16,
            *const u16,
            *const u16,
            *const *const u16,
            u32,
        ) -> Handle
    );
    let option = proc!(
        "SetOption",
        unsafe extern "system" fn(Handle, u32, *const u32, u32) -> i32
    );
    let send = proc!(
        "SendRequest",
        unsafe extern "system" fn(Handle, *const u16, u32, *const c_void, u32, u32, usize) -> i32
    );
    let receive = proc!(
        "ReceiveResponse",
        unsafe extern "system" fn(Handle, *const c_void) -> i32
    );
    let query = proc!("QueryHeaders", Query);
    let guard = |h: Handle| (h != 0).then(|| Request(h, close));
    let session = guard(open(
        wide("PawCursor/Studio").as_ptr(),
        4,
        null(),
        null(),
        0,
    ))?;
    if timeouts(session.0, 4000, 4000, 4000, 4000) == 0 {
        return None;
    }
    let domain = if gitee { "gitee.com" } else { "github.com" };
    let conn = guard(connect(session.0, wide(domain).as_ptr(), 443, 0))?;
    let url = wide(format!("/miniongk/PawCursor?clock={}", token().ok()?));
    let req = guard(begin(
        conn.0,
        wide("HEAD").as_ptr(),
        url.as_ptr(),
        null(),
        null(),
        null(),
        0x00800100,
    ))?;
    // Disable cookies, redirects and automatic authentication.
    if option(req.0, 63, &7, 4) == 0 {
        return None;
    }
    let request = wide("Cache-Control: no-cache, no-store\r\n");
    let start = tick();
    if send(
        req.0,
        request.as_ptr(),
        (request.len() - 1) as u32,
        null(),
        0,
        0,
        0,
    ) == 0
        || receive(req.0, null()) == 0
    {
        return None;
    }
    let mut status = 0u32;
    let mut bytes = 4;
    if query(
        req.0,
        0x2000_0013,
        null(),
        (&mut status as *mut u32).cast(),
        &mut bytes,
        null_mut(),
    ) == 0
    {
        return None;
    }
    let date = header(query, req.0, "Date")?;
    let age = header(query, req.0, "Age")?;
    let now = tick();
    Some((parse(status, &date, &age, now.checked_sub(start)?)?, now))
}

pub fn worker() -> bool {
    let mut region = [0u16; 8];
    let cn = unsafe { GetLocaleInfoEx(null(), 0x5A, region.as_mut_ptr(), 8) } == 3
        && region[..2] == [67, 78];
    let Some((day, t)) = (unsafe { fetch(cn).or_else(|| fetch(!cn)) }) else {
        return false;
    };
    let mut out = std::io::stdout().lock();
    writeln!(out, "{} {} {}", day.ymd, day.ms, t).is_ok()
}
fn result(child: &mut Child, started: u64, now: u64) -> Option<(Day, u64)> {
    let mut text = String::new();
    child
        .stdout
        .take()?
        .take(64)
        .read_to_string(&mut text)
        .ok()?;
    let mut p = text.split_whitespace();
    let ymd = p.next()?.parse().ok()?;
    let ms = p.next()?.parse().ok()?;
    let at = p.next()?.parse().ok()?;
    if p.next().is_some()
        || !valid_date(ymd)
        || ymd < 20260101
        || ms >= DAY
        || !(started..=now).contains(&at)
    {
        return None;
    }
    Some((Day { ymd, ms }, at))
}

#[derive(Default)]
pub struct Clock {
    sample: Option<(Day, u64)>,
    retry: u64,
    failures: usize,
    worker: Option<(Child, u64)>,
}
impl Clock {
    pub fn at(&self, now: u64) -> Option<Day> {
        let (day, start) = self.sample?;
        let ms = day.ms.checked_add(now.checked_sub(start)?)?;
        (ms < DAY).then_some(Day { ms, ..day })
    }
    fn accept(&mut self, sample: Option<(Day, u64)>, t: u64) {
        self.sample = sample;
        if sample.is_some() {
            self.retry = 0;
            self.failures = 0;
        } else {
            self.retry = t + RETRIES[self.failures.min(RETRIES.len() - 1)];
            self.failures = (self.failures + 1).min(RETRIES.len());
        }
    }
    pub fn retry_now(&mut self) {
        self.retry = 0;
    }
    pub fn pending(&self) -> bool {
        self.worker.is_some()
    }
    pub fn poll(&mut self, now: u64, can_connect: bool) -> Option<Day> {
        if let Some((mut child, start)) = self.worker.take() {
            let sample = match child.try_wait() {
                Ok(Some(s)) if s.success() => result(&mut child, start, now),
                Ok(None) if now.saturating_sub(start) <= 9500 => {
                    self.worker = Some((child, start));
                    return None;
                }
                _ => {
                    let _ = child.kill();
                    let _ = child.wait();
                    None
                }
            };
            self.accept(sample, now);
        }
        let verified = self.at(now);
        if verified.is_none() && can_connect && now >= self.retry {
            let child = std::env::current_exe().and_then(|exe| {
                Command::new(exe)
                    .arg("--day-clock")
                    .stdin(Stdio::null())
                    .stdout(Stdio::piped())
                    .stderr(Stdio::null())
                    .creation_flags(0x0800_0000)
                    .spawn()
            });
            if let Ok(c) = child {
                self.worker = Some((c, now));
            } else {
                self.accept(None, now);
            }
        }
        verified
    }
}
impl Drop for Clock {
    fn drop(&mut self) {
        if let Some((mut child, _)) = self.worker.take() {
            let _ = child.kill();
            let _ = child.wait();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn clock_date_strict_and_regional() {
        let end = parse(200, "Thu, 31 Dec 2026 15:59:59 GMT", "0", 4000).unwrap();
        assert_eq!(
            end,
            Day {
                ymd: 20261231,
                ms: DAY - 1000
            }
        );
        assert_eq!(
            parse(200, "Thu, 31 Dec 2026 16:00:00 GMT", "", 50),
            Some(Day {
                ymd: 20270101,
                ms: 0
            })
        );
        assert_eq!(
            parse(200, "Tue, 29 Feb 2028 17:15:33 GMT", "", 24)
                .unwrap()
                .ymd,
            20280301
        );
        for (status, text, age, t) in [
            (301, "Thu, 31 Dec 2026 16:00:00 GMT", "", 1),
            (200, "Thu, 31 Dec 2026 16:00:00 GMT", "1", 1),
            (200, "Thu, 31 Dec 2026 16:00:00 GMT", "", 4001),
            (200, "Thu, 31 Dec 2026 16:00:00 GMT,123", "", 4),
            (200, "Thu, 30 Feb 2028 16:00:00 GMT", "", 4),
            (200, "Wed, 31 Dec 2026 16:00:00 GMT", "", 4),
        ] {
            assert!(parse(status, text, age, t).is_none());
        }
    }
    #[test]
    fn no_credit_after_midnight_or_rollback() {
        let mut c = Clock::default();
        c.accept(
            Some((
                Day {
                    ymd: 20261231,
                    ms: DAY - 1000,
                },
                500,
            )),
            500,
        );
        assert_eq!(c.at(1499).unwrap().ymd, 20261231);
        assert!(c.at(499).is_none() && c.at(1500).is_none() && c.at(60_000_000).is_none());
        c.accept(None, 1500);
        assert_eq!(c.retry, 11500);
        assert!(c.poll(12000, false).is_none() && !c.pending());
    }
}
