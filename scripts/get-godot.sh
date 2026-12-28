#!/usr/bin/env bash
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
#
# Fetches the pinned Godot for a Mac into .tools/, and the export templates for one
# target into Godot's own folder. Used by CI. The checksums are Godot's own, so a
# download that was changed or cut short is refused.
# Usage: scripts/get-godot.sh macos|windows
set -euo pipefail
cd "$(dirname "$0")/.."

from=https://github.com/godotengine/godot-builds/releases/download/4.8-stable
editor=Godot_v4.8-stable_mono_macos.arm64.zip
templates=Godot_v4.8-stable_mono_export_templates.tpz
case "$1" in
  macos) wanted=templates/macos.zip ;;
  windows) wanted='templates/windows_release_x86_64*' ;;
  *) echo "Usage: scripts/get-godot.sh macos|windows" >&2; exit 2 ;;
esac

work=$(mktemp -d)
curl -fsSL --retry 3 --parallel -o "$work/$editor" "$from/$editor" -o "$work/$templates" "$from/$templates"
(cd "$work" && shasum -a 512 -c - <<SUMS
bc0f45b37ae5ba971d2d679f6094801ed7dce044e8fe83d09079fc2d4ab5b0263a22b642e5a55c57ba5922b18028d0e52f60c13b9355bbcd8de11cf65961ef11  $editor
50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c  $templates
SUMS
)
mkdir -p .tools
ditto -x -k "$work/$editor" .tools
folder="$HOME/Library/Application Support/Godot/export_templates/4.8.stable.mono"
mkdir -p "$folder"
unzip -qoj "$work/$templates" templates/version.txt "$wanted" -d "$folder"
rm -rf "$work"
