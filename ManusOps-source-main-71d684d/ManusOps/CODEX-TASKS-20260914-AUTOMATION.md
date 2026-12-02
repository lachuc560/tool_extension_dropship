# ĐỀ BÀI CHO CODEX — Crawl hàng loạt, dùng chung sản phẩm theo team, listing riêng theo shop, thao tác hàng loạt và tự động hoá (2026-09-14)

Cách làm việc: **F1, F3, F4 chạy song song** ở ba worktree riêng (`../Ebay-Manager-Grok-f1|f3|f4`, nhánh `codex/F1-…`, `codex/F3-…`,
`codex/F4-…` đã tạo sẵn từ `main` `7f97d1d`), mỗi task **đúng vùng file** ghi trong task, kèm test, commit **không push**.
**F2 làm sau** khi AI đã ghép cả ba (nhánh `codex/F2-…` tạo sau). AI (Fable) review theo **Tiêu chí nghiệm thu**, ghép `main`,
deploy bằng `./scripts/deploy.sh` (có migration thì vps-up.sh tự backup DB + chạy migration); Extension đóng gói bằng
`./scripts/package-extension-release.sh`. Minsu duyệt giao diện trên manusops.com. Không làm task khác "tiện tay".

Bối cảnh bắt buộc đọc trước: `AGENTS.md`, `CODEX-TASKS-20260906-LISTING.md` (quy ước chung; L1–L4 đã ghép: tag/người phụ trách,
bảng chọn shop + precheck, giá theo shop, markup theo team/nguồn), `CODEX-TASKS-20260914-ITEM-SPECIFICS.md` (E1–E4 đã ghép: aspect
metadata + cache, `AspectMapper`, form item specifics, cổng thiếu aspect), `HANDOFF-AI-NEXT-20260914.md` (mục cuối: trạng thái
production, Cloudflare/AI chưa cấu hình, D1–D3 đề xuất), `docs/EXTENSION-QA-20260906.md` mục 10 (Walmart mở từ trang tìm kiếm, 0.9.2).
Stack: ASP.NET Core 10 + EF Core (Postgres, migration ở `src/EbayManager.Api/Data/Migrations`, InMemory cho test) · Hangfire
(Postgres storage production, MemoryStorage khi test, **không** chạy server Hangfire trong test) · React 19 + TypeScript + react-query +
CSS tay · antd chỉ dùng `Select` qua `components/AppSelect.tsx` · Extension Chrome MV3 TypeScript + esbuild + vitest (jsdom).

Lệnh kiểm tra chuẩn (phải xanh trước khi nộp):
```
dotnet test EbayManager.slnx --no-restore
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
```
Riêng F1 thêm: `cd extension && npm test -- --run && npx tsc --noEmit && npm run build`.
Tạo migration: `dotnet ef migrations add <Tên> --project src/EbayManager.Api --output-dir Data/Migrations` (giữ đúng thư mục
đang dùng, cập nhật `AppDbContextModelSnapshot.cs`). Migration mới nhất hiện tại: `20260914095300_AddProductCategory`.
**Ba task song song đều có migration riêng** (F1, F3; F4 có một bảng job) → khi ghép, `AppDbContextModelSnapshot.cs` chắc chắn
xung đột, AI gộp tay; Codex **không** được sửa snapshot ngoài phần entity của mình.

Quy ước: chữ trên giao diện tiếng Việt; **không bịa dữ liệu** (AI/heuristic chỉ được sắp xếp lại, thêm/bớt từ khoá lấy từ aspects
có thật; thiếu thì để trống và ghi "Chưa có…"); không thêm thư viện mới (`package.json` của frontend và extension **không đổi**
dependency; dropdown dùng `AppSelect`); không đụng `.env`/`keys/`/secret/eBay Production; eBay mặc định **Sandbox**;
**hệ thống KHÔNG BAO GIỜ tự Publish/List lên eBay** — mọi automation dừng ở listing `Draft`, đăng eBay vẫn do người bấm ở trang
Listing; AI chỉ **đề xuất**, trừ khi quy tắc team bật "tự áp dụng vào nháp" (F2) — nháp vẫn do người bấm đăng. Giữ nguyên cách ly
team và quy tắc nhân viên chỉ thấy shop được gán (`EbayAccountService.VisibleAccounts`, `EbayAccountService.cs:592-609`). Ghi chú
trong code bằng tiếng Việt, nói **vì sao**.

## Vì sao có đợt này (yêu cầu của Minsu, 2026-09-14)

> "Crawl và tạo sản phẩm chưa tối ưu, chưa automation, chưa làm nhiều sản phẩm cùng lúc; 1 sản phẩm muốn listing ở nhiều tài khoản
> chưa được (cần nhiều biến thể hình ảnh, title, description khác nhau cho từng tài khoản)."

Bổ sung chiều 14-09: **nhiều nhân viên cùng team crawl cùng một sản phẩm nguồn là chuyện bình thường, và dữ liệu chỉ được xử lý
một lần** — không tạo Product thứ hai, không chạy lại ảnh/AI/ghép thuộc tính; ai đã crawl cũng được gắn vào Product và tạo listing
trên shop của mình. Biến thể theo shop mặc định chỉ cần **khác đủ để eBay không coi là trùng** (tiêu đề khác ≥ 30% từ so với bản
gốc và với listing khác của cùng product; mô tả đổi cấu trúc đoạn, giữ nguyên sự thật), có thêm gợi ý phong cách rẻ theo cửa hàng
(`EbayAccount.ListingStyleHint`).

Luồng đích sau đợt này: nhân viên tích chọn nhiều kết quả trên trang tìm kiếm Walmart/Amazon → Extension nhập lần lượt → server
gộp theo `(TeamId, Fingerprint)` → Hangfire rehost ảnh + AI đề xuất **một lần** → (F2, nếu team bật) chọn danh mục → ghép thuộc
tính → precheck → tạo **Draft** cho từng shop với tiêu đề/mô tả/thứ tự ảnh riêng → nhân viên mở Listing, kiểm tra, **tự bấm Đăng**.

## Phân vùng file (bắt buộc — ba task chạy song song)

| Task | Được sửa | KHÔNG được sửa |
|---|---|---|
| **F1** Extension 0.10 + nhập lại/dùng chung | `extension/**` · `src/EbayManager.Api/Features/SourceProducts/**` (trừ `SourceProductService.ListAsync` và `SourceProductsController.List` — F4 phân trang) · `Entities/SourceProduct.cs`, `Entities/SourceProductPriceHistory.cs` (mới), `Entities/ProductImporter.cs` (mới), `Entities/Product.cs` (chỉ thêm navigation `Importers`) · `Data/AppDbContext.cs` (chỉ khối SourceProduct + 2 entity mới) · 1 migration `AddSourceProductDedupAndImporters` · `Features/Products/ProductDtos.cs` (chỉ thêm `Importers`/`ImporterCount`) · `Features/Products/ProductService.cs` (**chỉ** `ToDto` và nhánh `assignee == "me"` trong `ListAsync`, ≤ 20 dòng) · `scripts/package-extension-release.sh` · `docs/EXTENSION-QA-20260906.md` (thêm mục 11) · test `SourceProductImportTests.cs`, `SourceProductReimportTests.cs` (mới), `extension/src/*.test.ts` | `frontend/**`, `Features/Listings/**`, `Features/Ai/**`, `Features/Ebay/**`, `ProductBulkService.cs`, `ProductsController.cs`, `Program.cs`, `Entities/Listing.cs`, `Entities/EbayAccount.cs` |
| **F3** Listing riêng theo shop | `Entities/Listing.cs`, `Entities/EbayAccount.cs` (chỉ `ListingStyleHint`) · `Data/AppDbContext.cs` (chỉ khối Listing + EbayAccount) · 1 migration `AddListingVariantFields` · `Features/Listings/**` · `Features/Ai/**` · `Integrations/Ai/**` (thêm method + heuristic + Http) · `Features/EbayAccounts/EbayAccountDtos.cs`, `EbayAccountService.cs` (chỉ thêm `UpdateStyleHintAsync`), `EbayAccountsController.cs` (chỉ thêm `PUT {id}/listing-style-hint`) · `Common/Text/TextSimilarity.cs` (mới) · frontend: `pages/ListingDetailPage.tsx(+.css)`, `pages/ListingsPage.tsx` (chỉ cột tiêu đề + form tạo lẻ), `components/BulkPushPanel.tsx` (chỉ ô "Biến thể nội dung" + cột kết quả), `pages/EbayAccountsPage.tsx` (chỉ ô hint), `types.ts` (chỉ `Listing`, `EbayAccount`, DTO mới) · test `ListingVariantTests.cs`, `FakeAiTextClient.cs` (thêm method), `pages/ListingDetailPage.test.tsx`, `components/BulkPushVariant.test.tsx` | `extension/**`, `Features/Products/**`, `Features/SourceProducts/**`, `pages/ProductsPage.tsx`, `ui/DataTable.tsx`, `Program.cs`, `Entities/Product.cs` |
| **F4** Thao tác hàng loạt + phân trang | `Features/Products/ProductBulkService.cs`, `ProductBulkJob.cs` (mới), `ProductsController.cs`, `ProductService.ListAsync` (**trừ** nhánh `assignee == "me"` và `ToDto` — F1) · `Entities/ProductBulkJob.cs` (mới) · `Data/AppDbContext.cs` (chỉ entity mới) · 1 migration `AddProductBulkJobs` · `Features/SourceProducts/SourceProductService.ListAsync` + `SourceProductsController.List` (**chỉ** hai method này) · `Program.cs` (chỉ đăng ký DI job) · frontend: `pages/ProductsPage.tsx(+.css)`, `pages/SourceProductsPage.tsx`, `components/BulkJobProgress.tsx` (mới), `ui/DataTable.tsx` (thêm prop phân trang server, giữ hành vi cũ), `types.ts` (chỉ `PagedResult`, `BulkJob*`, `Product.importers`) · test `ProductBulkJobsTests.cs`, `ProductPagingTests.cs`, `ProductsPage.test.tsx`, `BulkJobProgress.test.tsx`, `DataTable.test.tsx` | `extension/**`, `SourceProductService.ImportAsync`, `Features/Listings/**`, `Features/Ai/**`, `Entities/Listing.cs`, `Entities/SourceProduct.cs`, `pages/ListingDetailPage.tsx`, `BulkPushPanel.tsx` |
| **F2** Quy tắc tự động theo team (sau khi ghép F1/F3/F4) | `Entities/TeamAutomationRule.cs`, `Entities/ProductAutomationLog.cs` (mới) · `Data/AppDbContext.cs` · 1 migration `AddTeamAutomation` · `Features/Teams/**` · `Features/Products/Automation/**` (mới: service + job) · `ProductEnrichmentService.cs` (chỉ chỗ enqueue automation ở cuối `ProcessAsync` và `ApplyAiAsync`) · `ProductsController.cs` (2 endpoint log/run) · `Program.cs` (DI) · frontend `pages/TeamsPage.tsx(+.css)`, `pages/ProductDetailPage.tsx` (khối "Tự động hoá"), `types.ts` · test `TeamAutomationTests.cs`, `TeamAutomation.test.tsx` | Mọi thứ khác; **không** sửa `ListingPublishJob.cs`, không gọi `QueuePublishAsync` |

Nếu buộc phải sửa ngoài vùng (ví dụ thêm một `using`), ghi rõ trong mô tả commit để AI ghép tay.

## Hợp đồng dùng chung (tên JSON camelCase; F2 và các task khác nối theo đúng đây)

**Import (F1)** — `POST /api/source-products/import` (giữ mọi trường cũ):
```json
// request thêm (tuỳ chọn, extension gửi khi biết chắc; không biết thì bỏ trống — không đoán)
{ "available": true, "clientBatchId": "b-20260914-1", "extractorVersion": "0.10.0" }
// response
{ "result": "created" | "updated", "sourceProductId": "guid", "productId": "guid", "title": "…", "channel": "Dropship",
  "warnings": ["Sản phẩm đã có trong kho, do Mai Anh nhập lúc 14/09/2026 09:12."], "enrichmentStatus": "Processing|NeedsReview|ReadyToList|NeedsAttention",
  "firstImportedByName": "Mai Anh", "firstImportedAt": "2026-09-14T02:12:00Z", "importCount": 2,
  "priceChange": { "previous": 36.99, "current": 39.99, "currency": "USD", "percent": 8.1 } | null,
  "availabilityChanged": true | false }
```
`SourceProductDto` thêm: `available: bool|null`, `importCount`, `lastImportedAt`, `lastImportedByName`,
`priceHistory: [{ price, currency, available, recordedAt, recordedByName }]` (chỉ ở `GET /api/source-products/{id}`, tối đa 50 mốc mới nhất).
`ProductDto` thêm: `importers: [{ userId, displayName, importedAt }]` (người phụ trách đứng đầu), `importerCount`.
Khoá trùng: `SourceProduct.Fingerprint = sha256(UPPER(source) + "|" + UPPER(sourceProductId) + "|" + UPPER(channel))` (hex thường, 64 ký tự),
unique `(TeamId, Fingerprint)`. Bảng `ProductImporters(ProductId, UserId, SourceProductId?, ImportedAt)` unique `(ProductId, UserId)`.
Bảng `SourceProductPriceHistory(Id, SourceProductId, Price, Currency, Available?, RecordedAt, RecordedByUserId)`.

