# Scene reload and park test on Windows x64

Use PowerShell and MSVC x64 from a complete checkout with signed pack fixtures.
Supply a matching release build containing `Content`, `paw_scene.dll`,
`paw_packs.dll` and `paw_raster.dll`.

```powershell
./runtime/scene/tests/soak.ps1 -Native C:/build/rust -Work C:/temp/paw
```

The script builds a C++ consumer against the public scene header and creates
a new run directory under `-Work`. A separate observer launches it on a private
Windows desktop with fresh application data and temporary folders. Input is
synthetic. The test renders into actual 32-bit top-down GDI DIBs. It never
submits a window, reads the real desktop, requests audio or loads a user
profile. It does not force garbage collection or trim the working set.

## What it exercises

* Start with the default black cat, render 3,600 moving and 1,200 stationary
  frames, park, then load two signed fixture versions under the same key.
* Repeat 28 rounds of equipping a trail, crossing between 100% and 150%
  displays, removing the outfit, switching to Duo, five balls, Bubu, the
  external fennec and the original cat. Every fourth round also reloads
  the pack catalog. Each round renders 740 frames.
* Call park twice per stop, verify zero DIB leases and an unchanged role,
  advance the simulation clock by three seconds and check resumed layers.
  The test checks that animal and figure layers are present where expected,
  trails return after park and disappear when unequipped, and the software
  rasterizer stays on the native path.
* Finally reload, render the ordinary cat for 1,200 frames, park and destroy.
  A default run processes 26,900 frames at 489 checkpoints. Use `-Cycles 1`
  for a quick check or up to 128 for a longer run.

## Reading the results

`run.csv` combines the two processes' measurements. Use `stage` and `round`
to compare the same point in separate runs, especially `end_black`, the last
`parked` row and `destroy`. `summary.csv` gives last and highest values by
stage. `dlls.csv` records the exact build. The raw observer uses a generic
phase tag, so use the joined file for stage names.

`private_ws_ex2_MiB` is Windows' private working set. The page count estimate
`private_ws_pages_MiB` is also available. `total_ws_MiB` includes shared pages
and `private_commit_MiB` measures committed private memory. These are samples
at checkpoints, so transient peaks between them can be higher. Compare the
same build options on the same machine and alternate run order.

Frame times in microseconds cover each `paw_scene_step` call using QPC.
`cpu_ms` is cumulative process CPU, including reloads and test assertions.
`wall_ms` also includes cross-process sampling. Rendering runs as fast as
possible and the simulated clock advances at 60 Hz. The test does not
measure real-time desktop CPU, the Rust event loop, compositor, Studio or
sound. Use [the matching host replay](compare.md) for desktop measurements
and `verify.ps1` for full image comparisons.
