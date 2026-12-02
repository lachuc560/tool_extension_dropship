# HANDOFF CHÍNH THỨC — MANUSOPS IMPORTER EXTENSION 0.9.0

> **Cập nhật 2026-09-06 (AI):** đã hoàn thành P0–P2, Extension lên **0.9.1** (4 lỗi trang thật đã sửa kèm fixture,
> 29/29 test, backend 173/173, frontend 50/50). Bằng chứng, bảng URL, ZIP và checksum ở `../docs/EXTENSION-QA-20260906.md`.
> Chưa có import thật lên manusops.com vì cần API key cá nhân của người dùng; xem mục 9 của báo cáo đó.

**Cập nhật:** 2026-09-06

**Dành cho:** AI Code review, hoàn thiện kiểm thử trang thật và phát hành

**Source of truth:** thư mục `extension/` trong repository hiện tại

**Website đích:** `https://manusops.com`

## 1. Đọc trước khi sửa

1. `../AGENTS.md` trong repository; nếu đọc từ ZIP review thì dùng `AGENTS.md` cạnh file này.
2. File này
3. `../docs/superpowers/plans/2026-09-06-extension-AI-completion.md`; trong ZIP review dùng `AI-COMPLETION-PLAN.md`.
4. `README.md`
5. Chỉ dùng `HANDOFF-EXTENSION-P2-20260904.md` và `../LOI-CAN-SUA-20260904.md` làm lịch sử điều tra DOM.

Không dùng số test, version hoặc danh sách việc còn lại trong handoff 0.8.0 cũ làm trạng thái hiện tại.
Manifest của gói review ghi commit toàn hệ thống chính xác. Tại lần audit này:

- HEAD toàn hệ thống: `cc822c2b11a336349cd101bf7d28eba7ee5752b9`.
- Commit mới nhất thay đổi cây Extension: `a3cf8f148997d50c468cdd61903b465913e2cae9`.
- `main` đồng bộ `origin/main`, working tree sạch trước khi tạo handoff.
- Mã chạy và test trong `extension/` không đổi sau commit `a3cf8f1`; lượt này chỉ cập nhật handoff.

Nếu repository đã tiến thêm khi AI bắt đầu, AI phải kiểm lại `git status`, HEAD và log của
`extension/`; không reset, không checkout đè và không phục dựng theo các hash trên.

## 2. Mục tiêu sản phẩm đã chốt

Chrome Extension phục vụ nhiều nhân viên. Mỗi người dùng API key cá nhân để nhập sản phẩm từ
trang nguồn vào kho dùng chung của team trên ManusOps.

### POD

- Nguồn: **Etsy, Amazon, eBay và Website** có dữ liệu sản phẩm chuẩn, gồm Shopify/WooCommerce.
- Extension lấy title, mô tả nguồn, link ảnh gốc, giá/tiền tệ và dữ liệu sản phẩm tìm được.
- Nhân viên chọn loại **T-shirt 2D, T-shirt 3D hoặc Poster** trước khi nhập.
- Cloudflare rehost ảnh và AI đề xuất title/description/item specifics ở server.
- Nhân viên đối chiếu bản gốc, duyệt rồi mới áp dụng đề xuất AI.

### Dropship

- Nguồn chính: **Walmart, Amazon, Zoro và AliExpress**.
- Nguồn đã hỗ trợ thêm: **Staples và eBay**.
- Ngoài title, mô tả, giá và ảnh, extractor ưu tiên lấy chi tiết item specifics và variants.
- Không đưa LotusBay hoặc Williams Sonoma trở lại.

### Quy trình bắt buộc

1. Extension đọc và hiển thị preview ngay trên tab sản phẩm.
2. Nhân viên chọn kho POD hoặc Dropship; POD chọn thêm loại sản phẩm.
3. Nhân viên bấm **Nhập vào kho**.
4. Server lưu snapshot gốc và tạo Product nháp ngay trong kho dùng chung.
5. Hangfire xử lý ảnh qua Cloudflare và tạo đề xuất AI.
6. Nhân viên duyệt rồi áp dụng đề xuất AI trong Kho sản phẩm.
7. Chỉ khi ảnh và AI sẵn sàng, nội dung đã được duyệt, người dùng mới chọn shop.
8. Hệ thống tạo listing nội bộ ở trạng thái Draft.
9. Đăng eBay là hành động riêng do người dùng bấm và xác nhận; Extension không publish.

