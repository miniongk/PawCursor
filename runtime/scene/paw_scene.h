#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif

/* Windows x64 C ABI. One session per process, one calling thread.
   All coordinates are physical screen pixels. Right and bottom are exclusive.
   Times are monotonic seconds. dpi is 1.0 at 96 DPI. Strings are UTF-8
   unless explicitly marked UTF-16. All pointers except handle are borrowed. */
typedef struct { int32_t left, top, right, bottom; } PawRect;
typedef struct { PawRect region; uint8_t edges[40*28]; } PawSpace;
typedef struct { PawRect work; float dpi; } PawMonitor;
typedef struct { int32_t kind, id, size, spot, pin_x, pin_y; } PawRole;

enum PawFlags {
    PAW_PAINT=1, PAW_RESET=2, PAW_DRAG=4, PAW_PRECISION=8, PAW_TEXT=16,
    PAW_MENU=32, PAW_NO_POINTER=64, PAW_LEFT_HELD=128, PAW_OBSCURED=256,
    PAW_BUSY=512, PAW_GRAB=1024, PAW_YARN=2048, PAW_TOY_REACTION=4096,
    PAW_REDUCED=8192, PAW_KEEP_CLEAR=16384, PAW_OUTLINE=32768
};
typedef struct {
    double time, dt;
    PawRect work, caret;
    int32_t x, y, press, scroll, volume_key, toy;
    uint32_t flags;
    int32_t distance, policy;
    float dpi;
    const PawSpace *nearby;  /* optional, supply on a new sample only */
    const PawMonitor *monitors; /* optional contiguous work areas including current */
    int32_t monitor_count, volume; /* 0..100 audio level, 0 when muted */
    const char *demo; /* optional one-shot action request */
} PawInput;

typedef struct {
    const uint8_t *pixels; /* top-down premultiplied BGRA, null if hidden */
    int32_t x, y, w, h, stride, alpha; /* stride in bytes, alpha 0..255 */
    intptr_t hdc; /* optional borrowed memory DC, 0 when using the BGRA fallback */
} PawSurface;
enum PawResultFlags {
    PAW_AUDIBLE=1, PAW_BALL=2, PAW_SLEEPING=4, PAW_CALM=8, PAW_RASTER=16,
    PAW_DRAWN=32, PAW_TRAIL_STOP=64
};
typedef struct {
    PawSurface trail, cat, figures; /* back to front */
    PawRect footprint;
    float ball_x, ball_y; /* absolute screen position if PAW_BALL */
    uint32_t flags;
    int32_t alpha, hit, voice, figure_cue, interval_ms;
    char state[48], motion_cue[48];
} PawOutput;
/* On a logic-only step, keep the last image unless alpha==0. PAW_TRAIL_STOP
   hides the trail immediately. Surface storage expires at the next call. */
/* Both create and reload return the resolved partner, including pack-key remapping.
   A null resolved pointer discards the role. The profile is the application data folder. */
void *paw_scene_create(const uint16_t *absolute_profile_utf16, PawRole *resolved);
int32_t paw_scene_reload(void *scene, PawRole *resolved);
/* Use on any Companions directory change, including before resuming from
   Studio after an import. Plain reload is for preferences and wardrobe only. */
int32_t paw_scene_reload_packs(void *scene, PawRole *resolved);
/* Always returns the active role for a valid scene if resolved is non-null.
   1 indicates a recoverable read fault. Retry reload_packs with backoff. */
int32_t paw_scene_retry(void *scene, PawRole *resolved);
/* Invalidates all borrowed frame pointers. The next step reopens the renderer. */
int32_t paw_scene_park(void *scene);
int32_t paw_scene_config(void *scene, int32_t kind, int32_t id, int32_t size,
    int32_t spot, int32_t pin_x, int32_t pin_y, int32_t options, const char *look);
int32_t paw_scene_talk_anchor(void *scene, int32_t speaker, int32_t *x, int32_t *y);
int32_t paw_scene_step(void *scene, const PawInput *input, PawOutput *output);
/* Optional, synchronous. One borrowed PCM16 mono RIFF clip, NULL = stop.
   Unregister the callback before destroying its context. */
typedef void (*PawAudioSink)(void *context, const uint8_t *wav, int32_t size);
void paw_scene_audio(PawAudioSink sink, void *context);
typedef struct { const uint8_t *wav; int32_t size; double rate,gain,delay; } PawTrack;
typedef int32_t (*PawMixSink)(void *context, const PawTrack *tracks, int32_t count);
void paw_scene_mixer(PawMixSink sink);
/* Synchronous 24 kHz mono WAV writer. Return 1 after filling exactly size bytes,
   otherwise 0 for the built-in fallback. The output buffer is borrowed. */
typedef int32_t (*PawRenderFoley)(int32_t seed, int32_t form, int32_t volume,
    double pitch, double decay, double air, uint8_t *output, int32_t size);
void paw_scene_foley(PawRenderFoley callback);
/* Optional. Call before create, unregister with two NULL pointers after destroy.
   The returned token owns a top-down 32-bit DIB (stride = width * 4) and HDC.
   On failure return 0. Every nonzero token is released exactly once. */
typedef intptr_t (*PawCreateDib)(int32_t width, int32_t height, uint8_t **pixels, intptr_t *hdc);
typedef void (*PawReleaseDib)(intptr_t token);
void paw_scene_set_dib(PawCreateDib create, PawReleaseDib release);
/* The host owns each HCURSOR. Neither generating a handle nor inspecting
   a label applies it. A null laser output retires the cached laser bitmap. */
void *paw_scene_cursor(int32_t id, const uint16_t *custom_path);
int32_t paw_scene_name(const PawRole *role, int32_t language, int32_t paused, uint16_t *result, int32_t count);
int32_t paw_scene_laser(int32_t x, int32_t y, double time, float dpi, PawSurface *output);
void paw_scene_destroy(void *scene);
const char *paw_scene_error(void); /* null on success. Functions return 1 on success, 0 on error. */
#ifdef __cplusplus
}
#endif
