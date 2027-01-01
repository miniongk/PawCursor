#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
version=2.7.0
case "$(uname -m)" in
    x86_64) arch=x64; debarch=amd64 ;;
    aarch64|arm64) arch=arm64; debarch=arm64 ;;
    *) echo "Expected x86_64 or aarch64" >&2; exit 2 ;;
esac
rid=linux-$arch
out=$(realpath -m "${1:-bin/packages}")
mkdir -p "$out" obj
scratch=$(mktemp -d "$PWD/obj/build.XXXXXX")
trap 'rm -rf "$scratch"' EXIT
base=PawCursor-$version-Linux-$arch
bundle="$scratch/$base"
mkdir -p "$bundle"/{resources,licenses,Wayland}
native=(gtk+-3.0 x11 xcb xi xext xfixes libpulse-simple json-c)
pkg-config --exists "${native[@]}" gtk-layer-shell-0
compiler=(g++ -std=c++17 "-DPAW_VERSION=\"$version\"")
publish=(dotnet publish PawCursor.csproj -c Release -r "$rid" -o "$scratch/publish" --self-contained true)
runtime_root="$scratch/runtime"
bash ../tools/runtime/build-native.sh "$runtime_root" "$bundle" "$rid"
compiler+=(-DPAW_PACKS)
publish+=(-p:BundledRuntime=true "-p:RuntimeRoot=$runtime_root")
# Only use the gtk-layer-shell headers. Native Wayland can fall back to
# a standalone interactive window if the optional library is absent.
"${compiler[@]}" -O2 -fPIC -fvisibility=hidden -fstack-protector-strong -D_FORTIFY_SOURCE=2 \
    -Wall -Wextra -Werror -Wno-deprecated-declarations \
    -shared Native/*.cpp "$runtime_root/obj/libpaw_host.a" -Wl,--exclude-libs,libpaw_host.a \
    -o "$bundle/libPawLinux.so" -pthread -ldl \
    $(pkg-config --cflags gtk-layer-shell-0) $(pkg-config --cflags --libs "${native[@]}") \
    -Wl,-z,defs,-z,relro,-z,now,-z,noexecstack
strip --strip-unneeded "$bundle/libPawLinux.so"
"${publish[@]}" -p:ContinuousIntegrationBuild=true -p:UseSharedCompilation=false
install -m755 "$runtime_root/obj/PawCursor" "$bundle/"
install -m755 "$scratch/publish/libPawEngine.so" "$bundle/"
install -m644 "$scratch/publish/libSkiaSharp.so" "$bundle/"
"$bundle/PawCursor" --version
"$bundle/PawCursor" --export-resources "$bundle/resources"
if [[ -n "${PAWCURSOR_PACK_TEST_DIR:-}" ]]; then
    "$bundle/PawCursor" --check-packs "$PAWCURSOR_PACK_TEST_DIR"
fi
cp ../NOTICE.txt ../LICENSE README.md "$bundle/"
nuget=${NUGET_PACKAGES:-$HOME/.nuget/packages}
skia=$nuget/skiasharp.nativeassets.linux.nodependencies/3.119.4
cp "$skia/LICENSE.txt" "$bundle/licenses/SkiaSharp.txt"
cp "$skia/THIRD-PARTY-NOTICES.txt" "$bundle/licenses/SkiaSharp-NOTICES.txt"
dotnet_root=$(dirname "$(readlink -f "$(command -v dotnet)")")
cp "$dotnet_root/LICENSE.txt" "$bundle/licenses/dotnet.txt"
cp "$dotnet_root/ThirdPartyNotices.txt" "$bundle/licenses/dotnet-NOTICES.txt"
gnome_package() {
    local target="$scratch/gnome-$1"
    mkdir -p "$target"
    cp "Wayland/gnome/$2" "$target/metadata.json"
    cat "Wayland/gnome/$1.js" Wayland/gnome/relay.js > "$target/extension.js"
    (cd "$target" && zip -q -X "$bundle/Wayland/$3.zip" metadata.json extension.js)
}
gnome_package extension metadata.json pawcursor@miniongk.github.io
gnome_package legacy metadata-42.json pawcursor-gnome42
(cd Wayland/kwin && zip -q -X -r "$bundle/Wayland/pawcursor.kwinscript" metadata.json contents)

tar -czf "$out/$base.tar.gz" --owner=0 --group=0 -C "$scratch" "$base"
pkg="$scratch/deb"
mkdir -p "$pkg"/{DEBIAN,opt,usr/bin,usr/share/applications,usr/share/icons/hicolor/256x256/apps,usr/share/doc/pawcursor}
mv "$bundle" "$pkg/opt/pawcursor"
ln -s /opt/pawcursor/PawCursor "$pkg/usr/bin/pawcursor"
cat ../LICENSE ../NOTICE.txt > "$pkg/usr/share/doc/pawcursor/copyright"
install -m644 io.github.miniongk.PawCursor.desktop "$pkg/usr/share/applications/"
gdk-pixbuf-thumbnailer -s 256 "$pkg/opt/pawcursor/resources/AppIcon.png" \
    "$pkg/usr/share/icons/hicolor/256x256/apps/io.github.miniongk.PawCursor.png"
cat > "$pkg/DEBIAN/control" <<EOF
Package: pawcursor
Version: $version
Architecture: $debarch
Maintainer: miniongk <miniongk@users.noreply.github.com>
Section: utils
Priority: optional
Installed-Size: $(du -sk "$pkg/opt" | cut -f1)
Depends: libc6 (>= 2.35), libstdc++6, libgcc-s1, libgtk-3-0 | libgtk-3-0t64, libxi6, libxext6, libxfixes3, libx11-6, libxcb1, libjson-c5, libpulse0, zlib1g
Recommends: libgtk-layer-shell0, libayatana-appindicator3-1, libxss1
Homepage: https://github.com/miniongk/PawCursor
Description: Animated desktop companions and card album for X11 and Wayland
 Follow the pointer on X11, try a Wayland overlay on compatible desktops,
 or play inside the companion window. Existing companions work offline.
 New daily packs use an online date check. The album uses Simplified Chinese.
EOF
dpkg-deb -Zxz -z6 --root-owner-group --build "$pkg" "$out/pawcursor_${version}_${debarch}.deb"
rpmarch=$(uname -m)
rpmfile=pawcursor-$version-1.$rpmarch.rpm
rpmbuild -bb --define "_topdir $scratch/rpm" --define "layout $pkg" pawcursor.spec
cp "$scratch/rpm/RPMS/$rpmarch/$rpmfile" "$out/"
(cd "$out" && sha256sum "$base.tar.gz" "pawcursor_${version}_${debarch}.deb" "$rpmfile" > "checksums-$arch.txt")
