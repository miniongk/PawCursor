//! Shared settings and save formats. Files are always read and replaced next
//! to the originals, so both the Studio and older Windows builds can read them.
use std::{
    ffi::{c_void, OsStr},
    fs::{self, File, OpenOptions},
    io::{self, Read, Write},
    os::windows::{ffi::OsStrExt, fs::OpenOptionsExt},
    path::{Path, PathBuf},
    ptr::{null, null_mut},
};
pub type Result<T> = io::Result<T>;
pub fn invalid(s: impl Into<String>) -> io::Error {
    io::Error::new(io::ErrorKind::InvalidData, s.into())
}
pub fn wide(text: impl AsRef<OsStr>) -> Vec<u16> {
    text.as_ref().encode_wide().chain([0]).collect()
}
pub fn read_text(file: &Path, limit: usize) -> Result<Option<String>> {
    let f = match File::open(file) {
        Ok(f) => f,
        Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(None),
        Err(e) => return Err(e),
    };
    let mut data = Vec::new();
    f.take((limit + 1) as u64).read_to_end(&mut data)?;
    if data.len() > limit {
        return Err(invalid("Profile file exceeds size limit"));
    }
    if data.starts_with(&[0xff, 0xfe]) || data.starts_with(&[0xfe, 0xff]) {
        if data.len() % 2 != 0 {
            return Err(invalid("Incomplete UTF-16 data"));
        }
        let u = if data[0] == 0xff {
            u16::from_le_bytes
        } else {
            u16::from_be_bytes
        };
        return char::decode_utf16(data[2..].chunks_exact(2).map(|p| u([p[0], p[1]])))
            .collect::<std::result::Result<String, _>>()
            .map(Some)
            .map_err(|_| invalid("Invalid UTF-16"));
    }
    if data.starts_with(&[0xef, 0xbb, 0xbf]) {
        data.drain(..3);
    }
    String::from_utf8(data)
        .map(Some)
        .map_err(|_| invalid("Invalid UTF-8"))
}

pub fn random<const N: usize>() -> Result<[u8; N]> {
    let mut out = [0u8; N];
    if unsafe { BCryptGenRandom(0, out.as_mut_ptr(), N as u32, 2) } < 0 {
        return Err(io::Error::other("System random generator unavailable"));
    }
    Ok(out)
}
pub fn token() -> Result<String> {
    Ok(hex(&random::<16>()?))
}
pub fn hex(bytes: &[u8]) -> String {
    use std::fmt::Write;
    let mut text = String::with_capacity(bytes.len() * 2);
    for b in bytes {
        let _ = write!(text, "{b:02X}");
    }
    text
}
// A same-volume rename after a complete, durable write is the commit point.
// Never delete a previous record or truncate it in place.
pub fn atomic(file: &Path, contents: &str) -> Result<()> {
    let parent = file.parent().ok_or_else(|| invalid("Missing directory"))?;
    let tmp = parent.join(format!("paw-{}.tmp", token()?));
    let mut f = OpenOptions::new()
        .write(true)
        .create_new(true)
        .share_mode(0)
        .open(&tmp)?;
    let result = (|| {
        f.write_all(contents.as_bytes())?;
        f.sync_all()?;
        drop(f);
        fs::rename(&tmp, file)
    })();
    if result.is_err() {
        let _ = fs::remove_file(tmp);
    }
    result
}

