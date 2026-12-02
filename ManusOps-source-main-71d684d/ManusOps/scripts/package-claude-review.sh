#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if ! command -v rsync >/dev/null 2>&1; then
  echo "rsync is required to create the AI review package."
  exit 1
fi

RELEASE_ID="${1:-$(date -u +%Y%m%dT%H%M%SZ)}"
if [[ ! "$RELEASE_ID" =~ ^[A-Za-z0-9._-]+$ ]]; then
  echo "Release ID may contain only letters, numbers, dots, underscores, and dashes."
  exit 1
fi

OUTPUT_DIR="$ROOT/releases"
STAGE_NAME="ebay-manager-tool-AI-review-$RELEASE_ID"
ARCHIVE="$OUTPUT_DIR/$STAGE_NAME.tar.gz"
CHECKSUM="$ARCHIVE.sha256"
TEMP_ROOT="$(mktemp -d "${TMPDIR:-/tmp}/ebay-manager-AI-review.XXXXXX")"
STAGE="$TEMP_ROOT/$STAGE_NAME"
trap 'rm -rf "$TEMP_ROOT"' EXIT

mkdir -p "$OUTPUT_DIR" "$STAGE"
if [[ -e "$ARCHIVE" || -e "$CHECKSUM" ]]; then
  echo "Review package already exists: $STAGE_NAME"
  exit 1
fi

rsync -a \
  --include='/.env.example' \
  --include='/keys/.gitkeep' \
  --exclude='/.git/' \
  --exclude='/.ai/' \
  --exclude='/.codex/' \
  --exclude='/.env' \
  --exclude='/.env.*' \
  --exclude='/keys/*' \
  --exclude='/backups/' \
  --exclude='/releases/' \
  --exclude='**/bin/' \
  --exclude='**/obj/' \
  --exclude='**/node_modules/' \
  --exclude='**/dist/' \
  --exclude='**/coverage/' \
  --exclude='**/.vite/' \
  --exclude='**/TestResults/' \
  --exclude='/.DS_Store' \
  --exclude='**/.DS_Store' \
  --exclude='*.zip' \
  --exclude='*.tar.gz' \
  --exclude='/Dropship-Grok' \
  --exclude='/POD-Grok' \
  --exclude='/_luu-tru/' \
  --exclude='/Ebay-Manager-Grok-*/' \
  --exclude='/Tool-Grok/' \
  --exclude='/.agents/' \
  --exclude='/skills-lock.json' \
  --exclude='/docs/DOCTORX-COMPETITOR-AUDIT.md' \
  --exclude='/docs/screenshots/' \
  --exclude='/docs/SPEC-TINH-NANG.md' \
  --exclude='/docs/SPEC-UI-UX.md' \
  --exclude='/docs/UI-V7-DESIGN.md' \
  --exclude='/docs/UI-V7-HANDOFF.md' \
  --exclude='/docs/CHAY-THU-V1.md' \
  --exclude='/docs/DEPLOY.md' \
  --exclude='/PROMPT-*.md' \
  --exclude='/HANDOFF.md' \
  --exclude='/HANDOFF-AI.md' \
  --exclude='/HANDOFF-CODEX-NEXT.md' \
  --exclude='/HANDOFF-EXTENSION.md' \
  --exclude='/HANDOFF-UI-UX.md' \
  ./ "$STAGE/"

if find "$STAGE" -type l -print -quit | grep -q .; then
  echo "Review package aborted: symbolic links are not allowed."
  exit 1
fi

if find "$STAGE" -type f \( \
  -name '.env' -o \( -name '.env.*' ! -name '.env.example' \) -o -name '*.pem' -o -name '*.p12' -o \
  -name 'id_rsa' -o -path '*/keys/*' ! -name '.gitkeep' \
\) -print -quit | grep -q .; then
  echo "Review package aborted: a secret file was copied into staging."
  exit 1
fi

if rg -n --hidden \
  --glob '!*.lock' \
  --glob '!.env.example' \
  '(sk-(proj-)?[A-Za-z0-9_-]{24,}|emk_live_[A-Za-z0-9_-]{12,}|xox[baprs]-[A-Za-z0-9-]{20,})' \
  "$STAGE" >/dev/null; then
  echo "Review package aborted: a value resembling a live secret was found."
  exit 1
fi

COMMIT="unknown"
if command -v git >/dev/null 2>&1 && git rev-parse --verify HEAD >/dev/null 2>&1; then
  COMMIT="$(git rev-parse --short=12 HEAD)"
fi

printf '%s\n' \
  "Package: $STAGE_NAME" \
  "Generated (UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)" \
  "Source commit baseline: $COMMIT" \
  "Source snapshot includes uncommitted working-tree changes: yes" \
  "Secrets included: no" \
  "Start here: HANDOFF-AI-REVIEW.md" \
  "UI/UX handoff: HANDOFF-UI-UX-AI-REVIEW.md" \
  "Extension handoff: extension/HANDOFF-AI-REVIEW.md" \
  > "$STAGE/AI-REVIEW-MANIFEST.txt"

chmod +x "$STAGE"/scripts/*.sh
tar -czf "$ARCHIVE" -C "$TEMP_ROOT" "$STAGE_NAME"

if command -v shasum >/dev/null 2>&1; then
  (cd "$OUTPUT_DIR" && shasum -a 256 "$(basename "$ARCHIVE")") > "$CHECKSUM"
else
  (cd "$OUTPUT_DIR" && sha256sum "$(basename "$ARCHIVE")") > "$CHECKSUM"
fi

echo "AI review package: $ARCHIVE"
echo "SHA-256 file:         $CHECKSUM"
