#!/bin/bash
# Combine the two independently tested native ZIPs without a signing identity.
set -euo pipefail
cd "$(dirname "$0")/../.."
source macos/Scripts/common.sh
inputs="${1:?Pass a folder containing PawCursor-osx-arm64.zip and PawCursor-osx-x64.zip}"
out="$(absolute_dir "${2:-$PWD/bin/mac-universal}")"
scratch="$(mktemp -d "${TMPDIR:-/tmp}/PawCursorUniversal.XXXXXX")"
for rid in osx-arm64 osx-x64; do
    ditto -x -k "$inputs/PawCursor-$rid.zip" "$scratch/$rid"
    codesign --verify --strict --deep "$scratch/$rid/PawCursor.app"
done
arm="$scratch/osx-arm64/PawCursor.app"
intel="$scratch/osx-x64/PawCursor.app"
cmp "$arm/Contents/Info.plist" "$intel/Contents/Info.plist"
cmp "$arm/Contents/Resources/Catalog.json" "$intel/Contents/Resources/Catalog.json"
binaries=(PawCursor libPawEngine.dylib libPawApp.dylib libSkiaSharp.dylib)
diff -qr "$arm/Contents/Resources/Content" "$intel/Contents/Resources/Content"
binaries+=(libpaw_packs.dylib libpaw_raster.dylib)
disk="$scratch/Disk"
mkdir -p "$disk"
app="$disk/PawCursor.app"
ditto "$arm" "$app"
for file in "${binaries[@]}"; do
    binary="Contents/MacOS/$file"
    lipo -create "$arm/$binary" "$intel/$binary" -output "$app/$binary"
    chmod 755 "$app/$binary"
    lipo "$app/$binary" -verify_arch arm64 x86_64
    lipo -info "$app/$binary"
done
sign_app "$app"
name=PawCursor-2.7.0-macOS-Universal
ditto -c -k --sequesterRsrc --keepParent "$app" "$out/$name.zip"
ditto -x -k "$out/$name.zip" "$scratch/reopened"
codesign --verify --deep --strict "$scratch/reopened/PawCursor.app"
ln -s /Applications "$disk/Applications"
cp macos/Resources/ReadMe.txt "$disk/ReadMe.txt"
cp macos/Resources/ReadMe.txt "$out/ReadMe.txt"
hdiutil create -ov -volname PawCursor -srcfolder "$disk" -format UDZO -fs HFS+ "$out/$name.dmg"
hdiutil verify "$out/$name.dmg"
mount="$scratch/mounted"
mkdir "$mount"
# Treat the disk image like a user would: copy the app, unmount the
# read-only volume, and only then start the installed copy. Running the
# executable in place can leave the disk busy after the process exits.
detach_image() {
    local delay
    for delay in 1 2 4 6; do
        if hdiutil detach "$mount"; then return 0; fi
        sleep "$delay"
    done
    # This mount is private to this job, read-only, and was created below.
    if [[ "${GITHUB_ACTIONS:-}" == "true" && "$mount" == "$scratch/mounted" ]]; then
        hdiutil detach -force "$mount"
    else
        hdiutil detach "$mount"
    fi
}
hdiutil attach -readonly -nobrowse -noautoopen -mountpoint "$mount" "$out/$name.dmg"
trap 'detach_image' EXIT
codesign --verify --deep --strict --verbose=2 "$mount/PawCursor.app"
test -L "$mount/Applications"
test "$(readlink "$mount/Applications")" = /Applications
installed="$scratch/Applications/PawCursor.app"
mkdir -p "$scratch/Applications"
ditto "$mount/PawCursor.app" "$installed"
for file in "${binaries[@]}"; do
    cmp "$app/Contents/MacOS/$file" "$installed/Contents/MacOS/$file"
    cmp "$app/Contents/MacOS/$file" "$scratch/reopened/PawCursor.app/Contents/MacOS/$file"
done
trap - EXIT
detach_image
test_app "$installed" "$out/qa"
(cd "$out" && shasum -a 256 "$name.dmg" "$name.zip" > SHA256SUMS.txt && shasum -a 256 -c SHA256SUMS.txt)
echo "Verified Universal app, ZIP and read-only DMG at $out"
