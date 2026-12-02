#!/usr/bin/env bash
# Chỉ cập nhật EBAY_CLIENT_SECRET rồi khởi động lại API.
# Dùng khi Client ID / RuName trong .env đã đúng, chỉ cần sửa Cert ID.
set -eu

cd /opt/ebay-manager

printf 'Dan Cert ID (36 ky tu) roi Enter. Man hinh khong hien chu: '
IFS= read -rs SECRET < /dev/tty
printf '\n'

SECRET=$(printf '%s' "$SECRET" | tr -d '[:space:]')
LEN=${#SECRET}
echo "Da nhan $LEN ky tu: ${SECRET%"${SECRET#????}"}...${SECRET#"${SECRET%????}"}"

if [ "$LEN" -lt 30 ] || [ "$LEN" -gt 45 ]; then
  echo "Do dai khong hop le (Cert ID thuong 36). Khong ghi gi. Chay lai."
  exit 1
fi
case "$SECRET" in
  *PRD-*PRD-*|*SBX-*SBX-*) echo "Co ve dan 2 lan. Khong ghi gi. Chay lai, dan MOT lan."; exit 1 ;;
esac
case "$SECRET" in
  *[!A-Za-z0-9._~-]*) echo "Co ky tu la. Khong ghi gi. Chay lai."; exit 1 ;;
esac

cp .env ".env.bak.$(date -u +%Y%m%dT%H%M%SZ)"
chmod 600 .env.bak.* 2>/dev/null || true

grep -v '^EBAY_CLIENT_SECRET=' .env > .env.new
echo "EBAY_CLIENT_SECRET=$SECRET" >> .env.new
mv .env.new .env
chmod 600 .env
echo "Da ghi .env. Khoi dong lai API..."

docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate api >/dev/null 2>&1
i=0
while [ "$i" -lt 30 ]; do
  if docker compose -f docker-compose.prod.yml exec -T api curl -fsS http://127.0.0.1:8080/health >/dev/null 2>&1; then
    echo "API healthy. Xong."
    exit 0
  fi
  i=$((i+1))
  sleep 3
done
echo "API chua healthy. Xem: docker compose -f docker-compose.prod.yml logs --tail=50 api"
exit 1
