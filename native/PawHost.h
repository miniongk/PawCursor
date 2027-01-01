#pragma once
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Shared, monotonic timeline. All fields start at zero. Use one timeline for
// each independent stage. A scene reset may reset the whole struct to zero.
typedef struct PawTimeline {
    double last, deadline;
    int32_t period_us, initialized;
} PawTimeline;

// Call with the monotonic time in seconds. Returns elapsed animation time, or
// 0 if this sample is early. Input edges, pointer movement and resets are urgent.
// wait_us() never advances the clock. Wake earlier for UI and input as needed.
double paw_host_tick(PawTimeline *clock, double now_seconds, int32_t rest, int32_t urgent);
int32_t paw_host_wait_us(const PawTimeline *clock, double now_seconds, int32_t rest);

// One synchronous scene step, borrowing Tick and DisplayFrame on the UI thread.
// The scene owns the returned pixels and audio until its next call. A nonzero
// result invalidates the entire frame. Input and output must never alias.
typedef int32_t (*PawSceneStep)(const void *tick, void *frame);
int32_t paw_host_render(PawSceneStep step, const void *tick, void *frame);

// Existing, initialized, nonoverlapping premultiplied BGRA surfaces. Output
// rect is optional {x,y,w,h} enclosing changed pixels. Padding is never copied.
// Returns 1 if updated, 0 if identical, -1 on malformed dimensions or pointers.
int32_t paw_pixels_update(void *dst, int32_t dst_stride, const void *src, int32_t src_stride,
                          int32_t width, int32_t height, int32_t *rect4);

// AppKit can defer provider reads well past the next scene update. Each capture
// returns an independent retained reference, even if identical to previous.
// Pixels are immutable, tightly packed width*4. Keep one reference live during
// any read. The holder of previous remains responsible for its own release.
typedef struct PawImage PawImage;
PawImage *paw_image_capture(const PawImage *previous, const void *pixels,
                            int32_t width, int32_t height, int32_t stride);
PawImage *paw_image_retain(const PawImage *image);
void paw_image_release(const PawImage *image);
const uint8_t *paw_image_pixels(const PawImage *image);

#ifdef __cplusplus
}
#endif
