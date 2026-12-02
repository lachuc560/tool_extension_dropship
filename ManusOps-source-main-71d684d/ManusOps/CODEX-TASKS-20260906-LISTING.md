# ĐỀ BÀI CHO CODEX — Phân loại kho sản phẩm & listing nhiều tài khoản (2026-09-06)

Cách làm việc: Codex làm **một task một lần** (L1 → L4), đúng phạm vi file ghi trong task, kèm test, nộp patch/nhánh
`codex/L<n>-…`. AI (Fable) review theo **Tiêu chí nghiệm thu** rồi ghép `main` và deploy bằng `./scripts/deploy.sh`
(có migration thì vps-up.sh tự backup DB + chạy migration). Minsu duyệt giao diện trên manusops.com. Không làm task khác "tiện tay".

Bối cảnh bắt buộc đọc trước: `AGENTS.md`, `CODEX-TASKS-20260904.md` (quy ước chung), `docs/EXTENSION-QA-20260906.md`
(luồng Extension → kho hiện tại). Stack: ASP.NET Core 10 + EF Core (Postgres, migration ở `src/EbayManager.Api/Data/Migrations`,
InMemory cho test) · React 19 + TypeScript + react-query + CSS tay · antd chỉ dùng `Select` qua `components/AppSelect.tsx`.

Lệnh kiểm tra chuẩn (phải xanh trước khi nộp):
```
dotnet test EbayManager.slnx --no-restore
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
```
Tạo migration: `dotnet ef migrations add <Tên> --project src/EbayManager.Api --output-dir Data/Migrations` (giữ đúng thư mục
đang dùng, cập nhật `AppDbContextModelSnapshot.cs`).

Quy ước: chữ trên giao diện tiếng Việt; không bịa số liệu (thiếu thì ghi "Chưa có…"); không thêm thư viện mới; không đụng
`.env`/secret/eBay Production; **không tự Publish/List** — mọi listing tạo ra vẫn là `Draft`, đăng eBay vẫn do người bấm ở
trang Listing. Giữ nguyên cách ly team và quy tắc nhân viên chỉ thấy shop được gán (`EbayAccountService.VisibleAccounts`).
Ghi chú trong code bằng tiếng Việt, nói **vì sao**.

## Hiện trạng đã kiểm (để không làm lại)

- Extension → `POST /api/source-products/import` → snapshot `SourceProduct` + `Product` nháp (`CostPrice = SalePrice = giá nguồn`,
  `Quantity = 1`, `Status = Draft`), Hangfire rehost ảnh + AI đề xuất. Gate listing: ảnh Ready + AI Ready + `ContentReviewedAt`
  (`ProductEnrichmentState.CanCreateListing`), server chặn 409 `product_not_ready`.
- Kho sản phẩm (`frontend/src/pages/ProductsPage.tsx`) lọc: Draft/Ready/Archived, trạng thái xử lý, loại POD, nguồn, tìm title/SKU.
  Bulk: giá, tìm-thay text, áp template, "Chọn shop & tạo listing" (`components/BulkPushPanel.tsx`).
- `BulkPushPanel` = danh sách **checkbox** shop (`GET /api/ebay-accounts`), mỗi shop chọn location + 3 policy; `POST /api/listings/bulk`
  nhận `ProductIds[] × Targets[]`, tối đa 500 cặp, một `CategoryId` chung, giá/số lượng lấy từ Product.
- `Product` **chưa có** tag, danh mục nội bộ, người phụ trách. Phân công chỉ ở cấp shop (`EbayAccountAssignment`).

---

## L1 — Tag và người phụ trách trên Product (ưu tiên cao, phân loại kho) — Codex (GPT-5 Codex) code · AI review — ✅ Codex làm xong (nhánh codex/L1-product-tags-assignee), AI review + ghép main `0e832d6`, deploy release 20260906T141948Z, migration AddProductTagsAndAssignee đã áp trên manusops.com; 191/191 backend, 56/56 frontend

**Vấn đề.** Nhiều seller cùng crawl vào một kho; hiện không có cách đánh dấu "hàng của ai", "nhóm sản phẩm gì" ngoài nguồn và loại POD.

**Logic.**
1. Entity `Product` thêm `AssigneeUserId` (Guid?, FK `User`, không cascade) và `TagsJson` (string, mặc định `"[]"`, JSON mảng chuỗi).
   Migration `AddProductTagsAndAssignee`. Tag chuẩn hoá: trim, gộp khoảng trắng, không phân biệt hoa thường khi so, tối đa 20 tag/sản phẩm,
   mỗi tag ≤ 40 ký tự; lưu theo chữ người nhập đầu tiên.
