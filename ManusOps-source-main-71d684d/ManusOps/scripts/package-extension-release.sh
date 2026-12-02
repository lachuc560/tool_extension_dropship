#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
EXTENSION_ROOT="$ROOT/extension"
OUTPUT_DIR="$ROOT/releases"
VERSION="$(node -p "require('$EXTENSION_ROOT/package.json').version")"
RELEASE_ID="${1:-v${VERSION}-$(date -u +%Y%m%dT%H%M%SZ)}"

if [[ ! "$RELEASE_ID" =~ ^[A-Za-z0-9._-]+$ ]]; then
  echo "Release ID may contain only letters, numbers, dots, underscores, and dashes."
  exit 1
fi

if ! command -v zip >/dev/null 2>&1; then
  echo "zip is required to package the Chrome extension."
  exit 1
fi

STAGE_NAME="manusops-importer-extension-$RELEASE_ID"
STAGE="$OUTPUT_DIR/$STAGE_NAME"
ARCHIVE="$OUTPUT_DIR/$STAGE_NAME.zip"
CHECKSUM="$ARCHIVE.sha256"

mkdir -p "$OUTPUT_DIR"
if [[ -e "$STAGE" || -e "$ARCHIVE" ]]; then
  echo "Release already exists: $STAGE_NAME"
  exit 1
fi

cd "$EXTENSION_ROOT"
npm ci
npm test -- --run
npx tsc --noEmit
npm run build

mkdir -p "$STAGE/dist"
cp manifest.json popup.html popup.css README.md "$STAGE/"
cp dist/background.js dist/content.js dist/popup.js "$STAGE/dist/"

if find "$STAGE" -type l -print -quit | grep -q .; then
  echo "Release aborted: symbolic links are not allowed."
  exit 1
fi

if grep -rnE \
  '(sk-(proj-)?[A-Za-z0-9_-]{24,}|emk_live_[A-Za-z0-9_-]{12,}|xox[baprs]-[A-Za-z0-9-]{20,})' \
  "$STAGE" >/dev/null; then
  echo "Release aborted: a value resembling a live secret was found."
  exit 1
fi

(cd "$OUTPUT_DIR" && zip -qr "$STAGE_NAME.zip" "$STAGE_NAME")

if command -v shasum >/dev/null 2>&1; then
  (cd "$OUTPUT_DIR" && shasum -a 256 "$STAGE_NAME.zip") > "$CHECKSUM"
else
  (cd "$OUTPUT_DIR" && sha256sum "$STAGE_NAME.zip") > "$CHECKSUM"
fi

echo "Load unpacked folder: $STAGE"
echo "Extension archive:    $ARCHIVE"
echo "SHA-256 file:         $CHECKSUM"
