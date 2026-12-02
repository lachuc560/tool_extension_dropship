# HANDOFF — AI phiên tiếp theo (2026-09-14)

Người viết: AI (Opus 5), phiên dài từ 2026-09-06 tới 2026-09-14. Trả lời Minsu bằng tiếng Việt.

## Đọc trước khi làm

1. `AGENTS.md`
2. File này
3. `docs/EXTENSION-QA-20260906.md` (mục 10 là lỗi Walmart và bản 0.9.2)
4. `CODEX-TASKS-20260906-LISTING.md` (L1–L4 đã xong, dùng làm mẫu viết đề bài Codex)

## Trạng thái hiện tại

| Hạng mục | Giá trị |
|---|---|
| `main` (đã push) | `a8cbedb` — Extension 0.9.2 |
| Production manusops.com | release `20260907T024929Z`, commit `4be2ddc` (L4). `main` chỉ hơn production ở `extension/` và tài liệu → **không cần deploy web** |
| Test | Extension 35/35 · Backend 268/268 · Frontend 105/105 |
| Extension mới nhất | 0.9.2 — `releases/manusops-importer-extension-v0.9.2-20260914T081623Z.zip`, SHA-256 `4cee51b2937706196cca8c91bcf472127c4478339e33b5c44130abedcf69ee83`; bản giải nén `~/Desktop/ManusOps-Extension-0.9.2` |

Đã hoàn thành trong phiên trước:
- Extension 0.9.0 → 0.9.1 (4 lỗi trang thật: Amazon Product facts, Zoro logo cookie + trùng cỡ ảnh, Staples og:image logo, Shopify headless) → 0.9.2 (Walmart mở từ trang tìm kiếm).
- Codex L1 tag + người phụ trách, L2 bảng chọn shop + precheck, L3 giá/SL/danh mục theo shop + tiền tệ theo marketplace, L4 markup theo team + ô giá ở form tạo lẻ. AI review, ghép, deploy cả bốn.

## Crawl thật đầu tiên (2026-09-14)

- Minsu cài Extension 0.9.1, tạo API key (production có 1 key), popup hiện "Đã kết nối · Cửa hàng chính".
- 1 snapshot: Walmart `17296107899` (Crescent City Paperback Box Set), kho Dropship, 36.99 USD, 12 ảnh, **0 thuộc tính**, mô tả og — do lỗi đã sửa ở 0.9.2.
- Product `WMT-17296107899`: ảnh `Failed` ("Chưa cấu hình Cloudflare Images"), AI `Ready` nguồn `heuristic`. Dữ liệu thiếu, Minsu có thể lưu trữ và nhập lại bằng 0.9.2.

## Việc đang chặn (chỉ Minsu làm được)

Trên VPS, các biến sau **rỗng** trong container `api` (đã kiểm chỉ tên, không đọc giá trị):
`CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_IMAGES_TOKEN`, `CLOUDFLARE_IMAGES_DELIVERY_BASE`, `AI_PROVIDER`, `AI_API_KEY`, `AI_MODEL`, `AI_TEXT_ENDPOINT`, `AI_IMAGE_ENDPOINT`.
Hệ quả: ảnh không rehost được → cổng listing chặn (`ProductEnrichmentState.CanCreateListing` đòi ảnh Ready); AI dùng `HeuristicAiTextClient`.

Khi Minsu báo đã điền `.env` trên VPS (`/opt/ebay-manager/.env`, AI **không** mở hay sửa file này):
1. Nạp lại env cho API: `ssh root@207.148.118.241 "cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml up -d api"` (restart không đọc lại env).
2. Kiểm `https://manusops.com/health` và log `docker compose -f docker-compose.prod.yml logs --since 5m api`.
3. Kiểm lại tên biến có giá trị (không in giá trị):
   `docker compose -f docker-compose.prod.yml exec -T api printenv | grep -iE '^(CLOUDFLARE|AI_)' | awk -F= '{v=substr($0,index($0,"=")+1); print $1, (length(v)>0?"(có)":"(RỖNG)")}'`
4. Cho sản phẩm đã crawl xử lý lại: nút "Thử xử lý lại" trên trang sản phẩm (`POST /api/products/{id}/enrichment/retry`).

## Việc Minsu cần làm tiếp

1. `chrome://extensions` → Remove 0.9.1 → Load unpacked `~/Desktop/ManusOps-Extension-0.9.2` → dán lại API key (bản mới không giữ cấu hình).
2. Crawl lại Walmart từ trang tìm kiếm (popup phải hiện khoảng 36 thuộc tính) và 1 sản phẩm Amazon vào kho POD (Áo 2D; giá VND là bình thường, cần giá USD khi listing).
3. Điền Cloudflare + AI vào `.env` trên VPS.
4. Cài đặt team → "Giá bán mặc định" (markup %, làm tròn). Chưa đặt thì giá bán = giá vốn.
5. Duyệt giao diện L2–L4 trên manusops.com với dữ liệu thật.

