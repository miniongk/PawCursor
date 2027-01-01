# PawCursor desktop host

This crate builds the macOS and Linux executable and the static library linked into the AppKit and GTK adapters. Windows uses its own [Win32 host](../../tools/native-win/README.md). The three applications share the Rust [rasterizer](../raster) and [companion package reader](../packs). Existing motion, drawing and Studio logic still includes C# compiled with NativeAOT. See [the ABI](../../native/PawHost.h) and [engine entry points](../../native/Runtime/Engine.cs).

## Window and scene lifetime

- The executable loads the platform adapter relative to its own installation. On Linux, a secondary command can reach the existing GTK application without loading another copy of the scene engine.
- The window thread owns its monotonic clock. A late wake skips missed deadlines. New input can interrupt rest. Pausing and resuming reset the schedule.
- A rendered plane is borrowed. The producer can overwrite it on the next call. A GTK surface receives the visible pixels row by row, with independent source and destination pitches. An AppKit picture owns a snapshot until both the canvas and the Core Graphics provider release it. Row padding is never part of an equality check.

## Verification

From the repository root, run `cargo test --locked --manifest-path runtime/host/Cargo.toml`. To test the complete application, follow the [macOS](../../macos/README.md) or [Linux](../../linux/README.md) build guide. The [release workflow](../../.github/workflows/runtime-lab.yml) verifies the packaged executable and its libraries together.

The macOS desktop probe starts a new process with a simulated pointer before opening Studio. It writes `desktop/appkit-runtime.json`, then opens the album, visits the editor, returns to the album and closes it ten times. The `desktop/studio-cycles.json` samples are taken between interactions on the main run loop. The full interaction suite launches independently and records `appkit-runtime.json` after exercising the catalogue, voices, updates and Studio. Its high-water memory measurements include those operations. Both runs measure synchronous draw time using a fixed simulation step. Display refresh must be measured separately.

On Linux, compare resident memory, anonymous pages and CPU over the same phase and desktop environment. On Windows, compare the same [trajectory and DPI](../scene/tests/compare.md) and report both private and total working sets. Include Studio separately while it is running. These process counters measure different things on each OS.