Import trùng được phép. `Fingerprint` chỉ dùng nhóm/lọc sau, không tự xóa hay ghi đè sản phẩm.

## 3. Trạng thái code hiện tại

### Version và cấu trúc

- `manifest.json`, `package.json`, `EXTRACTOR_VERSION`: cùng là **0.9.0**.
- Chrome Manifest V3; build bằng esbuild, target `chrome120`.
- `src/extract.ts`: nhận diện nguồn, đọc JSON-LD/Open Graph/DOM, làm sạch ảnh/spec/variant.
- `src/content.ts`: cầu nối message `EXTRACT_PRODUCT`.
- `src/popup.ts`: preview, chọn kho, cấu hình API key, ping server và import.
- `src/popupNotice.ts`: cảnh báo tiền tệ khác USD, không chặn import.
- `dist/`: bundle phải được build lại sau mọi thay đổi source.

### Nguồn đã có fixture từ DOM thật

| Nguồn | Nhánh dữ liệu đã phủ | Kết quả hiện tại |
|---|---|---|
| Amazon | giá DOM khi `.a-offscreen` đầu rỗng, VND, ảnh động, twister, detail bullets | Đạt fixture |
| eBay | khoảng giá, `/thumbs/images/g/`, `.x-sku`, Item specifics `dl`, bỏ shipping/category rác | Đạt fixture |
| Walmart | `#__NEXT_DATA__`, `product` + `idml`, ảnh/spec/variant/mô tả | Đạt fixture |
| AliExpress | JSON-LD VND, ảnh `_220x220q75`, `.sku-item`, `.specification--prop`, bỏ footer `dl` | Đạt fixture |
| Etsy | `priceSpecification`, `ImageObject.contentURL`, ảnh `il_fullxfull`, bỏ giá dính tên variant | Đạt fixture |
| Zoro | `ImageObject.contentUrl`, mã `/i/G.../`, `dl dt/dd` trong `attribute-group` | Đạt fixture |
| Staples | `productAttributes`, ảnh scene7, loại logo/banner và thuộc tính giao hàng dịch vụ | Đạt fixture |
| Website/Shopify | `ProductGroup.hasVariant`, `/cdn/shop/files/`, bỏ ảnh gợi ý và poster video | Đạt fixture |

### Baseline đã chạy ngày 2026-09-06

- Extension: **25/25 test đạt**, TypeScript đạt, build tạo đủ ba bundle.
- Backend: **172/172 test đạt**.
- Frontend: **50/50 test đạt**, lint và production build đạt.
- `https://manusops.com/health`: HTTP 200.

Build xanh chưa chứng minh mọi DOM thật hoặc credential Cloudflare/AI trên production hoạt động.

## 4. Hợp đồng Extension → ManusOps

### Cấu hình và auth

- Backend mặc định: `https://manusops.com`.
- Mỗi nhân viên tạo API key riêng tại **Cài đặt → Extension**.
- Key bắt đầu bằng `emk_live_`, chỉ gửi qua header `X-Api-Key`.
- Extension chỉ lưu config trong `chrome.storage.local`; không nhúng key vào source, ZIP, ảnh hoặc báo cáo.
- `GET /api/extension/ping` xác nhận user và team của key.

### Payload import

`POST /api/source-products/import` nhận:

```json
{
  "source": "Amazon",
  "sourceProductId": "B0EXAMPLE",
  "sourceUrl": "https://www.amazon.com/dp/B0EXAMPLE",
  "title": "Title nguồn",
  "description": "Mô tả nguồn",
  "price": 29.99,
  "currency": "USD",
  "images": ["https://.../image.jpg"],
  "variants": [],
  "itemSpecifics": { "Brand": "Example" },
  "raw": {},
  "channel": "Dropship",
  "podKind": null
}
```

