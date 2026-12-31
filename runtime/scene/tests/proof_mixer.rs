//! Device-free adapter. COM playback and queueing are intentionally absent.
#[path = "../../windows/src/mixer.rs"]
mod mixer;
#[path = "../../windows/src/foley.rs"]
mod foley;

/// # Safety
/// The caller pins a writable output buffer for the synchronous render.
#[no_mangle]
pub unsafe extern "C" fn verify_foley(
    seed:i32,form:i32,volume:i32,pitch:f64,decay:f64,air:f64,output:*mut u8,size:i32,
)->i32 {
    foley::render(seed,form,volume,pitch,decay,air,output,size)
}

use std::ffi::c_void;
use mixer::Track;

type Sink = unsafe extern "C" fn(*mut c_void, *const u8, i32);

/// # Safety
/// The synchronous test callback and pinned tracks must remain valid until return.
#[no_mangle]
pub unsafe extern "C" fn verify_mix(
    sink: Option<Sink>,
    tracks: *const Track,
    count: i32,
) -> i32 {
    let Some(receive)=sink else { return 0 };
    if tracks.is_null() || !(1..=16).contains(&count) { return 0; }
    let input=std::slice::from_raw_parts(tracks,count as usize);
    match mixer::mix(input){
        Some(pcm) => {
            receive(std::ptr::null_mut(),pcm.as_ptr(),pcm.len() as i32);
            1
        },
        None => 0,
    }
}