2. `ProductDto` thêm `assigneeUserId`, `assigneeName`, `tags: string[]`. `SaveProductRequest` thêm `assigneeUserId?`, `tags?` (null = giữ nguyên).
   Assignee phải là user **active cùng team** với product (SystemAdmin gán được mọi team); sai → 400 `validation_error` field `assigneeUserId`.
3. `GET /api/products` thêm query `tag` (nhiều, AND), `assignee` (Guid hoặc `me`/`none`), `search` (title/SKU/tag, server-side, không phân biệt dấu
   là **không** bắt buộc — chỉ cần `ILIKE`). Giữ `status`, `channel`.
4. `GET /api/products/tags?channel=` trả danh sách tag của team kèm số sản phẩm (để gợi ý và lọc).
5. `POST /api/products/bulk/assign` `{ productIds[], assigneeUserId? }` và `POST /api/products/bulk/tags` `{ productIds[], add[], remove[] }`
   trong `ProductBulkService`, tối đa 500 id, chỉ sản phẩm trong phạm vi actor, trả `BulkResult` như bulk giá. Ghi `AuditLog`
   `product.bulk_assign` / `product.bulk_tags`.
6. Extension **không đổi**: khi import, `AssigneeUserId = ImportedByUserId` (người crawl mặc định là người phụ trách), `TagsJson = "[]"`.

**Giao diện** (`ProductsPage.tsx`, `ProductDetailPage.tsx`):
- Kho sản phẩm: thêm `FilterChip` "Tag" (multi, lấy từ `/api/products/tags`) và "Người phụ trách" (Tôi / Chưa giao / từng user trong team);
  cột "Phụ trách" (avatar chữ cái + tên) và cột "Tag" (tối đa 3 chip, còn lại "+n"). Lọc ghi vào URL như các filter hiện có.
- Bulk bar thêm hai mode: "Giao người" (AppSelect user) và "Gắn tag" (ô nhập tag, Enter để thêm, gợi ý từ danh sách tag; có nút Gỡ tag).
- Chi tiết sản phẩm: khối "Phân loại" trong cột phải: người phụ trách (AppSelect), tag (chip có nút x, ô thêm). Lưu chung nút Lưu hiện có.

**Test.**
- Backend `ProductTagsAssigneeTests.cs`: gán assignee khác team → 400; tag chuẩn hoá và dedupe (" Áo Tết " + "áo tết" = 1 tag); lọc `tag=a&tag=b`
  chỉ trả sản phẩm có cả hai; `assignee=me`/`none`; bulk 501 id → 400; nhân viên team A không bulk được sản phẩm team B (404 như bulk giá);
  import qua Extension đặt assignee = người nhập.
- Frontend: test render cột/filter với dữ liệu giả (theo mẫu `ListingsPage.test.tsx`).

**Tiêu chí nghiệm thu.** Migration chạy trên DB có sẵn dữ liệu (cột mới nullable/mặc định); toàn bộ suite xanh; DTO cũ không đổi tên;
lọc và bulk hoạt động trên manusops.com với ≥ 2 user trong team; không có tag/assignee rò sang team khác.

---

## L2 — Bảng chọn cửa hàng khi tạo listing hàng loạt (ưu tiên cao, nhiều tài khoản) — Codex code · AI review · Minsu duyệt UI — ✅ Codex làm xong (nhánh codex/L2-shop-table-precheck), AI review + ghép main `4a76762`, deploy release 20260906T152724Z; 205/205 backend, 73/73 frontend. Minsu duyệt bảng trên manusops.com: chưa

**Vấn đề.** `BulkPushPanel` là danh sách checkbox phẳng; với nhiều seller và nhiều tài khoản không thấy ai phụ trách shop nào, shop nào
hết token, shop nào đã có SKU này. Người dùng dễ tạo nhầm shop.

**Logic backend.**
1. `POST /api/listings/precheck` `{ productIds[], ebayAccountIds[] }` trả từng cặp `{ productId, ebayAccountId, outcome }` với
   `outcome ∈ { Ok, Duplicate (SKU đã có listing chưa Ended trên shop), ProductNotReady, StoreNotActive, TeamMismatch }` — dùng lại đúng
   điều kiện trong `ListingService.CreateAsync`, **không** tạo gì, tối đa 500 cặp. Nhân viên chỉ được precheck shop mình thấy.
2. `GET /api/ebay-accounts` đã có `listingCount`, `orderCount30d`, `assignedUsers`, `status`, `accessTokenExpiresAt` → không thêm field mới,
   chỉ bảo đảm trả đủ khi gọi từ trang kho (kiểm `EbayAccountService.ListAsync` không bỏ qua các trường này).

