# HANDOFF EXTENSION ĐỢT 2 — 2026-09-04 (tạm dừng, tiếp ở phiên sau)

**Trạng thái:** đã test extractor trên **8 trang thật** bằng trình duyệt trong app (tiêm bundle `src/extract.ts` vào trang, không cần cài extension), sửa `src/extract.ts` theo kết quả, test 9/9, TypeScript đạt, `dist` đã build lại. **Chưa commit**, popup chưa sửa, chưa test luồng import vào server, chưa test tay popup thật trong Chrome. Version vẫn 0.8.0 trong `manifest.json`/`package.json`; `EXTRACTOR_VERSION` trong code đã là `0.9.0` — bump 2 file kia khi phát hành.

Quyết định của Minsu: phiên sau làm **từng nguồn một**, hoặc giao Codex code theo logic dưới đây rồi AI review, để tiết kiệm limit.

## 1. Cách test không cần cài extension (đã kiểm chứng)

```bash
cd extension && npx esbuild src/extract.ts --bundle --format=iife --global-name=ManusExtract --target=chrome120 --minify --outfile=/tmp/extract.iife.min.js
```
Mở trang sản phẩm trong trình duyệt của AI Code (hoặc DevTools Chrome), dán nội dung file vào console rồi chạy `ManusExtract.extractProduct()`. Cách này chạy đúng DOM thật (kể cả JSON-LD, `__NEXT_DATA__`, lazy image), nhanh hơn Load unpacked. Bot-wall không gặp ở 8 trang dưới; Etsy search cần đợi render.

## 2. Kết quả trên trang thật (URL không nhạy cảm)

