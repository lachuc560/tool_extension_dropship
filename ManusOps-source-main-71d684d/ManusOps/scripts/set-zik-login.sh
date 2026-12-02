#!/usr/bin/env bash
# Ghi ZIK_EMAIL / ZIK_PASSWORD vào /opt/ebay-manager/.env trên VPS. Chạy TỪ MÁY MAC trong thư mục repo:
#   ./scripts/set-zik-login.sh            # chỉ ghi .env — lần deploy tới tự nạp
#   ./scripts/set-zik-login.sh --restart  # ghi rồi khởi động lại API ngay (dùng khi đổi mật khẩu sau này)
# Mật khẩu gõ ở chế độ ẩn, gửi qua SSH stdin dạng base64 (không nằm trên dòng lệnh), không in ra màn hình.
# Sau khi ghi, kiểm bằng mã băm rằng docker compose và bash (backup.sh có source .env) đọc ra đúng mật khẩu;
# sai thì trả lại .env cũ. (`compose config` in "$" thành "$$" nên phải đổi lại trước khi băm.)
set -euo pipefail

HOST="${DEPLOY_HOST:-root@207.148.118.241}"
REMOTE_DIR="${REMOTE_DIR:-/opt/ebay-manager}"
RESTART=0
case "${1:-}" in
  --restart) RESTART=1 ;;
  "") ;;
  *) echo "Tham số không hiểu: $1"; exit 1 ;;
esac

IFS= read -rp "Email đăng nhập ZIK: " EMAIL < /dev/tty
EMAIL="${EMAIL//[[:space:]]/}"
if [[ ! "$EMAIL" =~ ^[^@\'\\]+@[^@\'\\]+\.[^@\'\\]+$ ]]; then
  echo "Email không hợp lệ. Không ghi gì."
  exit 1
fi

PASS=""
for attempt in 1 2 3; do
  IFS= read -rsp "Mật khẩu ZIK (ẩn khi gõ, dán được, rồi Enter): " PASS < /dev/tty; echo
  if [[ -z "$PASS" ]]; then
    echo "  → chưa nhận được gì. Còn $((3-attempt)) lần."
  elif [[ "$PASS" == *"'"* || "$PASS" == *"\\"* || "$PASS" =~ [[:cntrl:]] ]]; then
    # .env được cả docker compose lẫn bash đọc; dấu nháy đơn / gạch chéo ngược hai bên hiểu khác nhau.
    echo "  → mật khẩu có dấu ' hoặc \\ — file .env không ghi an toàn được. Đổi mật khẩu ZIK rồi chạy lại."
    exit 1
  else
    break
  fi
  PASS=""
done
[[ -n "$PASS" ]] || { echo "Không nhận được mật khẩu. Không ghi gì."; exit 1; }
echo "  → đã nhận ${#PASS} ký tự."

E64="$(printf '%s' "$EMAIL" | base64 | tr -d '\n')"
P64="$(printf '%s' "$PASS" | base64 | tr -d '\n')"
SUM="$(printf '%s' "$PASS" | shasum -a 256 | cut -d' ' -f1)"
unset PASS

echo "==> Ghi vào $REMOTE_DIR/.env trên $HOST"
{
  printf 'E64=%s\nP64=%s\nSUM=%s\nRESTART=%s\nREMOTE_DIR=%s\n' "$E64" "$P64" "$SUM" "$RESTART" "$REMOTE_DIR"
  cat <<'REMOTE'
set -euo pipefail
cd "$REMOTE_DIR"
[ -f .env ] || { echo "Không thấy $REMOTE_DIR/.env"; exit 1; }
EMAIL="$(printf '%s' "$E64" | base64 -d)"
PASS="$(printf '%s' "$P64" | base64 -d)"
BAK=".env.bak.$(date -u +%Y%m%dT%H%M%SZ)"
cp .env "$BAK" && chmod 600 "$BAK"
{ grep -v -e '^ZIK_EMAIL=' -e '^ZIK_PASSWORD=' .env || true; printf "ZIK_EMAIL='%s'\nZIK_PASSWORD='%s'\n" "$EMAIL" "$PASS"; } > .env.new
chmod 600 .env.new
mv .env.new .env
unset PASS P64

hash_of() { tr -d '\n' | sha256sum | cut -d' ' -f1; }
VIA_COMPOSE="$(docker compose -f docker-compose.prod.yml --env-file .env config --format json </dev/null 2>/dev/null \
  | jq -r '(.services.api.environment.ZIK_PASSWORD // "") | gsub("\\$\\$"; "$")' | hash_of)"
VIA_BASH="$(bash -c 'set -a; source ./.env >/dev/null 2>&1; printf "%s" "${ZIK_PASSWORD:-}"' </dev/null | hash_of)"
if [ "$VIA_COMPOSE" != "$SUM" ] || [ "$VIA_BASH" != "$SUM" ]; then
  cp "$BAK" .env && chmod 600 .env
  echo "Kiểm tra sau khi ghi KHÔNG khớp (compose: $([ "$VIA_COMPOSE" = "$SUM" ] && echo ok || echo sai), bash: $([ "$VIA_BASH" = "$SUM" ] && echo ok || echo sai)). Đã trả lại .env cũ."
  exit 1
fi
echo "    Đã ghi ZIK_EMAIL=$EMAIL và ZIK_PASSWORD (ẩn). Docker và bash đọc đúng. Sao lưu: $BAK"

if [ "$RESTART" = "1" ]; then
  echo "==> Khởi động lại API"
  docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate --no-deps api </dev/null >/dev/null 2>&1
  for i in $(seq 1 30); do
    if docker compose -f docker-compose.prod.yml exec -T api curl -fsS http://127.0.0.1:8080/health </dev/null >/dev/null 2>&1; then
      echo "    API healthy. Xong."
      exit 0
    fi
    sleep 3
  done
  echo "    API chưa healthy. Xem: docker compose -f docker-compose.prod.yml logs --tail=50 api"
  exit 1
else
  echo "    Chưa khởi động lại API — lần deploy tới sẽ nạp. (Đổi mật khẩu sau này: chạy lại với --restart.)"
fi
REMOTE
} | ssh "$HOST" bash -s
