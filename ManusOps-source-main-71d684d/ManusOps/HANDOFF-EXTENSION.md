# HANDOFF — Extension "Manus Importer" (Chrome MV3)

> **LƯU Ý 2026-08-31:** tài liệu này giữ lại lịch sử và các gotcha của extractor trước v0.8.0. Luồng hiện tại đã chuyển sang import trực tiếp vào Kho sản phẩm, Cloudflare + AI xử lý nền và nhân viên duyệt trước khi chọn shop. Hãy đọc `HANDOFF-CODEX-NEXT.md` và `docs/plans/2026-08-31-extension-product-import-design.md` trước; nếu có mâu thuẫn thì hai tài liệu mới này là nguồn đúng.

> **Đây là handoff RIÊNG cho extension.** App web + backend nằm ở `HANDOFF-AI.md` — đọc file đó nếu cần đụng API/DB.
> Workspace: `/Users/loveminsu/Desktop/Ebay-Manager-Grok/extension` · Backend production: `https://manusops.com`

---

## 1. Extension làm gì (hiện tại — v0.7.1, cập nhật 2026-08-27)

Nhân viên mở trang sản phẩm ở nguồn → bấm icon extension → bấm **Import** → sản phẩm bay vào eBay Manager (bảng `SourceProducts`) qua `X-Api-Key`.

**8 nguồn crawl được:** AliExpress · Amazon (.com/.co.uk/.ca) · Walmart · Zoro · Staples · **Etsy** · **eBay** (.com/.co.uk/.ca) · **Website** (Shopify/Woo bất kỳ)

- **Website generic không cần khai domain:** không có content script khai báo sẵn — popup dùng `activeTab` + `chrome.scripting.executeScript` inject `dist/content.js` vào tab đang mở. Nhận diện qua JSON-LD Product / `og:type=product` / dấu vết Shopify (`cdn.shopify.com` + `/products/`) / Woo (`.woocommerce-product-gallery`, body `single-product`). `sourceProductId` **luôn prefix domain** (`host:sku-hoặc-handle`) để hai shop trùng SKU không đè nhau.
- Popup chặn sớm nguồn sai channel (map `SOURCES_BY_CHANNEL` trong `popup.ts`, phải khớp `SourceCatalog.cs`).
- Etsy: ảnh carousel lazy (naturalWidth=0) lấy thẳng theo container selector; variants đọc từ `select[id^="variation-selector"]` + `label[for=]`.
- eBay: giá lấy DOM `.x-price-primary` **trước** JSON-LD (LD bị quy đổi tiền tệ theo IP người xem); title từ `h1.x-item-title__mainTitle`; description iframe cross-origin → dùng og:description.

**Chiến lược đọc dữ liệu (thứ tự ưu tiên):** JSON-LD (`script[type="application/ld+json"]`, có xử lý `@graph`) → Open Graph meta → selector riêng từng site. Ảnh: nâng lên HTTPS + nâng size gốc (Etsy `il_fullxfull`, eBay `s-l1600.jpg`, Shopify bỏ hậu tố size) **trước khi dedupe**, lọc theo domain CDN của từng site, **giới hạn 12 URL**.

**Dữ liệu gửi về:** `source`, `sourceProductId`, `sourceUrl`, `title`, `description`, `price`, `currency`, `images[]`, `variants?`, `raw?` + `channel` (Pod|Dropship) + `podKind` (khi Pod).

## 2. Cấu trúc code (nhỏ — 585 dòng TS)

```
extension/
├── manifest.json          MV3, permissions: storage/activeTab/scripting, host_permissions 7 nguồn đã khai domain + manusops.com + localhost:5080
├── popup.html / popup.css UI cấu hình + 3 nút (Test / Import / Lưu)
├── src/popup.ts    (143)  đọc/ghi chrome.storage.local, gọi API, chặn nguồn sai channel, điều phối import
├── src/content.ts   (14)  nghe message EXTRACT_PRODUCT → gọi extractProduct()
├── src/extract.ts  (425)  TOÀN BỘ logic bóc tách — nơi sẽ sửa nhiều nhất
├── src/background.ts (3)  service worker rỗng (chỉ để MV3 hợp lệ)
└── dist/                  bundle esbuild, PHẢI build lại sau mỗi lần sửa src
```

**Build:** `cd extension && npm install && npm run build` (esbuild, target chrome120). Không có bundler khác, không framework.

**Cài lên Chrome:** `chrome://extensions` → Developer mode → **Load unpacked** → chọn thư mục `extension` (không phải `dist`). Sửa code → `npm run build` → bấm **Reload** ở card extension.

## 3. Backend liên quan (đừng sửa mù)

| Endpoint | Auth | Việc |
|---|---|---|
| `GET /api/extension/ping` | `X-Api-Key` | Nút "Test kết nối" — trả user + team |
| `POST /api/source-products/import` | `X-Api-Key` | Nhận sản phẩm crawl |

