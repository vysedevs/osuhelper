#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -lt 2 ]; then
  echo "Usage: $0 <publish_dir> <output_appimage_path>" >&2
  exit 1
fi

PUBLISH_DIR="$(cd "$1" && pwd)"
OUTPUT_APPIMAGE="$2"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

BINARY_SRC=""
if [ -f "$PUBLISH_DIR/osu!helper" ]; then
  BINARY_SRC="$PUBLISH_DIR/osu!helper"
elif [ -f "$PUBLISH_DIR/osu-helper" ]; then
  BINARY_SRC="$PUBLISH_DIR/osu-helper"
else
  echo "Error: Could not find published binary in $PUBLISH_DIR" >&2
  exit 1
fi

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

APPDIR="$WORK_DIR/AppDir"
mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/icons/hicolor/512x512/apps" "$APPDIR/usr/share/applications"

cp "$BINARY_SRC" "$APPDIR/usr/bin/osu-helper"
chmod +x "$APPDIR/usr/bin/osu-helper"

cp "$SCRIPT_DIR/AppRun" "$APPDIR/AppRun"
chmod +x "$APPDIR/AppRun"

cp "$SCRIPT_DIR/osu-helper.desktop" "$APPDIR/osu-helper.desktop"
cp "$SCRIPT_DIR/osu-helper.desktop" "$APPDIR/usr/share/applications/osu-helper.desktop"

ICON_SRC="$REPO_ROOT/assets/osu-helper-icon.png"
if [ ! -f "$ICON_SRC" ]; then
  echo "Error: Missing icon at $ICON_SRC" >&2
  exit 1
fi
cp "$ICON_SRC" "$APPDIR/osu-helper.png"
cp "$ICON_SRC" "$APPDIR/.DirIcon"
cp "$ICON_SRC" "$APPDIR/usr/share/icons/hicolor/512x512/apps/osu-helper.png"

APPIMAGETOOL="${APPIMAGETOOL:-}"
if [ -z "$APPIMAGETOOL" ]; then
  APPIMAGETOOL="$WORK_DIR/appimagetool-x86_64.AppImage"
  curl -fsSL -o "$APPIMAGETOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
  chmod +x "$APPIMAGETOOL"
fi

mkdir -p "$(dirname "$OUTPUT_APPIMAGE")"
ARCH=x86_64 "$APPIMAGETOOL" --appimage-extract-and-run "$APPDIR" "$OUTPUT_APPIMAGE"
chmod +x "$OUTPUT_APPIMAGE"

ls -lh "$OUTPUT_APPIMAGE"
sha256sum "$OUTPUT_APPIMAGE"