**Listing riêng theo shop (F3)** — `ListingDto` thêm:
```json
{ "title": "…|null", "description": "…|null", "imageOrder": ["imageId1","imageId2"] | null, "variantSeed": 0, "variantSource": "ai|heuristic|user|null",
  "effectiveTitle": "…", "effectiveDescription": "…", "effectiveImageUrls": ["https://…"], "titleDiffPercent": 42.0, "descriptionDiffPercent": 35.0,
  "listingStyleHint": "…|null" }
```
`PUT /api/listings/{id}/content` `{ "title": "…|null|\"\"", "description": "…|null|\"\"", "imageOrder": [..]|null }` (null = giữ, "" hoặc [] = bỏ bản riêng, dùng Product) → `ListingDto`.
`POST /api/listings/{id}/ai/variant` `{ "seed": 1 }` → `{ "title", "description", "source": "ai|heuristic", "titleDiffPercent", "descriptionDiffPercent",
"usedTitles": ["…"], "warnings": [], "label": "Đề xuất — chưa lưu" }` (**không lưu**).
`POST /api/listings/bulk` và `POST /api/listings` thêm `"variantMode": "none" | "ai"`; `BulkCreateResultItem` thêm `variantTitle`, `variantSource`, `variantWarning`.
`EbayAccountDto` thêm `listingStyleHint`; `PUT /api/ebay-accounts/{id}/listing-style-hint` `{ "listingStyleHint": "…|null" }` (TeamAdmin/SystemAdmin).
Interface: `IAiTextClient.SuggestListingVariantAsync(AiVariantContext ctx, ct)` với `AiVariantContext { Title, Description, AspectHints[], UsedTitles[], Seed, StyleHint?, MarketplaceId }`
→ `AiVariantSuggestion { Title, Description, Warnings[], Source }`. Service nội bộ cho F2: `ListingVariantService.GenerateAsync(Listing, ct)` (đề xuất)
và `ListingVariantService.ApplyAsync(Listing, AiVariantSuggestion, string source)` (ghi vào listing, không SaveChanges).
Độ giống: `TextSimilarity.WordOverlapPercent(a, b)` (Jaccard theo từ, chữ thường, bỏ dấu câu, từ ≥ 2 ký tự); "khác X%" = 100 − overlap.
Ngưỡng: tiêu đề phải **khác ≥ 30%** (overlap ≤ 70%) so với `Product.Title` và với `effectiveTitle` của mọi listing khác cùng product.

**Thao tác hàng loạt + phân trang (F4)**:
```json
// GET /api/products?page=1&pageSize=50&sort=updatedAt&dir=desc&… (bộ lọc cũ giữ nguyên; KHÔNG có page → trả mảng như cũ, Take(200))
{ "items": [ProductDto], "total": 1234, "page": 1, "pageSize": 50 }
// GET /api/source-products?page=&pageSize=&sort=&dir= — cùng dạng, items là SourceProductDto
// POST /api/products/bulk/suggest-category { "productIds": [], "marketplaceId": "EBAY_US" }  → 202
// POST /api/products/bulk/map-aspects      { "productIds": [] }                            → 202
// POST /api/products/bulk/reprocess        { "productIds": [], "target": "images|ai|both", "force": false } → 202
{ "jobId": "guid", "kind": "SuggestCategory|MapAspects|Reprocess", "status": "Queued", "total": 120 }
// GET /api/products/bulk/jobs/{id}
{ "jobId": "guid", "kind": "…", "status": "Queued|Running|Done|Failed", "total": 120, "processed": 40, "changed": 30, "skipped": 6, "failed": 1, "needsManual": 3,
  "requestedByName": "…", "createdAt": "…", "startedAt": "…|null", "finishedAt": "…|null",
  "items": [{ "productId": "guid", "sku": "…", "outcome": "Changed|Skipped|NeedsManual|Failed", "before": "…|null", "after": "…|null", "message": "…" }] }
```
Helper nội bộ cho F2 (thuần, không gọi mạng): `CategoryAutoPicker.Pick(IReadOnlyList<EbayCategorySuggestion>)` → `(EbayCategorySuggestion? picked, string reason)`;
`ProductAspectAutoFill.Apply(Product, ProductAspectMappingDto)` → số ô đã điền (chỉ ô trống, `Source = "map"`).
`Product.enrichmentStatus` và `canCreateListing` giữ nguyên nghĩa.

**Tự động hoá team (F2)**:
```json
// GET/PUT /api/teams/{id}/automation
{ "teamId": "guid", "enabled": false, "autoCategory": true, "autoMapAspects": true, "aiApplyToDraft": false, "autoCreateDrafts": false,
  "variantMode": "none|ai", "targets": [{ "ebayAccountId": "guid", "marketplaceId": "EBAY_US", "itemLocation": "…", "merchantLocationKey": "…",
  "fulfillmentPolicyId": "…", "paymentPolicyId": "…", "returnPolicyId": "…", "priceMode": "Product|Set|Percent|Delta", "priceValue": null, "quantity": null }],
  "updatedAt": "…|null", "updatedByName": "…|null" }
// GET /api/products/{id}/automation-log
[{ "id": "guid", "step": "images|ai|category|aspects|precheck|draft", "outcome": "Done|Skipped|Stopped|Failed", "message": "…", "detailsJson": "…|null", "createdAt": "…" }]
// POST /api/products/{id}/automation/run → 202 { "queued": true }
```

## Hiện trạng đã kiểm (để không làm lại)

**Extension (F1)**
- `extension/src/extract.ts:875-945` `extractProduct` chỉ trích **một** trang sản phẩm; `sourceFromHost` (`:21-31`); **không có hàm nào trích danh
  sách từ trang tìm kiếm**. Walmart `walmartData` (`:284-293`) đọc `props.pageProps.initialData.data` (trang sản phẩm); trang tìm kiếm có
  `initialData.searchResult.itemStacks[]` (fixture thật ở `extract.test.ts:754`, chỉ có `itemStacks: []` nên **chưa biết chắc tên trường
  của từng item** — Codex phải lấy fixture thật, xem F1). Amazon `amazonAsin` (`:506-511`) chỉ dùng `[data-asin]` để lấy ASIN trang sản phẩm;
  không có fixture trang kết quả tìm kiếm. AliExpress không có gì cho danh sách.
- `popup.ts` chỉ luồng một sản phẩm: `extractActiveProduct` (`:189-203`) gửi `EXTRACT_PRODUCT` cho tab hiện tại; handler nhập (`:278-313`)
  chỉ đọc `result.productId`, **bỏ qua `warnings` và `result`** của server → nhân viên không thấy "giá VND", "chưa xếp hàng xử lý", v.v.
  `api()` (`:223-237`) ném lỗi theo `message`. `background.ts` chỉ 3 dòng (`onInstalled`); `content.ts` chỉ trả lời `EXTRACT_PRODUCT`.
  `manifest.json` permissions `storage, activeTab, scripting`; **không** có `tabs`/`alarms`; version `0.9.2` (cả `package.json:4`, `EXTRACTOR_VERSION` `extract.ts:15`).
- `scripts/package-extension-release.sh` chạy `npm ci`, test, `tsc --noEmit`, build rồi **chỉ copy** `manifest.json popup.html popup.css README.md`
  và `dist/background.js dist/content.js dist/popup.js` → file mới (html/css/dist khác) phải thêm vào dòng `cp`, nếu không gói thiếu file.
- Rate limit server cho import: policy `import` 30 request/phút/IP (`Program.cs:304-309`, `QueueLimit = 0` → 429 ngay) → hàng đợi Extension
  phải giãn ≥ 2 giây/sản phẩm và lùi lại khi gặp 429.
- Test extension dùng jsdom với `loadFixture(url, body)` (`extract.test.ts:5-13`); 35 test đang xanh.

**Nhập lại / dùng chung (F1)**
- `SourceProductService.ImportAsync` (`Features/SourceProducts/SourceProductService.cs:35-301`) **luôn tạo** `SourceProduct` + `Product` mới
  (`:181-224`), `AssigneeUserId = ImportedByUserId` (`:208`), `HasUserEdits = false` (`:220`), rồi `Enqueue<ProductEnrichmentJob>` (`:283`).
  Không tra fingerprint trước khi tạo.
- `Fingerprint()` (`:481-485`) = SHA256(`SOURCE|ID|URL bỏ #`) — URL Walmart mở từ tìm kiếm mang `?classType=…&from=/search` nên **cùng sản
  phẩm ra fingerprint khác** → phải bỏ URL khỏi khoá. Index `(TeamId, Fingerprint)` **không unique** (`Data/AppDbContext.cs:153`);
  `(TeamId, Source, SourceProductId, Channel)` cũng không unique (`:152`). `Fingerprint` maxLength 64 (`:149`).
- Test hiện tại `Import_allows_duplicate_source_and_creates_separate_products` (`tests/…/SourceProductImportTests.cs:176-194`) **khẳng định
  hành vi cũ** (hai lần import → hai product) → F1 phải viết lại thành hành vi mới.
- `ImportSourceProductResponse` (`SourceProductDtos.cs:22-31`): `Result = "created"`, `Warnings`, `EnrichmentStatus`. `SourceProduct`
  (`Entities/SourceProduct.cs`) không có tồn kho, số lần nhập, người nhập cuối; không có bảng lịch sử giá.
- `Product.HasUserEdits` (`Entities/Product.cs:27`) đặt `true` ở `ProductService.SaveAsync`, `ApplyAiAsync` (`ProductEnrichmentService.cs:138`),
  `ApplyTemplateAsync` (`ProductService.cs:358`). `TeamPricingSetting.CalculateSalePrice(cost, source)` (`Entities/TeamPricingSetting.cs:33-55`)
  đang dùng ở import (`SourceProductService.cs:165-169`, chỉ khi USD).
- `ProductDto` có `ImportedByUserId/ImportedAt` lấy từ `SourceProduct` (`ProductService.cs:408-413`); lọc `assignee=me` (`:63-78`) chỉ so
  `AssigneeUserId`. `ProductService.Visible` (`:389-398`) lọc theo team.
- **Tạo listing không ràng buộc người phụ trách**: `ListingService.LoadProductAsync` (`Features/Listings/ListingService.cs:914-923`) chỉ lọc
  `TeamId`; `LoadAccountAsync` (`:926-934`) dùng `VisibleAccounts` → nhân viên cùng team tạo được listing từ Product của người khác trên shop
  mình được gán. Không cần sửa gì cho yêu cầu "người crawl sau tạo listing trên shop của mình".
- Test không có fake `IBackgroundJobClient` (`CustomWebAppFactory.cs:71-86` chỉ fake eBay/AI/ảnh); Hangfire test dùng MemoryStorage và
  **không** `AddHangfireServer` (`Program.cs:214-231`) → job chỉ được xếp hàng, không chạy. Muốn đếm số lần enqueue phải thêm
  `FakeBackgroundJobClient` (ghi lại `Job.Method.Name` + tham số) và đăng ký thay `IBackgroundJobClient` trong factory.

**Listing (F3)**
- `Entities/Listing.cs:1-43` **không có `Title`/`Description`/thứ tự ảnh** — mọi listing cùng product gửi eBay y hệt nhau:
  `ToInventory` (`ListingService.cs:728-756`) lấy `listing.Product.Title/Description/Images`; `ToOffer` (`:758-776`) `ListingDescription =
  Product.Description ?? Product.Title`; `CollectPublishErrorsAsync` kiểm độ dài title (`:660`), mô tả (`:669`, `:683`), ảnh (`:670-677`) đều
  theo Product. `ListingDto.From` (`ListingDtos.cs:39-79`) chỉ có `ProductTitle`, `ProductImageUrl`. `AppDbContext.cs:249-274` cấu hình Listing.
- `BulkListingTarget` (`ListingDtos.cs:118-130`), `BulkCreateListingsRequest` (`:132-139`), `CreateListingRequest` (`:103-117`) **không có
  variantMode**; `BulkCreateAsync` (`ListingService.cs:304-378`) lặp product × target gọi `CreateCoreAsync` (`:89-136`) — chỗ thích hợp để sinh
  biến thể sau khi tạo nháp; `BulkCreateResultItem` (`:141-155`).
- `ListingPublishJob.Execute` (`Features/Listings/ListingPublishJob.cs:34-…`) chỉ chạy khi `QueuePublishAsync` (`ListingService.cs:380-399`,
  người bấm) enqueue; tuyệt đối không được gọi từ automation.
- AI: `IAiTextClient` (`Integrations/Ai/AiTextContracts.cs:55-61`) có 4 method; `AiProductContext` (`:26-33`) **không có** danh sách tiêu đề
  đã dùng/seed/hint. `HeuristicAiTextClient.SuggestSeoAsync` (`Integrations/Ai/HeuristicAiTextClient.cs:52-69`) trả **nguyên** title →
  không tạo được biến thể. `HttpAiTextClient.cs` là client thật (production đang chạy heuristic vì `AI_API_KEY` rỗng).
  `AiSuggestionService.SuggestSeoAsync` (`Features/Ai/AiSuggestionService.cs:169-189`) chỉ cho Dropship; `MarketplaceTextGuard.Sanitize/Violations`
  (`Common/Text/MarketplaceTextGuard.cs`) dùng để lọc email/số điện thoại. `FakeAiTextClient` (`tests/…/FakeAiTextClient.cs`) trả `SeoTitle` cố định.
- `EbayAccount` (`Entities/EbayAccount.cs`) có `DisplayName` sửa qua `PUT /api/ebay-accounts/{id}/display-name` (`EbayAccountsController.cs:101-109`,
  `RenameEbayAccountRequest` `EbayAccountDtos.cs:105-108`, UI `EbayAccountsPage.tsx:185-200, 419-426`) — mẫu để thêm `ListingStyleHint`.
