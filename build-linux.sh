#!/usr/bin/env bash
# SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
# Copyright (c) 2026 hmodymac8-droid
#
# Build PC Butler for Linux (x64): a .deb for Ubuntu, Debian, Mint and the like, and a
# .tar.gz that runs anywhere once unpacked. Both are self-contained (no .NET needed).
#
# Needs: the .NET 10 SDK (dotnet on PATH, or DOTNET=/path/to/dotnet) and dpkg-deb.
#
#   ./build-linux.sh            -> dist/linux/pcbutler_<version>_amd64.deb and PCButler-linux-x64.tar.gz
set -euo pipefail

root="$(cd "$(dirname "$0")" && pwd)"
dotnet="${DOTNET:-dotnet}"
version="$(sed -n 's/.*Version = "\([^"]*\)".*/\1/p' "$root/src/PCButler.Core/AppInfo.cs" | head -1)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
out="$root/dist/linux"
mkdir -p "$out"

echo "PC Butler $version for Linux"
# No EnableCompressionInSingleFile: a compressed program unpacks all its code into memory at
# every start (about 30 MB more while running). The .deb and .tar.gz are compressed anyway.
"$dotnet" publish "$root/src/PCButler.Linux/PCButler.Linux.csproj" -c Release -r linux-x64 --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:DebugType=None -p:Version="$version" -o "$work/publish"

# --- the .deb ---
deb="$work/deb"
mkdir -p "$deb/DEBIAN" "$deb/opt/pcbutler" "$deb/usr/bin" "$deb/usr/share/applications" "$deb/usr/share/icons/hicolor/512x512/apps"
install -m 755 "$work/publish/pcbutler" "$deb/opt/pcbutler/pcbutler"
ln -s /opt/pcbutler/pcbutler "$deb/usr/bin/pcbutler"
install -m 644 "$root/src/PCButler.Ui/icon.png" "$deb/usr/share/icons/hicolor/512x512/apps/pcbutler.png"
cat > "$deb/usr/share/applications/pcbutler.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=PC Butler
Comment=Sort, clean, search, share and protect your files
Comment[ar]=افرز ملفاتك ونظّفها وابحث فيها وشاركها واحمها
Exec=/opt/pcbutler/pcbutler %F
Icon=pcbutler
Terminal=false
Categories=Utility;FileTools;Network;
Keywords=sort;duplicates;cleaner;vault;courier;transfer;
StartupWMClass=pcbutler
EOF
size="$(du -sk "$deb" | cut -f1)"
cat > "$deb/DEBIAN/control" <<EOF
Package: pcbutler
Version: $version
Section: utils
Priority: optional
Architecture: amd64
Installed-Size: $size
Depends: libc6, libfontconfig1, libx11-6, libice6, libsm6, libicu76 | libicu74 | libicu72 | libicu71 | libicu70 | libicu67 | libicu66
Maintainer: PC Butler <hmodymac8-droid@users.noreply.github.com>
Homepage: https://github.com/hmodymac8-droid/PC-Butler
Description: PC Butler for Linux
 Sorts Downloads, finds duplicates, cleans caches, searches files, sends files
 to your other PCs and phone (Courier), keeps clipboard history and an
 encrypted vault. English and Arabic.
EOF
rm -f "$out"/pcbutler_*_amd64.deb
dpkg-deb --root-owner-group -Zxz --build "$deb" "$out/pcbutler_${version}_amd64.deb"

# --- the portable .tar.gz ---
portable="$work/PCButler"
mkdir -p "$portable"
install -m 755 "$work/publish/pcbutler" "$portable/pcbutler"
install -m 644 "$root/src/PCButler.Ui/icon.png" "$portable/pcbutler.png"
cat > "$portable/README.txt" <<EOF
PC Butler $version for Linux (x64)

Run it:   ./pcbutler
Needs a desktop (X11, or Wayland with XWayland) and the ICU library (libicu), which nearly every desktop Linux has.

On Ubuntu, Debian or Mint the .deb file installs it with a menu entry instead.
EOF
tar -C "$work" -czf "$out/PCButler-linux-x64.tar.gz" PCButler

ls -la "$out"
