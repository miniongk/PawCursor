//! The scene owns sample selection, never an audio device. Its borrowed clip
//! crosses one synchronous boundary. Only the most recent cue is queued, as in
//! the original player. The endpoint and thread retire after 4.8 s of silence.
use std::{
    ffi::c_void,
    ptr::{copy_nonoverlapping, null, null_mut},
    sync::{Arc, Condvar, Mutex},
    thread::{self, JoinHandle},
    time::Duration,
};

#[derive(Default)]
pub struct Player {
    worker: Option<JoinHandle<()>>,
    shared: Arc<Shared>,
    pub clips: u64,
    pub stop_count: u64,
    pub muted_device: bool,
}

#[derive(Default)]
struct Shared {
    slot: Mutex<Slot>,
    wake: Condvar,
    endpoint: std::sync::atomic::AtomicU8,
}
#[derive(Default)]
struct Slot {
    closing: bool,
    running: bool,
    pending: Option<Vec<u8>>, // an empty clip means stop
}

fn pcm(wav: &[u8]) -> Option<(u32, &[u8])> {
    if wav.len() < 46
        || !wav.len().is_multiple_of(2)
        || &wav[0..4] != b"RIFF"
        || &wav[8..16] != b"WAVEfmt "
        || &wav[20..24] != b"\x01\x00\x01\x00"
        || &wav[34..40] != b"\x10\x00data"
        || u32::from_le_bytes(wav[40..44].try_into().ok()?) as usize != wav.len() - 44
    {
        return None;
    }
    let rate = u32::from_le_bytes(wav[24..28].try_into().ok()?);
    if !matches!(rate, 24000 | 22050) {
        return None;
    }
    Some((rate, &wav[44..]))
}

impl Player {
    /// Called synchronously on the desktop thread. No callback may outlive
    /// this pinned owner or retain the scene's temporary PCM pointer.
    pub unsafe extern "C" fn submit(ctx: *mut c_void, data: *const u8, size: i32) {
        if ctx.is_null() {
            return;
        }
        let player = &mut *ctx.cast::<Self>();
        if data.is_null() && size == 0 {
            player.stop();
        } else if !data.is_null() && (46..=1_048_576).contains(&size) {
            let wav = std::slice::from_raw_parts(data, size as usize);
            if pcm(wav).is_some() {
                player.clips += 1;
                if !player.muted_device {
                    player.send(wav.to_vec());
                }
            }
        }
    }
    pub unsafe extern "C" fn composite(
        ctx: *mut c_void,
        data: *const crate::mixer::Track,
        count: i32,
    ) -> i32 {
        if ctx.is_null() || data.is_null() || !(1..=16).contains(&count) {
            return 0;
        }
        let Some(wav) = crate::mixer::mix(std::slice::from_raw_parts(data, count as usize)) else {
            return 0;
        };
        if pcm(&wav).is_none() {
            return 0;
        }
        let player = &mut *ctx.cast::<Self>();
        player.clips += 1;
        if !player.muted_device {
            player.send(wav);
        }
        1
    }
    pub fn stop(&mut self) {
        self.stop_count += 1;
        if self.worker.is_some() {
            self.send(Vec::new());
        }
    }
    /// Only used by the separate opt-in driver probe. Writes a well-formed
    /// mono buffer containing strictly digital silence, never source audio.
    pub fn silence_probe(&mut self, rate: u32) -> &'static str {
        use std::sync::atomic::Ordering;
        assert!(matches!(rate, 22050 | 24000));
        let data = (rate / 4) * 2;
        let mut wav = vec![0u8; 44 + data as usize];
        wav[..4].copy_from_slice(b"RIFF");
        wav[4..8].copy_from_slice(&(data + 36).to_le_bytes());
        wav[8..16].copy_from_slice(b"WAVEfmt ");
        wav[16] = 16;
        wav[20] = 1;
        wav[22] = 1;
        wav[24..28].copy_from_slice(&rate.to_le_bytes());
        wav[28..32].copy_from_slice(&(rate * 2).to_le_bytes());
        wav[32] = 2;
        wav[34] = 16;
        wav[36..40].copy_from_slice(b"data");
        wav[40..44].copy_from_slice(&data.to_le_bytes());
        self.shared.endpoint.store(0, Ordering::Release);
        self.send(wav);
        let deadline = std::time::Instant::now() + Duration::from_secs(5);
        loop {
            match self.shared.endpoint.load(Ordering::Acquire) {
                1 => return "wasapi",
                2 => return "winmm",
                3 => return "unavailable",
                _ => {}
            }
            if std::time::Instant::now() >= deadline {
                return "timeout";
            }
            thread::sleep(Duration::from_millis(12));
        }
    }
    fn send(&mut self, wav: Vec<u8>) {
        let mut slot = self.shared.slot.lock().unwrap_or_else(|e| e.into_inner());
        if !slot.running {
            if wav.is_empty() {
                return;
            }
            // A retired worker may still be closing a driver. It holds no
            // references into the scene or into the caller's address space.
            let share = Arc::clone(&self.shared);
            if let Ok(worker) = thread::Builder::new()
                .name("PawCursor.Audio".into())
                .spawn(move || run(share))
            {
                self.worker = Some(worker);
                slot.running = true;
            } else {
                return;
            }
        }
        slot.pending = Some(wav);
        self.shared.wake.notify_one();
    }
}

