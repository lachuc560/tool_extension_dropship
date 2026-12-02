#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [ -f .env ]; then
  set -a
  # shellcheck disable=SC1091
  source .env
  set +a
fi

STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
DEST="${BACKUP_DIR:-$ROOT/backups}/$STAMP"
mkdir -p "$DEST"

export PGPASSWORD="${POSTGRES_PASSWORD:?POSTGRES_PASSWORD missing}"
HOST="${POSTGRES_HOST:-localhost}"
PORT="${POSTGRES_PORT:-5432}"
DB="${POSTGRES_DB:-ebay_manager}"
USER_NAME="${POSTGRES_USER:-ebay}"

pg_dump -h "$HOST" -p "$PORT" -U "$USER_NAME" -d "$DB" --format=custom --file="$DEST/ebay_manager.dump"
cp keys/token-encryption.key "$DEST/token-encryption.key" 2>/dev/null || true

echo "Backup saved to $DEST"
echo "Restore: pg_restore -h $HOST -p $PORT -U $USER_NAME -d $DB --clean $DEST/ebay_manager.dump"
echo "Keep token-encryption.key with the dump. If you lose the key, eBay tokens cannot be decrypted."
