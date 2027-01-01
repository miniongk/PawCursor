#!/bin/bash
# Build exactly one native slice on a Mac. No signing account is required.
set -euo pipefail
cd "$(dirname "$0")/../.."
source macos/Scripts/common.sh

cpu="$(uname -m)"
case "$cpu" in
  arm64) rid=osx-arm64 ;;
  x86_64) rid=osx-x64 ;;
  *) echo "Please build on macOS with arm64 or x86_64." >&2; exit 2 ;;
esac
out="$(absolute_dir "${1:-$PWD/bin/mac-$cpu}")"
scratch="$(mktemp -d "${TMPDIR:-/tmp}/PawCursor.XXXXXX")"
app="$scratch/PawCursor.app"
exe="$app/Contents/MacOS"
res="$app/Contents/Resources"
mkdir -p "$exe" "$res/Notices"
cp macos/Resources/Info.plist "$app/Contents/"
plutil -lint "$app/Contents/Info.plist"

compiler=(xcrun clang)
publish=(dotnet publish macos/PawCursor.csproj -c Release -r "$rid" -o "$scratch/native")
runtime_root="$(absolute_dir "$scratch/runtime")"
bash tools/runtime/build-native.sh "$runtime_root" "$app/Contents" "$rid"
compiler+=(-DPAW_PACKS)
publish+=(-p:BundledRuntime=true "-p:RuntimeRoot=$runtime_root")
"${compiler[@]}" -fobjc-arc -fblocks -O2 -Wall -Wextra -Wno-unused-parameter -Werror=return-type \
    -fvisibility=hidden -arch "$cpu" -mmacosx-version-min=14.0 -dynamiclib \
    -install_name '@rpath/libPawApp.dylib' macos/Native/*.m "$runtime_root/obj/libpaw_host.a" \
    -framework Foundation -framework AppKit -framework CoreGraphics -framework QuartzCore -framework Carbon -framework AVFoundation \
    -framework ImageIO -framework UniformTypeIdentifiers -framework ScreenCaptureKit -framework ServiceManagement \
    -o "$exe/libPawApp.dylib"
"${publish[@]}"
cp "$runtime_root/obj/PawCursor" "$exe/"
cp "$scratch/native/libPawEngine.dylib" "$exe/"
xcrun install_name_tool -id '@rpath/libPawEngine.dylib' "$exe/libPawEngine.dylib"
lipo "$scratch/native/libSkiaSharp.dylib" -thin "$cpu" -output "$exe/libSkiaSharp.dylib"
chmod 755 "$exe/"*
for binary in "$exe/"*; do lipo "$binary" -verify_arch "$cpu"; done
for lib in "$exe/"*.dylib; do codesign --force --sign - --timestamp=none "$lib"; done
"$exe/PawCursor" --export-resources "$res"

icons="$scratch/AppIcon.iconset"
mkdir "$icons"
for base in 16 32 128 256 512; do
    sips -z "$base" "$base" "$res/AppIcon.png" --out "$icons/icon_${base}x${base}.png" >/dev/null
    sips -z "$((base*2))" "$((base*2))" "$res/AppIcon.png" --out "$icons/icon_${base}x${base}@2x.png" >/dev/null
done
iconutil --convert icns --output "$res/AppIcon.icns" "$icons"

cp LICENSE NOTICE.txt "$res/Notices/"
packages="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
skia="$packages/skiasharp.nativeassets.macos/3.119.4"
cp "$skia/LICENSE.txt" "$res/Notices/SkiaSharp-LICENSE.txt"
cp "$skia/THIRD-PARTY-NOTICES.txt" "$res/Notices/SkiaSharp-ThirdParty.txt"
sdk="$(dirname "$(python3 -c 'import os,shutil;print(os.path.realpath(shutil.which("dotnet")))')")"
cp "$sdk/LICENSE.txt" "$res/Notices/dotnet-LICENSE.txt"
cp "$sdk/ThirdPartyNotices.txt" "$res/Notices/dotnet-ThirdParty.txt"
sign_app "$app"
test_app "$app" "$out/qa" --stress-test
ditto -c -k --sequesterRsrc --keepParent "$app" "$out/PawCursor-$rid.zip"
echo "Built $out/PawCursor-$rid.zip"