| Nguồn | URL đã dùng | Trước sửa | Sau sửa (0.9.0) |
|---|---|---|---|
| Amazon | `amazon.com/dp/B0DR9Q1Q6L` | **Fail** "Không đọc được title/giá": `.a-price .a-offscreen` đầu tiên rỗng; giá hiển thị **VND1,173,262** (Amazon quy đổi theo IP, cookie `i18n-prefs=VND`); không có JSON-LD; spec/twister layout mới không match | OK: title `#productTitle`, giá từ `#corePrice/#apex .a-offscreen` (phần tử đầu không rỗng), **currency VND** nhận đúng, 8 ảnh (`data-a-dynamic-image` + `#altImages`, bỏ pixel giữ chỗ và thumbnail video), 23 spec (`#productOverview`, `#prodDetails`, detail bullets), biến thể Color/Size từ inline twister, mô tả từ `#feature-bullets` |
| eBay | `ebay.com/itm/236987313908` · `ebay.com/itm/158206788369` (T6b, 2026-09-05) | Chạy nhưng spec rác (Import charges, Delivery, Payments từ `<dl>`), biến thể bắt nhầm dropdown tìm kiếm "Select a category" | OK: 12 ảnh s-l1600, GBP 1.45 đúng giá niêm yết, spec chỉ còn Brand/MPN (listing này không có Item specifics), không còn biến thể rác. **T6b**: listing adidas có biến thể lộ markup 2025 (`.x-sku` listbox, Item specifics dạng `dl dt/dd`) → sau sửa: USD 28, 12 ảnh, biến thể US Shoe Size/Color/Size, 6 thuộc tính sạch, khoảng giá lấy số thấp nhất, nhận ảnh `/thumbs/images/g/` |
| Walmart | `walmart.com/ip/.../18256507800` | **Sẽ fail**: không có Product JSON-LD (chỉ WebPage/BreadcrumbList), `[itemprop=price]` = "USD", ảnh lazy | OK từ `#__NEXT_DATA__` → `props.pageProps.initialData.data.{product,idml}`: USD 24.97, 4 ảnh `imageInfo.allImages`, 12 spec (`idml.specifications` + brand/upc/model), biến thể `variantCriteria` (Volume Capacity, Actual Color), mô tả `idml.shortDescription`, id `usItemId` |
| AliExpress | `vi.aliexpress.com/item/1005013091034052.html` | JSON-LD có nhưng giá **VND** (quy đổi), ảnh chỉ 3 từ LD, thumb dạng `…jpg_220x220q75.jpg_.avif`, `runParams.data` rỗng | OK: 12 ảnh gốc (bỏ hậu tố `_220x220q75.jpg_.avif`), 11 spec từ `.specification--prop/title/desc`, biến thể từ `.sku-item--title` + `img[alt]`, currency VND nhận đúng. Còn 1 spec rác "Help=…" từ `<dl>` footer — đã thêm loại `<dl>` trong footer/nav sau lần chạy cuối, **chưa chạy lại trên trang** |
| Etsy | `etsy.com/listing/4388993275` | Giá VND nằm trong `offers.priceSpecification[0].priceCurrency` (offer không có `priceCurrency`) → trước đây thành "USD"; ảnh LD dùng `contentURL` (viết hoa) | OK: VND 454270 (giá min), 12 ảnh `il_fullxfull`, biến thể Colors:10/Sizes:7, spec Brand + SKU nguồn |
| Zoro | `zoro.com/.../i/G8579697/` | Ảnh LD là `ImageObject.contentUrl` → 0 ảnh từ LD, chỉ 1 ảnh DOM | OK: 12 ảnh, USD 141.99, id `G8579697` (regex `/i/G\d+/`), spec 4 (Brand/MPN/SKU/UPC); `<dl>` spec Zoro (MFR#, Zoro#, Country of Origin) bị `firstText`… **chưa vào** — cần kiểm `#specifications dl` (đợt sau) |
| Staples | `staples.com/.../product_2730291` | 41 ảnh cùng host (gợi ý lẫn gallery), thumb 90px, spec trong `ld.specifications.productAttributes` | OK: USD 25.89, 15 spec, 10 ảnh scene7 gắn `?wid=1200&hei=1200`; **còn 1 ảnh rác** `home-banners/.../nad_staples_logo2.png` (logo) — cần loại `[class*="product-image"]` khỏi collector hoặc lọc `logo|banner` |
| Website (Shopify) | `allbirds.com/products/mens-tree-runner-nz-medium-grey` | JSON-LD `ProductGroup` + `hasVariant` 83, ảnh không trên cdn.shopify.com | **T6h (2026-09-05)**: `hasVariant` gom thành Size 14 / Color 1; nhận `/cdn/shop/files/`; bỏ ảnh ô gợi ý (link sang sản phẩm khác) và poster video; USD 100, id `allbirds.com:MENS_TREE_RUNNER_NZ` |

Bài học chung: **giá theo IP**. Amazon/Etsy/AliExpress hiển thị giá quy đổi sang VND cho IP Việt Nam; extractor giờ trả `currency` đúng, nhưng giá vốn sẽ là VND. Popup phải cảnh báo rõ và hướng dẫn đổi tiền tệ trang về USD (Amazon: menu ngôn ngữ/tiền tệ; Etsy: footer; AliExpress: góc trên) rồi Đọc lại — **chưa làm** (mục 4).

**Cập nhật 2026-09-05 (T6c–T6h):** đã chạy lại bundle trên Walmart, AliExpress, Etsy, Zoro, Staples, Allbirds; lỗi thật và cách sửa ghi ở
`LOI-CAN-SUA-20260904.md` mục T6c–T6h (Zoro: dt/dd trong attribute-group bị bỏ sót; Etsy: giá dính tên biến thể; Shopify: hasVariant 83 object,
ảnh gợi ý). Mục 4 bên dưới: các việc 2, 3 đã xong; việc 1 xong ở T6 đợt 1; việc 4 mới chạy 1 trang/nguồn; việc 5 có test backend; việc 6 còn Load unpacked.

## 3. Đã sửa trong `src/extract.ts` (0.9.0)

- `firstText(selector)`: phần tử đầu không rỗng (Amazon `.a-offscreen`).
- `detectCurrency`: thêm VND/₫, JPY, INR, KRW và bảng ISO; mã dính số (`VND1,173,262`, `USD1.45`) nhận bằng `(^|[^A-Z])CODE(?![A-Z])`.
- `parsePrice`: lấy `priceCurrency` từ `priceSpecification` khi offer thiếu (Etsy).
- `pushUrl`: đọc `url|contentUrl|contentURL`, chấp nhận `//host`, bỏ pixel giữ chỗ/`.gif`.
- Amazon: giá/title/ảnh/spec/biến thể/mô tả theo layout 2025 (xem bảng).
- Walmart: parser `#__NEXT_DATA__` cho giá, ảnh, spec, biến thể, mô tả, id.
- AliExpress: nâng ảnh thumb, quét inline script `imagePathList`, sku props, spec class mới.
- Staples: collector giới hạn gallery, gắn cỡ 1200 sau dedupe, `ld.specifications.productAttributes`.
- Etsy: giá từ `[data-buy-box-region="price"]`, ảnh chỉ `etsystatic.com/*/r/il/`.
- eBay: bỏ `<dl>`, chỉ `.ux-labels-values` trong khối item specifics (fallback toàn trang khi <3), ảnh chỉ `/images/g/`.
- Chung: `NON_VARIANT_SELECT` thêm `search|category|cat|gh-cat|locale|dropdownbox`; `NON_SPECIFIC_NAME/VALUE` loại shipping/returns/payments/delivery/import charges/availability; `<dl>` trong footer/nav bị bỏ; `Condition` enum schema.org → tên ngắn.
- Test: 9/9 (`extract.test.ts`), test Etsy cũ đổi kỳ vọng (bỏ `Availability` có chủ ý), thêm 2 test tiền tệ.

## 4. Việc còn lại (đề xuất thứ tự cho phiên sau)

1. **Popup cảnh báo tiền tệ** (`src/popup.ts`, `popup.html`): nếu `product.currency !== 'USD'` hiện notice vàng "Trang đang hiển thị giá {currency} do quy đổi theo IP; giá vốn sẽ lưu theo {currency}. Đổi tiền tệ trang về USD rồi Đọc lại." — không chặn import. Cân nhắc server: `costPrice` + `currency` hiện lưu nguyên.
2. Chạy lại bundle 0.9.0 trên **AliExpress (dl footer), Staples (logo), Allbirds (ProductGroup)**; sửa Staples collector, kiểm Zoro `#specifications dl`.
3. **Fixture test theo nguồn** (`src/extract.test.ts`): Amazon (offscreen rỗng + VND + inline twister), Walmart (`__NEXT_DATA__` tối giản), eBay (dl shipping bị bỏ, select gh-cat), Zoro (`contentUrl`), Staples (`productAttributes`, thumb 90 → 1200), Etsy (`priceSpecification`, `contentURL`), AliExpress (`_220x220q75.jpg_.avif`, sku-item), Shopify ProductGroup. Mỗi fixture chỉ vài chục dòng HTML lấy từ mục 2.
4. Mỗi nguồn test tay **2 sản phẩm** (1 có biến thể, 1 không) theo checklist handoff gốc; ghi URL vào bảng mục 2.
5. Test luồng import thật vào API dev (`POST /api/source-products/import` với `X-Api-Key`), kiểm Kho nguồn hiển thị đúng ảnh/spec/biến thể; kiểm sai workspace bị chặn.
6. Bump `manifest.json`/`package.json` lên 0.9.0, `npm run build`, Load unpacked test popup bàn phím/loading/error.

## 5. Kiểm tra lúc bàn giao

`npx tsc --noEmit` đạt · `npm test -- --run` 9/9 · `npm run build` tạo `dist/{background,content,popup}.js` · chưa commit (nằm cùng working tree với UI/UX đợt 1+2). Không có API key hay secret trong tài liệu này.
