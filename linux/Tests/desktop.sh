#!/usr/bin/env bash
set -euo pipefail
pulseaudio --daemonize=no --exit-idle-time=-1 > "$PAW_QA_ROOT/audio.log" 2>&1 &
audio=$!
cleanup() {
    for pid in "${app:-}" "${server:-}" "${nested:-}" "$audio"; do
        [[ -n "$pid" ]] || continue
        kill "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
    done
}
trap cleanup EXIT
for _ in {1..50}; do
    if pactl info >/dev/null 2>&1; then break; fi
    sleep .1
done
pactl load-module module-null-sink sink_name=paw_test
pactl set-default-sink paw_test
pactl list short sinks
export PAW_REQUIRE_SOUND=1
# A fresh virtual server with no user session. Test a real, bounded XCB read
# and error paths without taking a sample from the host running the tests.
xvfb-run -a -s "-screen 0 1000x800x24" python3 "$PAW_BASE/Tests/space.py" "$PAW_BIN"
xvfb-run -a -s "-noreset -screen 0 1366x900x24" bash "$PAW_BASE/Tests/x11.sh"
echo 'Checking HiDPI drawing, input shapes and preview at 2x scale'
xvfb-run -a -s "-screen 0 2560x1600x24" env GDK_BACKEND=x11 GDK_SCALE=2 PAW_REQUIRE_HIDPI=1 \
    PAW_QA_DIR="$PAW_QA_ROOT/hidpi" timeout 75 "$PAW_BIN" --smoke-test
unset DISPLAY
for desktop in weston sway; do
    echo "Checking native Wayland ($desktop)"
    export GDK_BACKEND=wayland PAW_QA_DIR="$PAW_QA_ROOT/$desktop"
    if [[ $desktop = weston ]]; then
        # An X11-backed compositor gives GTK a real seat and pointer.
        Xvfb -displayfd 8 -screen 0 1440x960x24 8>seat-display > "$PAW_QA_ROOT/seat.log" 2>&1 &
        nested=$!
        for _ in {1..50}; do [[ -s seat-display ]] && break; sleep .1; done
        DISPLAY=":$(cat seat-display)" weston --backend=x11-backend.so --use-pixman --socket=wayland-paw --width=1366 --height=900 --idle-time=0 \
            > "$PAW_QA_ROOT/weston.log" 2>&1 &
        server=$!
        export WAYLAND_DISPLAY=wayland-paw
        expected=window
    else
        printf '%s\n' 'output * mode 1366x900' 'default_border none' 'xwayland disable' > sway.conf
        env WLR_BACKENDS=headless WLR_HEADLESS_OUTPUTS=1 WLR_RENDERER=pixman WLR_LIBINPUT_NO_DEVICES=1 \
            sway -c "$PWD/sway.conf" > "$PAW_QA_ROOT/sway.log" 2>&1 &
        server=$!
        for _ in {1..80}; do
            if compgen -G "$XDG_RUNTIME_DIR/wayland-[0-9]" >/dev/null; then break; fi
            sleep .1
        done
        socket=("$XDG_RUNTIME_DIR"/wayland-[0-9])
        export WAYLAND_DISPLAY="${socket[0]##*/}"
        expected=layer
    fi
    for _ in {1..70}; do
        if [[ -S $XDG_RUNTIME_DIR/$WAYLAND_DISPLAY ]]; then break; fi
        sleep .1
    done
    if [[ ! -S $XDG_RUNTIME_DIR/$WAYLAND_DISPLAY ]]; then
        tail -50 "$PAW_QA_ROOT/$desktop.log"; exit 1
    fi
    timeout 55 "$PAW_BIN" --smoke-test || { tail -50 "$PAW_QA_ROOT/$desktop.log"; exit 1; }
    # Even with a persisted X11 opt-in, a Wayland session must not sample.
    options=$(mktemp -d "$XDG_RUNTIME_DIR/wayland-options.XXXXXX")
    mkdir -p "$options/pawcursor"
    printf '[studio]\nfind_space=1\n' > "$options/pawcursor/settings.ini"
    XDG_CONFIG_HOME="$options" PAW_QA_TIMING=1 PAW_DISABLE_UPDATES=1 "$PAW_BIN" --desktop &
    app=$!
    gdbus wait --session --timeout 15 io.github.miniongk.PawCursor
    sleep 1
    status=$("$PAW_BIN" --status)
    echo "$status"
    grep -q "mode=$expected state=desktop.*samples=0 " <<< "$status"
    python3 "$PAW_BASE/Tests/process.py" "$app" "$desktop"
    if [[ $desktop = sway ]]; then
        gdbus call --session --dest io.github.miniongk.PawCursor.Tracking \
            --object-path /io/github/miniongk/PawCursor/Pointer \
            --method io.github.miniongk.PawCursor.Pointer1.Update '555,333,0'
        "$PAW_BIN" --status | grep 'bridge=1'
        "$PAW_BIN" --pause
        "$PAW_BIN" --status | grep 'state=paused.*bridge=0'
    fi
    "$PAW_BIN" --quit
    wait "$app"
    app=
    kill "$server" || true
    wait "$server" || true
    server=
    if [[ -n ${nested:-} ]]; then kill "$nested"; wait "$nested" || true; nested=; fi
    unset WAYLAND_DISPLAY
done
