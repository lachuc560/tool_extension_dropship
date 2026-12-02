# HANDOFF — Review & fix ManusOps / eBay Manager (đợt 2026-09-03)

- Ngày giờ / múi giờ: 2026-09-03, Asia/Ho_Chi_Minh
- AI hoặc người thực hiện: AI Code (Fable 5.1), theo yêu cầu của Minsu
- Project ID / đường dẫn: `~/Desktop/Ebay-Manager-Grok` (working copy thật). Gói review gốc: `releases/AI-REVIEW-20260903/`
- Remote: `https://github.com/gstarsabo56/Ebay-Manager-Grok` (private, tạo 2026-09-03, `origin/main` là nguồn chính thức; working copy `~/Desktop/Ebay-Manager-Grok`).
- Nhánh hoặc version: `main`, HEAD nền `14f7f251ab26`. **Working tree có nhiều thay đổi chưa commit** (một phần đã có từ trước khi review, phần còn lại là sửa lỗi đợt này). Không reset/checkout.
- Mục tiêu: review toàn hệ thống theo `HANDOFF-AI-REVIEW.md`, sửa lỗi theo thứ tự ưu tiên, giữ nguyên quy tắc: AI chỉ đề xuất, người bấm Publish, eBay mặc định Sandbox, không lộ secret.

## Đọc gì trước
1. `AGENTS.md`, `HANDOFF-AI-REVIEW.md` (hợp đồng review gốc).
2. `releases/AI-REVIEW-20260903/REVIEW-AI-20260903.md` — báo cáo đầy đủ: mục 2 (lỗi ban đầu), mục 7 (đọc sâu), **mục 8 (những gì đã sửa, còn gì chưa)**.
3. `docs/RELEASE-NOTES.md` mục "2026-09-03 — Review fixes".

## Đã hoàn thành
- 6 lỗi mức cao đã sửa, có test: rate limit gộp bucket (ForwardLimit), ảnh rehost lỗi một phần thành "sẵn sàng", Dashboard lộ lợi nhuận cho Nhân viên, JWT mang role cũ (thêm `SecurityStamp`), job đồng bộ chạy chồng/dùng chung DbContext, endpoint gán store cho nhân viên luôn 500 (lỗi tiền tồn tại, EF đánh dấu Modified).
- 29/31 mục trung bình và phần lớn mục thấp đã sửa (danh sách đầy đủ ở báo cáo mục 8): RBAC Kế toán, extension giá/tiền tệ/ảnh/biến thể, validate độ dài import, culture invariant, taxonomy theo marketplace, OAuth gắn trình duyệt, reconnect sai seller, redactor token, inbox N+1, gộp hội thoại, reply không gửi trùng, thuế sàn không tính vào thực nhận, cảnh báo trộn tiền tệ, confirm khi Đăng eBay, 401 đăng xuất, nhãn tiếng Việt, đổi mật khẩu, security headers Caddy.
- Migration mới: `src/EbayManager.Api/Data/Migrations/20260903040940_AddUserSecurityStamp.cs` (có SQL backfill stamp cho user hiện có).

## File đã thay đổi (đợt này, ngoài phần dirty có sẵn)
- Backend: `Program.cs`; `Common/{Authorization/CurrentUserService, Jwt/JwtTokenService, Security/DefaultPasswords, Logging/SensitiveDataRedactor, Cache/IOauthStateStore, Cache/MemoryOAuthStateStore}.cs`; `Entities/User.cs`; `Data/AppDbContext.cs`; `BackgroundJobs/AccountSyncRunner.cs` (mới); `Features/{Auth/*, Users/UsersController, ApiKeys/ApiKeyService, SourceProducts/SourceProductService, Products/{ImageProcessingService, ProductEnrichmentService, ProductEnrichmentJob, ProductService}, Listings/{ListingService, ListingPublishJob, ListingSyncJob}, Orders/{OrderService, OrderSyncJob}, Inbox/{InboxService, InboxPollJob}, EbayAccounts/EbayAccountService, Finance/{FinanceMath, FinanceSyncService, FinanceReportService}, ListingTemplates/ListingTemplateService, Dashboard/DashboardController, AccountHealth/AccountHealthController}.cs`; `Integrations/{Ebay/{EbaySellClient, EbayAuthClient, EbayAuthModels}, Ai/HeuristicAiTextClient}.cs`; `EbayManager.Api.csproj` (InvariantGlobalization).
- Tests: `FakeImageServices.cs`, `FakeEbayAuthClient.cs`, `ImageProcessingTests.cs`, `FinanceSettlementTests.cs`, `OrderPipelineAndCogsTests.cs`, mới: `ReviewFixesAuthTests.cs`, `ReviewFixesSyncTests.cs` (gồm cả `ReviewFixesOAuthTests`).
- Frontend: `api/client.ts`, `auth/AuthContext.tsx`, `realtime/useRealtime.ts`, `lib/{format, orders}.ts`, `components/{TrendCharts, TableShell}.tsx`, `pages/{ProductDetailPage, ListingsPage, ListingDetailPage, OrdersPage, FinancePage, CatalogHubPage, AiJobsPage, SettingsPage}.tsx`, `types.ts`.
- Extension: `src/extract.ts`, `src/extract.test.ts`, `manifest.json` (bỏ host localhost). `dist/` chưa build lại sau lần sửa cuối — chạy `npm run build` trước khi đóng gói.
- Deploy/docs: `deploy/Caddyfile` (security headers), `docs/RELEASE-NOTES.md`, `releases/AI-REVIEW-20260903/REVIEW-AI-20260903.md`.