Với POD, `channel` là `Pod` và `podKind` phải là `TShirt2D`, `TShirt3D` hoặc `Poster`.
Nguồn phải khớp kho ở cả popup và `SourceCatalog.cs`; server là lớp xác thực cuối.

Response thành công trả `sourceProductId`, `productId`, `warnings` và
`enrichmentStatus: "Processing"`. Popup dùng `productId` mở đúng:

- `/pod/products/{productId}` hoặc
- `/dropship/products/{productId}`.

### Server đã làm gì

- Lưu `SourceProduct` snapshot với người nhập, team, channel, pod kind, raw, variants, item specifics và fingerprint.
- Tạo `Product` nháp, giữ URL ảnh gốc trong `OriginalUrl`.
- Xếp `ProductEnrichmentJob`; ảnh/AI có trạng thái Pending → Processing → Ready/Failed.
- AI chỉ đề xuất. `POST /api/products/{id}/ai/apply` chỉ chạy khi người dùng bấm duyệt.
- `ListingService` chặn tạo listing nếu ảnh/AI chưa Ready hoặc nội dung chưa được duyệt.
- Bulk listing tạo tối đa 500 cặp product × shop và vẫn chỉ tạo Draft.

## 5. Giới hạn an toàn không được thay đổi

- Không gọi AI hoặc Cloudflare trực tiếp từ Extension; secret chỉ ở server.
- Không thêm chọn shop vào popup.
- Không tự chọn, tự áp dụng AI hoặc tự publish listing.
- Không bật/tắt eBay Production và không sửa `.env` trên VPS.
- Không dùng chung API key giữa nhân viên; thu hồi key khi nhân viên nghỉ việc.
- Không log API key, token, buyer data hoặc response chứa dữ liệu nhạy cảm.
- Không thêm `eval`, inline script hoặc CDN; giữ đúng CSP của MV3.
- Backend request chạy từ popup/background, không chuyển sang content script.
- Không thay extractor chung chỉ để chữa một selector nguồn; khoanh sửa theo nguồn và có fixture.
- UI và lỗi dành cho người dùng phải bằng tiếng Việt.

## 6. Việc AI cần làm tiếp

### P0 — Kiểm thử Chrome thật

1. Build rồi **Load unpacked** chính thư mục `extension/` trong Chrome.
2. Kiểm popup bằng chuột và bàn phím: mở cấu hình, lưu, test kết nối, đổi POD/Dropship,
   đổi loại POD, Đọc lại, lỗi trang không phải sản phẩm, loading, import success/error.
3. Kiểm focus visible, thứ tự Tab, label nút, trạng thái disabled và không lộ API key.
4. Kiểm ít nhất **hai sản phẩm mỗi nguồn**: một có biến thể và một không nếu nguồn hỗ trợ.
5. Ghi URL sản phẩm công khai, title, source ID, giá/currency, số ảnh, số specifics và variants.

Một trang thật/nguồn đã được kiểm trong T6; checklist hai trang/nguồn và popup Load unpacked vẫn chưa có bằng chứng hoàn tất.

### P0 — Kiểm thử end-to-end vào ManusOps

1. Dùng API key cá nhân lấy từ trình quản lý bí mật hoặc nhập trực tiếp trong popup; không dán vào chat.
2. Import tối thiểu một sản phẩm POD và một sản phẩm Dropship.
3. Xác nhận snapshot xuất hiện đúng **Lịch sử crawl** và Product xuất hiện đúng kho.
4. Đối chiếu source, source URL, người nhập, channel, pod kind, giá/currency, ảnh, specifics và variants.
5. Theo dõi Cloudflare + AI tới Ready hoặc ghi chính xác lỗi cấu hình/runtime; không biến thiếu credential thành “đã chạy”.
6. Duyệt và áp dụng AI bằng tay; xác nhận nút chọn shop chỉ xuất hiện sau đó.
7. Tạo một listing Draft để kiểm liên kết nếu có shop test phù hợp. Không bấm đăng eBay trong phạm vi Extension QA.
8. Thu hồi key kiểm thử sau khi xong nếu đó là key tạm.

