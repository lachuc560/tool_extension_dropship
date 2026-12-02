# QA Extension 0.9.0 → 0.9.1 — kiểm trang thật, sửa lỗi có bằng chứng, đóng gói

**Ngày:** 2026-09-06 · **Người làm:** AI (Fable 5.1) · **Đề bài:** `releases/AI-EXTENSION-HANDOFF-20260906/` (P0 → P1 → P2)

## 1. Trạng thái repository

- Bắt đầu: HEAD `cc822c2` (main = origin/main). Working tree đã có sẵn thay đổi chưa commit của Codex:
  `extension/HANDOFF-AI-REVIEW.md`, `scripts/package-extension-review.sh`, `docs/superpowers/plans/2026-09-06-extension-AI-completion.md`. Không reset, không checkout đè.
- Baseline trước khi sửa: Extension 25/25 test, TypeScript đạt, build đạt; ba chỗ version đều `0.9.0`.
- Kết thúc: Extension **29/29** test (thêm 4 fixture), TypeScript đạt, build đạt, version **0.9.1** ở `manifest.json`, `package.json`, `package-lock.json`, `EXTRACTOR_VERSION`.
- Backend **173/173** (172 cũ + 1 test E2E mới). Frontend lint đạt, **50/50** test, production build đạt.
- Không sửa code ứng dụng web/API (chỉ thêm test backend) → **không deploy** manusops.com.

## 2. Cách kiểm trang thật

Máy này không có Chrome thật kết nối với AI (AI in Chrome: 0 browser), nên không thể *Load unpacked* và bấm
popup trong Chrome của Minsu. Thay vào đó:

- **Extractor**: bundle `src/extract.ts` (đúng code chạy trong `dist/content.js`) được nạp vào từng trang sản phẩm thật
  trong trình duyệt nhúng và gọi `extractProduct()` trên DOM thật. Kết quả tương đương content script.
- **Popup**: `popup.html` + `popup.css` + `dist/popup.js` thật, chạy trong harness có shim `chrome.storage/tabs/scripting`
  và `fetch` giả lập server (kịch bản: ok, không phải trang sản phẩm, VND, sai kho, key sai, không key, server 500,
  import lỗi). Không dùng API key thật.

## 3. Bảng hai sản phẩm mỗi nguồn (extractor 0.9.1, sau sửa)

| Nguồn | URL công khai | Source ID | Giá / tiền tệ | Ảnh | Specifics | Variants | Ghi chú |
|---|---|---|---|---|---|---|---|
| Amazon | https://www.amazon.com/dp/B0D3VHRVDC | B0D3VHRVDC | 286.638 VND (IP VN) | 7 | 7 | Color(30), Size(5) | **Lỗi A** đã sửa: mô tả + Fabric type/Care/Origin/Closure |
| Amazon | https://www.amazon.com/dp/B078LD1SMG | B078LD1SMG | 651.450 VND | 6 | 4→8 | Color(21), Size(15) | Cùng layout "Product facts" |
| eBay | https://www.ebay.com/itm/267632046158 | 267632046158 | 15.99 USD | 12 | 4 | Color(8), Size(9) | Listing chỉ có 4 specifics |
| eBay | https://www.ebay.com/itm/188890158701 | 188890158701 | 28.99 USD | 12 | 26 | — | Không biến thể |
| Walmart | https://www.walmart.com/ip/20128056859 | 20128056859 | 14.98 USD | 5 | 28 | Color(10), Clothing Size(17) | Đọc từ `__NEXT_DATA__`, mô tả thật |
| Walmart | https://www.walmart.com/ip/19869863242 và /ip/19958962285 | — | — | — | — | — | **Bot-wall "Robot or human?"** (4 lượt), không vượt CAPTCHA; fixture `__NEXT_DATA__` 2026-09-05 vẫn xanh |
| AliExpress | https://www.aliexpress.com/item/1005005452007108.html | 1005005452007108 | 259.063 VND | 12 | 6 | Color(6), Size(11) | Redirect vi.aliexpress.com, nhận đúng nguồn |
| AliExpress | https://www.aliexpress.com/item/1005013062471029.html | 1005013062471029 | 773.171 VND | 12 | 7 | Color(1), Size(US)…(5) | Tên nhóm dính chữ "Size Chart" (nhỏ, chưa sửa) |
| Etsy | https://www.etsy.com/listing/1521285713 | 1521285713 | 19.783.037 VND | 9 | 3 | — | Vintage, không biến thể |
| Etsy | https://www.etsy.com/listing/4365709305 | 4365709305 | 13.774.105 VND | 7 | 3 | — | Vintage, không biến thể |
| Zoro | https://www.zoro.com/…/i/G6125397/ | G6125397 | 17.49 USD | 3→1 | 34 | — | **Lỗi B** đã sửa: logo OneTrust + trùng cỡ ảnh |
| Zoro | https://www.zoro.com/…/i/G512176320/ | G512176320 | 12.98 USD | 4→1 | 7 | — | Cùng lỗi B + URL có dấu cách |
| Staples | https://www.staples.com/…/product_24665620 | 24665620 | 11.99 USD | 10→9 | 15 | — | **Lỗi C** đã sửa: og:image là logo Staples |
| Website (Shopify) | https://www.allbirds.com/products/mens-cruiser-medium-grey | allbirds.com:MENS_CRUISER | 105 USD | 3 | 2 | Size(14), Color(1) | ProductGroup có offers |
| Website (Shopify headless) | https://www.gymshark.com/products/gymshark-crest-oversized-t-shirt-ss-tops-black-ss26 | gymshark.com:gymshark-crest-… | 26 USD | 2 | 2 | Size(7) | **Lỗi D** đã sửa: ProductGroup không có offers |

