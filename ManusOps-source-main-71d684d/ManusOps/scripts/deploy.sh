#!/usr/bin/env bash
# Deploy manusops.com bằng MỘT lệnh, chạy từ máy Mac trong thư mục repo:
#   ./scripts/deploy.sh            # đóng gói từ working tree hiện tại rồi deploy
#   ./scripts/deploy.sh --sync     # như trên, và sau khi lên thì kích đồng bộ đơn + tài chính + tin nhắn cho mọi cửa hàng
#   ./scripts/deploy.sh --sql scripts/x.sql   # chạy thêm file SQL sau khi lên (lặp được nhiều lần)
# Script: package-server-release.sh → scp gói + sha256 → trên VPS: kiểm sha, sao lưu mã nguồn cũ (600, chỉ root),
# giải nén, rsync --delete (giữ .env, keys/, backups/, media/), vps-up.sh (tự backup DB + migration + tạo lại caddy),
# chạy SQL hậu kỳ nếu có, rồi kiểm /health và mã bundle SPA. Không in secret.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
HOST="${DEPLOY_HOST:-root@207.148.118.241}"
SITE="${DEPLOY_SITE:-https://manusops.com}"
REMOTE_DIR="/opt/ebay-manager"
STAGE_DIR="/root/releases"
SYNC_AFTER=0
SQL_FILES=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --sync) SYNC_AFTER=1; shift ;;
    --sql) SQL_FILES+=("$2"); shift 2 ;;
    *) echo "Tham số không hiểu: $1"; exit 1 ;;
  esac
done

echo "==> 1/6 Đóng gói"
PKG_LINE="$(./scripts/package-server-release.sh | grep '^Release package:')"
PKG="${PKG_LINE#Release package: }"
NAME="$(basename "$PKG")"
ID="${NAME#ebay-manager-server-}"; ID="${ID%.tar.gz}"
echo "    $NAME"

echo "==> 2/6 Đẩy lên $HOST"
scp -q "$PKG" "$PKG.sha256" "$HOST:$STAGE_DIR/"

echo "==> 3/6 Cập nhật trên VPS (tự sao lưu, build ~10 phút)"
ssh "$HOST" "set -euo pipefail
cd $STAGE_DIR
sha256sum -c $NAME.sha256 >/dev/null
tar --exclude=ebay-manager/backups --exclude=ebay-manager/media -czf pre-$ID-src.tar.gz -C /opt ebay-manager && chmod 600 pre-$ID-src.tar.gz
rm -rf up-$ID && mkdir up-$ID && tar -xzf $NAME -C up-$ID 2>/dev/null
rsync -a --delete --exclude=.env --exclude=keys/ --exclude=backups/ --exclude=media/ up-$ID/Ebay-Manager-Grok/ $REMOTE_DIR/
cd $REMOTE_DIR && chmod +x scripts/*.sh
./scripts/vps-up.sh > $STAGE_DIR/deploy-$ID.log 2>&1 || { tail -40 $STAGE_DIR/deploy-$ID.log; exit 1; }
rm -rf $STAGE_DIR/up-$ID
tail -3 $STAGE_DIR/deploy-$ID.log"

if [[ ${#SQL_FILES[@]} -gt 0 ]]; then
  echo "==> 4/6 Chạy SQL hậu kỳ"
  for f in "${SQL_FILES[@]}"; do
    echo "    $f"
    ssh "$HOST" "cd $REMOTE_DIR && docker compose -f docker-compose.prod.yml exec -T postgres sh -c 'psql -U \$POSTGRES_USER -d \$POSTGRES_DB -v ON_ERROR_STOP=1' < $f" | tail -8
  done
else
  echo "==> 4/6 Không có SQL hậu kỳ"
fi

echo "==> 5/6 Kiểm tra"
curl -fsS "$SITE/health" >/dev/null && echo "    /health OK"
SERVED="$(curl -fsS "$SITE/" | grep -o 'assets/index-[A-Za-z0-9_-]*\.js' | head -1)"
LOCAL="$(ls frontend/dist/assets/ 2>/dev/null | grep '^index-.*\.js$' | head -1 || true)"
echo "    bundle đang phục vụ: ${SERVED#assets/}  (local: ${LOCAL:-?})"
ssh "$HOST" "grep -E 'Release|commit' $REMOTE_DIR/RELEASE-MANIFEST.txt | sed 's/^/    /'"

if [[ $SYNC_AFTER -eq 1 ]]; then
  echo "==> 6/6 Kích kéo lại đơn 90 ngày + tài chính + tin nhắn (scripts/kick-full-sync.sql)"
  ssh "$HOST" "cd $REMOTE_DIR && docker compose -f docker-compose.prod.yml exec -T postgres sh -c 'psql -U \$POSTGRES_USER -d \$POSTGRES_DB -v ON_ERROR_STOP=1' < scripts/kick-full-sync.sql" | tail -3
  echo "    job định kỳ sẽ kéo trong 5 phút (đơn, tin) và tối đa 1 giờ (tài chính); dữ liệu cũ tự xếp lại"
else
  echo "==> 6/6 Bỏ qua kích đồng bộ (thêm --sync nếu muốn)"
fi
echo "Xong: $NAME"