### P1 — Chỉ sửa lỗi có bằng chứng

Nếu trang thật thất bại:

1. Lưu một fixture HTML tối giản, bỏ buyer data, cookie, token và nội dung không cần thiết.
2. Thêm test thất bại vào `src/extract.test.ts` hoặc module thuần tương ứng.
3. Chạy riêng test để xác nhận đỏ vì đúng lỗi quan sát được.
4. Sửa selector/parser nhỏ nhất trong nhánh nguồn đó.
5. Chạy test mới, toàn bộ 25+ test, TypeScript và build.
6. Chạy lại chính URL lỗi trong Chrome; sau đó kiểm nhanh một nguồn khác để tránh regression.

Không refactor lớn `extract.ts` nếu không có lỗi tái hiện hoặc lợi ích đo được.

### P2 — Phát hành và cập nhật hệ thống

1. Nếu chỉ sửa Extension: không cần deploy web/API; tạo ZIP cài cho nhân viên bằng
   `../scripts/package-extension-release.sh`.
2. Nếu sửa contract API, backend hoặc frontend: chạy toàn bộ test, đóng gói server rồi dùng
   `../scripts/deploy.sh` không kèm `--sync` trừ khi thật sự cần kéo lại dữ liệu eBay.
3. Deploy phải giữ nguyên `.env`, `keys/`, backup và Docker volumes.
4. Sau deploy kiểm `/health`, bundle web đang phục vụ, log API và hai trang kho POD/Dropship.
5. Cài ZIP mới trên một máy/người dùng thử trước khi gửi toàn bộ nhân viên.

## 7. Lệnh kiểm tra bắt buộc

```bash
cd /Users/loveminsu/Desktop/Ebay-Manager-Grok/extension
npm ci
npm test -- --run
npx tsc --noEmit
npm run build

cd ..
dotnet test EbayManager.slnx --no-restore

cd frontend
npm ci
npm run lint
npm test -- --run
npm run build
```

Đóng gói source cho review:

```bash
cd /Users/loveminsu/Desktop/Ebay-Manager-Grok
release_id="$(date -u +%Y%m%dT%H%M%SZ)"
./scripts/package-extension-review.sh "$release_id"
```

Đóng gói bản chỉ để nhân viên Load unpacked:

```bash
./scripts/package-extension-release.sh "v0.9.0-$release_id"
```

## 8. Tiêu chí hoàn thành

- 25 test hiện tại và mọi test mới đều xanh; TypeScript/build xanh.
- Popup được test thật bằng Chrome với keyboard, loading, error và success.
- Có bảng bằng chứng hai sản phẩm/nguồn hoặc ghi rõ nguồn nào bị bot-wall/không thể kiểm.
- Có ít nhất một import POD và một import Dropship vào đúng kho ManusOps.
- Snapshot và Product giữ đúng dữ liệu; Cloudflare/AI được báo theo trạng thái thực tế.
- Không chọn shop trước khi xử lý + duyệt AI; không có auto-publish.
- ZIP release không chứa source, `node_modules`, API key hoặc secret; checksum đạt.
- Nếu deploy web/API, có backup, `/health` 200 và kiểm log sau deploy.

## 9. Báo cáo AI phải trả lại

1. Commit/working tree bắt đầu và kết thúc.
2. Bảng URL đã test theo nguồn cùng field thu được.
3. Luồng POD/Dropship end-to-end đã kiểm và ID bản ghi không nhạy cảm để đối chiếu.
4. Lỗi tìm thấy, fixture tái hiện, nguyên nhân và sửa đổi tối thiểu.
5. File đã sửa.
6. Kết quả test/lint/type-check/build với số lượng cụ thể.
7. Tên ZIP release và SHA-256.
8. Có deploy hay không; nếu có, ghi backup, release ID, `/health` và lỗi log.
9. Việc chưa thể xác minh vì bot-wall, credential hoặc cần Minsu thao tác trực tiếp.