- API key sinh trong web app: **Cài đặt / Extension → Tạo API key** → chuỗi `emk_live_…`, **chỉ hiện một lần**. Popup tự `normalizeApiKey()` (regex bắt `emk_live_[a-z0-9]+`) nên dán cả câu vẫn được.
- Unique khi import: `(Team, Source, SourceProductId, Channel)` — cùng ASIN tồn tại được ở cả POD và Dropship.
- **Dữ liệu crawl lưu 100% trên server** (Postgres). Extension chỉ giữ config trong `chrome.storage.local`.

## 4. ✅ Nợ kỹ thuật đã trả (cập nhật 2026-08-27, v0.7.1)

- **`host_permissions` production**: đã thêm `https://manusops.com/*`. Default `backendUrl` trong `popup.ts` → `https://manusops.com`; config cũ lưu localhost được **tự migrate** sang production khi mở popup.
- **Extractor POD**: đã viết Etsy, eBay, Website (Shopify/Woo generic) — test tay trên trang thật (Etsy áo có variant + poster không variant, 2 item eBay, Allbirds Shopify, Barefoot Buttons Woo). Nguồn gửi về đúng canonical: `Etsy`, `Ebay`, `Website`.
- Đã bump manifest + package.json lên 0.7.1. Hai nguồn không thuộc hệ thống đã bị loại khỏi danh sách nguồn, extractor, host permissions và backend allowlist theo quyết định của chủ dự án.
- `DOM.Iterable` đã được thêm vào tsconfig (trước đó `tsc -p` đỏ sẵn).

**Còn để ý:** nhân viên ở VN crawl Etsy sẽ ra giá **VND** (Etsy quy đổi theo IP, JSON-LD cũng đổi theo). eBay đã lấy giá niêm yết gốc từ DOM nên vẫn USD. Cách xử: dặn nhân viên chỉnh currency USD ở footer Etsy trước khi crawl (đã ghi trong `extension/README.md`).

## 5. Roadmap AI cho extension (chủ dự án nhấn mạnh: phần quan trọng, KHÔNG cắt)

Thuộc Phase 8, chưa làm gì cả. Ý tưởng đã bàn:
- AI viết lại tiêu đề/mô tả **ngay trong popup** trước khi import (không chờ vào app)
- AI gợi ý giá bán từ giá nguồn + phí sàn
- AI chấm điểm "sản phẩm này có nên list không" (cạnh tranh, tồn kho, ảnh)
- Crawl hàng loạt: quét trang danh sách/search, chọn nhiều sản phẩm một lượt
- Phát hiện biến thể (size/màu) tự động — hiện `variants` gần như luôn rỗng
- Cảnh báo trùng: sản phẩm đã có trong app rồi thì báo ngay trong popup

**Nguyên tắc bắt buộc khi làm AI:** người phải xem/sửa được trước khi lưu. Không tự động đăng, không bịa số liệu, không AI queue giả.

## 6. Gotcha đã trả giá để biết

- **MV3 CSP:** không `eval`, không inline script, không CDN. Mọi thứ phải bundle vào `dist/`.
- **Content script CORS:** fetch từ content script bị chặn bởi CSP của trang nguồn → mọi lệnh gọi backend phải chạy trong **popup** (như hiện tại) hoặc background, không phải content script.
- **"Extension context invalidated":** xảy ra khi reload extension mà tab cũ còn giữ content script. Popup đã xử lý: `sendMessage` thất bại → `chrome.scripting.executeScript` inject lại rồi gửi lại. Giữ pattern này.
- **`--load-extension` của Chrome:** không dùng được với MV3 khi Chrome đang mở sẵn profile; phải load unpacked bằng tay.
- **Ảnh Amazon:** URL thumbnail có hậu tố `_AC_US40_` → `upgradeAmazonImage()` cắt bỏ để lấy ảnh gốc. Site khác đổi CDN là hàm collect ảnh tương ứng hỏng — kiểm tra `naturalWidth` trước khi nghi code sai.
- Site nguồn đổi layout là chuyện thường. Khi một nguồn hỏng: mở DevTools trên trang đó, kiểm JSON-LD còn không, rồi sửa đúng hàm `collect*Images` / `*Id()` của nguồn đó. **Đừng viết lại cả extract.ts.**

## 7. Cách làm việc mà chủ dự án đã quen

1. Sửa `src/` → `npm run build` → Reload extension → thử trên trang thật của nguồn đó.
2. Thử ít nhất 2 sản phẩm khác nhau cho mỗi nguồn đã sửa (một cái có variant, một cái không).
3. Báo cáo cuối phiên: file đã đụng, nguồn nào đã test tay, cái gì cố ý KHÔNG làm và tại sao.
4. Tiếng Việt toàn bộ UI + thông báo lỗi.