**Giao diện** (`components/BulkPushPanel.tsx` + css; dùng `TableShell`/`DataTable` đang có):
- Thay `check-grid` bằng **bảng shop**: cột chọn (checkbox, có "chọn tất cả đang lọc"), Tên nội bộ (DisplayName, dưới là store/username),
  Môi trường (Sandbox/Production, Production tô đỏ nhạt), Trạng thái (Active / Cần kết nối lại / Hết hạn, kèm ngày hết token),
  Người phụ trách (assignedUsers, tối đa 2 tên + "+n"), Listing đang có, Đơn 30 ngày, Kết quả precheck (sau khi bấm "Kiểm tra").
- Bộ lọc trên bảng: tìm theo tên; "Người phụ trách" (AppSelect user; mặc định = tôi nếu tôi có shop được gán); "Môi trường"; ẩn shop
  không Active (mặc định bật). SystemAdmin thêm lọc Team.
- Hàng được tích mở phần cấu hình location + 3 policy như hiện nay (`ShopTargetRow`), **nhớ lựa chọn gần nhất theo shop** trong
  `localStorage` khoá `bulkpush.target.<accountId>` để lần sau không chọn lại.
- Nút "Kiểm tra N × M" gọi precheck và tô từng ô: Ok (xanh), Duplicate (xám, tự bỏ tích cặp đó khi tạo), lỗi khác (đỏ, chặn nút tạo).
  Nút "Tạo P bản nháp" chỉ bật khi không còn cặp đỏ. Kết quả tạo giữ bảng Created/SkippedDuplicate/Error như hiện tại.
- Không thêm nút Đăng ở đây. Sau khi tạo, link "Mở trang Listing (lọc theo các shop vừa chọn)".

**Test.** Backend `ListingPrecheckTests.cs`: Duplicate, ProductNotReady, StoreNotActive, TeamMismatch, nhân viên không thấy shop → không có
trong kết quả; 501 cặp → 400. Frontend: test bảng lọc theo người phụ trách và "chọn tất cả đang lọc" chỉ tích hàng đang hiện.

**Tiêu chí nghiệm thu.** Với 1 team ≥ 3 shop và 2 nhân viên gán khác nhau: nhân viên A chỉ thấy shop của A; precheck báo đúng SKU trùng;
tạo hàng loạt không sinh listing trùng; mọi listing vẫn Draft. Suite xanh. Minsu duyệt bảng trên manusops.com trước khi ghép.

---

## L3 — Giá, số lượng, danh mục riêng theo shop khi tạo hàng loạt (ưu tiên vừa) — Codex code · AI review — ✅ Codex làm xong (nhánh codex/L3-per-shop-pricing), AI review + ghép main `bd4fc60` 2026-09-07; 237/237 backend, 85/85 frontend; tiền tệ listing theo marketplace, precheck có CurrencyMismatch

**Vấn đề.** `BulkListingTarget` chỉ có location + policy; `BulkCreateListingsRequest` dùng một `CategoryId` chung; giá/số lượng lấy nguyên
`Product.SalePrice`/`Quantity`. Nhiều tài khoản cần giá khác nhau (shop mới giá thấp hơn, shop store giá cao hơn).

**Bổ sung tiền tệ (bắt buộc, thêm 2026-09-06 khi giao Codex).** Extension nhập Amazon/Etsy với `Product.Currency = VND` (giá theo IP), Walmart/Zoro
là USD; `Listing.Currency` hiện lấy theo Product nên listing EBAY_US có thể mang VND. Currency listing luôn theo marketplace (EBAY_US=USD,
EBAY_GB=GBP, EBAY_CA=CAD, EBAY_AU=AUD, EBAY_DE=EUR, mặc định USD). Product.Currency khác tiền tệ marketplace: target `PriceMode=Set` thì dùng giá đó;
Product/Percent/Delta → item `Error` "Giá vốn đang là {currency}; đặt giá bán USD cho cửa hàng này", không chặn đợt. Tạo lẻ: `Price` bắt buộc khi lệch
tiền tệ (400 field `price`). Precheck (L2) thêm outcome `CurrencyMismatch` (tô vàng, gợi ý nhập giá Set). Không quy đổi tỷ giá, không đổi Product.

**Logic backend** (`ListingDtos.cs`, `ListingService.BulkCreateAsync`, `CreateAsync` đã nhận Price/Quantity/CategoryId).
1. `BulkListingTarget` thêm `PriceMode` (`Product` mặc định | `Set` | `Percent` | `Delta`), `PriceValue` (decimal?), `Quantity` (int?),
   `CategoryId` (string?), `MarketplaceId` (string?, mặc định request.MarketplaceId).
   - `Set`: giá = PriceValue; `Percent`: giá = SalePrice × (1 + PriceValue/100); `Delta`: giá = SalePrice + PriceValue. Làm tròn 2 chữ số,
     phải > 0 nếu không → item `Error` "Giá sau điều chỉnh phải lớn hơn 0", không chặn cả đợt.
   - Ưu tiên category: `target.CategoryId` → `request.CategoryId` → template của product (logic `ResolveCategoryAsync` giữ nguyên).