## Kiểm tra đã chạy
- `dotnet test EbayManager.slnx` → **133/133 passed**; `dotnet build` không cảnh báo; `dotnet-ef migrations has-pending-model-changes` → không còn thay đổi bỏ sót (cần `DOTNET_ROOT=/opt/homebrew/Cellar/dotnet/10.0.301/libexec` và các env giả JWT_SECRET/POSTGRES_PASSWORD/TOKEN_ENCRYPTION_KEY/SEED_ADMIN_PASSWORD để chạy dotnet-ef trên máy này).
- Frontend: `npm run lint`, `npx tsc -b`, `npm test -- --run` (13/13), `npm run build` đều OK.
- Extension: `npm test -- --run` (7/7), `npx tsc --noEmit`, `npm run build` OK.
- `docker compose -f docker-compose.prod.yml config` hợp lệ (cần `SITE_ADDRESS`).
- Chưa: test tay trên site thật, staging Cloudflare/AI/eBay Sandbox (không có credential), chạy trên Postgres thật (test dùng InMemory).

## Quyết định và lý do
- Dùng `SecurityStamp` trong JWT thay vì chỉ kiểm tra role DB: xoá được mọi token cũ khi đổi mật khẩu/role/team/vô hiệu hoá. Hệ quả: sau deploy mọi người đăng nhập lại một lần.
- Ảnh rehost lỗi một phần → sản phẩm `Failed` (không phải loại ảnh lỗi): tránh URL nguồn lên eBay, người dùng bấm Thử lại chỉ xử lý ảnh lỗi.
- Tổng tài chính nhiều tiền tệ: chỉ cắm cờ `mixedCurrencies` + settlement tính theo tiền tệ chính, không tự quy đổi tỷ giá.
- OAuth: cookie nonce HttpOnly chỉ bắt buộc khi state được tạo qua API (payload có `BrowserNonceHash`); state seed thủ công trong test không bị ảnh hưởng.
- `PageSize` đơn hàng 100 (eBay tối đa 200) thay cho 2.

## Chưa làm / rủi ro
- **Đã chốt 2026-09-03 (Minsu):** (1) cho publish khi `ALLOW_EBAY_PRODUCTION=true` — đã sửa `ListingService.EnvironmentPublishError` + cảnh báo PRODUCTION ở UI + test `ListingEnvironmentGuardTests`; (2) marketplace theo store (bỏ hard-code `EBAY_US`) để đợt sau, cần `MarketplaceId` trên `EbayAccount` + migration; (3) Kế toán tạo/sửa WorkTask là chủ ý, giữ nguyên.
- Chưa sửa (thấp): alert dedupe va unique index khi evaluate tay + job; xoá macro/bỏ qua giao dịch chưa có confirm; `?error=` trên trang cửa hàng hiện thẳng thành toast.
- Toàn bộ backend test chạy EF InMemory: unique index, độ dài cột, transaction thật chưa được kiểm chứng trên Postgres.
- `.gitignore` đã thêm symlink `Dropship-Grok`, `POD-Grok`, `Ebay-Manager-Grok-handoff` và bản sao `Tool-Grok 2` (nằm trong thư mục repo nhưng không thuộc project).
- Đã commit theo 4 nhóm trên `main` (backend / frontend / extension / deploy+docs). Chưa push.