## Theo dõi crawl trên production (chỉ đọc)

Lưu SQL dưới vào file tạm rồi chạy:
`ssh -o BatchMode=yes root@207.148.118.241 "cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml exec -T postgres sh -c 'psql -U \$POSTGRES_USER -d \$POSTGRES_DB -tA -v ON_ERROR_STOP=1'" < watch-crawl.sql`

```sql
select 'API key đang hoạt động: ' || count(*) from "UserApiKeys" where "RevokedAt" is null;
select 'CRAWL ' || s."Source" || ' · ' || s."Channel"::text || ' · ' || s."PodKind"::text || ' · id ' || s."SourceProductId" || ' · ' || s."Price" || ' ' || s."Currency" || ' · ' || coalesce(jsonb_array_length(s."ImagesJson"::jsonb), 0) || ' ảnh · ' || coalesce((select count(*) from jsonb_object_keys(s."ItemSpecificsJson"::jsonb)), 0) || ' thuộc tính · ' || left(s."Title", 60) from "SourceProducts" s order by s."CreatedAt";
select 'PRODUCT ' || p."Sku" || ' · ảnh=' || p."ImageProcessingStatus"::text || ' · AI=' || p."AiProcessingStatus"::text || coalesce(' · AI nguồn=' || p."AiSuggestionSource", '') || coalesce(' · lỗi ảnh: ' || left(p."ImageProcessingError", 90), '') || coalesce(' · lỗi AI: ' || left(p."AiProcessingError", 90), '') from "Products" p order by p."CreatedAt";
```

## Bổ sung chiều 2026-09-14 (AI Fable)

- Bản 0.9.2 crawl thật đạt: Walmart `5383863898` (Wicked Years box set) 21 thuộc tính, mô tả 2077 ký tự, 5 ảnh đúng sản phẩm; Product `WMT-5383863898` có 21 aspects.
  Snapshot cũ `17296107899` (0.9.1) vẫn là dữ liệu rác, Minsu có thể lưu trữ.
- Minsu chốt **seller = nhân viên**. Đã ghép `main` một đợt sửa (deploy kèm migration `AddTeamSourceMarkups`):
  - Nguồn đã crawl: cột + chip lọc *Người nhập* (`importedByName` trong `SourceProductDto`); trang chi tiết snapshot có khối *Thuộc tính đã crawl*.
  - Cài đặt: mỗi API key hiện "của <tên>" (`ownerName`), mô tả nói rõ key gắn với người đăng nhập.
  - Sửa lỗi "System Admin (không còn khả dụng)": `ValidateAssigneeAsync` và `ProductDetailPage` chấp nhận SystemAdmin không team (khớp `HasVisibleAssignee`).
  - Giá bán mặc định theo **nguồn**: `TeamPricingSetting.SourceMarkupsJson`, `PUT /api/teams/{id}/pricing` nhận `sourceMarkupPercents` (null = giữ, {} = bỏ),
    import USD dùng mức của nguồn nếu có (`CalculateSalePrice(cost, source)`). UI thẻ team có bảng thêm/bỏ nguồn.
  - Hướng dẫn cho Minsu: `docs/CAU-HINH-CLOUDFLARE-AI-API-KEY.md` (API key theo nhân viên, Cloudflare Images, AI, nạp lại env).
  - Đề bài Codex mới: `CODEX-TASKS-20260914-ITEM-SPECIFICS.md` (E1–E4: aspect metadata + cache, AspectMapper, form item specifics kiểu eBay, gate). Chưa giao.
- Còn tồn: Employee chưa tự tạo được API key (chỉ TeamAdmin/SystemAdmin) — Minsu quyết có nới không. Production vẫn chưa có tài khoản nhân viên nào ngoài admin.

## Tối 2026-09-14 — Item specifics E1–E4 đã ghép và deploy

- Phân vai chốt: Codex code việc nặng, AI viết đề bài/review/ghép/deploy (ghi ở `AGENTS.md`).
- E1 (Codex) ghép `1c92e0f`, deploy `20260914T100247Z` (migration `AddEbayCategoryAspectCache`, `AddProductCategory`).
- E2/E3/E4 chạy **song song** ở worktree `../Ebay-Manager-Grok-e2|e3|e4` (đã gỡ sau khi ghép, nhánh `codex/E2…E4` còn), ghép `89a7fda` → `9274c38` → `68afe00`,
  deploy `20260914T103806Z`. Backend 372/372, frontend 144/144.