Giá VND ở Amazon/Etsy/AliExpress là do quy đổi theo IP Việt Nam; popup cảnh báo và không chặn (đúng thiết kế 0.9.0).

## 4. Lỗi tìm thấy, fixture tái hiện, sửa tối thiểu

| # | Nguồn | Hiện tượng trên trang thật | Fixture (test đỏ trước khi sửa) | Sửa |
|---|---|---|---|---|
| A | Amazon | Trang quần áo 2024+ không có `#feature-bullets`/`#productOverview_feature_div`; mô tả rỗng, mất Fabric type/Care instructions/Origin/Closure type | `Amazon apparel "Product facts" layout` | `amazonSpecifics` đọc thêm `#productFactsDesktopExpander .product-facts-detail` (.a-col-left/.a-col-right); `siteDescription` đọc thêm `#productFactsDesktopExpander ul li .a-list-item` |
| B | Zoro | Ảnh #3 là logo Zoro trong banner cookie OneTrust (cdn.cookielaw.org); ảnh 1–2 là cùng file ở `/large/` và `/full/`; JSON-LD để dấu cách, DOM để `%20` nên không dedupe | `Zoro single-photo page (real page G6125397)` | `dedupeZoroSizes`: chuẩn hoá `%20`, giữ bản cỡ lớn nhất của mỗi file (không tự bịa URL `/full/`); bộ quét ảnh dự phòng bỏ qua `[id*="onetrust"], [id*="cookie"], [class*="cookie"], [class*="consent"]` |
| C | Staples | `og:image` của trang là `home-banners/…nad_staples_logo2.png` → logo lọt vào danh sách ảnh | `Staples product page with logo in og:image` | Lọc `logo\|banner\|/dfw/` trên toàn bộ danh sách ảnh Staples (trước chỉ lọc trong gallery) |
| D | Website (Shopify headless) | JSON-LD `ProductGroup` không có `offers`, giá chỉ ở `hasVariant[].offers` → "Không đọc được title/giá" | `Shopify headless ProductGroup without group-level offers` | `lowestVariantOffer`: chỉ khi nguồn Website và không có offer cấp group, lấy offer giá thấp nhất trong hasVariant |

Kiểm lại trên chính URL lỗi sau khi sửa (bundle mới): A → 7 specifics + mô tả; B → 1 ảnh `/full/…%20…`; C → 9 ảnh
không logo; D → 26 USD, Size(7). Regression nhanh: eBay, AliExpress, Etsy, Allbirds không đổi kết quả.