2. `BulkCreateResultItem` thêm `price`, `quantity`, `categoryId` đã dùng để bảng kết quả hiển thị.
3. Giữ giới hạn 500 cặp; giữ idempotent SkippedDuplicate.

**Giao diện.** Trong hàng shop đã tích (L2): cụm "Giá" (AppSelect chế độ + ô số, xem trước "≈ $X cho sản phẩm đầu tiên"), "Số lượng",
"Danh mục" (ô ID + nút Gợi ý dùng `CategorySuggest` theo shop). Có nút "Áp dụng cho tất cả shop đang chọn". Bảng kết quả thêm cột Giá/SL/Danh mục.

**Test.** `ListingBulkPricingTests.cs`: Set/Percent/Delta ra đúng số (kể cả 12.995 → 13.00), Delta âm quá giá → item Error nhưng các cặp khác
vẫn Created; category theo target thắng category chung; quantity 0 → tạo được Draft nhưng `check` sau đó báo "Số lượng phải từ 1" (không đổi luật publish).

**Tiêu chí nghiệm thu.** API cũ (target không có field mới) vẫn cho kết quả như trước; suite xanh; tạo 2 shop với 2 giá khác nhau từ cùng
1 product thấy đúng trên trang Listing.

---

## L4 — Giá bán mặc định theo team khi import (ưu tiên thấp, làm sau L1–L3) — Codex code · AI review — ✅ Codex làm xong (nhánh codex/L4-team-pricing, kèm ô giá/số lượng ở form tạo lẻ), AI review + ghép main `4be2ddc` 2026-09-07; 268/268 backend, 105/105 frontend; migration AddTeamPricingSetting

**Vấn đề.** Import đặt `SalePrice = CostPrice = giá nguồn` (thường VND theo IP), nên giá bán trên listing sai nếu quên bulk giá.

**Logic.**
1. Bảng mới `TeamPricingSetting` (TeamId PK, `DefaultMarkupPercent` decimal mặc định 0, `RoundTo` decimal? ví dụ 0.99, `UpdatedAt`) +
   `GET/PUT /api/teams/{id}/pricing` (TeamAdmin/SystemAdmin). Migration `AddTeamPricingSetting`.
2. `SourceProductService.ImportAsync`: `CostPrice = giá nguồn` (giữ), `SalePrice` = CostPrice × (1 + markup/100) rồi làm tròn theo `RoundTo`
   **chỉ khi currency = USD**; currency khác → `SalePrice = CostPrice` và thêm warning "Giá nguồn là {currency}, cần đặt giá bán USD trước khi
   listing" vào `warnings` của response (Extension đã hiện `warnings`? — hiện popup chưa hiện; **không** sửa Extension trong task này, chỉ trả về).
3. Trang Cài đặt team: mục "Giá bán mặc định" (markup %, làm tròn), tiếng Việt, có ví dụ "Giá vốn $10 → giá bán $X".

**Test.** Import USD với markup 30% và RoundTo 0.99 → SalePrice 12.99; import VND → SalePrice = CostPrice + warning; team chưa cấu hình → như cũ.

**Tiêu chí nghiệm thu.** Snapshot `SourceProduct.Price` không đổi (vẫn giá nguồn); test E2E `Import_pod_and_dropship_extension_091_…` vẫn xanh
(cập nhật kỳ vọng SalePrice nếu team test có cấu hình); suite xanh.

---

## Thứ tự và bàn giao

| Task | Ai làm | Model | Review | Deploy |
|---|---|---|---|---|
| L1 Tag + người phụ trách | Codex | GPT-5 Codex | AI Fable | ✅ Đã deploy 2026-09-06 (release 20260906T141948Z) |
| L2 Bảng chọn shop + precheck | Codex | GPT-5 Codex | AI Fable + Minsu duyệt UI | ✅ Đã deploy 2026-09-06 (release 20260906T152724Z), chờ Minsu duyệt UI |
| L3 Giá/SL/danh mục theo shop | Codex | GPT-5 Codex | AI Fable | ✅ Ghép main bd4fc60, deploy 2026-09-07 |
| L4 Giá bán mặc định theo team | Codex | GPT-5 Codex | AI Fable | ✅ Ghép main 4be2ddc, deploy 2026-09-07 (có migration) |

Mỗi task nộp kèm: danh sách file sửa, số test trước/sau, ảnh chụp giao diện (L1, L2, L3), và ghi rõ **không** thêm nút Publish/List tự động.
