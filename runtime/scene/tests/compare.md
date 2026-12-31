# Matching a moving desktop companion on Windows

Run from a full checkout with PowerShell, Framework 4.x x64, MSVC, rustc and tar on Windows x64.

The default baseline is the previous optimized build at `1448eba`. To compare with a shipping version, pass `-Reference v2.6.2` or `-Reference v2.6.3` and set `-Legacy` to the corresponding original build tree including its generated `obj/*.g.cs`, assets, and two Rust DLLs. Check `reference.txt` and `dlls.csv` for the exact commit and binary hashes. This replays the matching source code in a test process. It never opens the installed application or reads its profile.

```powershell
./runtime/scene/tests/compare.ps1 -Legacy C:/build/original -Native C:/build/rust -Work C:/temp/paw -Runs 3
```

`-Legacy` supplies `Content`, `paw_packs.dll`, `paw_raster.dll` and `obj/*.g.cs` built for `1448eba`. Use binaries from that revision for end-to-end renderer comparisons. Passing the current reference DLLs instead isolates changes to the host and its bindings. `-Native` supplies the current Windows `Content` and three DLLs, including `paw_scene.dll`. The script copies both sets to a unique subdirectory under `-Work` and records library digests in `dlls.csv`. Compile the Rust host from the same checkout as the supplied scene.

`-Cases @(100,150,2125)` runs the black cat at 100% and 150% and all five balls at 125%. A case is 1000 times the partner kind plus the DPI percentage. Kind 0 is the black cat, 1 is Bubu, 2 is all five balls and 3 is the pair. All use medium size, smart follow, a 3840 × 2160 work area and a primed library of 36 installed and verified companions.

The old replay uses the Framework test constructor with the release controller, renderers and original Pocket overlay. The Rust replay imports the shipping Scene, settings, DIB and layered-window modules. Both submit real frames through UpdateLayeredWindow on a fresh private Win32 desktop created by the external observer in `tools/native-win/tests/baseline`. Neither switches the interactive desktop. No real input, taskbar icon, background services, sound device, network operations, screen sampling, forced collection or working-set trimming are part of this test.

- Both processes consume the same binary clock and pointer stream. After 30 warm-up frames the stationary phase forces 240 paints. The final warm-up frame resets the black cat on both sides, keeping the stationary interval under the 4.2-second minimum for a randomly selected idle trick. The moving phase runs 1,200 paints with left clicks every 73 frames, right clicks every 97 and wheel input every 180. Each simulated step is 1/60 s. The two hosts run sequentially and alternate order each round.
- Each process emits a rolling hash over every integer footprint box in each measured phase. Disagreement stops the run. Random blinks or ear twitches may still differ without moving that box. Pixel and audio comparisons belong to the separate `verify.ps1` test.
- The observer collects the private and total resident working sets and private commit while the child is paused on an event. `all.csv` contains the raw instances. Each field in `median.csv` is the median of the corresponding per-process results. `median_us` and `p95_us` cover one controller, render and presentation call. `mean_us` and `cpu_us` average the entire batch including input decoding and hashing. CPU sums process kernel and user time across threads, so it may exceed wall time. The CPU counter has coarse granularity on some versions of Windows.
- These are unpaced rendering costs. They do not predict actual idle CPU, display latency under DWM, or whole-application memory with Studio, audio and update services running.
