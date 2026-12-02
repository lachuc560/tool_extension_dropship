# Deploy eBay Manager

MVP monolith. Không dùng Kubernetes. Production eBay **không tự bật**.

## Thành phần

- ASP.NET Core API
- React frontend (Vite build)
- PostgreSQL (database + Hangfire storage)
- Redis (OAuth state)
- Chrome extension unpacked hoặc store riêng

## Secrets

Không commit `.env`. Không dán Client Secret / token / API key vào chat.

Cần:

- `POSTGRES_PASSWORD`
- `JWT_SECRET` (≥ 32 ký tự)
- `TOKEN_ENCRYPTION_KEY` (persist; mất key thì không giải mã được eBay token)
- `EBAY_CLIENT_ID`, `EBAY_CLIENT_SECRET`, `EBAY_RU_NAME`
- `EBAY_ENVIRONMENT=Sandbox` cho đến khi bạn chủ động đổi
- `ALLOW_EBAY_PRODUCTION=false` mặc định
- `EBAY_NOTIFICATION_VERIFICATION_TOKEN` cho webhook inbox
- `AI_API_KEY` / `AI_TEXT_ENDPOINT` nếu dùng AI thật
- Cloudflare Images nếu rehost ảnh

Sao lưu `keys/token-encryption.key` cùng database.

## Chạy bằng Docker Compose (khi máy có Docker)

```bash
cd ~/ebay-manager
cp .env.example .env
# điền secret trong .env
docker compose up -d postgres redis
dotnet ef database update --project src/EbayManager.Api
dotnet run --project src/EbayManager.Api
cd frontend && npm ci && npm run build
```

Frontend production: Nginx phục vụ SPA, Caddy (hoặc Nginx) reverse proxy `/api` và `/hubs`, bật HTTPS khi có domain.

Bản Docker Compose cho VPS: `docker-compose.prod.yml`. Làm theo `docs/VPS.md`.

## Checklist an toàn

- HTTPS ở production
- CORS chỉ origin frontend
- Rate limit login / OAuth / import / webhook
- Hangfire dashboard chỉ Development
- Health: `GET /health`
- Backup: `./scripts/backup.sh` mỗi ngày
- Không log token, Authorization, Client Secret

## Bật Production eBay (thủ công, sau khi Sandbox ổn)

1. Chạy đủ luồng Sandbox: OAuth, publish, revise, end, orders, inbox.
2. Tạo keyset Production trên eBay Developer.
3. Tạo RuName Production trỏ HTTPS callback.
4. Đặt `EBAY_ENVIRONMENT=Production` và `ALLOW_EBAY_PRODUCTION=true`.
5. Restart API. Ứng dụng **không** tự đổi môi trường.

## Monitoring tối thiểu

- `/health` cho API, database, Redis
- Hangfire dashboard local khi Development
- Dashboard web: listing Failed, store NeedsReconnect, lần sync gần nhất