- Frontend: `pages/ListingDetailPage.tsx:36-183` chỉ có sửa giá/SL (`:59-73`, chỉ khi Published) và bảng `dl` (`:123-145`); `ListingsPage.tsx`
  form tạo lẻ gửi cố định 11 trường (`:169-197`); `BulkPushPanel.tsx` `ShopTarget` (`:15-25`), mutation push (`:351-390`) gửi
  `{ productIds, targets, marketplaceId, categoryId }`.

**Kho sản phẩm (F4)**
- `ProductService.ListAsync` (`Features/Products/ProductService.cs:23-92`) lọc tag/search bằng SQL thô khi relational (`:29-45`), rồi
  **`Take(200)` cắt cứng** (`:88` InMemory, `:90` Postgres); không có `page/pageSize/total/sort`. Controller `List` (`ProductsController.cs:29-40`)
  nhận `status, channel, tag[], assignee, search`. `SourceProductService.ListAsync` (`SourceProductService.cs:303-324`) `Take(200)` (`:321`).
  `ListingService.ListAsync` (`:48-67`) cũng `Take(200)` — **không thuộc đợt này** (F3 đang sửa file đó).
- Mọi trang gọi `/api/products` và `/api/source-products` dạng **mảng**: `ProductsPage.tsx:86-95`, `SourceProductsPage.tsx:34-37`,
  `ListingsPage.tsx:96`, `TemplatesPage.tsx:70`, `AiJobsPage.tsx:10`, `CrawlerPage.tsx:14,18`, `CatalogHubPage.tsx:53-55`, `LandingPage.tsx:21-22`
  → đổi hình dạng response sẽ vỡ 6 trang ngoài vùng F4 → **giữ mảng khi không có `page`**, chỉ trả object khi có `page`.
- `ui/DataTable.tsx:38-60` phân trang **client** (`defaultPageSize`, `slice` ở `:86-88`), chân bảng ghi "chỉ 200 dòng mới nhất" (`:137`);
  không có prop cho phân trang server. Mẫu phân trang server đã có: `AuditLogPage` (`types.ts:163-168`) + `/api/audit-logs?page&pageSize`
  (`Features/Audit/AuditLogsController.cs:48-49,102-108`, clamp 10..100).
- `ProductBulkService` (`ProductBulkService.cs:62-280`): `BulkPrice/Text/Assign/Tags` **đồng bộ**, `LoadAsync` giới hạn 500 (`:245-266`),
  `BulkResult { Changed, Skipped, Failed, Applied, Items[BulkRowResult] }` (`:42-60`), controller routes `bulk/assign`, `bulk/tags`,
  `bulk-price`, `bulk-text` (`:283-330`). Không có job nền, không có tiến độ. `ProductsPage.tsx` bulk mode `'' | price | text | template | push | assign | tags`
  (`:23`), `selected` là `Set<string>` (`:67`), đổi bộ lọc xoá lựa chọn (`:72-75`), URL param qua `useParamState` (`lib/useListParams.ts:83-99`).
- `EbayTaxonomyService.SuggestCategoriesAsync(User actor, marketplaceId, q, ct)` (`Features/Ebay/EbayTaxonomyService.cs:125-144`) trả
  `{ Suggestions[{ CategoryId, Name, Path, Leaf }], Warnings }`, cần `actor` cho fallback token shop; `GetAspectsAsync` (`:44-…`) có cache DB.
  `ProductAspectMappingService.MapAsync` (`Features/Products/ProductAspectMappingService.cs:29-79`) **không ghi DB, không gọi AI**, trả
  `Mapped/Unmapped/Dropped/MissingRequired/Warnings`. `FakeEbaySellClient.SuggestCategoriesAsync` (`tests/…/FakeEbaySellClient.cs:204-215`) trả
  danh sách cứng, `GetCategoryAsync` (`:216-…`) coi `9999` là danh mục cha → mở rộng fake cho ca "1 gợi ý lá" / "gợi ý đầu là cha".
- Hangfire: `ProductEnrichmentJob` (`Features/Products/ProductEnrichmentJob.cs:14-16`) `AutomaticRetry(3, [30,120,600])` +
  `DisableConcurrentExecution("product-enrichment:{0}")`; `ListingPublishJob` `AutomaticRetry(3, [15,45,120])`; recurring ở
  `BackgroundJobs/HangfireRecurringJobs.cs:13-17`; **một queue `default`**, không có queue riêng, không có bảng trạng thái job trong DB
  (dashboard `/hangfire` chỉ dev). Test chạy job bằng cách gọi thẳng `job.Execute` (`tests/…/TestAuth.cs:114-119`).
- `ProductEnrichmentService.ProcessAsync` (`ProductEnrichmentService.cs:35-80`) ảnh → AI, ném lỗi để Hangfire retry; `RetryAsync` (`:82-101`)
  đặt Failed → Pending rồi enqueue; `GenerateAiSuggestionAsync` (`:152-207`) chỉ chạy khi `AiProcessingStatus != Ready`.

**Tự động hoá (F2)**
- `ProductEnrichmentState.CanCreateListing` (`Features/Products/ProductEnrichmentState.cs:23-26`) = ảnh Ready + AI Ready + `ContentReviewedAt`;
  `ContentReviewedAt` chỉ được đặt khi người bấm áp dụng AI (`ApplyAiAsync` `:137`) hoặc áp template. → automation tạo nháp bắt buộc đi qua
  cổng này: chỉ khi team bật `aiApplyToDraft`, hoặc người đã duyệt.
- Mẫu cài đặt team: `TeamPricingSetting` (entity 1 dòng/team, khoá `TeamId`), endpoint `GET/PUT /api/teams/{id}/pricing`
  (`Features/Teams/TeamsController.cs:91-154`, DTO `TeamPricingDtos.cs`), UI `TeamPricingCard` (`pages/TeamsPage.tsx:78-236`) đặt trong thẻ
  team (`:319-333`); test `TeamPricingTests.cs` (quyền đọc/ghi theo vai trò, team khác 404). Tab cài đặt ở `SettingsPage.tsx:67-71`/`TeamsPage.tsx:42-46`.
- `AuditLog` (`Entities/AuditLog.cs`) chỉ là nhật ký hành động chung; `ListingOperationLog` gắn với listing; **không có** log theo bước cho
  product → cần `ProductAutomationLog`.
- `ProductDetailPage.tsx:305-325` là khối trạng thái xử lý nền (nút "Thử xử lý lại" `:311-313`) — đặt khối "Tự động hoá" ngay dưới.

**D1 (đợt sau, không làm ở đây)**: `EbayOrderLine` (`Entities/EbayOrderLine.cs`) chỉ có `Sku/ItemId/Title`, chưa nối `Listing → Product →
SourceProduct` → chưa biết link mua hàng nguồn/giá vốn cho đơn. Lịch sử giá `SourceProductPriceHistory` của F1 là dữ liệu đầu vào cho D1.

---

## F1 — Extension 0.10: crawl hàng loạt + nhập lại là cập nhật, sản phẩm dùng chung theo team (ưu tiên cao) — Codex code · AI review · Minsu thử trên trang thật — ⏳ CHƯA làm: chờ Minsu lưu 2 fixture trang tìm kiếm vào Ebay-Manager-Grok-f1/extension/fixtures/

Worktree `/Users/loveminsu/Desktop/Ebay-Manager-Grok-f1`, nhánh `codex/F1-extension-batch-crawl`.

**Vấn đề.** Nhân viên phải mở từng trang sản phẩm rồi bấm Nhập; nhập lại cùng sản phẩm tạo Product mới (`ImportAsync` không tra fingerprint),
hai nhân viên cùng crawl một món là hai lần rehost ảnh + hai lần AI; popup không hiện cảnh báo của server.

### F1(a) Extension: chọn nhiều kết quả, hàng đợi có tiến độ

