# BÃ n giao ManusOps (manusops.com) cho developer

NgÃ y bÃ n giao: 2026-11-25. Báº£n trÃªn production: gÃ³i `20261119T164408Z`, commit `71d684d` (= `main` trÃªn GitHub).

## 1. Trong gÃ³i nÃ y cÃ³ gÃ¬

| File | DÃ¹ng Ä‘á»ƒ |
|---|---|
| `ManusOps-source-main-71d684d.zip` | MÃ£ nguá»“n nhÃ¡nh `main` (Ä‘Ãºng báº£n Ä‘ang cháº¡y production), khÃ´ng cÃ³ lá»‹ch sá»­ git |
| `ManusOps-git-history.bundle` | ToÃ n bá»™ lá»‹ch sá»­ git vÃ  má»i nhÃ¡nh. Clone: `git clone ManusOps-git-history.bundle ManusOps -b main` |
| `BAN-GIAO-DEVELOPER.md` | File nÃ y |
| `SHA256SUMS.txt` | Kiá»ƒm file khÃ´ng bá»‹ há»ng: `shasum -a 256 -c SHA256SUMS.txt` |

**KhÃ´ng cÃ³ trong gÃ³i (cá»‘ Ã½):** `.env`, thÆ° má»¥c `keys/` (khÃ³a mÃ£ hÃ³a token eBay), backup DB, dá»¯ liá»‡u Ä‘Æ¡n hÃ ng/ngÆ°á»i mua. Secret do chá»§ dá»± Ã¡n cáº¥p riÃªng qua kÃªnh an toÃ n (password manager), khÃ´ng gá»­i qua chat/email.

Repo chÃ­nh thá»©c: `github.com/gstarsabo56/Ebay-Manager-Grok` (private). Náº¿u Ä‘Ã£ Ä‘Æ°á»£c má»i lÃ m collaborator thÃ¬ clone tháº³ng tá»« GitHub, gÃ³i nÃ y lÃ  báº£n dá»± phÃ²ng.

## 2. Sáº£n pháº©m lÃ  gÃ¬

Web app quáº£n lÃ½ bÃ¡n hÃ ng eBay cho team ~20 ngÆ°á»i: nhiá»u cá»­a hÃ ng eBay, Ä‘Æ¡n hÃ ng, tÃ i chÃ­nh, tin nháº¯n ngÆ°á»i mua, listing, kho nguá»“n dropship (Amazon/Walmart) vÃ  POD, nghiÃªn cá»©u sáº£n pháº©m trending, AI Studio (title/mÃ´ táº£/áº£nh). Giao diá»‡n tiáº¿ng Viá»‡t.

NguyÃªn táº¯c nghiá»‡p vá»¥ khÃ´ng Ä‘Æ°á»£c phÃ¡:
- AI chá»‰ Ä‘á» xuáº¥t; ngÆ°á»i duyá»‡t má»›i lÆ°u. NÃºt Publish/List/Submit lÃªn eBay do ngÆ°á»i dÃ¹ng báº¥m.
- Há»‡ thá»‘ng khÃ´ng tá»± nháº¯n ngÆ°á»i mua, khÃ´ng tá»± Ä‘áº·t hÃ ng, khÃ´ng táº¡o tracking, khÃ´ng thao tÃ¡c tÃ i chÃ­nh.
- Team A khÃ´ng tháº¥y dá»¯ liá»‡u team B (phÃ¢n quyá»n theo team).
- KhÃ´ng bá»‹a UPC/MPN/thÃ´ng sá»‘ sáº£n pháº©m.

## 3. Kiáº¿n trÃºc

```text
Chrome extension (MV3) â”€â”€API keyâ”€â”€â”
React SPA (Vite) â”€â”€JWTâ”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”¼â”€â”€> ASP.NET Core 10 API â”€â”€> PostgreSQL 16 (EF Core)
                                  â”‚         â”œâ”€â”€ Redis 7
                                  â”‚         â”œâ”€â”€ Hangfire (job ná»n, lÆ°u trong Postgres)
                                  â”‚         â”œâ”€â”€ SignalR (tiáº¿n Ä‘á»™ listing)
                                  â”‚         â””â”€â”€ eBay Sell/Trading APIs, Cloudflare Images, AI provider, ZIK Analytics
Caddy (HTTPS, reverse proxy) â”€â”€â”€â”€â”€â”˜
```