- Production: 2 product Walmart chưa có `CategoryId`; 21 aspect cũ mang `Source=user` (migration mặc định). Minsu cần mở sản phẩm → chọn danh mục → "Ghép tự động từ dữ liệu nguồn" → duyệt → Lưu.
- Điểm tôi ghi nhận khi review (không chặn): (1) mỗi lượt đọc aspect vẫn gọi `get_default_category_tree_id` để kiểm phiên bản cây — cân nhắc memo 1 giờ/marketplace;
  (2) `POST /api/products/{id}/ai/aspects` trả `source: "ai"` cố định, mất phân biệt heuristic/model (frontend vẫn hiện cảnh báo heuristic qua `warnings`);
  (3) E3 khoá nút Lưu khi có giá trị SELECTION_ONLY ngoài danh sách — có banner đỏ chỉ rõ ô; nếu Minsu thấy phiền thì đổi thành cảnh báo;
  (4) E4 commit 2 ảnh PNG vào `docs/evidence/` (226 KB).
- Chưa xác minh với eBay thật (test dùng fake); lần đầu bấm "Gợi ý danh mục"/"Ghép tự động" trên production sẽ gọi Taxonomy API bằng application token Sandbox — cần `EBAY_CLIENT_ID/SECRET` có giá trị.

## Đêm 2026-09-14 — Đợt F (automation)

- Đề bài `CODEX-TASKS-20260914-AUTOMATION.md` (F1 crawl hàng loạt + sản phẩm dùng chung theo team, F3 listing riêng theo shop + AI biến thể, F4 bulk nền + phân trang, F2 quy tắc tự động làm sau).
- **F3 + F4 đã ghép và deploy** (`f66fbad`, `cd88b50`; migration `AddListingVariantFields`, `AddProductBulkJobs`). Sau ghép: backend 454/454, frontend 161/161, `has-pending-model-changes` sạch.
- **F1 chưa làm**: worktree `../Ebay-Manager-Grok-f1` còn nguyên (nhánh `codex/F1-extension-batch-crawl`), chờ Minsu lưu `extension/fixtures/walmart-search-20260914.html` + `amazon-search-20260914.html` (ai/Codex bị Walmart chặn). Khi F1 ghép mới có `ProductImporters`/lịch sử giá; F4 đã ẩn cột "+n người khác đã crawl" cho tới lúc đó.
- **F2 chưa giao** (phải sau F1). `ListingVariantService` hiện được `ListingService` tự `new` (không qua DI) — F2 cần dùng thì đăng ký DI hoặc gọi qua `ListingService`.
- Ghi nhận khi review (không chặn): F4 bỏ dạng thẻ (card) ở trang Nguồn đã crawl kho POD, dùng bảng chung có phụ đề loại POD; tìm kiếm nguồn chuyển sang server (chỉ tiêu đề + mã nguồn); KPI trên Kho sản phẩm tính theo trang hiện tại (có dòng chú thích). F3 heuristic không dùng được "gợi ý phong cách" (chỉ AI thật dùng) và báo warning.

## Việc tiếp theo cho Codex (đã đề xuất, CHƯA viết đề bài)

Làm sau khi Cloudflare + AI chạy thật và Minsu crawl được dữ liệu sạch:
- **D1 Đơn eBay → mua hàng nguồn (ưu tiên cao):** `EbayOrderLine` chỉ có SKU/ItemId, chưa nối Listing → Product → snapshot. Trang đơn cần khối "Mua hàng nguồn": link Amazon/Walmart, giá vốn, lãi ước tính, tạo WorkTask "Mua hàng" với mã đơn nguồn + tracking. Không tự mua.
- **D2 Phân trang server cho Kho sản phẩm và Listing:** `ProductService.ListAsync` và danh sách listing cắt cứng `Take(200)`; sản phẩm thứ 201 biến mất không báo.
- **D3 Cập nhật sản phẩm đã có + Extension 0.9.3:** nhập lại cùng fingerprint đang tạo Product mới; cần lựa chọn cập nhật snapshot (lịch sử giá vốn, cảnh báo tăng giá, hết hàng); popup hiện `warnings` của server (hiện chưa hiện).

Viết đề bài theo mẫu `CODEX-TASKS-20260906-LISTING.md` (một task một nhánh `codex/…`, test đỏ trước, tiêu chí nghiệm thu, prompt riêng cho từng task). Minsu dùng Codex cho việc lớn.

## Lưu ý kỹ thuật và giới hạn