**Logic.**
1. `extension/src/extractList.ts` (mới, thuần, test được bằng jsdom): `extractList(): { source, pageKind: 'search', items: ListedItem[] }` với
   `ListedItem { source, sourceProductId, url, title, price?: number, currency?: string, image?: string, sponsored: boolean }`.
   - **Walmart**: `location.pathname` là `/search` hoặc `/browse/…` và `#__NEXT_DATA__` có `props.pageProps.initialData.searchResult.itemStacks[].items[]`.
     Tên trường từng item (`usItemId`, `name`, `canonicalUrl`, `imageInfo.thumbnailUrl`, `priceInfo.linePrice`…) **phải lấy từ fixture thật**:
     Minsu lưu một trang tìm kiếm Walmart (Ctrl+S, "Webpage, HTML only") vào `extension/fixtures/walmart-search-20260914.html` (cắt bớt còn
     ≤ 300 KB, chỉ giữ `#__NEXT_DATA__` và vài thẻ `img`); Codex đọc fixture rồi mới viết selector — không đoán. Bỏ item không có `usItemId`
     hoặc là quảng cáo (`isSponsoredFlag`/`sponsoredProduct` nếu có). Trình duyệt của AI bị Walmart chặn nên AI không lấy fixture được.
   - **Amazon**: trang `/s?…`: `div[data-component-type="s-search-result"][data-asin]` → `sourceProductId = data-asin`, `url = h2 a[href]`
     (chuẩn hoá thành `https://www.amazon.<tld>/dp/<ASIN>`), `title = h2 span`, `image = img.s-image[src]`, `price = .a-price .a-offscreen`
     (qua `parsePrice`), `sponsored = có chữ "Sponsored"/"Được tài trợ" trong `.puis-sponsored-label-text` hoặc `[data-component-type="sp-sponsored-result"]`.
     Fixture: tự dựng từ một trang thật đã lưu (`extension/fixtures/amazon-search-20260914.html`, Minsu cung cấp; cắt như trên).
   - **AliExpress**: extractor hiện **không** có hỗ trợ danh sách và trang tìm kiếm của AliExpress render bằng JS/obfuscated → **không làm** trong
     đợt này; popup ghi "AliExpress: chỉ nhập từng trang sản phẩm". Ghi rõ trong README.
   - Trang không phải tìm kiếm → `pageKind: 'product'` để popup giữ luồng cũ.
2. `content.ts` thêm message `EXTRACT_LIST` (trả `extractList()`), giữ `EXTRACT_PRODUCT`.
3. `extension/src/queue.ts` (mới, thuần, **không** chạm `chrome.*`): máy trạng thái hàng đợi lưu được vào JSON:
   `QueueState { batchId, status: 'idle'|'running'|'paused'|'blocked'|'done', items: QueueItem[], settings: { delayMs (mặc định 2000, 2000–10000), skipSponsored: true }, startedAt, finishedAt }`,
   `QueueItem { key = source|id, source, sourceProductId, url, title, status: 'pending'|'running'|'created'|'updated'|'error'|'skipped', message?, productId?, warnings?: string[], attempts }`.
   Hàm: `enqueue(state, items)` (bỏ trùng theo `key`, tối đa **200** mục/đợt), `next(state)`, `markResult(...)`, `pause/resume/clear`,
   `shouldBackoff(error)` (429 → chờ 30 giây rồi thử lại 1 lần; lỗi bot (`WALMART_RELOAD_MESSAGE`, tiêu đề trang chứa "Robot or human",
   Amazon "Enter the characters you see") → `status: 'blocked'`, dừng cả đợt).
4. `background.ts` chạy hàng đợi (popup đóng vẫn chạy): trạng thái ở `chrome.storage.local['importQueue']`; với mỗi mục: `chrome.tabs.create({ url, active: false })`
   → chờ `tabs.onUpdated` `status === 'complete'` (timeout 30 giây → `error` "Trang tải quá lâu") → `tabs.sendMessage(EXTRACT_PRODUCT)`
   (fallback `scripting.executeScript` như `popup.ts:193-197`) → `POST /api/source-products/import` (cùng `api()` hiện có, chuyển hàm `api` sang
   `extension/src/api.ts` để popup và background dùng chung; kèm `channel/podKind` của lúc bấm, `clientBatchId`, `extractorVersion`) → đóng tab →
   ghi kết quả (`result`, `productId`, `warnings`) → `setTimeout(delayMs)` (dưới 30 giây để service worker không bị tắt giữa chừng). Thêm
   `"tabs"` vào `permissions` nếu `tabs.query`/`tabs.create` cần (ghi lý do trong manifest bằng chú thích ở README, manifest không cho comment).
   Nếu service worker bị tắt, popup mở lại gửi `QUEUE_RESUME` → chạy tiếp từ mục `pending` đầu tiên; mục đang `running` dở → đặt lại `pending`.
   Popup gửi `QUEUE_PAUSE`, `QUEUE_RESUME`, `QUEUE_CLEAR`, `QUEUE_STATE`.
5. "Nhập tất cả tab đang mở cùng nguồn": `chrome.tabs.query({ currentWindow: true })` → lọc tab có `url` cùng `sourceFromHost` với tab hiện tại và là
   trang sản phẩm (đường dẫn `/ip/`, `/dp/`, `/item/`…) → đưa vào hàng đợi với `url` của tab; **không** mở tab mới cho những tab đã mở (gửi
   `EXTRACT_PRODUCT` thẳng vào tab đó), không đóng tab của nhân viên.
6. Popup (`popup.html/.css/.ts`): khi `pageKind === 'search'` hiện khối **"Bước 2 · Chọn sản phẩm trên trang tìm kiếm"**: danh sách kết quả (ảnh nhỏ,
   tiêu đề, giá, nhãn "Tài trợ"), checkbox từng dòng, "Chọn tất cả (N)", "Bỏ kết quả tài trợ" (mặc định bật), nút **"Nhập N sản phẩm đã chọn"**,
   nút **"Nhập tất cả tab đang mở cùng nguồn (M)"**. Khối **"Hàng đợi"**: thanh tiến độ `x/N`, đếm `Đã tạo · Đã có trong kho · Lỗi`, dòng hiện tại,
   nút Tạm dừng/Tiếp tục/Xoá, trạng thái `blocked` hiện "Bị chặn kiểm tra bot — mở tab, xác minh rồi bấm Tiếp tục". Mỗi mục xong hiện `warnings`
   của server (chuỗi, tối đa 3 dòng, nút "…" xem hết). Luồng một sản phẩm cũ giữ nguyên, **và cũng hiện `warnings`**; `result === 'updated'` →
   "Đã có trong kho · mở sản phẩm" (không phải "Đã nhập vào kho").
7. Version: `manifest.json`, `package.json`, `EXTRACTOR_VERSION` → `0.10.0`. README extension thêm mục "Crawl hàng loạt" và giới hạn AliExpress.

### F1(a2) Kho POD: crawl hàng loạt web Shopify / WooCommerce (bổ sung 2026-09-15 theo yêu cầu Minsu)

**Vấn đề.** Sản phẩm POD nằm trên web bán hàng riêng (Shopify, WooCommerce; nguồn `Website`), không phải Walmart/Amazon. Extension 0.9.x
đã đọc được **trang sản phẩm** Website (`extract.ts:37-38` nhận diện Shopify qua `cdn.shopify.com` + `/products/`, WooCommerce qua
`body.single-product` / `.woocommerce-product-gallery`; ảnh `:449-458`; giá `:840-843`; JSON-LD `:879-891`), nhưng chưa có cách lấy
**danh sách** sản phẩm của một cửa hàng.

**Logic** (thêm vào `extractList.ts`, dùng chung `queue.ts`; KHÔNG cần fixture HTML từ Minsu vì hai nền tảng này có JSON công khai):
1. **Shopify**: trang `/collections/<handle>` hoặc `/collections/all` → gọi cùng origin `GET /collections/<handle>/products.json?limit=250&page=N`
   (trang chủ/`/products` → `/products.json`). Mỗi item: `sourceProductId = handle` (giống `websiteId` đang dùng cho trang sản phẩm — kiểm
   `extract.ts:563` để khớp fingerprint), `url = origin + /products/<handle>`, `title`, `price = min(variants[].price)`, `image = images[0].src`
   (qua `upgradeShopifyImage`), `available = variants.some(v => v.available)`. Lặp trang tới khi rỗng, tối đa 1.000 sản phẩm/cửa hàng.
   Cửa hàng tắt `products.json` (403/404) → rơi về đọc DOM lưới sản phẩm (`a[href*="/products/"]` trong `.collection`, `.product-grid`,
   `[data-product-id]`) và báo "Chỉ lấy được sản phẩm đang hiển thị trên trang".
2. **WooCommerce**: trang `/shop`, `/product-category/…` → gọi cùng origin `GET /wp-json/wc/store/v1/products?per_page=100&page=N`
   (Store API công khai, không cần khoá). Mỗi item: `sourceProductId = id` hoặc `slug` (khớp với `websiteId` hiện tại — Codex kiểm và ghi rõ),
   `url = permalink`, `title = name`, `price = prices.price / 10^prices.currency_minor_unit`, `image = images[0].src`. Store API tắt → rơi về DOM
   `ul.products li.product a.woocommerce-LoopProduct-link`.
3. Nguồn ghi `Website`, kho `Pod`, `podKind` do người chọn ở popup **một lần cho cả đợt** (T-shirt 2D/3D…); popup chặn nếu chưa chọn.
4. Etsy: trang tìm kiếm Etsy chặn bot và đổi cấu trúc thường xuyên → **không làm** đợt này, popup ghi "Etsy: chỉ nhập từng trang sản phẩm".
5. Mỗi item trong hàng đợi vẫn được **mở trang sản phẩm thật** để crawl đầy đủ (mô tả, biến thể, thuộc tính) như luồng đơn lẻ; danh sách
   chỉ để chọn và xếp hàng — không nhập dữ liệu rút gọn từ JSON danh sách.

**Fixture/test.** `extension/src/extractList.test.ts` thêm: fixture JSON `products.json` Shopify (tự viết theo cấu trúc thật: `products[].handle/title/variants[].price,available/images[].src`),
fixture JSON Store API WooCommerce (`id/slug/name/permalink/prices.price,currency_minor_unit/images[].src`), ca 403 → DOM fallback,
ca lặp trang dừng khi rỗng, ca >1.000 dừng và cảnh báo. Minsu cung cấp **1 URL cửa hàng Shopify và 1 URL WooCommerce đang crawl thật** để Codex
kiểm bằng tay (ghi vào file đề bài chỗ này: ______ ), không commit dữ liệu của cửa hàng đó.

### F1(b) Server: nhập lại là cập nhật, dữ liệu xử lý một lần, sản phẩm dùng chung

**Logic.**
1. **Khoá trùng** = `(TeamId, Fingerprint)` với `Fingerprint = sha256(UPPER(source)|UPPER(sourceProductId)|UPPER(channel))` (bỏ URL vì query
   string theo dõi làm cùng sản phẩm ra khoá khác; giữ channel vì một món có thể vào cả Dropship và POD như hai Product khác nhau — Amazon).
   Migration `AddSourceProductDedupAndImporters`:
   - Tính lại `Fingerprint` cho dữ liệu cũ bằng SQL thuần (Postgres ≥ 11 có `sha256()`):
     `UPDATE "SourceProducts" SET "Fingerprint" = encode(sha256(convert_to(upper("Source")||'|'||upper("SourceProductId")||'|'||upper("Channel"),'UTF8')),'hex')`.
   - Xử lý trùng đã có **trước** khi tạo unique index: trong mỗi nhóm `(TeamId, Fingerprint)` giữ dòng **mới nhất** (`CreatedAt` lớn nhất) làm
     chính; các dòng cũ giữ nguyên Product của chúng (đã rehost/AI rồi, không gộp) nhưng `Fingerprint = Fingerprint || '|dup|' || left("Id"::text, 8)`
     để không vướng index (nới `Fingerprint` maxLength 64 → 80). Ghi chú tiếng Việt trong migration vì sao không gộp Product.
   - Tạo unique index `(TeamId, Fingerprint)` thay index thường ở `AppDbContext.cs:153`.
   - Bảng `SourceProductPriceHistory` (Id, SourceProductId FK cascade, Price numeric(18,2), Currency(3), Available bool?, RecordedAt, RecordedByUserId)
     index `(SourceProductId, RecordedAt)`; backfill 1 dòng/snapshot cũ từ `Price/Currency/CreatedAt/ImportedByUserId`.
   - Bảng `ProductImporters` (ProductId FK cascade, UserId FK restrict, SourceProductId?, ImportedAt) unique `(ProductId, UserId)`; backfill từ
     `Products.SourceProductId → SourceProducts.ImportedByUserId`.
   - `SourceProduct` thêm `Available` (bool?), `ImportCount` (int, mặc định 1), `LastImportedAt`, `LastImportedByUserId`.
   `Product` thêm navigation `ICollection<ProductImporter> Importers`.
2. `ImportAsync` sau khi validate: tra `SourceProducts` theo `(teamId, fingerprint)`:
   - **Chưa có** → như cũ (tạo snapshot + Product + enqueue) **và** thêm `ProductImporter`, thêm mốc giá đầu tiên, `Result = "created"`.
   - **Đã có** → **không tạo Product, không enqueue gì**:
     - Cập nhật snapshot: `SourceUrl, Title, Description, Price, Currency, ImagesJson, VariantsJson, ItemSpecificsJson, RawJson, Available, UpdatedAt,
       LastImportedAt/By, ImportCount++`. Nếu giá/tiền tệ/`Available` đổi so với mốc mới nhất → thêm `SourceProductPriceHistory`.
     - Warnings: luôn `"Sản phẩm đã có trong kho, do <tên người nhập đầu> nhập lúc <dd/MM/yyyy HH:mm> (giờ VN)."`; giá tăng →
       `"Giá nguồn tăng từ 36.99 USD lên 39.99 USD (+8,1%)."`; giảm → tương tự; `Available == false` → `"Nguồn báo hết hàng."`; tiền tệ đổi →
       `"Tiền tệ nguồn đổi từ USD sang VND, kiểm tra lại giá bán."`; Product đã `Archived` → `"Sản phẩm đang lưu trữ, mở lại nếu muốn bán."`.
     - Product (nếu `SourceProduct.ProductId` có và cùng team): `CostPrice = giá mới` **luôn** (giá vốn là sự thật); `SalePrice` tính lại theo
       `CalculateSalePrice` **chỉ khi** `HasUserEdits == false` và tiền tệ USD; `Title/Description` và aspects `Source = "crawl"` chỉ thay khi
       `HasUserEdits == false` **và** `ContentReviewedAt == null` (chưa ai duyệt nội dung; giữ nguyên aspects `map/ai/user`); **không** đụng
       `Images`, `ImageProcessingStatus`, `AiProcessingStatus`, `AiSuggested*` — ảnh và AI đã chạy một lần, không chạy lại (người dùng muốn thì
       bấm "Thử xử lý lại"/F4 "Xử lý lại"). `SourceProduct.ProductId == null` (snapshot chưa tạo product, luồng `ConvertAsync`) → chỉ cập nhật snapshot.
     - Thêm `ProductImporter` cho người nhập nếu chưa có; `AssigneeUserId` **giữ người đầu tiên**. Ghi `AuditLog` `source_product.reimport`
       (metadata: `priceFrom/priceTo/available/importer`).
     - `Result = "updated"`, `ProductId`, `EnrichmentStatus = ProductEnrichmentState.Status(product)`, `PriceChange`, `FirstImportedByName/At`, `ImportCount`.
   - Đua: hai nhân viên nhập cùng lúc → unique index ném `DbUpdateException` → rollback, đọc lại theo fingerprint và chạy nhánh "đã có" (thử lại
     đúng 1 lần); vẫn lỗi → 409 `import_conflict` như cũ. Chú thích: InMemory không kiểm unique nên test đua chỉ chạy tuần tự.
   - Team khác nhập cùng fingerprint → Product riêng của team đó (khoá có TeamId), không thấy gì của team kia.
3. `SourceProductDto`/`GetAsync`: thêm `available, importCount, lastImportedAt, lastImportedByName, priceHistory` (50 mốc mới nhất, chỉ ở `GetAsync`).
   `ProductDto`: `Importers` (người phụ trách đứng đầu nếu có trong danh sách), `ImporterCount`; `ProductService.ToDto` include `Importers`
   + tên (một query gộp, không N+1); nhánh `assignee == "me"` (`ProductService.cs:63-78`) thành `AssigneeUserId == me || Importers.Any(i => i.UserId == me)`
   (giữ nguyên các nhánh `none`/Guid). **Không** sửa gì khác trong `ProductService`/`ProductsController` (F4 đang sửa phân trang).
4. `docs/EXTENSION-QA-20260906.md` thêm mục 11 (0.10.0: crawl hàng loạt, nhập lại = cập nhật, gói phát hành + SHA-256).

### F1(c) Đóng gói
`./scripts/package-extension-release.sh` phải gói đủ file mới (sửa dòng `cp`), chạy được từ sạch (`npm ci`), gói không chứa source/`node_modules`/key.
Nộp kèm đường dẫn zip + SHA-256 trong mô tả nhánh (không commit `releases/`).

**Giao diện.** Chỉ popup Extension (mô tả ở mục 6); **không sửa frontend web** (cột "+n người khác đã crawl" và lọc "Tôi" là của F4 theo hợp đồng).

**Test (viết đỏ trước).**
- `extension/src/extractList.test.ts`: fixture Walmart search thật → ra đúng N item có `usItemId`, url canonical, bỏ item tài trợ; fixture Amazon search →
  ASIN/url `/dp/`, giá qua `parsePrice`, nhãn tài trợ; trang sản phẩm thường → `pageKind: 'product'`; trang AliExpress search → lỗi tiếng Việt "chưa hỗ trợ".
- `extension/src/queue.test.ts`: enqueue bỏ trùng và chặn > 200; `next` theo thứ tự; 429 → backoff 30 s rồi thử lại 1 lần; lỗi bot → `blocked` và
  không lấy mục tiếp; pause/resume; mục `running` khi resume từ storage → về `pending`; `markResult('updated')` đếm vào "Đã có trong kho".
- `extension/src/popupNotice.test.ts` (mở rộng): hàm mới `serverNotice(result)` trả "Đã có trong kho · mở sản phẩm" cho `updated`, và gộp `warnings`.
- `tests/EbayManager.Api.Tests/SourceProductReimportTests.cs` (mới) + sửa `SourceProductImportTests.cs:176-194`:
  - Hai user **cùng team** import cùng `(source, sourceProductId, channel)` (URL khác nhau: một có `?from=/search`) → **1** `SourceProduct`, **1** `Product`,
    lần 2 `result == "updated"` cùng `productId`, `ProductImporters` có **2** dòng, `AssigneeUserId` = người đầu, `FakeBackgroundJobClient` ghi
    nhận **1** lần `ProductEnrichmentJob.Execute` (thêm fake vào `CustomWebAppFactory`), `warnings` có tên người nhập đầu.
  - User **team khác** import cùng fingerprint → Product riêng, `result == "created"`, không thấy product team kia.
  - Giá đổi 36.99 → 39.99 → `priceHistory` 2 mốc, `priceChange.percent ≈ 8.1`, warning "tăng"; `Product.CostPrice = 39.99`; product chưa sửa tay
    → `SalePrice` tính lại theo markup team (seed `TeamPricingSetting` 10%).
  - Product đã `HasUserEdits = true` (PUT `/api/products/{id}` trước) → `SalePrice`, `Title`, aspects `user` **không đổi**, `CostPrice` vẫn cập nhật.
  - `available: false` → warning "hết hàng", `SourceProductDto.available == false`; không gửi `available` → null, không có warning.
  - Snapshot cũ + fingerprint tính lại: seed 2 dòng cùng team, cùng source/id/channel nhưng URL khác (như dữ liệu trước migration) rồi gọi
    `MigrationRepair` (hàm tách riêng, thuần C#, dùng chung với migration nếu không thể chạy SQL trên InMemory) → dòng cũ mang hậu tố `|dup|`.
  - `GET /api/products?assignee=me` của người nhập thứ hai thấy product; `GET /api/products/{id}` có `importers` 2 người.
  - Cách ly: nhân viên team B không đọc được snapshot/lịch sử giá team A (giữ ca cũ `Team_b_cannot_read_team_a_source_product`).

**Tiêu chí nghiệm thu.** Extension 0.10.0: test + `tsc --noEmit` + build xanh, gói tạo được bằng script; trên trang tìm kiếm Walmart thật (Minsu) chọn
5 sản phẩm → 5 mục chạy lần lượt cách ≥ 2 giây, popup đóng mở vẫn thấy tiến độ, mỗi mục hiện warnings; nhập lại 1 sản phẩm → "Đã có trong kho",
DB không thêm Product, Hangfire không thêm job; migration chạy được trên DB production hiện có (2 snapshot Walmart, có dữ liệu trùng
`17296107899`? — kiểm bằng `watch-crawl.sql` sau deploy); suite backend xanh; không thêm dependency; `.env`/secret không đụng.

---

## F3 — Listing riêng theo shop: tiêu đề/mô tả/thứ tự ảnh riêng + AI sinh biến thể (ưu tiên cao) — Codex code · AI review · Minsu duyệt UI — ✅ Codex xong (e94f092), AI review + ghép main f66fbad; Minsu duyệt UI: chưa

Worktree `/Users/loveminsu/Desktop/Ebay-Manager-Grok-f3`, nhánh `codex/F3-listing-variants`.

**Vấn đề.** Một product đẩy lên 3 shop là 3 listing giống hệt (`ToInventory`/`ToOffer` lấy thẳng `Product.*`) → eBay dễ coi là trùng/spam.
Cần mỗi listing có bản riêng: tiêu đề, mô tả, thứ tự ảnh + ảnh chính; AI/heuristic sinh biến thể **khác đủ** so với bản gốc và các listing khác
cùng product; **không tạo ảnh mới bằng AI** trong đợt này (chỉ sắp xếp lại ảnh có sẵn).

**Logic.**
1. `Listing` thêm: `Title` (string?, maxLength 80), `Description` (string?, `text`), `ImageOrderJson` (string?, `text`, JSON mảng `ProductImage.Id`
   theo thứ tự gửi eBay, phần tử đầu là ảnh chính; dùng Id chứ không dùng URL để rehost đổi URL không vỡ), `VariantSeed` (int, mặc định 0),
   `VariantSource` (string?, maxLength 16: `ai|heuristic|user`), `VariantGeneratedAt` (DateTimeOffset?). `EbayAccount` thêm `ListingStyleHint`
   (string?, maxLength 300). Migration `AddListingVariantFields` (cả hai bảng, cột nullable/có default).
2. Hàm "hiệu lực" trong `ListingService` (hoặc `ListingContent` static): `EffectiveTitle(listing) = Title ?? Product.Title`,
   `EffectiveDescription = Description ?? Product.Description`, `EffectiveImages(listing)` = ảnh Product theo `ImageOrderJson` (Id không còn thì bỏ;
   ảnh Product không nằm trong danh sách thì **không gửi** — danh sách là đầy đủ; null/rỗng → toàn bộ ảnh Product theo `SortOrder`).
   `ToInventory` (`ListingService.cs:728-756`), `ToOffer` (`:758-776`), `CollectPublishErrorsAsync` (`:660, 669, 670-677, 683`) đều dùng bản hiệu lực.
   `ListingDto` thêm các trường ở Hợp đồng; `titleDiffPercent/descriptionDiffPercent` tính khi build DTO (so với Product), null khi không có bản riêng.
3. `Common/Text/TextSimilarity.cs`: `WordOverlapPercent(a, b)` Jaccard theo từ (lowercase, bỏ dấu câu, từ ≥ 2 ký tự); thuần, có test.
4. `IAiTextClient.SuggestListingVariantAsync(AiVariantContext, ct)`:
   - `HeuristicAiTextClient`: **xác định theo `Seed`** (Random(seed)): tiêu đề = đảo thứ tự các cụm tách bởi `,` `-` `|` `–`, thêm/bớt 1–2 từ khoá
     lấy từ `AspectHints` (Brand, Color, Material, Size, Format, Model… **chỉ giá trị có thật**), bỏ từ lặp, cắt ≤ 80; mô tả = đổi thứ tự đoạn/câu,
     chèn một dòng "Thông số: Brand · Color · …" từ aspects ở đầu hoặc cuối tuỳ seed, giữ nguyên mọi số liệu; `StyleHint` heuristic **không hiểu**
     → thêm warning "Bộ đề xuất heuristic chưa dùng được gợi ý phong cách". Sau khi sinh, nếu overlap với bất kỳ `UsedTitles` > 70% → thử seed+1
     (tối đa 3 lần), vẫn quá → trả kèm warning "Biến thể còn giống bản gốc N%".
   - `HttpAiTextClient`: prompt tiếng Anh nêu rõ: giữ đúng sự thật, không thêm thông tin không có trong aspects/mô tả, tiêu đề ≤ 80 ký tự,
     **khác ≥ 30% từ** so với từng tiêu đề trong `UsedTitles`, mô tả đổi cấu trúc đoạn; kèm `StyleHint` nếu có (rỗng thì bỏ dòng đó); trả JSON
     `{ title, description }`. Sau khi nhận: `MarketplaceTextGuard.Sanitize`, kiểm overlap như trên (sinh lại 1 lần với seed+1), `Source = "ai"`.
   - `FakeAiTextClient` (test): `VariantCalls`, `LastVariantContext`, trả tiêu đề theo seed (ví dụ `$"{SeoTitle} Variant {seed}"` đảo cụm) để test
     phân biệt được các listing.
5. `Features/Listings/ListingVariantService.cs`: `GenerateAsync(Listing listing, int? seed, ct)` → nạp Product + aspects + `UsedTitles` =
   `Product.Title` + `EffectiveTitle` của mọi listing khác cùng `ProductId` (không tính listing `Ended`), `StyleHint = listing.EbayAccount.ListingStyleHint`,
   `MarketplaceId`; gọi AI; trả `AiVariantSuggestion` + diff%. `ApplyAsync(listing, suggestion, source)` ghi `Title/Description/VariantSource/
   VariantGeneratedAt/VariantSeed`, không SaveChanges (caller quyết định). Dùng bởi endpoint, bulk và F2.
6. Endpoint `POST /api/listings/{id}/ai/variant` `{ seed? }` → đề xuất **không lưu** (`label: "Đề xuất — chưa lưu"`); chỉ Draft/Failed; `EnsureCanOperate`.
   Endpoint `PUT /api/listings/{id}/content` → lưu bản riêng (validate: title 3–80 ký tự sau trim, mô tả ≤ 50.000 và qua `MarketplaceTextGuard.Violations`
   → 400 field `description`; `imageOrder` phải là tập con Id ảnh của product, ≥ 1 ảnh, ≤ 24) — chỉ Draft/Failed, listing khác → 409
   `listing_not_editable` "Listing đã đăng, sửa nội dung trên eBay bằng Revise (đợt sau)". Ghi `AuditLog` `listing.content_update`. `VariantSource = "user"`
   khi người sửa tay.
7. `BulkCreateListingsRequest.VariantMode` (`none` mặc định | `ai`) và `CreateListingRequest.VariantMode`: sau khi `CreateCoreAsync` tạo nháp, nếu `ai` →
   `GenerateAsync(listing, seed: thứ tự target)` rồi `ApplyAsync`; AI lỗi → nháp **vẫn tạo**, `item.VariantWarning = "Chưa sinh được biến thể, dùng nội dung
   sản phẩm."`. `UsedTitles` cộng dồn trong cùng đợt bulk để 3 shop ra 3 tiêu đề khác nhau. Việc người dùng chọn `variantMode: ai` ở form là
   hành động người → được phép ghi thẳng vào nháp (vẫn Draft).
