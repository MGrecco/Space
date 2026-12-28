#!/usr/bin/env bash
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
#
# Makes a playable build, with the game's ships and missions beside it, as a zip
# in build/. Run it on a Mac, with Godot's export templates installed.
# Usage: GODOT=/path/to/Godot scripts/export.sh macos|windows
set -euo pipefail
cd "$(dirname "$0")/.."

target=$1
out="$PWD/build/$target"
rm -rf "$out"
mkdir -p "$out"

"$GODOT" --headless --path game --import
case "$target" in
  macos)
    "$GODOT" --headless --path game --export-release macOS "$out/First Light.app"
    app="$out/First Light.app"
    test -x "$app/Contents/MacOS/First Light"
    cp -R content "$app/Contents/Resources/content"
    # Adding files breaks the seal, so the app is signed again. This is a local
    # signature, not an Apple developer's: a Mac asks before opening a download.
    codesign --force --deep --preserve-metadata=entitlements --sign - "$app"
    codesign --verify --deep --strict "$app"
    (cd "$out" && ditto -c -k --keepParent "First Light.app" ../first-light-macos.zip)
    ;;
  windows)
    mkdir "$out/First Light"
    "$GODOT" --headless --path game --export-release Windows "$out/First Light/First Light.exe"
    test -s "$out/First Light/First Light.exe"
    cp -R content "$out/First Light/content"
    (cd "$out" && zip -qr ../first-light-windows.zip "First Light")
    ;;
  *) echo "Usage: scripts/export.sh macos|windows" >&2; exit 2 ;;
esac
ls -lh build/*.zip