Không sửa (thiếu bằng chứng đủ hoặc ngoài phạm vi): tên nhóm biến thể AliExpress dính "Size Chart"; Gymshark lấy thêm 1
ảnh "complete the look" (không nằm trong link sản phẩm); eBay giá trị Condition dài kèm mô tả tình trạng.

## 5. Popup (harness với popup.js thật)

| Kiểm | Kết quả |
|---|---|
| Thứ tự Tab | refresh → Cấu hình → Dropship → POD → (Áo 2D/3D/Poster khi POD) → Nhập vào kho → Cấu hình kết nối |
| Focus visible | outline `solid 3px` trên nút đang focus |
| Nhãn nút | Đọc lại trang (aria-label), Cấu hình, Dropship, POD, Áo 2D, Áo 3D, Poster, Nhập vào kho …, Kiểm tra kết nối, Lưu cấu hình; `lang="vi"` |
| Đổi POD/Dropship, loại POD | aria-checked đổi đúng, nhãn nút import đổi "Nhập vào kho POD/Dropship", lưu `chrome.storage.local` |
| Sai kho | Zoro + POD → "POD không hỗ trợ nguồn Zoro. Hãy chuyển sang kho Dropship." và nút import disabled; Etsy + Dropship → ngược lại |
| Không phải trang sản phẩm | Ẩn preview/badge, hiện lỗi tiếng Việt, import disabled |
| Loading / Đọc lại | Skeleton hiện, import disabled trong lúc đọc, xong thì preview + import bật |
| VND | Giá `₫286,638`, cảnh báo quy đổi IP + hướng dẫn Amazon; không chặn import |
| Không key | Kiểm tra kết nối → "Chưa có API key"; Nhập → "Chưa có API key. Mở Cấu hình và dán API key cá nhân."; **không gọi fetch** |
| Key sai (401) | "Kết nối thất bại" + "API key không hợp lệ hoặc đã bị thu hồi." |
| Lưu cấu hình | URL bỏ `/` cuối; key được cắt từ chuỗi dán thừa (`normalizeApiKey`); "Đã lưu cấu hình kết nối." rồi tự ping |
| Import thành công | Nút chuyển "Đang tạo sản phẩm trong kho…" (disabled, loading) → "Đã nhập vào kho…" + link `/dropship/products/{id}` |
| Import lỗi (400) | Hiện message server, không hiện link, nút bật lại |
| Không lộ key | Ô key `type=password`; key không xuất hiện trong text trang; chỉ gửi qua header `X-Api-Key` |
| Payload | `source, sourceProductId, sourceUrl, title, price, currency, images, itemSpecifics, channel` (+ `podKind` khi POD, `variants`/`description`/`raw` khi có) |

Giới hạn: trình duyệt nhúng chỉ đưa `keydown` Enter/Space tới trang, không tạo click gốc, nên kích hoạt nút bằng phím
được kiểm qua `.click()`; popup dùng `<button type="button">` gốc, không chặn phím, nên Chrome thật kích hoạt bình thường.
**Vẫn cần Minsu Load unpacked `extension/` (hoặc ZIP mới) và bấm thử popup trên một tab sản phẩm thật.**

## 6. Import POD + Dropship end-to-end

Không có API key `emk_live_…` nào được dán vào popup hay chat, nên **chưa import lên manusops.com**. Thay vào đó thêm test
backend chạy đúng đường `POST /api/source-products/import` với `X-Api-Key` và payload lấy từ extractor 0.9.1 trên trang thật:

- `tests/EbayManager.Api.Tests/SourceProductImportTests.cs` → `Import_pod_and_dropship_extension_091_real_page_payloads_end_to_end`
- POD: Amazon B0D3VHRVDC, `channel=Pod`, `podKind=TShirt2D`, 286.638 VND, 7 ảnh, 2 nhóm biến thể, 7 specifics.
- Dropship: Zoro G512176320, `channel=Dropship`, 12.98 USD, 1 ảnh `/full/…%20…`, 6 specifics.
- Xác nhận: 200 + `result=created`, `enrichmentStatus=Processing`; snapshot đúng channel/podKind/source/URL/giá/tiền tệ/
  số ảnh/variants/specifics/người nhập/productId; `GET /api/source-products?channel=` lọc đúng kho; Product `Draft`,
  ảnh & AI `Pending`, aspects có "Fabric type"/"Brand". Không chọn shop, không áp dụng AI, không publish.