8. `PUT /api/ebay-accounts/{id}/listing-style-hint` (TeamAdmin/SystemAdmin của team đó; ≤ 300 ký tự; null/rỗng = xoá), `EbayAccountDto.ListingStyleHint`.
   **Không** đổi gì khác trong `EbayAccountService`.

**Giao diện.**
- `pages/ListingDetailPage.tsx`: Card mới **"Nội dung riêng cho cửa hàng này"** (dưới Card chi tiết): ô tiêu đề (đếm ký tự /80), textarea mô tả, danh sách
  ảnh của product với checkbox "gửi lên eBay", nút ▲/▼ đổi thứ tự và "Đặt làm ảnh chính" (không kéo-thả, không thư viện), badge
  "Khác X% so với bản gốc" cho tiêu đề và mô tả (tô cam khi < 30%), nút **"AI sinh biến thể"** → bảng "Đề xuất — chưa lưu" (tiêu đề, mô tả,
  nguồn heuristic/ai, cảnh báo) với "Dùng bản này" (điền vào form, chưa lưu) / "Bỏ", nút **"Dùng lại nội dung sản phẩm"** (xoá bản riêng), nút
  **Lưu nội dung** (gọi `PUT /content`). Listing `Published/Queued/Publishing/Ended` → chỉ xem, ghi "Sửa nội dung sau khi đăng sẽ có ở đợt Revise".
  Kế toán chỉ xem. Dòng nhắc cố định: "Lưu chỉ cập nhật bản nháp — đăng eBay vẫn do bạn bấm."
- `pages/ListingsPage.tsx`: cột tiêu đề hiện `effectiveTitle` (badge nhỏ "Riêng" khi có `title`), form tạo lẻ thêm checkbox "AI sinh tiêu đề/mô tả khác bản gốc".
- `components/BulkPushPanel.tsx`: `AppSelect` **"Biến thể nội dung"**: "Dùng nguyên nội dung sản phẩm" / "AI sinh tiêu đề + mô tả khác nhau cho từng cửa hàng"
  (gửi `variantMode`), kết quả sau tạo thêm cột tiêu đề biến thể + cảnh báo. Giữ nguyên mọi thứ khác của L2–L4/E4.
- `pages/EbayAccountsPage.tsx`: ô "Gợi ý phong cách listing" (textarea ≤ 300, ví dụ "tiêu đề ngắn, nhấn từ khoá thương hiệu") cạnh ô đổi tên,
  chỉ TeamAdmin/SystemAdmin sửa; mô tả "AI dùng gợi ý này khi sinh biến thể cho cửa hàng; để trống thì bỏ qua."

**Test (viết đỏ trước).**
- `tests/EbayManager.Api.Tests/ListingVariantTests.cs`:
  - `TextSimilarity.WordOverlapPercent("Acme Steel Widget", "Steel Widget Acme") == 100`; câu khác một nửa từ ≈ 50.
  - Bulk 1 product × 3 shop, `variantMode: "ai"` → 3 listing `Draft`, 3 `title` đôi một overlap ≤ 70% và ≤ 70% với `Product.Title`; `FakeAi.VariantCalls == 3`;
    `LastVariantContext.UsedTitles` của lần 3 chứa 2 tiêu đề trước.
  - `variantMode: "none"` → `title == null`, `effectiveTitle == Product.Title`, `FakeAi.VariantCalls == 0`.
  - `POST /ai/variant` không đổi DB (đếm/so sánh listing trước sau); `PUT /content` lưu và `ToInventory` ra đúng `Title/Description/ImageUrls` theo `imageOrder`
    (ảnh bị bỏ không gửi, ảnh chính đứng đầu); `imageOrder` có Id lạ → 400 field `imageOrder`; listing Published → 409.
  - Heuristic (dùng `HeuristicAiTextClient` trực tiếp): cùng seed cho cùng kết quả; seed khác cho tiêu đề khác; tiêu đề chỉ chứa từ có trong
    title/aspects gốc (không bịa); mô tả giữ nguyên các số (regex số) của bản gốc.
  - `ListingStyleHint`: shop có hint → `LastVariantContext.StyleHint` đúng chuỗi; shop không có → null; `PUT /listing-style-hint` Employee → 403,
    team khác → 404, > 300 ký tự → 400.
  - `CheckAsync` báo lỗi độ dài theo `Title` riêng (81 ký tự) chứ không theo `Product.Title`.
  - Publish job (gọi thẳng `ListingPublishJob.Execute` với FakeSell) gửi `InventoryItemRequest.Title` = bản riêng — chứng minh biến thể lên eBay; và
    **không** có test nào gọi publish tự động từ bulk/variant.
- Frontend `pages/ListingDetailPage.test.tsx` (mẫu `ListingDraftPricing.test.tsx`): hiện "Khác X%"; bấm "AI sinh biến thể" → hiện "Đề xuất — chưa lưu" và
  chưa gọi `PUT`; "Dùng bản này" + "Lưu nội dung" → gọi `PUT /content` đúng payload; đổi thứ tự ảnh gửi `imageOrder` đúng; listing Published không có nút Lưu.
  `components/BulkPushVariant.test.tsx`: chọn "AI sinh…" → payload bulk có `variantMode: "ai"`.

