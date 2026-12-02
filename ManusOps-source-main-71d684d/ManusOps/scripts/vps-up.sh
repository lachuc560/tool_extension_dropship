#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ ! -f .env ]]; then
  echo "Missing .env. Run: ./scripts/generate-vps-env.sh https://YOUR_DOMAIN admin@congty.com"
  exit 1
fi

if ! command -v docker >/dev/null 2>&1; then
  echo "Docker is not installed. See docs/VPS.md step 2."
  exit 1
fi

mkdir -p keys backups

# Mỗi lần nâng phiên bản trên máy chủ đang chạy đều có một bản sao lưu trước khi
# build image mới và chạy migration. Lần cài đầu tiên chưa có Postgres nên bỏ qua.
if [[ -n "$(docker compose -f docker-compose.prod.yml --env-file .env ps --status running -q postgres 2>/dev/null)" ]]; then
  echo "Creating a pre-update backup..."
  ./scripts/vps-backup.sh
fi

docker compose -f docker-compose.prod.yml --env-file .env config --quiet
docker compose -f docker-compose.prod.yml --env-file .env up -d --build
# Caddyfile là bind-mount một file: khi rsync/giải nén thay file (inode mới), container cũ vẫn
# giữ file cũ và "caddy reload" không thấy thay đổi. Tạo lại caddy (gián đoạn ~3s) cho chắc.
docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate --no-deps caddy
echo
echo "Waiting for health..."
for i in $(seq 1 40); do
  if docker compose -f docker-compose.prod.yml exec -T api curl -fsS http://127.0.0.1:8080/health >/dev/null 2>&1; then
    echo "App is healthy. Open the PUBLIC_URL from .env"
    docker compose -f docker-compose.prod.yml ps
    exit 0
  fi
  sleep 3
done

echo "Health check did not pass yet. Run: docker compose -f docker-compose.prod.yml logs --tail=80"
exit 1