| ThÆ° má»¥c | Ná»™i dung |
|---|---|
| `src/EbayManager.Api/` | Backend. `Features/<Máº£ng>/` (Orders, Finance, Inbox, Listings, Products, SourceProducts, Trending, AiStudio, EbayCsv, Tasksâ€¦), `Integrations/` (Ebay, Ai, Images, Media, Zik), `Entities/`, `Data/` (DbContext + 48 migration) |
| `tests/EbayManager.Api.Tests/` | xUnit. DÃ¹ng fake eBay HTTP client, khÃ´ng gá»i eBay tháº­t |
| `frontend/` | React 19 + TypeScript + react-query. CSS viáº¿t tay theo trang (`pages/<Trang>.css`), component ná»n á»Ÿ `src/ui/`, token mÃ u á»Ÿ `tokens.css` (giao diá»‡n "Aven"). antd chá»‰ dÃ¹ng cho Select. Icon Phosphor. Test: vitest |
| `extension/` | Chrome extension 0.12.0: crawl/import sáº£n pháº©m tá»« Amazon, Walmart, AliExpressâ€¦, xuáº¥t CSV eBay |
| `workers/image-worker/` | CÃ´ng cá»¥ Python cháº¡y trÃªn Mac (podbatch: tÃ¡ch hÃ¬nh in, upscale, váº½ láº¡i Ã¡o báº±ng FLUX). ChÆ°a ná»‘i vÃ o server |
| `scripts/` | Deploy, backup, dev-up, set keyâ€¦ |
| `deploy/` | `Caddyfile`, `nginx.conf` |
| `docs/` | Spec, hÆ°á»›ng dáº«n deploy, thiáº¿t káº¿. Äá»c `docs/DEPLOY-SERVER.md` vÃ  `docs/SPEC-TINH-NANG.md` trÆ°á»›c |

Job ná»n Hangfire (láº·p): `orders-sync`, `finance-sync`, `inbox-poll`, `listings-sync`, `alert-evaluation`, `trending-zik-sync`, `trending-zik-autoscan`, `trending-research-tick`, `trending-research-nightly`, `trending-catalog-tick`. Báº£ng Ä‘iá»u khiá»ƒn `/hangfire` chá»‰ báº­t á»Ÿ mÃ´i trÆ°á»ng Development (`HangfireDevOnlyFilter`).

## 4. Cháº¡y trÃªn mÃ¡y local

Cáº§n: .NET SDK 10 (`global.json`), Node.js báº£n LTS, PostgreSQL 16 vÃ  Redis. `scripts/dev-up.sh` viáº¿t cho macOS + Homebrew; mÃ¡y khÃ¡c thÃ¬ tá»± cÃ i Postgres/Redis hoáº·c dÃ¹ng `docker-compose.yml`.

```bash
cp .env.example .env          # Ä‘iá»n giÃ¡ trá»‹ dev, KHÃ”NG commit
./scripts/dev-up.sh           # báº­t Postgres + Redis
dotnet run --project src/EbayManager.Api        # API: http://localhost:5080/health
cd frontend && npm install && npm run dev        # Web: http://localhost:5173
```

- `TOKEN_ENCRYPTION_KEY` pháº£i dÃ i Ä‘Ãºng 16/24/32 byte (base64 32 byte lÃ  chuáº©n).
- ÄÄƒng nháº­p láº§n Ä‘áº§u báº±ng `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` trong `.env`.
- Local luÃ´n dÃ¹ng `EBAY_ENVIRONMENT=Sandbox` vá»›i keyset Sandbox riÃªng. KhÃ´ng dÃ¹ng key Production á»Ÿ local.
- Extension: `chrome://extensions` â†’ Developer mode â†’ Load unpacked â†’ thÆ° má»¥c `extension/` (build: `cd extension && npm install && npm run build`).

Kiá»ƒm tra trÆ°á»›c khi ghÃ©p:

```bash
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
cd .. && dotnet test EbayManager.slnx
```

Migration má»›i: `dotnet ef migrations add <Ten> --project src/EbayManager.Api` (cáº§n `dotnet-ef` trong PATH vÃ  cÃ¡c biáº¿n JWT_SECRET, POSTGRES_PASSWORD, TOKEN_ENCRYPTION_KEY, SEED_ADMIN_PASSWORD, giÃ¡ trá»‹ giáº£ lÃ  Ä‘á»§).

## 5. Biáº¿n mÃ´i trÆ°á»ng (chá»‰ tÃªn, giÃ¡ trá»‹ xin chá»§ dá»± Ã¡n)

Máº«u Ä‘áº§y Ä‘á»§: `.env.example` (local) vÃ  `.env.vps.example` (mÃ¡y chá»§).

