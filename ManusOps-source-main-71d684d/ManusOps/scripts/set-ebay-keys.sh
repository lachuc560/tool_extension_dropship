#!/usr/bin/env bash
# Nhập eBay Production keyset và chuyển app sang Production.
# Chạy TRÊN SERVER: ./scripts/set-ebay-keys.sh — sẽ hỏi từng giá trị, không hiện secret.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
[[ -f .env ]] || { echo "Thiếu .env — chạy generate-vps-env.sh trước."; exit 1; }

valid() { [[ "$1" =~ ^[A-Za-z0-9._~-]+$ ]]; }

# Đọc một giá trị, thử lại tối đa 3 lần nếu rỗng/sai ký tự.
# Secret đọc ở chế độ ẩn nhưng in lại độ dài + 4 ký tự đầu/cuối để người dùng tự đối chiếu.
ask() { # ask VAR_NAME "Nhãn" hidden|plain
  local __var="$1" label="$2" mode="$3" value=""
  for attempt in 1 2 3; do
    if [[ "$mode" == "hidden" ]]; then
      read -rsp "$label (ẩn khi gõ, dán được): " value < /dev/tty; echo
    else
      read -rp "$label: " value < /dev/tty
    fi
    value="${value//[[:space:]]/}"
    if [[ -z "$value" ]]; then
      echo "  → chưa nhận được gì. Thử dán lại (Cmd+V rồi Enter). Còn $((3-attempt)) lần."
      continue
    fi
    if ! valid "$value"; then
      echo "  → có ký tự lạ (dấu cách/nháy?). Thử lại. Còn $((3-attempt)) lần."
      continue
    fi
    if [[ "$mode" == "hidden" ]]; then
      echo "  → đã nhận ${#value} ký tự: ${value:0:4}…${value: -4}"
      # Cert ID eBay dài 36 ký tự và chỉ chứa "PRD-"/"SBX-" một lần.
      # Dán 2 lần (hay gặp vì ô ẩn không hiện chữ) sẽ ra 72 ký tự — chặn tại đây.
      local marks
      marks=$(grep -o -E 'PRD-|SBX-' <<< "$value" | wc -l | tr -d ' ')
      if [[ "$marks" -gt 1 ]]; then
        echo "  → có vẻ bạn dán 2 lần (thấy $marks lần \"PRD-\"). Dán MỘT lần rồi Enter. Còn $((3-attempt)) lần."
        continue
      fi
      if [[ ${#value} -lt 30 || ${#value} -gt 45 ]]; then
        echo "  → độ dài ${#value} không giống Cert ID (thường 36). Kiểm tra rồi dán lại. Còn $((3-attempt)) lần."
        continue
      fi
    fi
    printf -v "$__var" '%s' "$value"
    return 0
  done
  echo "Không nhận được giá trị hợp lệ sau 3 lần. Nếu Terminal không dán được vào ô ẩn,"
  echo "chạy lại với: SHOW_SECRET=1 $0   (secret sẽ hiện trên màn hình — chỉ làm khi không ai nhìn)"
  exit 1
}

SECRET_MODE=hidden
[[ -n "${SHOW_SECRET:-}" ]] && SECRET_MODE=plain

ask CLIENT_ID     "eBay Client ID (App ID)"        plain
ask CLIENT_SECRET "eBay Client Secret (Cert ID)"   "$SECRET_MODE"
ask RU_NAME       "eBay RuName (Redirect URL name)" plain

cp .env ".env.bak.$(date -u +%Y%m%dT%H%M%SZ)" && chmod 600 .env.bak.*

set_kv() { # set_kv KEY VALUE
  if grep -q "^$1=" .env; then
    sed -i "s|^$1=.*|$1=$2|" .env
  else
    echo "$1=$2" >> .env
  fi
}

set_kv EBAY_CLIENT_ID "$CLIENT_ID"
set_kv EBAY_CLIENT_SECRET "$CLIENT_SECRET"
set_kv EBAY_RU_NAME "$RU_NAME"
set_kv EBAY_ENVIRONMENT "Production"
set_kv ALLOW_EBAY_PRODUCTION "true"
chmod 600 .env

echo "Đã lưu. Khởi động lại API..."
docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate api >/dev/null
for i in $(seq 1 30); do
  if docker compose -f docker-compose.prod.yml exec -T api curl -fsS http://127.0.0.1:8080/health >/dev/null 2>&1; then
    echo "API healthy — app đã ở chế độ PRODUCTION. Vào web bấm 'Kết nối shop'."
    exit 0
  fi
  sleep 3
done
echo "API chưa healthy sau 90s — xem log: docker compose -f docker-compose.prod.yml logs --tail=50 api"
exit 1