#[link(name = "bcrypt")]
extern "system" {
    fn BCryptGenRandom(alg: isize, dst: *mut u8, len: u32, flags: u32) -> i32;
    fn BCryptOpenAlgorithmProvider(
        alg: *mut isize,
        name: *const u16,
        implementation: *const u16,
        flags: u32,
    ) -> i32;
    fn BCryptCloseAlgorithmProvider(alg: isize, flags: u32) -> i32;
    fn BCryptCreateHash(
        alg: isize,
        hash: *mut isize,
        obj: *mut c_void,
        count: u32,
        key: *const u8,
        key_len: u32,
        flags: u32,
    ) -> i32;
    fn BCryptHashData(hash: isize, bytes: *const u8, len: u32, flags: u32) -> i32;
    fn BCryptFinishHash(hash: isize, dst: *mut u8, len: u32, flags: u32) -> i32;
    fn BCryptDestroyHash(hash: isize) -> i32;
}
fn status(v: i32) -> Result<()> {
    if v >= 0 {
        Ok(())
    } else {
        Err(io::Error::other(format!("CNG error 0x{v:08x}")))
    }
}
struct Sha {
    alg: isize,
    handle: isize,
}
impl Sha {
    fn new(key: Option<&[u8; 32]>) -> Result<Sha> {
        let mut obj = Self { alg: 0, handle: 0 };
        let (flags, key, len) = match key {
            Some(k) => (8, k.as_ptr(), 32),
            None => (0, null(), 0),
        };
        unsafe {
            status(BCryptOpenAlgorithmProvider(
                &mut obj.alg,
                wide("SHA256").as_ptr(),
                null(),
                flags,
            ))?;
            status(BCryptCreateHash(
                obj.alg,
                &mut obj.handle,
                null_mut(),
                0,
                key,
                len,
                0,
            ))?;
        }
        Ok(obj)
    }
    fn add(&self, b: &[u8]) -> Result<()> {
        status(unsafe { BCryptHashData(self.handle, b.as_ptr(), b.len() as u32, 0) })
    }
    fn finish(self) -> Result<[u8; 32]> {
        let mut out = [0; 32];
        status(unsafe { BCryptFinishHash(self.handle, out.as_mut_ptr(), 32, 0) })?;
        Ok(out)
    }
}
impl Drop for Sha {
    fn drop(&mut self) {
        unsafe {
            if self.handle != 0 {
                BCryptDestroyHash(self.handle);
            }
            if self.alg != 0 {
                BCryptCloseAlgorithmProvider(self.alg, 0);
            }
        }
    }
}
pub fn hmac(key: &[u8; 32], record: &str) -> Result<[u8; 32]> {
    let state = Sha::new(Some(key))?;
    state.add(record.as_bytes())?;
    state.finish()
}

pub fn lock_component(root: &Path, name: &str, hash: Option<&str>) -> Result<(PathBuf, File)> {
    if !cfg!(debug_assertions) && hash.is_none() {
        return Err(invalid(
            "Build the Windows package with tools/native-win/build.ps1",
        ));
    }
    let path = root.join(name);
    if !path.is_absolute() || !fs::symlink_metadata(&path)?.is_file() {
        return Err(invalid(format!("Invalid binary {name}")));
    }
    let mut f = OpenOptions::new().read(true).share_mode(1).open(&path)?;
    if let Some(hash) = hash {
        let state = Sha::new(None)?;
        let mut buf = [0; 16384];
        loop {
            let n = f.read(&mut buf)?;
            if n == 0 {
                break;
            }
            state.add(&buf[..n])?;
        }
        if !hash.eq_ignore_ascii_case(&hex(&state.finish()?)) {
            return Err(invalid(format!("Please restore the bundled {name}")));
        }
    }
    Ok((path, f))
}

#[link(name = "crypt32")]
extern "system" {
    fn CryptBinaryToStringA(
        data: *const u8,
        size: u32,
        flags: u32,
        out: *mut u8,
        n: *mut u32,
    ) -> i32;
    fn CryptStringToBinaryA(
        data: *const u8,
        size: u32,
        flags: u32,
        out: *mut u8,
        n: *mut u32,
        skip: *mut u32,
        actual: *mut u32,
    ) -> i32;
}
pub fn encode(bytes: &[u8; 32]) -> Result<String> {
    let mut b = [0; 48];
    let mut n = b.len() as u32;
    if unsafe { CryptBinaryToStringA(bytes.as_ptr(), 32, 0x40000001, b.as_mut_ptr(), &mut n) } == 0
        || n != 44
    {
        return Err(invalid("Invalid journal tag"));
    }
    Ok(String::from_utf8_lossy(&b[..44]).into_owned())
}
pub fn decode(text: &str) -> Result<[u8; 32]> {
    let mut out = [0; 32];
    let mut n = 32;
    if text.len() != 44
        || unsafe {
            CryptStringToBinaryA(
                text.as_ptr(),
                44,
                1,
                out.as_mut_ptr(),
                &mut n,
                null_mut(),
                null_mut(),
            )
        } == 0
        || n != 32
        || encode(&out)? != text
    {
        return Err(invalid("Invalid journal key"));
    }
    Ok(out)
}