| NhÃ³m | Biáº¿n |
|---|---|
| App | `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_URLS`, `FRONTEND_ORIGIN`, `PUBLIC_URL`, `SITE_ADDRESS` |
| DB/Cache | `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `REDIS_CONNECTION` |
| ÄÄƒng nháº­p | `JWT_SECRET`, `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_EXPIRY_MINUTES`, `SEED_ADMIN_EMAIL`, `SEED_ADMIN_NAME`, `SEED_ADMIN_PASSWORD` |
| MÃ£ hÃ³a token eBay | `TOKEN_ENCRYPTION_KEY`, `TOKEN_ENCRYPTION_KEY_PATH` (file trong `keys/`) |
| eBay | `EBAY_ENVIRONMENT`, `ALLOW_EBAY_PRODUCTION`, `EBAY_CLIENT_ID`, `EBAY_CLIENT_SECRET`, `EBAY_RU_NAME`, `EBAY_SCOPES`, `EBAY_NOTIFICATION_VERIFICATION_TOKEN` |
| áº¢nh | `CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_IMAGES_TOKEN`, `CLOUDFLARE_IMAGES_DELIVERY_BASE` |
| AI | `AI_PROVIDER`, `AI_API_KEY`, `AI_MODEL`, `AI_TEXT_ENDPOINT`, `AI_IMAGE_ENDPOINT`, `AI_IMAGE_MODEL` (khÃ³a AI cÅ©ng dÃ¡n Ä‘Æ°á»£c trong trang CÃ i Ä‘áº·t AI) |
| ZIK Analytics | `ZIK_EMAIL`, `ZIK_PASSWORD` |

**Máº¥t `TOKEN_ENCRYPTION_KEY` (hoáº·c file trong `keys/`) = má»i token eBay Ä‘Ã£ lÆ°u khÃ´ng giáº£i mÃ£ Ä‘Æ°á»£c, pháº£i káº¿t ná»‘i láº¡i táº¥t cáº£ cá»­a hÃ ng.** KhÃ´ng Ä‘á»•i khÃ³a nÃ y khi chÆ°a cÃ³ káº¿ hoáº¡ch mÃ£ hÃ³a láº¡i.

## 6. MÃ¡y chá»§ production

- VPS Ubuntu 24.04, IP `207.148.118.241`, Ä‘Äƒng nháº­p SSH báº±ng key. ThÆ° má»¥c app `/opt/ebay-manager`. Domain `manusops.com`, Caddy tá»± cáº¥p HTTPS.
- Docker Compose `docker-compose.prod.yml`: `postgres`, `redis`, `api`, `web`, `caddy`.
- **eBay Production Ä‘ang Báº¬T** (cá»­a hÃ ng tháº­t, Ä‘Æ¡n tháº­t, tiá»n tháº­t). KhÃ´ng cÃ³ staging. Má»i thay Ä‘á»•i lÃªn Ä‘Ã¢y lÃ  áº£nh hÆ°á»Ÿng tháº­t.
- Secret: `/opt/ebay-manager/.env` vÃ  `/opt/ebay-manager/keys/` (quyá»n 600, chá»‰ root). Deploy khÃ´ng ghi Ä‘Ã¨ hai chá»— nÃ y.
- Backup: cron `0 2 * * *` cháº¡y `scripts/vps-backup.sh` â†’ `/opt/ebay-manager/backups/` (DB dump háº±ng ngÃ y). NÃªn thÃªm báº£n sao ra ngoÃ i VPS náº¿u chÆ°a cÃ³.
- Health: `https://manusops.com/health`.

Deploy (tá»« mÃ¡y dev, trong repo, cÃ¢y lÃ m viá»‡c sáº¡ch, Ä‘Ãºng commit muá»‘n lÃªn):

```bash
./scripts/deploy.sh            # Ä‘Ã³ng gÃ³i â†’ scp â†’ sao lÆ°u mÃ£ cÅ© â†’ rsync â†’ vps-up.sh (backup DB + migration + build) â†’ kiá»ƒm /health
./scripts/deploy.sh --sync     # thÃªm: kÃ­ch Ä‘á»“ng bá»™ láº¡i Ä‘Æ¡n/tÃ i chÃ­nh/tin nháº¯n (dÃ¹ng khi thÃªm cá»™t dá»¯ liá»‡u Ä‘Æ¡n)
```

LÆ°u Ã½: `deploy.sh` Ä‘Ã³ng gÃ³i **cáº£ cÃ¢y lÃ m viá»‡c**, nÃªn file sá»­a dá»Ÿ cÅ©ng bá»‹ Ä‘Æ°a lÃªn. Build máº¥t ~10 phÃºt. Má»—i láº§n deploy Ä‘á»ƒ láº¡i `/root/releases/pre-<id>-src.tar.gz` Ä‘á»ƒ quay láº¡i (xem má»¥c 7 cá»§a `docs/DEPLOY-SERVER.md`).

