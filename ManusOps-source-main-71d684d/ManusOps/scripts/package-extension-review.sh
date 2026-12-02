#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
EXTENSION_ROOT="$ROOT/extension"
OUTPUT_DIR="$ROOT/releases"
VERSION="$(node -p "require('$EXTENSION_ROOT/package.json').version")"
RELEASE_ID="${1:-$(date -u +%Y%m%dT%H%M%SZ)}"

if [[ ! "$RELEASE_ID" =~ ^[A-Za-z0-9._-]+$ ]]; then
  echo "Release ID may contain only letters, numbers, dots, underscores, and dashes."
  exit 1
fi

if ! command -v rsync >/dev/null 2>&1 || ! command -v zip >/dev/null 2>&1; then
  echo "rsync and zip are required to create the Extension source package."
  exit 1
fi

STAGE_NAME="manusops-extension-source-v$VERSION-$RELEASE_ID"
ARCHIVE="$OUTPUT_DIR/$STAGE_NAME.zip"
CHECKSUM="$ARCHIVE.sha256"
TEMP_ROOT="$(mktemp -d "${TMPDIR:-/tmp}/manusops-extension-review.XXXXXX")"
STAGE="$TEMP_ROOT/$STAGE_NAME"
trap 'rm -rf "$TEMP_ROOT"' EXIT

mkdir -p "$OUTPUT_DIR" "$STAGE"
if [[ -e "$ARCHIVE" || -e "$CHECKSUM" ]]; then
  echo "Extension review package already exists: $STAGE_NAME"
  exit 1
fi

cd "$EXTENSION_ROOT"
npm ci
npm test -- --run
npx tsc --noEmit
npm run build

rsync -a \
  --exclude='/.env' \
  --exclude='/.env.*' \
  --exclude='/node_modules/' \
  --exclude='/coverage/' \
  --exclude='/.DS_Store' \
  --exclude='*.zip' \
  --exclude='*.tar.gz' \
  ./ "$STAGE/"

cp "$ROOT/AGENTS.md" "$STAGE/AGENTS.md"
cp "$ROOT/docs/superpowers/plans/2026-09-06-extension-AI-completion.md" \
  "$STAGE/AI-COMPLETION-PLAN.md"

if find "$STAGE" -type l -print -quit | grep -q .; then
  echo "Extension review package aborted: symbolic links are not allowed."
  exit 1
fi

if find "$STAGE" -type f \( \
  -name '.env' -o -name '.env.*' -o -name '*.pem' -o -name '*.p12' -o -name 'id_rsa' \
\) -print -quit | grep -q .; then
  echo "Extension review package aborted: a secret file was copied into staging."
  exit 1
fi

if grep -rnE \
  --glob '!*.lock' \
  '(sk-(proj-)?[A-Za-z0-9_-]{24,}|emk_live_[A-Za-z0-9_-]{12,}|xox[baprs]-[A-Za-z0-9-]{20,})' \
  "$STAGE" >/dev/null; then
  echo "Extension review package aborted: a value resembling a live secret was found."
  exit 1
fi

COMMIT="unknown"
cd "$ROOT"
if command -v git >/dev/null 2>&1 && git rev-parse --verify HEAD >/dev/null 2>&1; then
  COMMIT="$(git rev-parse --short=12 HEAD)"
fi

printf '%s\n' \
  "Package: $STAGE_NAME" \
  "Generated (UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)" \
  "Extension version: $VERSION" \
  "Source commit baseline: $COMMIT" \
  "Includes TypeScript source, tests and built dist: yes" \
  "Secrets included: no" \
  "Start here: HANDOFF-AI-REVIEW.md" \
  "Completion plan: AI-COMPLETION-PLAN.md" \
  > "$STAGE/EXTENSION-REVIEW-MANIFEST.txt"

(cd "$TEMP_ROOT" && zip -qr "$ARCHIVE" "$STAGE_NAME")
unzip -tq "$ARCHIVE"

if command -v shasum >/dev/null 2>&1; then
  (cd "$OUTPUT_DIR" && shasum -a 256 "$(basename "$ARCHIVE")") > "$CHECKSUM"
else
  (cd "$OUTPUT_DIR" && sha256sum "$(basename "$ARCHIVE")") > "$CHECKSUM"
fi

echo "Extension source package: $ARCHIVE"
echo "SHA-256 file:           $CHECKSUM"