Việc Minsu cần làm để có bằng chứng production: cài ZIP 0.9.1 → Cài đặt → Extension → Tạo API key → dán vào popup →
Kiểm tra kết nối → mở https://www.amazon.com/dp/B0D3VHRVDC (POD, Áo 2D) và https://www.zoro.com/wokin-16-oz-claw-hammer-251216/i/G512176320/
(Dropship) → Nhập vào kho → xem Lịch sử crawl + Kho sản phẩm, theo dõi Cloudflare/AI tới Ready, duyệt AI bằng tay rồi mới
thấy chọn shop. Thu hồi key tạm sau khi xong.

## 7. File đã sửa

- `extension/src/extract.ts` — 4 sửa theo nguồn (A–D) + bộ quét dự phòng bỏ banner cookie; `EXTRACTOR_VERSION = '0.9.1'`.
- `extension/src/extract.test.ts` — 4 fixture mới (29 test).
- `extension/manifest.json`, `extension/package.json`, `extension/package-lock.json` — 0.9.1.
- `extension/dist/*.js` — build lại.
- `tests/EbayManager.Api.Tests/SourceProductImportTests.cs` — 1 test E2E mới.
- `docs/EXTENSION-QA-20260906.md` — file này.

## 8. Đóng gói

Release ID `20260906T104205Z` (script chạy lại `npm ci`, 29/29 test, `tsc`, build trước khi đóng gói).

| Gói | File | SHA-256 |
|---|---|---|
| Nhân viên (Load unpacked: manifest, popup, dist) | `releases/manusops-importer-extension-v0.9.1-20260906T104205Z.zip` | `9c7418512d9a45e9b28fb4f5c47b8aa552aac3662c2adfb7478a55c475d8ef15` |
| Source để review (src, test, dist, handoff, AGENTS.md, kế hoạch) | `releases/manusops-extension-source-v0.9.1-20260906T104205Z.zip` | `53e40c4f86954bf1e5ba8362ea253cdca1e54dbfb6fd5f1d9ea4bc2a89839f52` |

Đã kiểm: `shasum -a 256 -c` OK cả hai; `unzip -t` không lỗi; ZIP nhân viên chỉ có `manifest.json, popup.html, popup.css,
README.md, dist/background.js, dist/content.js, dist/popup.js`; ZIP review không có `.env`, `node_modules`, `.git`, `keys/`;
grep không thấy giá trị giống API key/secret trong cả hai.

**Lỗi script phát hiện khi đóng gói:** máy không có `rg` nên bước quét secret trong
`scripts/package-extension-release.sh` và `scripts/package-extension-review.sh` im lặng bỏ qua (`if rg …` sai → không abort).
Đã đổi sang `grep -rnE` (có sẵn trên mọi máy); quét lại thủ công hai gói trên bằng đúng regex đó: sạch.

## 9. Việc còn lại cần Minsu

1. Load unpacked thư mục `releases/manusops-importer-extension-v0.9.1-20260906T104205Z/` trên một Chrome profile (canary),
   dán API key cá nhân, Kiểm tra kết nối, import thử POD (Amazon B0D3VHRVDC, Áo 2D) và Dropship (Zoro G512176320), theo dõi
   Cloudflare/AI, duyệt AI bằng tay, xác nhận chỉ khi đó mới chọn được shop. Không đăng eBay.
2. Walmart: mở trang trong Chrome thật (đã đăng nhập/qua CAPTCHA) để có bằng chứng trang thứ hai.
3. Commit + push `main` theo AGENTS.md (chưa commit: chờ Minsu duyệt diff).


---