Xem lá»—i:

```bash
ssh root@207.148.118.241
cd /opt/ebay-manager
docker compose -f docker-compose.prod.yml logs api --since 10m | grep -iE 'sync failed|unhandled|exception'
```

## 7. Viá»‡c Ä‘ang dá»Ÿ / cáº§n biáº¿t

1. **4 nhÃ¡nh chÆ°a ghÃ©p vÃ o `main`** (cÃ³ trong bundle vÃ  GitHub, cáº§n review trÆ°á»›c khi ghÃ©p):
   - `ai/audit-bao-mat-20261104`: soÃ¡t báº£o máº­t, vÃ¡ vÃ i lá»—i rÃµ. **Æ¯u tiÃªn Ä‘á»c Ä‘áº§u tiÃªn.**
   - `ai/tang-test-coverage-e2e` (5 commit): thÃªm test, sá»­a xáº¿p háº¡ng nhÃ¢n viÃªn khÃ´ng tÃ­nh Ä‘Æ¡n há»§y/hoÃ n.
   - `ai/ui-tieng-viet-20261104` (7 commit): sá»­a chuá»—i tiáº¿ng Viá»‡t.
   - `ai/ai-studio-worker-queue`: hÃ ng Ä‘á»£i viá»‡c áº£nh cho worker trÃªn Mac (spec `docs/superpowers/specs/2026-10-27-ai-studio-local-image-worker-design.md`).
2. **Cloudflare Images + AI trÃªn VPS** cÃ³ thá»ƒ cÃ²n trá»‘ng â†’ chÆ°a Ä‘Äƒng listing tá»± Ä‘á»™ng Ä‘Æ°á»£c. Há»i chá»§ dá»± Ã¡n tráº¡ng thÃ¡i.
3. Sá»• viá»‡c giao diá»‡n theo trang: `HANDOFF-UX-TUNG-TRANG.md` (nguyÃªn táº¯c UI "thÃ´ng minh", viá»‡c cÃ²n chá» á»Ÿ ÄÆ¡n hÃ ng, Tin nháº¯n, Chi tiáº¿t Ä‘Æ¡n, Trending, má»¥c X.1â€“X.6).
4. Nháº­t kÃ½ lá»—i/deploy: `LOI-CAN-SUA-20260904.md`. CÃ¡c file `HANDOFF-*.md`, `CODEX-TASKS-*.md`, `PROMPT-*.md` á»Ÿ gá»‘c repo lÃ  lá»‹ch sá»­ lÃ m viá»‡c vá»›i AI, Ä‘á»c Ä‘á»ƒ hiá»ƒu bá»‘i cáº£nh; cÃ³ thá»ƒ dá»n vÃ o `docs/history/`.
5. `README.md` vÃ  `BAT-DAU.md` Ä‘Ã£ cÅ© (váº«n ghi "Sandbox trÆ°á»›c"). Thá»±c táº¿ production Ä‘ang cháº¡y eBay Production.
6. ZIK Analytics dÃ¹ng tÃ i khoáº£n tráº£ phÃ­ cá»§a chá»§ dá»± Ã¡n; ZIK chá»‰ giá»¯ má»™t phiÃªn Ä‘Äƒng nháº­p, mÃ¡y chá»§ tá»± nhÆ°á»ng phiÃªn cho trÃ¬nh duyá»‡t.

## 8. Quy Æ°á»›c lÃ m viá»‡c

- NhÃ¡nh tÃ­nh nÄƒng, ghÃ©p vÃ o `main` báº±ng `--no-ff`, má»—i viá»‡c má»™t nhÃ¡nh. KhÃ´ng commit `.env`, `keys/`, `node_modules`, `releases/`, `backups/`.
- Chá»‰ má»™t nhÃ¡nh thÃªm migration táº¡i má»™t thá»i Ä‘iá»ƒm.
- Deploy chá»‰ khi chá»§ dá»± Ã¡n Ä‘á»“ng Ã½, tá»« cÃ¢y lÃ m viá»‡c sáº¡ch.
- KhÃ´ng log token/secret (Ä‘Ã£ cÃ³ `SensitiveDataRedactor`, giá»¯ nguyÃªn).
- Giao diá»‡n: má»—i thÃ´ng tin hiá»‡n má»™t láº§n, báº£ng vá»«a 1440px khÃ´ng cuá»™n ngang, tiá»n to rÃµ, phÃ­ mÃ u Ä‘á».
