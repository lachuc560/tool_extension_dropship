#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if ! command -v rsync >/dev/null 2>&1; then
  echo "rsync is required to create a release package."
  exit 1
fi

RELEASE_ID="${1:-$(date -u +%Y%m%dT%H%M%SZ)}"
OUTPUT_DIR="$ROOT/releases"
ARCHIVE="$OUTPUT_DIR/ebay-manager-server-$RELEASE_ID.tar.gz"
CHECKSUM="$ARCHIVE.sha256"
TEMP_ROOT="$(mktemp -d "${TMPDIR:-/tmp}/ebay-manager-release.XXXXXX")"
STAGE="$TEMP_ROOT/Ebay-Manager-Grok"
trap 'rm -rf "$TEMP_ROOT"' EXIT

mkdir -p "$OUTPUT_DIR" "$STAGE"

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
  --exclude='/media/' \
  --exclude='/src/EbayManager.Api/media/' \
  --exclude='/releases/' \
  --exclude='**/bin/' \
  --exclude='**/obj/' \
  --exclude='**/node_modules/' \
  --exclude='**/dist/' \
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
  --exclude='/docs/plans/' \
  --exclude='/docs/superpowers/' \
  --exclude='/PROMPT-*.md' \
  --exclude='/HANDOFF*.md' \
  --exclude='**/HANDOFF*.md' \
  ./ "$STAGE/"

if find "$STAGE" -type l -print -quit | grep -q .; then
  echo "Release aborted: symbolic links are not allowed in the server package."
  exit 1
fi

if find "$STAGE" -type f \( -name '.env' -o -path '*/keys/*' ! -name '.gitkeep' \) -print -quit | grep -q .; then
  echo "Release aborted: a secret file was copied into the staging folder."
  exit 1
fi

SECRET_PATTERN='(sk-(proj-)?[A-Za-z0-9_-]{24,}|emk_live_[A-Za-z0-9_-]{12,}|xox[baprs]-[A-Za-z0-9-]{20,})'
if command -v rg >/dev/null 2>&1; then
  secret_hit="$(rg -n --hidden --glob '!*.lock' --glob '!.env.example' "$SECRET_PATTERN" "$STAGE" || true)"
else
  # Máy không có ripgrep: dùng grep để bước quét không bị bỏ qua âm thầm.
  secret_hit="$(grep -rnE --exclude='*.lock' --exclude='.env.example' "$SECRET_PATTERN" "$STAGE" || true)"
fi
if [[ -n "$secret_hit" ]]; then
  echo "Release aborted: a value resembling a live secret was found."
  exit 1
fi

COMMIT="unknown"
if command -v git >/dev/null 2>&1 && git rev-parse --verify HEAD >/dev/null 2>&1; then
  COMMIT="$(git rev-parse --short=12 HEAD)"
fi

cat > "$STAGE/RELEASE-MANIFEST.txt" <<EOF
Release: $RELEASE_ID
Generated (UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)
Source commit: $COMMIT
Secrets included: no
Deployment guide: docs/DEPLOY-SERVER.md
EOF

chmod +x "$STAGE"/scripts/*.sh
# macOS bsdtar mặc định nhét AppleDouble (._*) vào gói; GNU tar trên Linux giải nén thành file thật
# và dotnet/npm build lỗi "binary file". Tắt hẳn và loại mọi ._* / .DS_Store.
find "$STAGE" \( -name '._*' -o -name '.DS_Store' \) -delete
COPYFILE_DISABLE=1 tar --exclude='._*' --exclude='.DS_Store' -czf "$ARCHIVE" -C "$TEMP_ROOT" Ebay-Manager-Grok

if tar -tzf "$ARCHIVE" | grep -q '/\._'; then
  echo "Release aborted: AppleDouble (._*) entries found in the archive."
  exit 1
fi

if command -v shasum >/dev/null 2>&1; then
  (cd "$OUTPUT_DIR" && shasum -a 256 "$(basename "$ARCHIVE")") > "$CHECKSUM"
else
  (cd "$OUTPUT_DIR" && sha256sum "$(basename "$ARCHIVE")") > "$CHECKSUM"
fi

echo "Release package: $ARCHIVE"
echo "SHA-256 file:   $CHECKSUM"