impl Drop for Player {
    fn drop(&mut self) {
        if let Some(worker) = self.worker.take() {
            self.shared
                .slot
                .lock()
                .unwrap_or_else(|e| e.into_inner())
                .closing = true;
            self.shared.wake.notify_one();
            let _ = worker.join();
        }
    }
}

fn run(shared: Arc<Shared>) {
    let initialized = unsafe { CoInitializeEx(null_mut(), 0) >= 0 };
    let mut output = Output::default();
    loop {
        let slot = shared.slot.lock().unwrap_or_else(|e| e.into_inner());
        let (mut slot, _) = shared
            .wake
            .wait_timeout_while(slot, Duration::from_millis(4800), |s| {
                !s.closing && s.pending.is_none()
            })
            .unwrap_or_else(|e| e.into_inner());
        if slot.closing || slot.pending.is_none() {
            // Keep ownership until playback has actually been stopped. No
            // PlaySoundW call from the old player may cut off the new one.
            drop(slot);
            drop(output);
            slot = shared.slot.lock().unwrap_or_else(|e| e.into_inner());
            if slot.closing || slot.pending.is_none() {
                slot.running = false;
                break;
            }
            output = Output::default();
        }
        let wav = slot.pending.take().unwrap_or_default();
        drop(slot);
        if wav.is_empty() {
            output = Output::default();
        } else {
            output.play(wav, initialized);
            let code = if output.fallback.is_some() {
                2
            } else if output.voices.iter().any(Option::is_some) {
                1
            } else {
                3
            };
            shared
                .endpoint
                .store(code, std::sync::atomic::Ordering::Release);
        }
    }
    if initialized {
        unsafe { CoUninitialize() }
    }
}