**Tiêu chí nghiệm thu.** Migration chạy trên DB có sẵn (listing cũ `title == null` → hành vi y hệt trước); suite backend/frontend xanh; `package.json`
không đổi; không thêm nút Publish/List tự động; heuristic không bịa từ; Minsu duyệt UI trên manusops.com với product Walmart thật đẩy 2 shop Sandbox.

---

## F4 — Thao tác hàng loạt trong kho chạy nền + phân trang server (ưu tiên cao) — Codex code · AI review · Minsu duyệt UI — ✅ Codex xong (d54b8a5), ghép main cd88b50 (gộp tay types.ts); Minsu duyệt UI: chưa

Worktree `/Users/loveminsu/Desktop/Ebay-Manager-Grok-f4`, nhánh `codex/F4-bulk-catalog-pagination`.

**Vấn đề.** Sau F1, một đợt crawl 50–200 sản phẩm là bình thường; kho cắt cứng 200 dòng (`ProductService.cs:88-90`), sản phẩm thứ 201 biến mất không
báo; chọn danh mục/ghép thuộc tính/xử lý lại phải làm từng sản phẩm (E3).

**Logic — phân trang.**
1. `GET /api/products` thêm `page` (≥ 1), `pageSize` (mặc định 50, clamp 10..200), `sort` (`updatedAt|createdAt|title|sku|salePrice|status`, mặc định
   `updatedAt`), `dir` (`asc|desc`, mặc định `desc`). **Không có `page`** → trả mảng như cũ (`Take(200)`) để 6 trang khác không vỡ; có `page` → trả
   `PagedResult<ProductDto> { Items, Total, Page, PageSize }`. `Total` đếm **sau** mọi bộ lọc (tag/search/assignee/status/channel), một query `CountAsync`
   + một query trang; InMemory giữ nhánh lọc trong bộ nhớ như hiện tại (`ProductService.cs:82-88`) rồi `Skip/Take`. Giữ nguyên nhánh `assignee == "me"`
   và `ToDto` (F1 đang sửa), chỉ bọc thêm.
2. `GET /api/source-products` tương tự (`SourceProductService.ListAsync` + controller `List`), thêm `search` (title/sourceProductId `ILIKE`) vì trang
   nguồn chưa có tìm kiếm server. Không đụng `ImportAsync`.
3. `ui/DataTable.tsx`: prop tuỳ chọn `server?: { page, pageSize, total, onPageChange(page), onPageSizeChange(size), sort?: { key, dir }, onSortChange?(key, dir) }`.
   Có `server` → không `slice`, không sort client, chân bảng "Tổng cộng {total} · Trang p/N", bỏ dòng "chỉ 200 dòng mới nhất"; không có → hành vi cũ nguyên vẹn
   (test cũ phải vẫn xanh).
4. `ProductsPage.tsx`: `page/pageSize/sort/dir` vào URL (`useParamState`), đổi bộ lọc/tab → `page = 1` và xoá lựa chọn (đã có `:72-75`), đổi trang cũng xoá lựa chọn;
   "Chọn tất cả" = trang hiện tại, dòng nhắc "Đã chọn N trên trang này (tối đa 500 cho thao tác hàng loạt)"; KPI (`ready/processing/review/failed`, `:110-113`)
   hiện đang đếm trên 200 dòng → đổi thành đếm trên trang + ghi "trên trang này", hoặc thêm `GET /api/products/summary?channel=` trả 4 số (tuỳ Codex, ghi rõ).
   Cột "Phụ trách" hiện thêm "+n người khác đã crawl" từ `product.importers` (F1; chưa có thì ẩn), lọc "Người phụ trách → Tôi" giữ nguyên tham số
   `assignee=me` (server F1 mở rộng nghĩa). `SourceProductsPage.tsx` dùng phân trang server + ô tìm kiếm.

**Logic — thao tác hàng loạt chạy nền.**
5. Entity `ProductBulkJob` (Id, TeamId, RequestedByUserId, Kind `SuggestCategory|MapAspects|Reprocess`, Status `Queued|Running|Done|Failed`,
   ProductIdsJson text, OptionsJson text, Total, Processed, Changed, Skipped, Failed, NeedsManual, ResultJson text (mảng `BulkRowResult`),
   CreatedAt, StartedAt, FinishedAt, Error string? ≤ 500). Migration `AddProductBulkJobs`. Index `(TeamId, CreatedAt)`.
6. Endpoints (trong `ProductBulkController`): `POST /api/products/bulk/suggest-category`, `bulk/map-aspects`, `bulk/reprocess` → validate 1..500 id trong
   phạm vi actor (`LoadAsync` sẵn có), tạo `ProductBulkJob` Queued, `Enqueue<ProductBulkJob>(job => job.Execute(jobId))`, trả **202**. Team đang có
   ≥ 3 job `Queued/Running` → 409 `bulk_job_busy` "Đang có đợt xử lý khác, chờ xong rồi chạy tiếp." `GET /api/products/bulk/jobs/{id}` → DTO ở Hợp đồng
   (chỉ team của job; SystemAdmin thấy hết); `GET /api/products/bulk/jobs?limit=10` danh sách gần nhất của team (cho hộp "Đợt gần đây").
7. `Features/Products/ProductBulkJob.cs` Hangfire: `[AutomaticRetry(Attempts = 0)]` (không tự chạy lại cả đợt để không áp dụng hai lần),
   `[DisableConcurrentExecution("product-bulk:{0}", 60*30)]`; xử lý theo **lô 20** sản phẩm, sau mỗi lô `SaveChanges` + cập nhật `Processed/…/ResultJson`
   (để tiến độ nhích), lỗi từng sản phẩm → `Failed` dòng đó, tiếp tục; lỗi hệ thống → `Status = Failed`, `Error`. Actor cho các service cần `User` =
   `RequestedByUserId` nạp từ DB (giữ cách ly team và fallback token shop). Ghi `AuditLog` `product.bulk_<kind>` mỗi sản phẩm `Changed`.
   - **SuggestCategory**: sản phẩm đã có `CategoryId` → `Skipped` "Đã có danh mục"; gọi `EbayTaxonomyService.SuggestCategoriesAsync(actor, product.MarketplaceId, product.Title)`;
     `CategoryAutoPicker.Pick(suggestions)`: **chọn** khi chỉ có đúng 1 gợi ý và là lá, **hoặc** gợi ý đầu tiên là lá → `Product.CategoryId`, `After = "id · path"`,
     `Changed`; còn lại → `NeedsManual`, `Message` liệt kê ≤ 3 gợi ý "id · path (lá/cha)"; không gợi ý/eBay lỗi → `Failed` với warning. Gọi eBay tuần tự
     (không song song) và nghỉ 200 ms giữa hai lần để không vượt hạn mức Taxonomy.
   - **MapAspects**: chưa có `CategoryId` → `Skipped` "Chưa có danh mục — chạy Gợi ý danh mục trước"; gọi `ProductAspectMappingService.MapAsync`;
     `ProductAspectAutoFill.Apply(product, dto)`: với mỗi `Mapped` — aspect cùng tên chưa có → thêm (`Source = "map"`, `SortOrder` tiếp), có nhưng giá trị
     rỗng → điền (`Source = "map"`), có giá trị (`crawl/ai/user/map`) → **không đè**; `Changed` khi điền ≥ 1 ô, `Message` "Điền N ô · còn thiếu bắt buộc: …";
     `HasUserEdits`/`ContentReviewedAt` **không đổi**. **Không** gọi AI.
   - **Reprocess** (`target: images|ai|both`, `force`): giống `RetryAsync` (`ProductEnrichmentService.cs:82-101`) nhưng theo target: `images` → chỉ khi
     `ImageProcessingStatus` là `Failed` (hoặc `force` và khác `Processing`) → về `Pending`; `ai` tương tự với `AiProcessingStatus` (force = sinh lại đề xuất,
     **không** áp dụng); rồi `Enqueue<ProductEnrichmentJob>` cho sản phẩm đó; không có gì cần làm → `Skipped`. Ghi rõ đây là bước duy nhất được tạo job con.
8. `Program.cs`: đăng ký `ProductBulkJob` (scoped) như `ProductEnrichmentJob`.

**Giao diện.**
- `ProductsPage.tsx` bulk bar thêm 3 mode: **"Gợi ý danh mục"** (panel: marketplace hiện `EBAY_US`, dòng nhắc "Chỉ tự chọn khi gợi ý rõ ràng là danh mục lá;
  còn lại đánh dấu cần chọn tay"), **"Ghép thuộc tính"** ("Chỉ điền ô trống, không đè giá trị đã có, không gọi AI"), **"Xử lý lại ảnh/AI"** (`AppSelect` target,
  checkbox "Sinh lại cả sản phẩm đã xong"). Bấm → 202 → `components/BulkJobProgress.tsx` (mới): poll `GET /bulk/jobs/{id}` mỗi 2 giây
  (`refetchInterval` tới `Done/Failed`), thanh tiến độ `processed/total`, đếm `Đã cập nhật · Bỏ qua · Cần chọn tay · Lỗi`, bảng kết quả (reuse kiểu
  `textPreviewColumns`) với badge outcome, `message`, link "Mở sản phẩm" cho `NeedsManual/Failed`; xong → invalidate `products`. Hộp "Đợt gần đây" (≤ 5).
  Không có nút tạo listing/publish trong các panel này.
- `DataTable` phân trang server ở Kho sản phẩm và Nguồn đã crawl (ô chọn 25/50/100/200 dòng).

**Test (viết đỏ trước).**
- `tests/EbayManager.Api.Tests/ProductPagingTests.cs`: seed 230 product → không `page` trả 200 (hành vi cũ); `page=1&pageSize=50` → 50 + `total=230`;
  `page=5` → 30; `pageSize=999` → 200; lọc tag + `page` → `total` đúng sau lọc; `sort=title&dir=asc` đúng thứ tự; team B `total = 0`; source-products tương tự + `search`.
- `tests/EbayManager.Api.Tests/ProductBulkJobsTests.cs` (gọi `ProductBulkJob.Execute(jobId)` thẳng như `RunPublishJobAsync`):
  - `CategoryAutoPicker.Pick`: [1 lá] → chọn; [cha, lá] → NeedsManual; [lá, lá] → chọn cái đầu; [] → không chọn.
  - SuggestCategory với `FakeEbaySellClient` mở rộng (gợi ý theo từ khoá trong query): 3 product (1 đã có danh mục, 1 gợi ý lá, 1 gợi ý cha) → `Skipped/Changed/NeedsManual`,
    `Product.CategoryId` chỉ đổi ở 1; job `Done`, `processed == 3`, `GET jobs/{id}` đúng số.
  - MapAspects: product có aspect `user` "Brand=X" + snapshot `Brand=Y` → `Brand` vẫn X; ô trống được điền `Source = "map"`; `FakeAi.AspectCalls` không tăng;
    `HasUserEdits`/`ContentReviewedAt` không đổi; product không danh mục → Skipped.
  - Reprocess `images` với 2 product (1 Failed, 1 Ready) → `FakeBackgroundJobClient` ghi 1 lần `ProductEnrichmentJob.Execute` (nếu F1 chưa ghép, tự thêm fake
    giống hợp đồng — AI gộp), Ready → Skipped; `force` → cả hai.
  - 501 id → 400; job team A không đọc được bởi team B (404); 3 job đang chạy → 409.
  - Tiến độ theo lô: seed 45 product, chạy job, `ResultJson` có 45 dòng và `Processed == 45`.
- Frontend: `ProductsPage.test.tsx` thêm ca: URL `?page=2&pageSize=50` gọi API đúng query; đổi tab về `page=1`; chọn 2 dòng → "Gợi ý danh mục" → gọi
  `POST /bulk/suggest-category` đúng `productIds` → hiện tiến độ → khi mock trả `Done` hiện bảng kết quả với "Cần chọn tay". `BulkJobProgress.test.tsx`: poll dừng
  khi `Done`. `DataTable.test.tsx`: có `server` → không slice, gọi `onPageChange`.

**Tiêu chí nghiệm thu.** Suite xanh; 6 trang khác (`CatalogHub/Crawler/AiJobs/Templates/Landing/Listings`) không đổi và vẫn chạy; job không bao giờ gọi AI trong
`MapAspects`, không tạo listing, không publish; migration chạy trên DB có sẵn; Minsu duyệt UI với ≥ 60 sản phẩm crawl thật (sau F1).

---

## F2 — Quy tắc tự động theo team: pipeline sau enrichment tới Draft từng shop (ưu tiên cao, **làm sau khi F1/F3/F4 đã ghép**) — Codex code · AI review · Minsu duyệt UI

Worktree `/Users/loveminsu/Desktop/Ebay-Manager-Grok-f2`, nhánh `codex/F2-team-automation` (AI tạo từ `main` sau khi ghép ba task trên).

**Vấn đề.** Sau khi crawl, mỗi sản phẩm vẫn cần người: duyệt AI → chọn danh mục → ghép thuộc tính → chọn shop → tạo nháp. Team muốn bật một quy tắc để
hệ thống làm các bước này **tới nháp**, ghi rõ từng bước và lý do dừng, và **không bao giờ** đăng eBay.

**Logic.**
1. Entity `TeamAutomationRule` (khoá `TeamId`; `Enabled`, `AutoCategory`, `AutoMapAspects`, `AiApplyToDraft`, `AutoCreateDrafts`, `VariantMode` (`none|ai`),
   `TargetsJson` text (mảng target như Hợp đồng — cùng hình `BulkListingTarget` + `PriceMode/PriceValue/Quantity` của L3), `UpdatedAt`, `UpdatedByUserId`).
   Entity `ProductAutomationLog` (Id, ProductId FK cascade, TeamId, Step, Outcome, Message ≤ 500, DetailsJson text?, CreatedAt; index `(ProductId, CreatedAt)`).
   Migration `AddTeamAutomation`.
