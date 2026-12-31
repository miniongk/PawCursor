# Windows baseline at 1448eba

Run in a Windows x64 checkout with the full Git history, Framework 4.x compiler, MSVC C++17 and tar. Point `-Runtime` to the standard Windows build with `obj/*.g.cs`, `Content`, `paw_raster.dll` and `paw_packs.dll`. Use the same runtime inputs as the new host for comparison. A separate checkout of the old program is unnecessary.

```powershell
./tools/native-win/tests/baseline/verify.ps1 -Runtime C:/build/windows -Work C:/temp/paw -CheckBuffer
```

The script extracts the old sources with `git archive`. It starts a fresh process on a private Windows desktop for each run. Nothing switches the interactive desktop. All settings, logs and verified copies of the 36 bundled packs stay inside a new work directory. A warm-up process primes only the pack cache. The harness uses the existing test constructor, never steps audio, and performs no system input registration, screen capture, network access, forced collections or working-set reductions. It exercises the real guide, motion controller, raster path and Studio, excluding the live input loop, taskbar icon and desktop presentation.

## Matching another host

Use a synthetic 3840 × 2160 work area, 150% DPI, stock black cat, medium size, smart following and no outfit. The role tuple is `0,0,1,-1,0,0`. The cat DIB is 376 × 376. The Studio client area is 1620 × 1080. LegacyProbe.cs writes the same 20-field settings as the original StudioMemory test.

- `startup`, `profile`, `host`, `cat1` and `desktop` cover entry to managed code, pack loading, test-host construction, the first sitting frame, and 30 sitting frames at 28 ms per simulated frame.
- `stable` runs 240 full renders at a pointer position of (1700, 1100). Simulation starts at 12 seconds and advances by 1/60 second before each frame.
- `active300` and `active1200` measure the same trajectory, continuing the clock. The pointer follows (1700 + 720 sin(2.6t), 1100 + 360 cos(3.1t)), rounded towards zero. Starting at frame zero, send a left press every 73 frames, otherwise a right press every 97, and a +120 wheel delta every 180. Events go directly to the renderer. The synthetic run is unpaced.
- `open` samples after drawing the Studio home page on an offscreen bitmap and releasing that temporary bitmap. It does not measure the transient peak. `closed` samples immediately after closing and drawing a new cat frame. `expired` samples 3.5 seconds after the tenth close, after checking artwork-cache expiry.

## Reading the reports

`all.csv` contains three runs by default. `median.csv` groups these fresh processes by phase and cycle. Each child waits on an event while the parent samples its counters. `private_ws_ex2_MiB` uses the OS private working-set counter. `private_ws_pages_MiB` counts unshared pages via QueryWorkingSet, as in the historical test. `total_ws_MiB` includes shared pages. `private_commit_MiB` uses PrivateUsage. For a split Studio, sum simultaneous private counters for all child processes and report total working sets separately to avoid double counting shared pages. `action_ms` records the exercise time, while `wall_ms` includes observer pauses.

`-CheckBuffer` starts a **separate** process that allocates the historical 4 MiB scratch buffer. Compare `buffer_private_pages` in `buffer.csv` before and after its first in-process QueryWorkingSet. A non-page-aligned allocation can intersect 1,025 pages of 4 KiB each. Compare the change in resident pages, as the allocator may already have touched an edge page. The measured runs always use external sampling alone.