type Ptr = *mut c_void;
#[repr(C)]
struct Guid(u32, u16, u16, [u8; 8]);
impl Guid {
    const fn from(n: u128) -> Self {
        Self(
            (n >> 96) as u32,
            (n >> 80) as u16,
            (n >> 64) as u16,
            (n as u64).to_be_bytes(),
        )
    }
}
const ENUMERATOR: Guid = Guid::from(0xbcde0395_e52f_467c_8e3d_c4579291692e);
const DEVICES: Guid = Guid::from(0xa95664d2_9614_4f35_a746_de8db63617e6);
const CLIENT: Guid = Guid::from(0x1cb9ad4c_dbfa_4c32_b178_c2f568a703b2);
const RENDER: Guid = Guid::from(0xf294acfc_3146_4483_a7bf_addca7c260e2);
#[link(name = "ole32")]
extern "system" {
    fn CoInitializeEx(reserved: Ptr, flags: u32) -> i32;
    fn CoUninitialize();
    fn CoCreateInstance(
        class: *const Guid,
        outer: Ptr,
        context: u32,
        iid: *const Guid,
        instance: *mut Ptr,
    ) -> i32;
}
#[link(name = "winmm")]
extern "system" {
    fn PlaySoundW(name: *const u8, module: Ptr, flags: u32) -> i32;
}
#[repr(C, packed(2))]
struct Format {
    tag: u16,
    channels: u16,
    hz: u32,
    bytes: u32,
    align: u16,
    bits: u16,
    extra: u16,
}
struct Com(Ptr);
impl Com {
    fn new() -> Self {
        Self(null_mut())
    }
    fn ok(&self, status: i32) -> Option<()> {
        (status >= 0 && !self.0.is_null()).then_some(())
    }
    unsafe fn slot(&self, index: usize) -> Ptr {
        *(*(self.0 as *const *const Ptr)).add(index)
    }
}
macro_rules! method {
    ($o:expr,$i:literal,$($ty:ty),*) => {
        std::mem::transmute::<Ptr,unsafe extern "system" fn(Ptr,$($ty),*)->i32>($o.slot($i))
    }
}
impl Drop for Com {
    fn drop(&mut self) {
        if !self.0.is_null() {
            unsafe {
                method!(self, 2,)(self.0);
            }
        }
    }
}
struct Session {
    render: Com,
    client: Com,
    capacity: u32,
    running: bool,
}
impl Session {
    // IMMDeviceEnumerator::GetDefaultAudioEndpoint, IMMDevice::Activate,
    // IAudioClient (shared, auto conversion), IAudioRenderClient. Keep all
    // pointer transfers on the audio thread, including on error paths.
    unsafe fn open(rate: u32) -> Option<Self> {
        let (mut devices, mut device, mut client, mut render) =
            (Com::new(), Com::new(), Com::new(), Com::new());
        let hr = CoCreateInstance(&ENUMERATOR, null_mut(), 23, &DEVICES, &mut devices.0);
        devices.ok(hr)?;
        let hr = method!(devices, 4, i32, i32, *mut Ptr)(devices.0, 0, 1, &mut device.0);
        device.ok(hr)?;
        let hr = method!(device, 3, *const Guid, u32, Ptr, *mut Ptr)(
            device.0,
            &CLIENT,
            23,
            null_mut(),
            &mut client.0,
        );
        client.ok(hr)?;
        let fmt = Format {
            tag: 1,
            channels: 1,
            hz: rate,
            bytes: rate * 2,
            align: 2,
            bits: 16,
            extra: 0,
        };
        let init = method!(client, 3, i32, u32, i64, i64, *const Format, *const Guid);
        if init(client.0, 0, 0x88000000, 40_000_000, 0, &fmt, null()) < 0 {
            return None;
        }
        let mut capacity = 0;
        if method!(client, 4, *mut u32)(client.0, &mut capacity) < 0 {
            return None;
        }
        let hr = method!(client, 14, *const Guid, *mut Ptr)(client.0, &RENDER, &mut render.0);
        render.ok(hr)?;
        Some(Self {
            render,
            client,
            capacity,
            running: false,
        })
    }
    unsafe fn play(&mut self, samples: &[u8]) -> bool {
        let frames = (samples.len() / 2) as u32;
        let mut target = null_mut();
        if frames > self.capacity
            || method!(self.render, 3, u32, *mut Ptr)(self.render.0, frames, &mut target) < 0
        {
            return false;
        }
        if target.is_null() {
            method!(self.render, 4, u32, u32)(self.render.0, 0, 0);
            return false;
        }
        copy_nonoverlapping(samples.as_ptr(), target.cast::<u8>(), samples.len());
        if method!(self.render, 4, u32, u32)(self.render.0, frames, 0) < 0 {
            return false;
        }
        if !self.running {
            self.running = method!(self.client, 10,)(self.client.0) >= 0;
        }
        self.running
    }
    fn interrupt(&mut self) {
        if !self.running {
            return;
        }
        unsafe {
            let mut padding = 0;
            if method!(self.client, 6, *mut u32)(self.client.0, &mut padding) >= 0 && padding == 0 {
                return;
            }
            method!(self.client, 11,)(self.client.0);
            self.running = false;
            method!(self.client, 12,)(self.client.0);
        }
    }
}
impl Drop for Session {
    fn drop(&mut self) {
        if self.running {
            unsafe {
                method!(self.client, 11,)(self.client.0);
            }
        }
    }
}
#[derive(Default)]
struct Output {
    voices: [Option<Session>; 2],
    fallback: Option<Vec<u8>>,
}
impl Output {
    fn silence(&mut self) {
        for voice in self.voices.iter_mut().flatten() {
            voice.interrupt();
        }
        if self.fallback.is_some() {
            unsafe {
                PlaySoundW(null(), null_mut(), 0);
            }
            self.fallback = None;
        }
    }
    fn play(&mut self, wav: Vec<u8>, initialized: bool) {
        let Some((rate, samples)) = pcm(&wav) else {
            return;
        };
        self.silence();
        if initialized {
            let voice = &mut self.voices[(rate == 22050) as usize];
            for _ in 0..2 {
                unsafe {
                    if voice.is_none() {
                        *voice = Session::open(rate);
                    }
                    if let Some(v) = voice.as_mut() {
                        if v.play(samples) {
                            return;
                        }
                    }
                }
                *voice = None;
            }
        }
        // SND_ASYNC | SND_NODEFAULT | SND_MEMORY. Keep the buffer until the
        // driver has stopped, including on shutdown or device removal.
        if unsafe { PlaySoundW(wav.as_ptr(), null_mut(), 7) } != 0 {
            self.fallback = Some(wav);
        }
    }
}
impl Drop for Output {
    fn drop(&mut self) {
        self.silence();
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn layout_and_invalid_data() {
        assert_eq!(std::mem::size_of::<Format>(), 18);
        assert_eq!(std::mem::size_of::<Guid>(), 16);
        assert!(pcm(&[0; 44]).is_none());
        let mut player = Player::default();
        player.muted_device = true;
        let ctx = (&mut player as *mut Player).cast();
        let mut wav = vec![0; 48];
        wav[0..4].copy_from_slice(b"RIFF");
        wav[8..16].copy_from_slice(b"WAVEfmt ");
        wav[20] = 1;
        wav[22] = 1;
        wav[24..28].copy_from_slice(&24000u32.to_le_bytes());
        wav[34] = 16;
        wav[36..40].copy_from_slice(b"data");
        wav[40] = 4;
        unsafe {
            Player::submit(ctx, wav.as_ptr(), 48);
            Player::submit(ctx, null(), 0);
        }
        assert_eq!((player.clips, player.stop_count), (1, 1));
        assert!(player.worker.is_none());
        wav[40] = 90;
        assert!(pcm(&wav).is_none());
    }
}
