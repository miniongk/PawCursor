"""Sample an existing packaged instance on a private Xvfb, Weston or Sway session."""
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
import time


pid, backend = sys.argv[1:]
root = Path("/proc") / str(int(pid))
host = Path(os.environ["PAW_BIN"])
report = Path(os.environ["PAW_QA_DIR"]) / "process.json"
hz = os.sysconf("SC_CLK_TCK")
if not host.samefile(root / "exe") or os.environ.get("GSETTINGS_BACKEND") != "memory":
    raise RuntimeError("Expected the running test bundle and isolated GTK settings")


def call(*args):
    return subprocess.check_output(args, text=True, timeout=12).strip()


def status(**wanted):
    deadline = time.monotonic() + 10
    while True:
        raw = call(host, "--status")
        state = dict(word.split("=", 1) for word in raw.split() if "=" in word)
        if all(state.get(key) == value for key, value in wanted.items()):
            return state
        if time.monotonic() >= deadline:
            raise AssertionError((wanted, raw))
        time.sleep(.08)


def fields(name):
    result = {}
    for line in (root / name).read_text().splitlines():
        key, _, value = line.partition(":")
        if value.endswith(" kB"):
            result[key] = int(value.split()[0])
    return result


def process():
    # The executable name (field 2) can contain spaces and parentheses.
    stat = (root / "stat").read_text().rsplit(")", 1)[1].split()
    info = fields("status")
    result = {"cpu_ticks": int(stat[11]) + int(stat[12]),
              "rss_kib": info["VmRSS"], "peak_rss_kib": info["VmHWM"],
              "anonymous_kib": info["RssAnon"]}
    try:
        smaps = fields("smaps_rollup")
    except (FileNotFoundError, PermissionError):
        return result
    result["pss_kib"] = smaps["Pss"]
    result["private_kib"] = smaps["Private_Clean"] + smaps["Private_Dirty"]
    return result


def measure(label, state="desktop", locked="0", moving=False):
    status(state=state, suspended=locked)
    time.sleep(.35)
    before = status(state=state, suspended=locked)
    start = process()
    t = time.monotonic_ns()
    rss = [start["rss_kib"]]
    for n in range(12):
        if moving:
            call("xdotool", "mousemove", str(240 + n * 54), str(325 + n * 15))
        time.sleep(.1)
        rss.append(fields("status")["VmRSS"])
    elapsed_ms = (time.monotonic_ns() - t) / 1e6
    end = process()
    after = status(state=state, suspended=locked)
    delta = {key: int(after[key]) - int(before[key])
             for key in ("frames", "wakes", "scene_us", "studio_frames", "studio_us")}
    row = dict(phase=label, elapsed_ms=round(elapsed_ms, 2),
               cpu_ms=round((end["cpu_ticks"] - start["cpu_ticks"]) * 1000 / hz, 2),
               rss_min_kib=min(rss), rss_max_kib=max(rss), start=start, end=end, **delta)
    rows.append(row)
    report.write_text(json.dumps(results, indent=2) + "\n")
    print(backend, row, flush=True)
    assert min(rss) > 0 and row["cpu_ms"] >= 0
    if state == "paused" or locked == "1":
        assert all(n == 0 for n in delta.values()), row
    elif state == "studio":
        assert delta["studio_frames"] > 0 and delta["studio_us"] > 0 and not delta["frames"], row
    else:
        assert delta["frames"] > 0 and delta["scene_us"] > 0 and not delta["studio_frames"], row


rows = []
results = {"backend": backend, "arch": platform.machine(), "clock_ticks_per_second": hz,
           "samples": rows}
# Reading only the names of our own mapped libraries confirms this is the
# resident GTK + scene process, not a short-lived CLI or a benchmark stand-in.
loaded = {Path(line.split()[-1]).name for line in (root / "maps").read_text().splitlines()}
assert {"libPawLinux.so", "libPawEngine.so"} <= loaded
measure("stationary")
if backend == "x11":
    measure("moving", moving=True)
    # Emit a screen-saver event on the test bus, without changing the host.
    signal = ("gdbus", "emit", "--session", "--object-path", "/org/freedesktop/ScreenSaver",
              "--signal", "org.freedesktop.ScreenSaver.ActiveChanged")
    try:
        call(*signal, "true")
        measure("locked", locked="1")
    finally:
        call(*signal, "false")
    measure("unlocked")
    call(host, "--studio")
    measure("studio", state="studio")
    call(host, "--desktop")
    status(state="desktop")
call(host, "--pause")
measure("paused", state="paused")
call(host, "--resume")
measure("resumed")
