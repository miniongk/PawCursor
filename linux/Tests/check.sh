#!/usr/bin/env bash
set -eu -o pipefail
cd "$(dirname "$0")/.."
base=$PWD
dest=$(realpath "${1:-bin/packages}")
qa=$(realpath -m "${2:-bin/qa}")
mkdir -p "$qa"
temp=$(mktemp -d)
cleanup() {
    # Session-bus helpers can still be flushing their own caches on exit.
    for _ in {1..5}; do
        if rm -rf "$temp" 2>/dev/null; then return; fi
        sleep .2
    done
    rm -rf "$temp"
}
trap cleanup EXIT
export XDG_RUNTIME_DIR="$temp/runtime" XDG_CONFIG_HOME="$temp/config" XDG_CACHE_HOME="$temp/cache"
mkdir -m700 "$XDG_RUNTIME_DIR" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export NO_AT_BRIDGE=1 GSETTINGS_BACKEND=memory LIBGL_ALWAYS_SOFTWARE=1
unset WAYLAND_DISPLAY DISPLAY GDK_BACKEND
cd "$dest"
dpkgarch=$(dpkg --print-architecture)
file=pawcursor_2.7.0_$dpkgarch.deb
dpkg-deb --info "$file"
dpkg-deb -x "$file" "$temp/deb"
test "$(readlink "$temp/deb/usr/bin/pawcursor")" = /opt/pawcursor/PawCursor
desktop-file-validate "$temp/deb/usr/share/applications/io.github.miniongk.PawCursor.desktop"
if [[ $dpkgarch = amd64 ]]; then arch=x64; else arch=arm64; fi
sha256sum -c "checksums-$arch.txt"
bundle=PawCursor-2.7.0-Linux-$arch
tar -zxf "$bundle.tar.gz" -C "$temp"
diff -qr "$temp/$bundle" "$temp/deb/opt/pawcursor"
rpmfile=pawcursor-2.7.0-1.$(uname -m).rpm
rpm -K "$rpmfile"
rpm -qpR "$rpmfile"
mkdir "$temp/rpm"
rpm2cpio "$rpmfile" | (cd "$temp/rpm" && cpio -id --quiet)
diff -qr --no-dereference "$temp/rpm" "$temp/deb"
"$temp/rpm/opt/pawcursor/PawCursor" --version
export PAW_QA_ROOT="$qa" PAW_BIN="$temp/$bundle/PawCursor" PAW_BASE="$base"
test -x "$PAW_BIN"
for part in PawCursor libPawLinux.so libPawEngine.so libpaw_raster.so libpaw_packs.so libSkiaSharp.so; do
    test -s "$temp/$bundle/$part"
    echo "$part"
    ldd "$temp/$bundle/$part"
done | tee "$qa/native-libraries.txt"
if grep -q 'not found' "$qa/native-libraries.txt"; then exit 1; fi
test -s "$temp/$bundle/licenses/StudioSC-OFL.txt"
"$PAW_BIN" --check-runtime
"$PAW_BIN" --check-studio "$qa/album"
test -s "$qa/album/10-wrapper@2x.png"
"$PAW_BIN" --stress-test
"$temp/deb/opt/pawcursor/PawCursor" --version
if "$PAW_BIN" --studio; then echo "No-display startup must fail gracefully"; exit 1; fi
unzip -p "$temp/$bundle/Wayland/pawcursor@miniongk.github.io.zip" extension.js | node --input-type=module --check
unzip -p "$temp/$bundle/Wayland/pawcursor-gnome42.zip" extension.js | node --check
node --check "$base/Wayland/kwin/contents/code/main.js"
unzip -t "$temp/$bundle/Wayland/pawcursor@miniongk.github.io.zip"
unzip -t "$temp/$bundle/Wayland/pawcursor.kwinscript"
cd "$temp"
dbus-run-session -- bash "$base/Tests/desktop.sh"