- AI in Chrome **chưa kết nối** trình duyệt thật; Walmart chặn trình duyệt nhúng của AI ("Robot or human?") ở mọi trang. Kiểm Walmart qua dữ liệu production.
- Không đọc/sửa `.env`, `keys/`; không nhập API key vào form; không tự Publish/List; không đổi eBay Production.
- Deploy web: `./scripts/deploy.sh` (tự backup DB + migration), sau đó kiểm `/health`, bundle, log API. Extension chỉ cần `./scripts/package-extension-release.sh "v<ver>-<UTC>"`.
- Máy Mac không có `rg`; script đóng gói đã dùng `grep -rnE`. `dotnet` ở `/opt/homebrew/opt/dotnet/bin` (cần `DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec`).
- Test backend dùng InMemory: SQL Postgres thô (lọc tag L1) phải thử trên container `postgres:16-alpine` tạm.
- Việc nhỏ còn tồn: tên nhóm biến thể AliExpress dính "Size Chart"; RoundTo `.00` với giá vốn < 1 USD có thể ra 0; trang chi tiết sản phẩm chưa bỏ được người phụ trách; "Thử lại tất cả listing lỗi" chạy vòng lặp phía client.

## Cập nhật 2026-09-25 — đợt giao diện Aven (AI, Opus 5.5)
Minsu gửi dự án mẫu Aven (Grok) và chốt *"Update UI UX theo dự án này"*. Theo phân vai trong `AGENTS.md` (UI mới → Codex), AI soạn
đề bài `CODEX-TASKS-20260925-AVEN-UI.md` (G1 nền + khung → G2a/G2b chuyển trang song song → G3 chế độ "Luồng" cho Đơn hàng → AI dọn +
deploy), đưa bộ kit vào `docs/design/aven/`, đo tương phản (7 màu chữ của kit dưới 4.5:1 → đậm lên, giữ nền/tông), tạo sẵn worktree
`../Ebay-Manager-Grok-g1` nhánh `codex/G1-aven-nen-khung` (đã `npm install`). F1 (extension, cấm đụng `frontend/**`) không xung đột.
Bước kế tiếp: Minsu giao G1 cho Codex; AI review ảnh trước/sau ở `releases/aven-shots/g1/`, ghép, rồi tạo worktree G2a/G2b.
Chiều 2026-09-25: Codex code xong G1 (G1a `1db6f07`, G1b `b842aef`), chờ AI review. Minsu chốt **không đợi duyệt G1** — G2 chia ba làn chạy ngay:
G2a + G2b giao Codex (GPT-6 Sol), **G2c (9 trang quản trị) giao Grok 4.7 qua Grok Build**, nhánh `grok/G2c-aven-quan-tri`. Worktree
`../Ebay-Manager-Grok-g2{a,b,c}` đã tạo + merge G1a. Sửa sau review G1 thì commit **trên nhánh G1** để các làn G2 merge lại được.
Minsu xem ảnh G1 góp ý tiền chưa rõ, không biết đơn có từ quảng cáo không, bấm mã đơn không ra chi tiết (bấm mã = sao chép). AI viết
`CODEX-TASKS-20260925-O1-DON-HANG.md`: đọc thêm `soldViaAdCampaign`, `totalMarketplaceFee` (phí tạm tính), hold (số tiền, ngày nhả),
số phiếu bán hàng, biến thể; `OrderMoneyDto` tính bằng `FinanceMath` (không đổi số báo cáo); bấm mã đơn mở chi tiết. Codex GPT-6 Sol
làm sau G2a trong worktree g2a, nhánh `codex/O1-don-hang`. Deploy O1 cần `--sync` để đồng bộ lại 90 ngày.
Tối 2026-09-25: Minsu duyệt **"ok Aven"** → `main` = nhánh tích hợp `aven/tich-hop` (G1 + G2a/G2b/G2c + O1 + các sửa của AI), đã push
GitHub, **CHƯA deploy**. G3 (Codex Sol) đang chạy **trong thư mục chính** `~/Desktop/Ebay-Manager-Grok` ở nhánh `codex/G3-luong-don-hang`
(lẽ ra ở g2a) → **không deploy từ thư mục chính** cho tới khi G3 commit xong và thư mục chính về lại `main`. Deploy Aven cần
`./scripts/deploy.sh --sync` (O1 thêm cột, đồng bộ lại 90 ngày).
Sau đó (2026-09-25): G3 xong, AI review + sửa thứ tự cột, gộp `main`; thư mục chính **đã về lại `main`**. Toàn bộ Aven (G1–G3 + O1) nằm
trên `main`, **chờ Minsu cho deploy** bằng `./scripts/deploy.sh --sync`.
**ĐÃ DEPLOY 2026-09-25:** Aven (G1–G3 + O1 + dọn P8) lên manusops.com, gói `20260925T100254Z` (`--sync`) rồi `20260925T101128Z` (sửa cảnh báo
môi trường trang Đăng nhập). Kiểm: health, bundle, migration O1, 4 dòng đơn từ quảng cáo, 0 lỗi. Worktree cũ đã xoá, chỉ còn `-f1`. Việc treo:
F1 (Codex, crawl hàng loạt extension) chờ fixture.

