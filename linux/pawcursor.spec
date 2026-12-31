# The native binaries are produced by build.sh. Do not rewrite their
# symbols, rpaths or build IDs when reusing them in the RPM.
%global debug_package %{nil}
%global _build_id_links none
%global __os_install_post %{nil}
Name:           pawcursor
Version:        2.6.2
Release:        1
Summary:        Animated desktop companions and card album for X11 and Wayland
License:        LicenseRef-PawCursor-NC-1.0 AND LicenseRef-MITNC-1.0 AND LicenseRef-PawCursor-Artwork AND OFL-1.1
URL:            https://github.com/miniongk/PawCursor
Requires:       glibc >= 2.35
Requires:       gtk3
Requires:       libXfixes
Requires:       libpulse-simple.so.0()(64bit)
Requires:       libjson-c.so.5()(64bit)
Recommends:     gtk-layer-shell
Recommends:     libXss.so.1()(64bit)

%description
Choose cats, a red panda, Bubu or the five balls. An interactive studio,
transparent desktop overlays where supported, and a companion window.
Existing companions work offline. New daily packs use an online date
check. The album uses Simplified Chinese.
See /opt/pawcursor/NOTICE.txt for artwork attribution and permissions.

%install
mkdir -p "%{buildroot}"
cp -a "%{layout}/opt" "%{layout}/usr" "%{buildroot}/"

%files
/opt/pawcursor
/usr/bin/pawcursor
/usr/share/doc/pawcursor
/usr/share/applications/io.github.miniongk.PawCursor.desktop
/usr/share/icons/hicolor/256x256/apps/io.github.miniongk.PawCursor.png