## Staging cục bộ 2026-09-03 (Docker, compose production, Postgres thật)
- Dựng bằng `docker-compose.prod.yml` + override riêng (tên container `ebay-staging-*`, cổng 18080 API / 18081 web / 127.0.0.1:15432 Postgres, project `ebay-staging-local`). Không đụng stack dev `ebay-manager-*` có sẵn.
- Kết quả: API/web healthy; migration áp đủ tới `AddUserSecurityStamp` trên Postgres 16; 46 unique index tạo được; JWT có claim `stamp`; đăng nhập 200, sai mật khẩu/không token 401; các endpoint dashboard/summary, account-health, orders, listings, ebay-accounts, finance, alerts, audit-logs, users, teams đều 200; nginx proxy `/api`, `/health`, SPA route OK.
- Đường nâng cấp giống production: DB `ebay_upgrade` dừng ở `AddDirectImportEnrichment` (đúng trạng thái VPS), chèn 2 user cũ, chạy `dotnet-ef database update` → 2 user nhận `SecurityStamp` riêng, 32 ký tự; `has-pending-model-changes` sạch.
- Chưa test: Caddy/HTTPS (không chạy caddy cục bộ), eBay/Cloudflare/AI thật (không có credential).
- Dọn: `docker compose -p ebay-staging-local down -v`.

## Máy chủ thật (đọc 2026-09-03, chỉ đọc)
- VPS `manusops` = `https://manusops.com`, mã nguồn rsync từ gói `20260831T110201Z` (commit nền `14f7f251ab26`), **không có staging riêng**. `.env` trên VPS: `EBAY_ENVIRONMENT=Production`, `ALLOW_EBAY_PRODUCTION=true`. DB: 1 user, 0 store eBay, migration tới `AddDirectImportEnrichment`. Backup cron 02:00 hằng ngày, đĩa còn 54G, health OK, không lỗi 48h.
- Hệ quả khi deploy gói mới lên đó: mọi người đăng nhập lại (1 user); vì cờ Production đã bật nên sau M1 store Production (khi được kết nối) sẽ đăng listing thật được.
- Gói phát hành đã đóng: `releases/ebay-manager-server-20260903T072814Z.tar.gz` (+ `.sha256`, commit `c663424`), đã kiểm tra không có `.env`/`keys`/symlink/handoff.

## Deploy production 2026-09-03 (đã xong, Minsu duyệt)
- Gói `20260903T072814Z` (commit `f36dd3c`) → `manusops.com`. Lần 1 build lỗi `CS2015` vì 409 file AppleDouble `._*` lọt vào gói; đã xoá trên VPS, chạy lại `vps-up.sh` → thành công. Script đóng gói đã sửa (commit `fa6ddf8`) nên gói sau không còn `._*`.
- Kiểm tra sau deploy: `/health` Healthy; migration đầu bảng `20260903040940_AddUserSecurityStamp`; 1/1 user có stamp; log API không lỗi; `/api/config` → Production; SPA và 401 đúng; TLS OK.
- Caddy: `caddy reload` không nạp Caddyfile mới (bind-mount file cũ theo inode) → đã `up -d --force-recreate caddy`; HSTS/nosniff/X-Frame/Referrer/Permissions-Policy đã hiện, header `Server` đã ẩn. `vps-up.sh` giờ tự tạo lại caddy.
- Backup trước cập nhật: `backups/20260903T073127Z`. Rollback: `/root/releases/pre-20260903-src.tar.gz` (chứa cả `.env` và key, quyền 600, chỉ root) hoặc đóng gói lại từ commit `14f7f25`. Log: `/root/releases/deploy-20260903*.log`.
- Chưa test tay trên trình duyệt (không có mật khẩu admin production, đúng quy tắc không lấy secret).

## Bước kế tiếp duy nhất
- Minsu đăng nhập lại `https://manusops.com` (token cũ đã bị vô hiệu), bấm qua Tổng quan / Cửa hàng / Listing / Cài đặt → Đổi mật khẩu, rồi kết nối một store eBay Production và thử luồng đăng listing (hộp xác nhận phải hiện PRODUCTION). Ổn thì mở việc M29 (marketplace theo store).

## Lưu ý an toàn
- Không chứa secret, token, dữ liệu buyer/employee hoặc KYC. Không tự deploy production, không bật eBay Production, không tự publish listing.
