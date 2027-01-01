# Shared helpers for native builds, Universal packaging and read-only DMG checks.
absolute_dir() {
    mkdir -p "$1"
    (cd "$1" && pwd)
}

sign_app() {
    local pkg="$1"
    for lib in "$pkg"/Contents/MacOS/*.dylib; do
        codesign --force --sign - --timestamp=none "$lib"
    done
    codesign --force --sign - --timestamp=none "$pkg"
    codesign --verify --deep --strict --verbose=2 "$pkg"
}

test_app() {
    local app="$1" qa="$2"
    local exe="$app/Contents/MacOS/PawCursor"
    mkdir -p "$qa"
    file "$app"/Contents/MacOS/*
    for binary in "$app"/Contents/MacOS/*; do
        xcrun vtool -show-build "$binary" | grep -E 'minos|platform' || true
    done
    codesign --verify --deep --strict --verbose=2 "$app"
    if [[ -n "${PAWCURSOR_PACK_TEST_DIR:-}" ]]; then
        "$exe" --check-packs "$PAWCURSOR_PACK_TEST_DIR"
    fi
    test -s "$app/Contents/Resources/Notices/StudioSC-OFL.txt"
    "$exe" --check-runtime
    "$exe" --check-studio "$qa/album"
    test -s "$qa/album/10-wrapper@2x.png"
    "$exe" "${3:---self-test}"
    PAW_QA_DIR="$qa" python3 - "$exe" <<'PY'
import subprocess, sys
subprocess.run([sys.argv[1], "--smoke-test"], timeout=90, check=True)
PY
    test -s "$qa/01-cats.png"
    test -s "$qa/09-transparent.png"
    test -s "$qa/appkit-runtime.json"
}
