#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ -f .env ]]; then
  echo "File .env already exists. Not overwriting."
  echo "If this is a fresh VPS, move the old file aside first: mv .env .env.bak"
  exit 1
fi

PUBLIC_URL="${1:-}"
ADMIN_EMAIL="${2:-admin@ebaymanager.local}"
if [[ -z "$PUBLIC_URL" ]]; then
  echo "Usage: ./scripts/generate-vps-env.sh https://ebay.congty.com [admin-email]"
  echo "Production requires HTTPS. Example: ./scripts/generate-vps-env.sh https://ebay.congty.com admin@congty.com"
  exit 1
fi

PUBLIC_URL="${PUBLIC_URL%/}"
if [[ "$PUBLIC_URL" != https://* ]]; then
  echo "Production must use https://domain. HTTP exposes passwords, JWT and API keys."
  exit 1
fi
SITE_ADDRESS="${PUBLIC_URL#https://}"

rand() { openssl rand -base64 "$1" | tr -d '\n'; }

umask 077
cat > .env <<EOF
PUBLIC_URL=${PUBLIC_URL}
FRONTEND_ORIGIN=${PUBLIC_URL}
SITE_ADDRESS=${SITE_ADDRESS}

ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://+:8080
POSTGRES_HOST=postgres
POSTGRES_PORT=5432
POSTGRES_USER=ebay
POSTGRES_PASSWORD=$(rand 24)
POSTGRES_DB=ebay_manager
REDIS_CONNECTION=redis:6379

JWT_ISSUER=EbayManager
JWT_AUDIENCE=EbayManager
JWT_SECRET=$(rand 48)
JWT_EXPIRY_MINUTES=480

SEED_ADMIN_EMAIL=${ADMIN_EMAIL}
SEED_ADMIN_PASSWORD=$(rand 12)
SEED_ADMIN_NAME=System Admin

TOKEN_ENCRYPTION_KEY=$(openssl rand -base64 32 | tr -d '\n')
TOKEN_ENCRYPTION_KEY_PATH=/app/keys/token-encryption.key

EBAY_ENVIRONMENT=Sandbox
ALLOW_EBAY_PRODUCTION=false
EBAY_CLIENT_ID=
EBAY_CLIENT_SECRET=
EBAY_RU_NAME=
EBAY_SCOPES="https://api.ebay.com/oauth/api_scope https://api.ebay.com/oauth/api_scope/sell.inventory https://api.ebay.com/oauth/api_scope/sell.account https://api.ebay.com/oauth/api_scope/sell.fulfillment https://api.ebay.com/oauth/api_scope/sell.finances https://api.ebay.com/oauth/api_scope/sell.stores https://api.ebay.com/oauth/api_scope/commerce.identity.readonly https://api.ebay.com/oauth/api_scope/commerce.message"
EBAY_NOTIFICATION_VERIFICATION_TOKEN=$(openssl rand -hex 16)

AI_PROVIDER=
AI_API_KEY=
AI_MODEL=
AI_TEXT_ENDPOINT=
AI_IMAGE_ENDPOINT=
AI_IMAGE_MODEL=gpt-image-1

CLOUDFLARE_ACCOUNT_ID=
CLOUDFLARE_IMAGES_TOKEN=
CLOUDFLARE_IMAGES_DELIVERY_BASE=

ZIK_EMAIL=
ZIK_PASSWORD=
EOF

mkdir -p keys
chmod 600 .env
echo "Created .env (mode 600). Admin email: ${ADMIN_EMAIL}"
echo "Open .env on the server to copy SEED_ADMIN_PASSWORD. Do not paste it into chat."
echo "Public URL: ${PUBLIC_URL}"
echo "Caddy site: ${SITE_ADDRESS}"
