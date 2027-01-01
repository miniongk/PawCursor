#!/usr/bin/env bash
set -euo pipefail
# Read only this test session's virtual null sink. A silent stream keeps
# sample timing steady even if no companion effect is playing.
probe_output() {
    local state=$1 target="$XDG_RUNTIME_DIR/$1.pcm"
    pacat --playback --device=paw_test --raw --rate=24000 --format=s16le --channels=1 \
        --latency-msec=30 < /dev/zero &
    local silence=$!
    parec --device=paw_test.monitor --raw --format=s16le --rate=24000 --channels=1 \
        --latency-msec=20 > "$target" &
    local capture=$!
    sleep .32
    xdotool click 1
    sleep .35
    xdotool click 3
    sleep .60
    kill "$capture" "$silence"
    wait "$capture" || true
    wait "$silence" || true
    python3 - "$state" "$target" <<'PY'
import array, sys
from pathlib import Path

pcm = array.array('h', Path(sys.argv[2]).read_bytes())
assert len(pcm) >= 12000, len(pcm)
peak = max(map(abs, pcm))
print('Null sink monitor', sys.argv[1], 'samples', len(pcm), 'peak', peak)
if sys.argv[1] == 'muted':
    assert peak <= 1, peak
else:
    assert peak > 30, peak
PY
}

export GDK_BACKEND=x11
xdotool mousemove 1250 825
# The read-only CLI must not start an application or claim an idle bus name.
"$PAW_BIN" --status && exit 1 || test "$?" -eq 3
"$PAW_BIN" --quit
export PAW_QA_DIR="$PAW_QA_ROOT/x11"
echo "Checking classic X11 without compositing"
timeout 55 "$PAW_BIN" --smoke-test
xcompmgr -a > "$PAW_QA_ROOT/xcompmgr.log" 2>&1 &
compositor=$!
trap 'kill "$compositor" || true' EXIT
export PAW_QA_DIR="$PAW_QA_ROOT/composited"
echo "Checking X11 with a compositor"
timeout 55 "$PAW_BIN" --smoke-test
stdbuf -oL xev -geometry 1100x740+5+5 -name PawUnderlay -event button > "$PAW_QA_ROOT/underlay.log" &
underlay=$!
PAW_QA_TIMING=1 PAW_DISABLE_UPDATES=1 "$PAW_BIN" --desktop &
app=$!
gdbus wait --session --timeout 15 io.github.miniongk.PawCursor
sleep 1
"$PAW_BIN" --status | grep 'mode=x11 state=desktop.*hotkey=1.*samples=0 '
xdotool mousemove 670 375
sleep .5
overlay=$(xdotool search --onlyvisible --name 'PawCursor .* Overlay' | head -1)
read -r x y width height < <(xdotool getwindowgeometry --shell "$overlay" | awk -F= '/^[XY]=|^WIDTH=|^HEIGHT=/ { printf "%d ", $2 } END { print "" }')
xdotool mousemove "$((x+width/2))" "$((y+height/2))" click 1 click 3 click 4
grep 'ButtonPress event' "$PAW_QA_ROOT/underlay.log"
kill "$underlay"
wait "$underlay" || true
sleep .6
"$PAW_BIN" --status | grep -E 'sounds=[1-9]'
xdotool key alt+p
sleep .6
"$PAW_BIN" --status | grep 'state=studio'
"$PAW_BIN" --desktop
sleep .6
probe_output audible
"$PAW_BIN" --mute
"$PAW_BIN" --status | grep 'state=desktop.*muted=1'
sleep .3
probe_output muted
"$PAW_BIN" --mute
"$PAW_BIN" --pause
"$PAW_BIN" --status | grep 'state=paused'
"$PAW_BIN" --resume
"$PAW_BIN" --status | grep 'state=desktop'
python3 "$PAW_BASE/Tests/process.py" "$app" x11
"$PAW_BIN" --quit
wait "$app"
echo "X11 input, native sound, hotkey, pause and single-instance controls passed"

# An explicitly opted-in instance in this isolated Xvfb session exercises the
# complete GTK -> NativeAOT -> XCB path, including suppression during a drag.
export XDG_CONFIG_HOME
XDG_CONFIG_HOME=$(mktemp -d "$XDG_RUNTIME_DIR/sample-options.XXXXXX")
mkdir -p "$XDG_CONFIG_HOME/pawcursor"
printf '[studio]\nfind_space=1\ndistance=1\n' > "$XDG_CONFIG_HOME/pawcursor/settings.ini"
xdotool mousemove 408 513
"$PAW_BIN" --desktop &
app=$!
gdbus wait --session --timeout 15 io.github.miniongk.PawCursor
for _ in {1..35}; do
    status=$("$PAW_BIN" --status)
    if grep -Eq 'samples=[1-9]' <<< "$status"; then break; fi
    sleep .1
done
echo "$status"
grep -Eq 'samples=1 sample_state=[01]' <<< "$status"
sleep 1.25
"$PAW_BIN" --status | grep 'samples=1 '
xdotool mousedown 1
sleep .08
xdotool mousemove 865 523
sleep 1.35
drag_status=$("$PAW_BIN" --status)
xdotool mouseup 1
echo "$drag_status"
grep -q 'samples=1 ' <<< "$drag_status"
"$PAW_BIN" --quit
wait "$app"
echo "X11 opt-in local sample passed, no resampling on idle or drag"
