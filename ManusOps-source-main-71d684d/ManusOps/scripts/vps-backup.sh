#!/usr/bin/env bash
set -euo pipefail
umask 077

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
BACKUP_ROOT="${BACKUP_DIR:-$ROOT/backups}"
DEST="$BACKUP_ROOT/$STAMP"
mkdir -p "$DEST"
chmod 700 "$BACKUP_ROOT" "$DEST"

docker compose -f docker-compose.prod.yml --env-file .env exec -T postgres \
  sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -F c' > "$DEST/ebay_manager.dump"

if [[ -f keys/token-encryption.key ]]; then
  cp keys/token-encryption.key "$DEST/token-encryption.key"
  chmod 600 "$DEST/token-encryption.key"
fi
if [[ -f keys/ai-keys.json ]]; then
  # Khóa AI dán trong AI Studio (đã mã hóa bằng token-encryption.key ở trên).
  cp keys/ai-keys.json "$DEST/ai-keys.json"
  chmod 600 "$DEST/ai-keys.json"
fi
cp .env "$DEST/env.backup"
chmod 600 "$DEST/env.backup" "$DEST/ebay_manager.dump"

if [[ -d media ]]; then
  # Ảnh AI Studio (mockup ảnh chính, template, thư viện ảnh). Chỉ giữ bản nén media của 7 lần sao lưu gần nhất (ảnh có thể nặng).
  tar -czf "$DEST/media.tar.gz" -C "$ROOT" media
  chmod 600 "$DEST/media.tar.gz"
  find "$BACKUP_ROOT" -mindepth 2 -maxdepth 2 -name media.tar.gz -printf '%T@ %p\n' 2>/dev/null | sort -rn | tail -n +8 | cut -d' ' -f2- | xargs -r rm -f
fi

echo "Backup saved to $DEST"
echo "Keep this folder private. It contains the database and encryption key."