2. `GET/PUT /api/teams/{id}/automation` (`Features/Teams/TeamAutomationDtos.cs`, controller như pricing: thành viên team đọc, TeamAdmin/SystemAdmin ghi,
   team khác 404). Validate: mỗi target `ebayAccountId` thuộc team và **không** `Disconnected`; `priceMode` hợp lệ; `AutoCreateDrafts == true` mà `targets` rỗng → 400
   field `targets`. Ghi `AuditLog` `team.automation_update`.
3. `Features/Products/Automation/ProductAutomationService.cs` + `ProductAutomationJob.cs` (`[AutomaticRetry(Attempts = 0)]`, `DisableConcurrentExecution("product-automation:{0}")`).
   Kích hoạt: cuối `ProductEnrichmentService.ProcessAsync` khi **không** lỗi và team có rule `Enabled` → `Enqueue<ProductAutomationJob>`; và trong `ApplyAiAsync`
   (người vừa duyệt AI) nếu rule bật → enqueue (để pipeline đã dừng ở bước `ai` chạy tiếp); và `POST /api/products/{id}/automation/run` (canOperate).
   Chỉ chạy cho product có `SourceProductId` (crawl từ Extension); import lần 2 (F1 `updated`) **không** kích hoạt lại.
   Actor của pipeline = **người nhập đầu tiên** (`SourceProduct.ImportedByUserId`; không còn active → TeamAdmin đầu tiên của team; không có → dừng "Không có
   người đại diện"), để `CreatedByUserId` của nháp là người thật và chỉ tạo trên shop người đó được thấy (`VisibleAccounts`).
   Các bước, mỗi bước 1 dòng `ProductAutomationLog`, dừng ở bước đầu tiên `Stopped/Failed`:
   - `images`: `ImageProcessingStatus == Ready` → Done; `Failed` → Stopped "Ảnh chưa rehost được — bấm Thử xử lý lại"; đang chạy → Skipped "Chờ ảnh" (job sẽ được enqueue lại khi enrichment xong).
   - `ai`: `AiProcessingStatus != Ready` → Stopped; `ContentReviewedAt != null` → Done "Đã duyệt"; `AiApplyToDraft` → áp dụng như `ApplyAiAsync` (tách phần lõi thành
     `ApplyAiCoreAsync(product, actorId?)` để không lặp code; AuditLog `product.ai_apply_auto`) → Done "AI áp dụng vào nháp theo quy tắc team"; không bật → Stopped
     "Chờ người duyệt nội dung AI" (Product hiện trạng `NeedsReview` như thường).
   - `category`: có `CategoryId` → Done; `AutoCategory` → `SuggestCategoriesAsync` + `CategoryAutoPicker.Pick` (F4) → Done/Stopped "Không có danh mục lá rõ ràng — chọn tay
     (gợi ý: …)"; không bật và chưa có → Stopped "Chưa có danh mục".
   - `aspects`: `AutoMapAspects` → `MapAsync` + `ProductAspectAutoFill.Apply` (F4); sau đó kiểm aspect bắt buộc còn thiếu (`EbayTaxonomyService.GetAspectsAsync`, có cache) →
     thiếu → Stopped "Thiếu aspect bắt buộc: A, B (tối đa 5)"; đủ → Done.
   - `precheck`: với từng target trong rule mà actor thấy được (target không thấy → Skipped "Nhân viên không được gán shop"); dùng `ListingService.PrecheckAsync`
     (E4) → `Ok` → tiếp; `Duplicate` → Skipped; `CurrencyMismatch` mà target không phải `Set` → Stopped "Tiền tệ lệch, chưa có giá USD"; `StoreNotActive` → Skipped;
     `MissingAspects/NoCategory` → Stopped. Không target nào Ok → Stopped "Không có shop nào sẵn sàng".
   - `draft`: `AutoCreateDrafts` → gọi `ListingService.BulkCreateAsync(actor, { ProductIds: [id], Targets: targets Ok, VariantMode })` (F3 lo biến thể) → Done
     "Tạo N nháp: <shop> (<listingId>)…" + `DetailsJson` danh sách listing; không bật → Done "Quy tắc không tạo nháp".
   **Tuyệt đối không** gọi `QueuePublishAsync`/`ListingPublishJob`; chú thích tiếng Việt ở đầu service nói vì sao (quy tắc sản phẩm: hệ thống không tự đăng).
4. `GET /api/products/{id}/automation-log` (team của product), `ProductDto` thêm `automation: { lastStep, lastOutcome, lastMessage, lastAt } | null` (đọc 1 dòng mới nhất, không N+1: subquery).
5. `Program.cs`: DI service + job.

**Giao diện.**
- `pages/TeamsPage.tsx`: `TeamAutomationCard` dưới `TeamPricingCard`: dòng đỏ cố định **"Hệ thống không tự đăng eBay — mọi bước dừng ở bản nháp, nhân viên vẫn bấm Đăng."**;
  công tắc Bật; checkbox "Tự chọn danh mục (chỉ khi gợi ý rõ ràng là danh mục lá)", "Tự ghép thuộc tính từ dữ liệu nguồn (chỉ điền ô trống)", "AI tự áp dụng tiêu đề/mô tả
  vào nháp sản phẩm (không cần người duyệt trước)", "Tự tạo bản nháp listing"; `AppSelect` "Biến thể nội dung" (none/ai); bảng shop đích: checkbox từng shop của team +
  các ô location/policy/giá/SL như `BulkPushPanel` (tái sử dụng phần ô nhập theo shop của `BulkPushPanel` — tách thành `components/ShopTargetFields.tsx` nếu F3 chưa tách;
  ghi rõ trong commit); nút Lưu; kế toán/nhân viên chỉ xem.
- `pages/ProductDetailPage.tsx`: Card **"Tự động hoá"** dưới khối xử lý nền: timeline các bước (icon Done/Skipped/Stopped/Failed, thông điệp, giờ), nút "Chạy lại tự động hoá"
  (canOperate), link tới listing đã tạo; team chưa bật → "Team chưa bật tự động hoá — TeamAdmin bật ở Cài đặt › Team".

**Test (viết đỏ trước).** `tests/EbayManager.Api.Tests/TeamAutomationTests.cs` (chạy job bằng cách gọi `Execute` thẳng; `FakeEbaySellClient` cần gợi ý lá + aspect
Brand/Type; `FakeAi` biến thể theo seed của F3):
- Rule bật đủ (category + map + aiApply + drafts, 2 shop, variant ai): import 1 product (extension fake) → chạy `ProductEnrichmentJob` rồi `ProductAutomationJob` →
  `CategoryId` có, aspects `map` được điền, `ContentReviewedAt` có, **2 listing `Draft`** với 2 tiêu đề overlap ≤ 70%, `FakeSell.PublishCalls == 0`, không listing nào
  ngoài `Draft`, log đủ 6 bước `Done`.
- `AiApplyToDraft = false` → dừng ở `ai` (`Stopped`), 0 listing; sau `POST /api/products/{id}/ai/apply` (người duyệt) → job chạy tiếp → 2 nháp.
- Thiếu aspect bắt buộc (fake trả `Author` required) → dừng ở `aspects`, 0 nháp, thông điệp có "Author".
- Không có danh mục lá (fake trả toàn cha) → dừng ở `category`.
- Product giá VND, target `PriceMode = Product` → dừng `precheck` "Tiền tệ lệch"; target `Set` 19.99 → tạo nháp giá 19.99.
- Người nhập là Employee không được gán shop B → shop B `Skipped`, chỉ 1 nháp trên shop A.
- Rule tắt → không log, không nháp. Team B có rule không ảnh hưởng product team A. Import lần 2 (`updated`) không tạo thêm log/nháp.
- `PUT /automation` Employee → 403; target shop team khác → 400; `autoCreateDrafts` không target → 400.
- Frontend `pages/TeamAutomation.test.tsx`: hiện dòng đỏ; lưu gửi đúng payload; kế toán chỉ xem. `ProductDetailPage.test.tsx` thêm ca timeline.

**Tiêu chí nghiệm thu.** Không có đường code nào từ automation tới publish (grep `QueuePublishAsync|ListingPublishJob` trong `Features/Products/Automation` = 0);
mọi bước có log và lý do dừng tiếng Việt; suite xanh; migration chạy trên DB có sẵn; Minsu bật thử trên team production với 1 product và 2 shop Sandbox, thấy nháp
và tự bấm Đăng.

---

## D1 — Đơn eBay → mua hàng nguồn (đợt sau, chưa giao)

`EbayOrderLine` chỉ có `Sku/ItemId`; cần nối `Listing (Sku, EbayAccountId) → Product → SourceProduct` để trang đơn có khối "Mua hàng nguồn": link Amazon/Walmart,
giá vốn mới nhất và lịch sử (`SourceProductPriceHistory` của F1), lãi ước tính, tạo `WorkTask` "Mua hàng" (`WorkTaskType` mới `PurchaseSource`) với mã đơn nguồn +
tracking; **không tự mua**. Viết đề bài riêng sau khi F1–F4 chạy thật.

---

## Thứ tự và bàn giao

**Kết quả:** (AI điền sau khi ghép.)

| Task | Ai làm | Model | Review | Ghi chú |
|---|---|---|---|---|
| F1 Extension 0.10 + nhập lại/dùng chung | Codex | GPT-5 Codex | AI Fable + Minsu thử trang thật | Song song. Migration `AddSourceProductDedupAndImporters` (tính lại fingerprint, unique index) — deploy cần backup DB. Cần fixture trang tìm kiếm thật từ Minsu |
| F3 Listing riêng theo shop | Codex | GPT-5 Codex | AI Fable + Minsu duyệt UI | Song song. Migration `AddListingVariantFields` (Listing + `EbayAccount.ListingStyleHint`) |
| F4 Bulk chạy nền + phân trang | Codex | GPT-5 Codex | AI Fable + Minsu duyệt UI | Song song. Migration `AddProductBulkJobs`. Giữ mảng khi không có `page` |
| F2 Quy tắc tự động theo team | Codex | GPT-5 Codex | AI Fable + Minsu bật thử | **Sau** khi ghép F1/F3/F4. Migration `AddTeamAutomation`. Không bao giờ publish |

Ghép dự kiến: F1 → F4 → F3 (xung đột chắc chắn ở `AppDbContextModelSnapshot.cs`, `AppDbContext.cs`, `types.ts`, có thể `ProductService.cs`/`FakeAiTextClient.cs`/
`CustomWebAppFactory.cs` — AI gộp tay), rồi deploy một lượt; F2 sau đó.

Mỗi task nộp kèm: danh sách file sửa, số test trước/sau (backend, frontend, extension nếu có), ảnh chụp giao diện (F3, F4, F2; F1 ảnh popup), và ghi rõ **không** thêm nút
Publish/List tự động, **không** đụng `.env`/`keys/`/eBay Production, **không** thêm dependency.

---

## Prompt dán cho Codex

**F1**
```
Repo Ebay-Manager-Grok, làm ở worktree /Users/loveminsu/Desktop/Ebay-Manager-Grok-f1, nhánh codex/F1-extension-batch-crawl (đã tạo từ main 7f97d1d).
Làm task F1 trong CODEX-TASKS-20260914-AUTOMATION.md, chỉ F1. Đọc trước AGENTS.md, mục "Phân vùng file", "Hợp đồng dùng chung" và "Hiện trạng đã kiểm" của file đề bài.
Vùng được sửa: extension/**, Features/SourceProducts/** (TRỪ SourceProductService.ListAsync và SourceProductsController.List), Entities/SourceProduct.cs,
Entities/SourceProductPriceHistory.cs (mới), Entities/ProductImporter.cs (mới), Entities/Product.cs (chỉ navigation Importers), Data/AppDbContext.cs (chỉ khối của mình),
1 migration AddSourceProductDedupAndImporters, Features/Products/ProductDtos.cs (chỉ Importers/ImporterCount), ProductService.cs (CHỈ ToDto và nhánh assignee=="me"),
scripts/package-extension-release.sh, docs/EXTENSION-QA-20260906.md (mục 11), tests. KHÔNG sửa frontend/**, Features/Listings/**, Features/Ai/**, ProductBulkService.cs,
ProductsController.cs, Program.cs, Entities/Listing.cs, Entities/EbayAccount.cs.
(a) Extension 0.10.0: extractList.ts (Walmart searchResult.itemStacks từ fixture thật do Minsu cung cấp, Amazon div[data-component-type="s-search-result"][data-asin];
AliExpress không làm), queue.ts thuần (≤200 mục, 2 giây/mục, 429 lùi 30 giây, bot → blocked), background.ts chạy hàng đợi qua tab nền + chrome.storage.local,
popup chọn nhiều kết quả / "Nhập tất cả tab đang mở cùng nguồn" / tiến độ / tạm dừng / hiện warnings của server / "Đã có trong kho · mở sản phẩm" khi result=updated.
(b) Server: Fingerprint = sha256(UPPER(source)|UPPER(sourceProductId)|UPPER(channel)), unique (TeamId, Fingerprint) — migration tính lại fingerprint bằng SQL sha256,
dòng trùng cũ giữ bản mới nhất và gắn hậu tố |dup| cho bản cũ; bảng SourceProductPriceHistory và ProductImporters; import lần 2 (bất kỳ ai trong team) → KHÔNG tạo Product,
KHÔNG enqueue job, cập nhật snapshot + lịch sử giá + warnings ("Sản phẩm đã có trong kho, do <tên> nhập lúc <giờ>", tăng/giảm giá, hết hàng), Product: CostPrice luôn,
SalePrice theo markup chỉ khi HasUserEdits=false, không đụng ảnh/AI; AssigneeUserId giữ người đầu; response result="updated" + productId + priceChange.
Thêm FakeBackgroundJobClient vào CustomWebAppFactory để đếm enqueue.
Viết test đỏ trước: extension/src/extractList.test.ts, queue.test.ts, popupNotice.test.ts; tests/EbayManager.Api.Tests/SourceProductReimportTests.cs và sửa lại
Import_allows_duplicate_source_and_creates_separate_products theo hành vi mới (2 user cùng team → 1 SourceProduct, 1 Product, 1 lần enqueue, 2 ProductImporters;
team khác → Product riêng; giá đổi → 2 mốc + warning; đã sửa tay → giá bán không đổi).
Không thêm thư viện, không đụng .env/keys/secret, eBay giữ Sandbox, không có đường nào tự Publish. Chú thích code tiếng Việt nói vì sao.
Chạy: dotnet test EbayManager.slnx --no-restore; cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build;
cd extension && npm test -- --run && npx tsc --noEmit && npm run build; rồi ./scripts/package-extension-release.sh (không commit releases/).
Commit trên nhánh, KHÔNG push. Nộp: danh sách file, số test trước/sau, đường dẫn zip + SHA-256, ảnh popup.
```

**F3**
```
Repo Ebay-Manager-Grok, làm ở worktree /Users/loveminsu/Desktop/Ebay-Manager-Grok-f3, nhánh codex/F3-listing-variants (đã tạo từ main 7f97d1d).
Làm task F3 trong CODEX-TASKS-20260914-AUTOMATION.md, chỉ F3. Đọc trước AGENTS.md, "Phân vùng file", "Hợp đồng dùng chung", "Hiện trạng đã kiểm".
Vùng được sửa: Entities/Listing.cs, Entities/EbayAccount.cs (chỉ ListingStyleHint), Data/AppDbContext.cs (chỉ khối Listing + EbayAccount), 1 migration AddListingVariantFields,
Features/Listings/**, Features/Ai/**, Integrations/Ai/**, Features/EbayAccounts (chỉ DTO + UpdateStyleHintAsync + PUT {id}/listing-style-hint), Common/Text/TextSimilarity.cs,
frontend pages/ListingDetailPage.tsx(+css), ListingsPage.tsx (chỉ cột tiêu đề + form tạo lẻ), components/BulkPushPanel.tsx (chỉ ô "Biến thể nội dung" + cột kết quả),
pages/EbayAccountsPage.tsx (chỉ ô hint), types.ts (chỉ Listing/EbayAccount/DTO mới), tests. KHÔNG sửa extension/**, Features/Products/**, Features/SourceProducts/**,
pages/ProductsPage.tsx, ui/DataTable.tsx, Program.cs, Entities/Product.cs.
Listing thêm Title/Description/ImageOrderJson (mảng ProductImage.Id, phần tử đầu là ảnh chính; KHÔNG tạo ảnh mới bằng AI)/VariantSeed/VariantSource/VariantGeneratedAt;
EbayAccount.ListingStyleHint ≤ 300. ToInventory/ToOffer/CollectPublishErrorsAsync dùng bản hiệu lực (riêng → rỗng thì Product).
IAiTextClient.SuggestListingVariantAsync(AiVariantContext{Title,Description,AspectHints,UsedTitles,Seed,StyleHint,MarketplaceId}); Heuristic sinh biến thể xác định theo seed
(đảo cụm, thêm/bớt từ khoá từ aspects, KHÔNG bịa; mô tả đổi thứ tự đoạn, giữ số liệu); Http đưa UsedTitles + StyleHint vào prompt; TextSimilarity.WordOverlapPercent (Jaccard theo từ),
tiêu đề phải khác ≥ 30% so với Product.Title và mọi listing khác cùng product, quá giống → sinh lại seed+1 rồi cảnh báo.
ListingVariantService.GenerateAsync/ApplyAsync; POST /api/listings/{id}/ai/variant (không lưu, label "Đề xuất — chưa lưu"); PUT /api/listings/{id}/content (chỉ Draft/Failed);
bulk và tạo lẻ nhận variantMode none|ai, mỗi listing một biến thể, AI lỗi vẫn tạo nháp kèm variantWarning; PUT /api/ebay-accounts/{id}/listing-style-hint (TeamAdmin/SystemAdmin).
UI: Card "Nội dung riêng cho cửa hàng này" (tiêu đề/mô tả/thứ tự ảnh ▲▼ + ảnh chính, "Khác X% so với bản gốc", nút "AI sinh biến thể" → đề xuất chưa lưu → "Dùng bản này" → Lưu),
AppSelect "Biến thể nội dung" ở BulkPushPanel, ô "Gợi ý phong cách listing" ở Quản lý cửa hàng. Dùng AppSelect, KHÔNG thêm thư viện, package.json không đổi. Chữ tiếng Việt.
Viết test đỏ trước: tests/EbayManager.Api.Tests/ListingVariantTests.cs (3 shop → 3 tiêu đề overlap ≤ 70%; none → không gọi AI; /ai/variant không đổi DB; imageOrder;
Published → 409; heuristic không bịa từ; StyleHint có/không trong context; CheckAsync theo Title riêng; publish job gửi Title riêng) + mở rộng FakeAiTextClient;
frontend pages/ListingDetailPage.test.tsx, components/BulkPushVariant.test.tsx.
Không tự Publish/List, không đụng .env/keys/secret, eBay giữ Sandbox. Chạy đủ hai lệnh test chuẩn. Commit trên nhánh, KHÔNG push. Gửi kèm ảnh chụp giao diện.
```

**F4**
```
Repo Ebay-Manager-Grok, làm ở worktree /Users/loveminsu/Desktop/Ebay-Manager-Grok-f4, nhánh codex/F4-bulk-catalog-pagination (đã tạo từ main 7f97d1d).
Làm task F4 trong CODEX-TASKS-20260914-AUTOMATION.md, chỉ F4. Đọc trước AGENTS.md, "Phân vùng file", "Hợp đồng dùng chung", "Hiện trạng đã kiểm".
Vùng được sửa: Features/Products/ProductBulkService.cs, ProductBulkJob.cs (mới), ProductsController.cs, ProductService.ListAsync (TRỪ nhánh assignee=="me" và ToDto — F1 sửa),
Entities/ProductBulkJob.cs, Data/AppDbContext.cs (chỉ entity mới), 1 migration AddProductBulkJobs, SourceProductService.ListAsync + SourceProductsController.List (CHỈ hai method này),
Program.cs (chỉ DI job), frontend pages/ProductsPage.tsx(+css), pages/SourceProductsPage.tsx, components/BulkJobProgress.tsx, ui/DataTable.tsx (thêm prop server, giữ hành vi cũ),
types.ts (chỉ PagedResult/BulkJob*/Product.importers), tests. KHÔNG sửa extension/**, SourceProductService.ImportAsync, Features/Listings/**, Features/Ai/**, Entities/Listing.cs,
Entities/SourceProduct.cs, pages/ListingDetailPage.tsx, BulkPushPanel.tsx.
Phân trang: GET /api/products và /api/source-products nhận page/pageSize(10..200, mặc định 50)/sort/dir; KHÔNG có page → trả mảng như cũ (Take 200) để 6 trang khác không vỡ;
có page → { items, total, page, pageSize }, total đếm sau mọi bộ lọc. DataTable prop server (không slice, chân bảng Tổng cộng/Trang). ProductsPage: page/pageSize vào URL, đổi lọc → page 1,
chọn tất cả = trang hiện tại, cột Phụ trách hiện "+n người khác đã crawl" từ product.importers (F1, chưa có thì ẩn).
Bulk chạy nền: bảng ProductBulkJob; POST /api/products/bulk/suggest-category | bulk/map-aspects | bulk/reprocess (1..500 id, 202 { jobId }), GET /api/products/bulk/jobs/{id};
Hangfire ProductBulkJob AutomaticRetry(0), lô 20, cập nhật tiến độ mỗi lô, ≥3 job đang chạy → 409. SuggestCategory: EbayTaxonomyService.SuggestCategoriesAsync + CategoryAutoPicker.Pick
(chỉ chọn khi đúng 1 gợi ý lá hoặc gợi ý đầu là lá, còn lại NeedsManual kèm ≤3 gợi ý). MapAspects: ProductAspectMappingService.MapAsync + ProductAspectAutoFill.Apply
(chỉ điền ô trống, Source="map", KHÔNG đè, KHÔNG gọi AI). Reprocess: như RetryAsync theo target images|ai|both + force, enqueue ProductEnrichmentJob.
UI: 3 mode bulk mới với dòng giải thích, BulkJobProgress poll 2 giây tới Done/Failed, bảng kết quả với badge Changed/Skipped/NeedsManual/Failed + link Mở sản phẩm; hộp Đợt gần đây.
Viết test đỏ trước: tests/EbayManager.Api.Tests/ProductPagingTests.cs (230 product: không page → 200; page=1 → 50 + total 230; lọc tag + page; sort; team B total 0),
ProductBulkJobsTests.cs (CategoryAutoPicker 4 ca; SuggestCategory Skipped/Changed/NeedsManual với FakeEbaySellClient mở rộng; MapAspects không đè aspect user, FakeAi.AspectCalls không tăng;
Reprocess chỉ enqueue cho Failed; 501 id → 400; team khác 404; tiến độ theo lô 45 dòng); frontend ProductsPage.test.tsx, BulkJobProgress.test.tsx, DataTable.test.tsx.
Không tạo listing, không Publish, không gọi AI trong MapAspects, không thêm thư viện, không đụng .env/keys/secret. Chạy đủ hai lệnh test chuẩn. Commit trên nhánh, KHÔNG push. Gửi kèm ảnh chụp.
```

**F2** (dán sau khi AI ghép F1/F3/F4 và tạo nhánh)
```
Repo Ebay-Manager-Grok, làm ở worktree /Users/loveminsu/Desktop/Ebay-Manager-Grok-f2, nhánh codex/F2-team-automation (tạo từ main sau khi F1/F3/F4 đã ghép).
Làm task F2 trong CODEX-TASKS-20260914-AUTOMATION.md, chỉ F2. Đọc trước AGENTS.md, "Hợp đồng dùng chung" (dùng đúng ListingVariantService, CategoryAutoPicker,
ProductAspectAutoFill, ListingService.PrecheckAsync/BulkCreateAsync đã có), "Hiện trạng đã kiểm".
Vùng được sửa: Entities/TeamAutomationRule.cs, Entities/ProductAutomationLog.cs, Data/AppDbContext.cs, 1 migration AddTeamAutomation, Features/Teams/**,
Features/Products/Automation/** (mới), ProductEnrichmentService.cs (chỉ chỗ enqueue automation cuối ProcessAsync và trong ApplyAiAsync + tách ApplyAiCoreAsync),
ProductsController.cs (2 endpoint automation-log / automation/run), Program.cs (DI), frontend pages/TeamsPage.tsx(+css), pages/ProductDetailPage.tsx (khối "Tự động hoá"), types.ts, tests.
KHÔNG sửa ListingPublishJob.cs, KHÔNG gọi QueuePublishAsync/ListingPublishJob ở bất kỳ đâu trong Automation (grep phải bằng 0).
Rule theo team: enabled, autoCategory, autoMapAspects, aiApplyToDraft, autoCreateDrafts, variantMode none|ai, targets[] (shop + location/policy + priceMode/priceValue/quantity như L3).
Pipeline Hangfire ProductAutomationJob (AutomaticRetry 0) sau ProductEnrichmentJob, actor = người nhập đầu tiên (chỉ tạo nháp trên shop người đó được thấy):
images → ai (áp dụng AI vào nháp CHỈ khi aiApplyToDraft, không thì Stopped chờ người duyệt; người bấm ai/apply thì chạy tiếp) → category → aspects (dừng khi thiếu bắt buộc)
→ precheck (dừng khi tiền tệ lệch không có giá Set, không danh mục lá) → draft (BulkCreateAsync với variantMode). Mỗi bước 1 dòng ProductAutomationLog (step, outcome, message, detailsJson).
Chỉ chạy cho product crawl từ Extension và chỉ lần import đầu; import lần 2 (updated) không kích hoạt lại.
Endpoints GET/PUT /api/teams/{id}/automation (TeamAdmin/SystemAdmin ghi, team khác 404), GET /api/products/{id}/automation-log, POST /api/products/{id}/automation/run.
UI: TeamAutomationCard trong Cài đặt › Team với dòng đỏ "Hệ thống không tự đăng eBay — mọi bước dừng ở bản nháp, nhân viên vẫn bấm Đăng."; Card "Tự động hoá" (timeline) ở trang sản phẩm.
Viết test đỏ trước: tests/EbayManager.Api.Tests/TeamAutomationTests.cs (rule đủ → 2 nháp Draft với 2 tiêu đề khác nhau, FakeSell.PublishCalls == 0, 6 log Done;
aiApplyToDraft=false → dừng ở ai rồi chạy tiếp sau ai/apply; thiếu aspect → dừng; không danh mục lá → dừng; VND không giá Set → dừng; Employee không gán shop B → chỉ 1 nháp;
rule tắt → không log; team B không ảnh hưởng team A; import lần 2 không tạo thêm; quyền PUT), frontend pages/TeamAutomation.test.tsx + ProductDetailPage.test.tsx.
Không thêm thư viện, không đụng .env/keys/secret, eBay giữ Sandbox, chú thích tiếng Việt nói vì sao. Chạy đủ hai lệnh test chuẩn. Commit trên nhánh, KHÔNG push. Gửi kèm ảnh chụp.
```