#[cfg(test)]
pub struct Temp(pub PathBuf);
#[cfg(test)]
impl Temp {
    pub fn new() -> Self {
        let path = std::env::temp_dir().join(format!("PawNative-{}", token().unwrap()));
        fs::create_dir(&path).unwrap();
        Self(path)
    }
}
#[cfg(test)]
impl Drop for Temp {
    fn drop(&mut self) {
        if self.0.starts_with(std::env::temp_dir())
            && self
                .0
                .file_name()
                .unwrap()
                .to_string_lossy()
                .starts_with("PawNative-")
        {
            let _ = fs::remove_dir_all(&self.0);
        }
    }
}

/// Only inputs consumed by the renderer belong in its generation stamp.
/// Album progress, a menu hover, or a journal checkpoint cannot rebuild a rig.
pub fn look_stamp(dir: &Path) -> Result<[u8; 32]> {
    let hash = Sha::new(None)?;
    let mut buf = [0u8; 8192];
    for file in [
        "partners.txt",
        "outfits-v1.txt",
        "outfits-packs.txt",
        "closet.v2",
        "settings.txt",
    ] {
        hash.add(file.as_bytes())?;
        let mut f = match File::open(dir.join(file)) {
            Ok(v) => v,
            Err(e) if e.kind() == io::ErrorKind::NotFound => continue,
            Err(e) => return Err(e),
        };
        let length = f.metadata()?.len();
        if length > 8 * 1024 * 1024 {
            return Err(invalid("Oversized wardrobe file"));
        }
        hash.add(&length.to_le_bytes())?;
        let mut left = length as usize;
        while left > 0 {
            let n = left.min(buf.len());
            f.read_exact(&mut buf[..n])?;
            hash.add(&buf[..n])?;
            left -= n;
        }
    }
    hash.finish()
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn substituted_runtime_is_rejected_before_use() {
        let dir = Temp::new();
        let path = dir.0.join("probe.dll");
        fs::write(&path, b"first").unwrap();
        let state = Sha::new(None).unwrap();
        state.add(b"first").unwrap();
        let expected = hex(&state.finish().unwrap());
        let (_, handle) = lock_component(&dir.0, "probe.dll", Some(&expected)).unwrap();
        assert!(fs::write(&path, b"different").is_err());
        drop(handle);
        fs::write(&path, b"different").unwrap();
        assert!(lock_component(&dir.0, "probe.dll", Some(&expected)).is_err());
    }
    #[test]
    fn journal_cng_matches_standard() {
        let mut key = [0; 32];
        key[..3].copy_from_slice(b"key");
        let hash = hmac(&key, "The quick brown fox jumps over the lazy dog").unwrap();
        assert_eq!(
            hex(&hash),
            "F7BC83F430538424B13298E6AA6FB143EF4D59A14946175997479DBC2D1A3CD8"
        );
        assert_eq!(decode(&encode(&hash).unwrap()).unwrap(), hash);
        assert!(decode("bad").is_err());
    }
    #[test]
    fn written_or_unchanged() {
        let tmp = Temp::new();
        let p = tmp.0.join("伙伴.txt");
        assert_eq!(read_text(&p, 64).unwrap(), None);
        atomic(&p, "初始").unwrap();
        let lock = OpenOptions::new()
            .read(true)
            .share_mode(1)
            .open(&p)
            .unwrap();
        assert!(atomic(&p, "写入被阻止").is_err());
        assert_eq!(read_text(&p, 64).unwrap().unwrap(), "初始");
        drop(lock);
        atomic(&p, "成功").unwrap();
        assert_eq!(read_text(&p, 64).unwrap().unwrap(), "成功");
        assert!(read_text(&p, 1).is_err());
        assert_eq!(fs::read_dir(&tmp.0).unwrap().count(), 1);
    }
}