## 10. Bổ sung 2026-09-14 — Extension 0.9.2: Walmart mở từ trang tìm kiếm

**Người làm:** AI (Opus 5) · **Nguồn lỗi:** lần crawl thật đầu tiên của Minsu trên manusops.com.

**Hiện tượng (dữ liệu thật trên production).** Snapshot `Walmart 17296107899` (Crescent City Paperback Box Set), URL có
`from=/search`: title lấy từ thẻ h1, mô tả là og:description "Buy … at Walmart.com", **0 thuộc tính**, 12 ảnh trong đó ảnh #2 là
`i5.walmartimages.com/dfw/…/spark-icon.svg`. Cùng trang đó tải trực tiếp thì `#__NEXT_DATA__` có `product` và `idml` với
36 thông số và shortDescription thật.

**Nguyên nhân.** Bấm sản phẩm từ trang tìm kiếm, Walmart (Next.js) chuyển trang kiểu SPA nên thẻ `#__NEXT_DATA__` vẫn giữ dữ liệu
trang cũ. Extractor 0.9.1 không có `product` → rơi xuống nhánh dự phòng (h1, og:description, quét ảnh DOM gồm cả icon SVG).
Trình duyệt tự động của AI bị Walmart chặn "Robot or human?" nên không tái hiện trực tiếp được thao tác bấm; kết luận dựa trên
đúng bộ trường của snapshot trên production và so sánh với trang tải trực tiếp.

**Sửa (chỉ nhánh Walmart, fixture đỏ trước).**
- `isWalmartDataForCurrentItem`: `#__NEXT_DATA__` chỉ được dùng khi có `product` và `usItemId` khớp mã trong URL.
- `extractProductAsync` (content script dùng): dữ liệu cũ → đọc lại chính URL hiện tại bằng `fetch` cùng origin (gửi cookie của nhân viên),
  parse `#__NEXT_DATA__` từ HTML trả về. Vẫn không khớp (trang bot, lỗi mạng, sản phẩm khác) → báo lỗi tiếng Việt yêu cầu **F5 rồi Đọc lại**,
  không nhập dữ liệu rác.
- `extractProduct` gọi trực tiếp với dữ liệu Walmart cũ cũng báo lỗi F5.
- Ảnh dự phòng Walmart bỏ `*.svg` và đường dẫn `/dfw/` (icon giao diện).
- `content.ts` trả lời bất đồng bộ (`return true` giữ kênh).

**Test.** 6 fixture mới trong `extract.test.ts` (dữ liệu trang tìm kiếm, dữ liệu sản phẩm khác, đọc lại thành công, trang bot/lỗi mạng/sai sản phẩm,
đường nhanh không fetch khi dữ liệu khớp, bỏ SVG). Extension **35/35**, TypeScript đạt, build đạt. Không sửa backend/frontend → không deploy web.

**Gói phát hành.**

| Gói | File | SHA-256 |
|---|---|---|
| Nhân viên (Load unpacked) | `releases/manusops-importer-extension-v0.9.2-20260914T081623Z.zip` | `4cee51b2937706196cca8c91bcf472127c4478339e33b5c44130abedcf69ee83` |

Bản giải nén để cài thử: `~/Desktop/ManusOps-Extension-0.9.2`.

**Trạng thái crawl thật lúc viết.** Kết nối popup đạt ("Đã kết nối · Cửa hàng chính"), 1 API key đang hoạt động, 1 snapshot Walmart vào đúng kho
Dropship. Server: Cloudflare Images và AI **chưa cấu hình** trên production (biến `CLOUDFLARE_*`, `AI_PROVIDER/AI_API_KEY/AI_MODEL/AI_TEXT_ENDPOINT` rỗng) →
ảnh `Failed` "Chưa cấu hình Cloudflare Images", AI dùng bộ đề xuất dự phòng `heuristic`; sản phẩm chưa thể tạo listing cho tới khi điền `.env` trên VPS.
Sản phẩm `WMT-17296107899` tạo từ dữ liệu cũ vẫn nằm trong kho; import lại sau khi cập nhật sẽ tạo sản phẩm mới (nhập trùng được phép).
