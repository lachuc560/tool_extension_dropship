#!/usr/bin/env bash
# Ghi khóa API của dịch vụ AI (AI Studio viết title / mô tả) vào /opt/ebay-manager/.env trên VPS rồi khởi động lại API. Chạy TỪ MÁY MAC trong thư mục repo:
#   ./scripts/set-ai-key.sh deepseek     # DEEPSEEK_API_KEY (mặc định trong AI Studio)
#   ./scripts/set-ai-key.sh openai       # OPENAI_API_KEY
#   thêm --no-restart để chỉ ghi .env (lần deploy tới tự nạp)
# Khóa gõ / dán ở chế độ ẩn, gửi qua SSH stdin dạng base64 (không nằm trên dòng lệnh), không in ra màn hình.
# Sau khi ghi, kiểm bằng mã băm rằng docker compose và bash đọc ra đúng khóa; sai thì trả lại .env cũ.
set -euo pipefail

HOST="${DEPLOY_HOST:-root@207.148.118.241}"
REMOTE_DIR="${REMOTE_DIR:-/opt/ebay-manager}"
PROVIDER="${1:-}"
RESTART=1
[[ "${2:-}" == "--no-restart" ]] && RESTART=0
case "$PROVIDER" in
  deepseek) VAR=DEEPSEEK_API_KEY; LABEL="DeepSeek (platform.deepseek.com → API keys)" ;;
  openai) VAR=OPENAI_API_KEY; LABEL="OpenAI (platform.openai.com → API keys)" ;;
  *) echo "Dùng: ./scripts/set-ai-key.sh deepseek|openai [--no-restart]"; exit 1 ;;
esac

KEY=""
for attempt in 1 2 3; do
  IFS= read -rsp "Khóa $LABEL (ẩn khi gõ, dán được, rồi Enter): " KEY < /dev/tty; echo
  KEY="${KEY//[[:space:]]/}"
  if [[ -z "$KEY" ]]; then
    echo "  → chưa nhận được gì. Còn $((3-attempt)) lần."
  elif [[ ! "$KEY" =~ ^[A-Za-z0-9._-]{20,300}$ ]]; then
    echo "  → khóa có ký tự lạ hoặc quá ngắn (khóa thật chỉ gồm chữ, số, - _ .). Còn $((3-attempt)) lần."
    KEY=""
  else
    break
  fi
done
[[ -n "$KEY" ]] || { echo "Không nhận được khóa hợp lệ. Không ghi gì."; exit 1; }
echo "  → đã nhận ${#KEY} ký tự."

K64="$(printf '%s' "$KEY" | base64 | tr -d '\n')"
SUM="$(printf '%s' "$KEY" | shasum -a 256 | cut -d' ' -f1)"
unset KEY

echo "==> Ghi $VAR vào $REMOTE_DIR/.env trên $HOST"
{
  printf 'K64=%q\nSUM=%q\nVAR=%q\nRESTART=%q\nREMOTE_DIR=%q\n' "$K64" "$SUM" "$VAR" "$RESTART" "$REMOTE_DIR"
  cat <<'REMOTE'
set -euo pipefail
cd "$REMOTE_DIR"
[ -f .env ] || { echo "Không thấy $REMOTE_DIR/.env"; exit 1; }
KEY="$(printf '%s' "$K64" | base64 -d)"
BAK=".env.bak.$(date -u +%Y%m%dT%H%M%SZ)"
cp .env "$BAK" && chmod 600 "$BAK"
{ grep -v -e "^$VAR=" .env || true; printf "%s='%s'\n" "$VAR" "$KEY"; } > .env.new
chmod 600 .env.new
mv .env.new .env
unset KEY K64

hash_of() { tr -d '\n' | sha256sum | cut -d' ' -f1; }
# Lệnh kiểm lỗi (jq / compose hỏng) → băm rỗng → không khớp → trả lại .env cũ (không thoát giữa chừng vì set -e).
VIA_COMPOSE="$( { docker compose -f docker-compose.prod.yml --env-file .env config --format json </dev/null 2>/dev/null \
  | jq -r --arg v "$VAR" '(.services.api.environment[$v] // "") | gsub("\\$\\$"; "$")'; } 2>/dev/null | hash_of || true)"
VIA_BASH="$( { VAR="$VAR" bash -c 'set -a; source ./.env >/dev/null 2>&1; printf "%s" "${!VAR:-}"' </dev/null; } | hash_of || true)"
if [ "$VIA_COMPOSE" != "$SUM" ] || [ "$VIA_BASH" != "$SUM" ]; then
  cp "$BAK" .env && chmod 600 .env
  echo "Kiểm tra sau khi ghi KHÔNG khớp (compose: $([ "$VIA_COMPOSE" = "$SUM" ] && echo ok || echo sai), bash: $([ "$VIA_BASH" = "$SUM" ] && echo ok || echo sai)). Đã trả lại .env cũ."
  exit 1
fi
echo "    Đã ghi $VAR (ẩn). Docker và bash đọc đúng. Sao lưu: $BAK"

if [ "$RESTART" = "1" ]; then
  echo "==> Khởi động lại API"
  docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate --no-deps api </dev/null >/dev/null 2>&1
  for i in $(seq 1 30); do
    if docker compose -f docker-compose.prod.yml exec -T api curl -fsS http://127.0.0.1:8080/health </dev/null >/dev/null 2>&1; then
      echo "    API healthy. Mở AI Studio → Cài đặt AI: dịch vụ sẽ hiện \"Đã có khóa\"."
      exit 0
    fi
    sleep 3
  done
  echo "    API chưa healthy. Xem: docker compose -f docker-compose.prod.yml logs --tail=50 api"
  exit 1
else
  echo "    Chưa khởi động lại API — lần deploy tới sẽ nạp."
fi
REMOTE
} | ssh "$HOST" bash -s
