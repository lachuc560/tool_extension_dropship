# ĐỀ BÀI CHO CODEX — eBay Manager / ManusOps (2026-09-04)

Cách làm việc: Codex làm **một task một lần**, đúng phạm vi file ghi trong task, kèm test; nộp patch/nhánh. AI review theo
**Tiêu chí nghiệm thu** của task đó rồi ghép vào `main` và deploy bằng `./scripts/deploy.sh --sync`. Không làm task khác "tiện tay".

Bối cảnh bắt buộc đọc trước: `AGENTS.md` (repo không có `AI.md`), `HANDOFF-AI-NEXT-20260904.md`, mục liên quan trong
`LOI-CAN-SUA-20260904.md`. Stack: ASP.NET Core 10 + EF Core (Postgres, InMemory cho test) · React 19 + TypeScript + react-query +
CSS tay (`frontend/src/index.css`, token ở `tokens.css`) · antd chỉ dùng `Select` qua `components/AppSelect.tsx`.
Lệnh kiểm tra chuẩn (phải xanh trước khi nộp):
```
dotnet test EbayManager.slnx --no-restore
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
```
Quy ước: chữ trên giao diện tiếng Việt, không bịa số liệu (thiếu thì ghi "Chưa có…"), không thêm thư viện mới nếu task không cho phép,
không đụng `.env`/secret, không tự Publish/List. Ghi chú trong code bằng tiếng Việt, nói **vì sao** chứ không kể lại code.

---

## T1 — Trả lời từ app bị hiện hai lần sau lượt đồng bộ (ưu tiên cao, lỗi dữ liệu) — ✅ Codex làm xong, AI đã review và ghép (commit T1)

**Vấn đề.** `InboxService.ReplyAsync` gửi tin qua eBay rồi lưu một `InboxMessage` với `ExternalMessageId = "local-<guid>"`,
`Direction = Outbound`. Lượt đồng bộ sau, eBay trả lại chính tin đó với `messageId` thật; `IngestAsync` khử trùng theo
`ExternalMessageId` nên không nhận ra → tạo thêm một tin Outbound nữa (sau S2, tin do cửa hàng gửi được nhận diện qua
`senderUsername`). Kết quả: mỗi câu trả lời từ app hiện **hai bong bóng**.

**Logic cần làm** (`src/EbayManager.Api/Features/Inbox/InboxService.cs`, hàm `IngestAsync`):
1. Khi tin đến là **Outbound** (sender = cửa hàng) và hội thoại đã có một tin Outbound `ExternalMessageId` bắt đầu bằng `local-`
   với **nội dung trùng sau khi chuẩn hóa** (trim, gộp khoảng trắng, so không phân biệt hoa thường) và `SentAt` cách nhau
   **≤ 10 phút** → **không tạo tin mới**, mà cập nhật tin local đó: gán `ExternalMessageId` = id thật của eBay, `SentAt` = mốc eBay.
2. Không đụng tin `Note`. Không đổi hành vi với tin Inbound.
3. Giữ nguyên `LastOutboundAt`, `State` (WaitingBuyer) đã có.

**Test** (`tests/EbayManager.Api.Tests/InboxSenderMappingTests.cs` hoặc file mới, lớp riêng vì DB dùng chung theo lớp):
- Gọi `ReplyAsync` (FakeSell ghi nhận `SendMessageAsync`), rồi `FakeSell.AddMessage` tin Outbound cùng nội dung, sender =
  `sandbox_seller`, `SentAt` +2 phút, `MessageId = "ebay-real-1"`; chạy `SyncAccountAsync` → hội thoại có **đúng 1** tin Outbound,
  `ExternalMessageId == "ebay-real-1"`.
- Tin Outbound khác nội dung hoặc cách > 10 phút → vẫn tạo tin mới (2 tin).

**Tiêu chí nghiệm thu.** 2 test trên xanh; toàn bộ suite xanh; không thay đổi API/DTO; không migration.

---

## T2 — Dùng `readStatus` / `unreadCount` của eBay cho cờ Chưa đọc (ưu tiên cao, đúng số liệu) — ✅ Codex làm xong, AI đã review và ghép

**Vấn đề.** `IngestAsync` đặt `conversation.Unread = true` cho **mọi** tin Inbound, kể cả tin đã đọc trên eBay từ lâu → lần kéo
đầu tiên 132 thư eBay và mọi hội thoại cũ đều "chưa đọc". eBay Message API trả `MessageDetail.readStatus` (bool) và
`ConversationDetail.unreadCount` (int) — xem sơ đồ đã ghi trong `EbaySellClient.MapConversation`.

**Logic.**
1. `EbaySellClient.MapConversation`: đọc `readStatus` vào `RemoteMessage.ReadOnEbay` (bool?, null nếu thiếu) và `unreadCount`
   vào `RemoteConversation.UnreadCount` (int?). Thêm 2 thuộc tính vào `EbaySellModels.cs`.
2. `InboxService.IngestAsync`: với tin Inbound, chỉ đặt `Unread = true` khi `ReadOnEbay != true`. Với hội thoại đã có
   trong DB mà eBay báo `UnreadCount == 0` → đặt `Unread = false` (eBay là nguồn sự thật về "đã đọc" khi người vận hành
   đọc trên Seller Hub). Người dùng đọc trong app (`GetAsync`) vẫn xóa cờ như hiện nay.
3. Không gọi thêm API nào.

**Test.** Tin Inbound `ReadOnEbay = true` → `Unread == false`; `ReadOnEbay = null` → `true`; hội thoại có Unread = true, lượt sau
`UnreadCount = 0` và không có tin mới → `false`.

**Tiêu chí nghiệm thu.** Test xanh; `FakeEbaySellClient` cập nhật để truyền 2 trường; không đổi DTO frontend.

---

## T3 — Ảnh đính kèm trong tin nhắn khách (ưu tiên vừa) — ✅ Codex làm xong, AI đã review, soát mắt và ghép

**Vấn đề.** eBay trả `messageMedia[] { mediaName, mediaType (IMAGE/PDF/DOC…), mediaUrl }` nhưng app bỏ qua → khách gửi ảnh lỗi
hàng thì nhân viên không thấy.

**Logic.**
1. `RemoteMessage.MediaUrls: List<(string Type, string Url, string? Name)>` từ `messageMedia`.
2. Không thêm cột: lưu vào **cuối `Body`** dạng một dòng mỗi tệp `[media:IMAGE] https://…` (URL của eBay, không tải về, không rehost).
   `HtmlText.ToPlainText` phải giữ nguyên các dòng này.
3. `InboxMessageDto` thêm `Media: List<{ Type, Url, Name }>` bóc từ các dòng `[media:…]` (và **bỏ** các dòng đó khỏi `Body` khi trả về).
4. Frontend `InboxPage.tsx`: trong bong bóng, ảnh (`IMAGE`) hiện thumbnail 96px bấm mở tab mới; loại khác hiện link kèm tên.
   Danh sách hội thoại: preview thêm "📎" nếu tin cuối có media (dùng ký tự, không thêm icon mới).

**Test.** Backend: tin có 2 media → DTO `Media.Count == 2`, `Body` không còn dòng `[media:`. Frontend: không bắt buộc test.

**Tiêu chí nghiệm thu.** Không migration; test xanh; ảnh mở đúng URL eBay; không tải/lưu file.

---

## T4 — Chi phí cửa hàng vào Lãi lỗ (ưu tiên vừa, số liệu) — ✅ Codex làm xong, AI đã review, đối chiếu số thật và ghép

**Vấn đề.** Sau L14, khoản `StoreCharge` (phí thuê shop, điều chỉnh) đã tách khỏi đối chiếu nhưng **chưa được trừ** trong báo cáo
Lãi lỗ (`FinanceReportService` – PnL theo cửa hàng/kênh/nhân viên), nên lợi nhuận đang cao hơn thực tế đúng bằng các khoản này.

**Logic.**
1. PnL theo **cửa hàng** và **kênh**: thêm cột `StoreCharges` (tổng `Amount` các `SettlementTransaction` có
   `MatchStatus == StoreCharge`, trong kỳ lọc, theo `EbayAccountId`), `NetProfit = … + StoreCharges` (Amount đã âm).
   PnL theo **nhân viên** KHÔNG trừ (không gán được cho ai) — ghi rõ trong tooltip.
2. DTO thêm `storeCharges` (decimal). Thẻ tổng "Lợi nhuận ròng" và dòng "All" cũng trừ.
3. Frontend `FinancePage.tsx` tab Lãi lỗ: thêm cột "Chi phí cửa hàng" (đỏ, âm) trước "Lợi nhuận ròng"; dòng giải thích thẻ
   Lợi nhuận ròng thêm "…, phí cửa hàng".

**Test.** `FinanceSettlementTests`/file mới: 1 SALE net 85 (fee 15) + 1 NON_SALE_CHARGE −2 không mã đơn → PnL cửa hàng
`storeCharges == -2`, `netProfit` giảm đúng 2 so với trước; PnL nhân viên không đổi.

**Tiêu chí nghiệm thu.** Test xanh; số trên thẻ = số dòng "All"; không đổi cách tính phí sàn/COGS hiện có.

---

## T5 — Trang Phân tích dạng tab như DoctorX (ưu tiên vừa, giao diện + API) — ✅ Codex làm xong, AI đã review và ghép (commit T5)

**Tham chiếu.** `releases/doctorx-ref/DoctorX_ Phân tích.html` (ngoài Git, chỉ đọc bố cục — không chép code/CSS của họ).
Tab: Tổng quan · Theo kênh · Sản phẩm nổi bật · Cửa hàng nổi bật · Khu vực · Nhân viên bán hàng · Doanh số sản phẩm.

**Phạm vi đợt này (chỉ 3 tab).** Tổng quan (4 thẻ: Doanh thu, Lợi nhuận ròng kèm chip độ phủ như Lãi lỗ, Đơn hàng, Lượt đồng bộ
listing = số lần job `listings`/`orders` thành công trong kỳ; biểu đồ đường Doanh thu & Lợi nhuận theo ngày; biểu đồ cột "Ngày bận
rộn nhất" = số đơn theo ngày) · Sản phẩm nổi bật (bảng: ảnh, tiêu đề, SKU/#item, số đơn, doanh thu, thực nhận — nhóm theo
`EbayOrderLine.ItemId`) · Khu vực (bảng theo bang từ ZIP: 3 chữ số đầu ZIP → bang bằng bảng tra tĩnh 50 bang; số đơn, doanh thu).

**Logic API** (`Features/Analytics/AnalyticsController.cs` + `AnalyticsService.cs`, mới): `GET /api/analytics/overview?days=&shopId=`,
`/top-products`, `/regions`. Quyền: `AccessRules.EnsureFinanceAccess`. Chỉ đơn không hủy/hoàn toàn bộ. Doanh thu = `EbayOrder.Total`;
thực nhận/lợi nhuận dùng `FinanceMath.NetReceived/NetProfit` sẵn có (không tự bịa công thức).

**Frontend.** Trang mới `pages/AnalyticsPage.tsx`, route `/analytics`, mục menu "Phân tích" dưới "Tài chính". Biểu đồ dùng
component `TrendCharts.tsx` sẵn có (xem cách Dashboard dùng) — **không thêm thư viện chart**. Bố cục: tab dạng pill ở đầu, hàng lọc
(kỳ 7/30/90 ngày, cửa hàng), thẻ số liệu kiểu `.stats-row` hiện có, panel biểu đồ, bảng `TableShell`.

**Tiêu chí nghiệm thu.** 3 endpoint có test (số đơn/doanh thu khớp fixture; đơn hủy bị loại); lint/tsc/build xanh; soát mắt 1440px
bằng bản dựng tạm (`qa-pages.html` mẫu trong lịch sử, xóa sau khi chụp).

---

## T6 — Hoàn thiện Extension 0.9.0, đợt 1: Amazon + cảnh báo tiền tệ + phát hành 0.9.0 (ưu tiên vừa) — ✅ Codex làm xong, AI đã review, chạy trang thật và ghép (commit T6 đợt 1)

**Bối cảnh.** Extractor 0.9.0 (`extension/src/extract.ts`) đã commit ở `ac61ede`, đã chạy trên 8 trang thật (bảng ở
`extension/HANDOFF-EXTENSION-P2-20260904.md` mục 2 — **đọc trước**). Còn thiếu: popup chưa cảnh báo giá quy đổi theo IP, chưa có
fixture test theo nguồn, chưa test luồng nhập vào server với payload 0.9.0, `manifest.json`/`package.json` vẫn 0.8.0. Minsu quyết
làm **từng nguồn một**; đợt này = **Amazon** (nguồn đầu) + phần popup dùng chung + phát hành 0.9.0. Các nguồn sau là T6b–T6h bên dưới.

**Phạm vi file.** `extension/src/popup.ts`, `extension/popup.html`, `extension/popup.css`, `extension/src/popupNotice.ts` (mới),
`extension/src/popupNotice.test.ts` (mới), `extension/src/extract.test.ts`, `extension/src/extract.ts` (**chỉ** khi fixture Amazon lộ
lỗi — ghi rõ sửa gì), `extension/manifest.json`, `extension/package.json`, `extension/README.md`,
`tests/EbayManager.Api.Tests/SourceProductImportTests.cs` (thêm 1 test). **Không** đụng server code, không đụng extractor nguồn khác.

**Logic 1 — Cảnh báo tiền tệ trong popup (dùng chung mọi nguồn).**
- Tạo `src/popupNotice.ts` thuần (không dùng `chrome.*`) export `currencyNotice(product: { source: string; currency: string }): { text: string; hint: string } | null`.
  Trả `null` khi `currency === 'USD'`. Ngược lại `text` = "Trang đang hiện giá {currency} do quy đổi theo IP. Giá vốn sẽ lưu theo {currency}.";
  `hint` theo nguồn: Amazon → "Đổi tiền tệ ở menu ngôn ngữ/tiền tệ cạnh ô tìm kiếm (hoặc amazon.com/customer-preferences/edit) về USD rồi bấm Đọc lại.";
  Etsy → "Chọn vùng/tiền tệ ở cuối trang về USD rồi bấm Đọc lại."; AliExpress → "Chọn tiền tệ ở góc trên phải về USD rồi bấm Đọc lại.";
  nguồn khác → "Đổi tiền tệ trang về USD rồi bấm Đọc lại." Chữ tiếng Việt, không chặn import.
- `popup.html`: thêm `<div id="currencyNotice" class="notice warn" hidden>` (icon + `<span id="currencyNoticeText">` + `<small id="currencyNoticeHint">`) ngay dưới
  `#productPreview`. `popup.css`: `.notice.warn` màu hổ phách (thêm biến `--amber`, `--amber-tint` cạnh `--red`), cùng kiểu `.notice.error`.
- `popup.ts`: trong `renderPreview` gọi `currencyNotice`, hiện/ẩn notice; `renderPreviewError` và `refreshPreview` ẩn notice. Giá trong preview vẫn
  `formatMoney(price, currency)` (VND hiện `₫1,173,262`).
- Test `popupNotice.test.ts` (vitest, không cần jsdom): USD → null; Amazon+VND → text có "VND", hint nhắc "Đọc lại"; Website+GBP → hint chung.

**Logic 2 — Fixture test Amazon** (`extract.test.ts`, `describe('Amazon layout 2025 (real page 2026-09-04)')`), dựng từ mục 2 handoff, mỗi fixture
vài chục dòng HTML, **không** JSON-LD:
1. `https://www.amazon.com/dp/B0DR9Q1Q6L`: `#productTitle` có khoảng trắng thừa hai đầu; `.a-price .a-offscreen` **đầu tiên rỗng** (giá gợi ý);
   `#corePrice_feature_div .priceToPay .a-offscreen` = `VND1,173,262`; `#landingImage` với `data-a-dynamic-image` JSON 2 URL (một URL có `._AC_SX679_.jpg`);
   `#altImages` gồm 1 thumb sản phẩm `._AC_US40_.jpg`, 1 thumb video có `PKplay-button`, 1 pixel `https://m.media-amazon.com/images/G/01/x-locale/common/transparent-pixel._V_.gif`;
   `#productOverview_feature_div` bảng 2 dòng (Brand, Color); `#detailBullets_feature_div` 2 `li` dạng `span > span` ("Item model number‎ :", "ASIN‎ :");
   inline twister: `#inline-twister-row-color_name` (title "Color: Black", 3 `li img[alt]`) + `#inline-twister-row-size_name` (title "Size: Large", không `li`,
   `#inline-twister-expanded-dimension-text-size_name` = "Large"); `#feature-bullets` 2 `li .a-list-item`; một `<dl>` trong `<footer>` ("Help"/"…") phải bị bỏ.
   Kỳ vọng: `source` Amazon, `sourceProductId` `B0DR9Q1Q6L`, `price` 1173262, `currency` VND, `title` đã trim, `images` chứa URL đã bỏ `._AC_SX679_`/`._AC_US40_`,
   **không** chứa `PKplay-button` hay `.gif`, không trùng; `itemSpecifics` có `Brand`, `Color`, `Item model number`, `ASIN`, **không** có `Help`;
   `variants` = `[{ name: 'Color', values: [3 alt] }, { name: 'Size', values: ['Large'] }]`; `description` = 2 bullet nối bằng `\n`.
2. `https://www.amazon.co.uk/dp/B0EXAMPLE1`: `.a-price .a-offscreen` đầu = `£19.99` (giá gạch, nằm ngoài corePrice) và
   `#corePriceDisplay_desktop_feature_div .priceToPay .a-offscreen` = `£12.99` → `price` 12.99, `currency` GBP (giá corePrice thắng giá gạch).
3. Layout cũ: chỉ `#priceblock_ourprice` = `$9.99`, twister cũ `#twister #variation_color_name` (`.a-form-label` "Color:", 2 `li` với `.a-button-text`) → USD 9.99, variants Color 2 giá trị.
Nếu fixture làm lộ lỗi trong `extract.ts` → sửa tối thiểu, ghi chú tiếng Việt vì sao.

**Logic 3 — Test luồng nhập payload 0.9.0 vào server** (`SourceProductImportTests.cs`, dùng helper tạo API key sẵn có trong file):
`POST /api/source-products/import` với `X-Api-Key`, body đúng hình extractor: `source` "Amazon", `sourceProductId` "B0DR9Q1Q6L", `sourceUrl` https,
`price` 1173262, `currency` "VND", 3 ảnh https, `variants` = mảng `[{name, values}]`, `itemSpecifics`, `raw` có `extractorVersion: "0.9.0"`,
`channel` "Dropship". Kỳ vọng: 200/201, rồi `GET /api/source-products/{id}`: `currency` "VND", `price` giữ nguyên, `hasVariants` true, `variants` giữ
đúng mảng, `channel` Dropship. Nếu server hạ VND thành USD hay mất biến thể → đó là lỗi server, **báo lại** chứ không sửa trong task này.

**Logic 4 — Phát hành 0.9.0.** `manifest.json` + `package.json` → `0.9.0`; `npm run build`; `README.md` mục "Lưu ý giá tiền theo vùng" sửa: Amazon/Etsy/AliExpress
đều quy đổi VND theo IP, popup sẽ cảnh báo, đổi về USD rồi bấm Đọc lại.

**Lệnh kiểm tra.**
```
cd extension && npm test -- --run && npx tsc --noEmit && npm run build
dotnet test EbayManager.slnx --no-restore
```

**Tiêu chí nghiệm thu.** Extension test ≥ 15 (9 cũ + 3 Amazon + 3 notice) xanh, `tsc`, `build`; backend xanh với test mới; không thư viện mới; không đổi
hình `ExtractedProduct`/`ImportSourceProductRequest`; chữ popup tiếng Việt; `dist/` build lại từ 0.9.0. AI review sẽ tự chạy bundle trên trang Amazon
thật bằng cách ở handoff mục 1 (2 sản phẩm: có/không biến thể) và kiểm popup bằng Load unpacked.

**T6c–T6h — ✅ AI tự làm xong 2026-09-05 (không giao Codex, xem LOI mục T6c–T6h). Khuôn cũ để tham khảo:**
eBay (dl shipping bị bỏ, select gh-cat, `/images/g/`) → Walmart (`__NEXT_DATA__` tối giản, `variantCriteria`) → AliExpress (`_220x220q75.jpg_.avif`,
sku-item, dl footer "Help") → Etsy (`priceSpecification`, `contentURL`) → Zoro (`ImageObject.contentUrl`, kiểm `#specifications dl`) → Staples
(`productAttributes`, thumb 90 → 1200, loại logo/banner) → Shopify `ProductGroup`/`hasVariant` (Allbirds, chưa chạy). Chỉ giao khi T6 đợt 1 đã ghép.

## T6b — Extension 0.9.0, đợt 2: eBay (ưu tiên vừa) — ✅ Codex làm xong, AI review + sửa thêm 2 lỗi trên listing thật, đã ghép

**Bối cảnh.** Đợt 1 (Amazon) đã ghép ở commit `9a196b9`. Extractor eBay 0.9.0 mới chạy trên **một** listing thật (`ebay.com/itm/236987313908`,
không có Item specifics, không biến thể) — xem `extension/HANDOFF-EXTENSION-P2-20260904.md` mục 2. Chưa có fixture riêng cho eBay ngoài 2 test cũ
(ebay.ca CAD; không bịa giá từ phí ship). Rủi ro chính: listing có **Item specifics** thật và listing có **biến thể** (msku) chưa được kiểm.

**Phạm vi file.** `extension/src/extract.test.ts` (thêm `describe('eBay listing layout (real page 2026-09-04)')`), `extension/src/extract.ts`
(**chỉ** khi fixture lộ lỗi, sửa tối thiểu trong nhánh `Ebay`, ghi chú tiếng Việt vì sao). Không đụng popup, server, nguồn khác, không bump phiên bản.

**Cách extractor eBay hiện làm (để viết fixture đúng, không mô tả hành vi cũ sai):** title `h1.x-item-title__mainTitle` bỏ tiền tố "Details about";
giá `.x-price-primary .ux-textspans` (phần tử đầu không rỗng) đọc trước JSON-LD; ảnh chỉ `ebayimg.com/images/g/` từ `data-zoom-src|data-src|src`
(thumb phải có `s-l\d{3,}` hoặc `naturalWidth ≥ 120`), nâng `s-lNNN → s-l1600`, `.webp → .jpg`, dedupe, tối đa 12; item specifics chỉ trong
`.ux-layout-section--features / .ux-layout-section-evo__item / [data-testid="ux-layout-section-evo"] / .x-about-this-item` `.ux-labels-values`,
fallback toàn trang `.ux-labels-values` khi < 3 dòng; **bỏ hẳn `<dl>`** với eBay; tên `Shipping/Returns/Payments/Delivery/Import charges…` và giá trị
`See details/Opens in a new window/estimated between…` bị loại; biến thể dùng bộ thu `select` chung (loại `gh-cat|search|category|quantity…`);
`sourceProductId` = số ≥ 9 chữ số sau `/itm/`.

**Logic — 3 fixture** (mỗi cái vài chục dòng HTML, không dùng JSON-LD trừ fixture 3):
1. **Listing có Item specifics + shipping dl + gh-cat** (`https://www.ebay.com/itm/123456789012`): `h1.x-item-title__mainTitle` = "Details about  Cordless Drill 20V";
   `.x-price-primary .ux-textspans` đầu rỗng, cái sau "US $45.99"; `.x-price-approx .ux-textspans` = "Approximately VND 1,150,000" (phải **không** thắng);
   `.x-price-original` "US $59.99" (giá gạch, phải không thắng); `<select id="gh-cat"><option>All Categories</option><option>Tools</option></select>`;
   `<dl class="ux-labels-values"><dt>Shipping:</dt><dd>US $8.00 Standard</dd></dl>` (dl → bỏ);
   khối `.ux-layout-section-evo__item` với 4 `.ux-labels-values` (labels-content/values-content): Brand=DeWalt, Voltage=20 V, Type=Cordless Drill,
   Shipping="See details" (tên bị loại); một `.ux-labels-values` **ngoài** khối features: "Returns" = "30 days returns. Buyer pays…" (phải không vào);
   ảnh: `.ux-image-carousel-item img[data-zoom-src="https://i.ebayimg.com/images/g/AbC/s-l1600.jpg"]`, `img src="https://i.ebayimg.com/images/g/AbC/s-l500.webp"`
   (trùng ảnh trên sau nâng → dedupe còn 1), `img src="https://i.ebayimg.com/images/g/XyZ/s-l140.jpg"` (thumb hợp lệ → `s-l1600.jpg`),
   `img src="https://i.ebayimg.com/thumbs/images/g/QQQ/s-l225.jpg"` (không phải `/images/g/` trực tiếp — hiện tại regex vẫn khớp vì có `/images/g/`; ghi rõ
   kỳ vọng: **được nhận**, nâng lên s-l1600), `img src="https://ir.ebaystatic.com/rs/v/logo.png"` (bỏ), `img src="https://i.ebayimg.com/images/g/RRR/s-l64.jpg"`
   trong `[class*="carousel-recs"]` hoặc `.x-recommendation` (thumb gợi ý s-l64: hiện regex `s-l\d{3,}` không khớp 64 → bỏ; nếu jsdom naturalWidth=0 → bỏ).
   Kỳ vọng: `title` "Cordless Drill 20V", `price` 45.99, `currency` USD, `sourceProductId` "123456789012", `images` = 3 URL s-l1600.jpg đúng thứ tự,
   `itemSpecifics` = {Brand, Voltage, Type} (không Shipping/Returns), `variants` undefined.
2. **Listing biến thể (msku)** (`https://www.ebay.com/itm/234567890123?var=0`): `h1` "Running Shoes"; giá "US $30.00 to US $45.00" trong `.x-price-primary`
   (khoảng giá → `parsePrice` trả null vì 2 số → hiện tại **sẽ ném lỗi** "Không đọc được title/giá"). **Quyết định:** với eBay lấy **số đầu** của khoảng
   giá (giá thấp nhất) như Etsy đang làm với `lowPrice` — thêm nhánh nhỏ trong `sitePrice('Ebay')`: nếu chuỗi dạng "X to Y" thì parse phần trước "to";
   ghi chú vì sao. `<select id="msku-sel-1" name="Color"><option>Select</option><option>Black</option><option>White</option></select>` và
   `<select id="msku-sel-2" name="Size"><option>Select</option><option>8</option><option>9</option><option>10</option></select>`, cộng
   `<select id="gh-cat">…` và `<select name="quantity"><option>1</option><option>2</option></select>`.
   Kỳ vọng: `price` 30, `currency` USD, `variants` = [{Color:[Black,White]},{Size:[8,9,10]}] (theo `name` của select vì không có label), không có gh-cat/quantity.
3. **ebay.co.uk có JSON-LD + giá DOM khác** (`https://www.ebay.co.uk/itm/345678901234`): JSON-LD Product `offers.price` "12.50", `priceCurrency` "GBP";
   DOM `.x-price-primary .ux-textspans` = "£11.99" (giá DOM phải thắng JSON-LD vì `preferSite`); `h1` "Vintage Mug"; ảnh từ JSON-LD `image`
   `https://i.ebayimg.com/images/g/MMM/s-l300.jpg` → nâng s-l1600. Kỳ vọng: 11.99 GBP, images gồm `…/g/MMM/s-l1600.jpg`.

**Lệnh kiểm tra.** `cd extension && npm test -- --run && npx tsc --noEmit && npm run build`.

**Tiêu chí nghiệm thu.** Extension test ≥ 18 xanh, `tsc`, build; nếu sửa `extract.ts` chỉ trong nhánh eBay (`sitePrice`, `collectEbayImages`, regex) và có
test tương ứng; không đổi hình `ExtractedProduct`; không thư viện mới. AI review sẽ chạy bundle trên 2 listing eBay thật (một có Item specifics
+ biến thể, một đơn giản) và ghi kết quả vào bảng handoff extension mục 2.

---

---

## T7 — Trả hàng / tranh chấp (backlog, cần quyết định của Minsu trước khi làm)
DoctorX có tab "Trả hàng" (159 đơn). Ta chưa kéo Post-Order API (return/cancel/inquiry). Chỉ làm khi Minsu chốt: scope
`sell.fulfillment` đã có, cần thêm `https://api.ebay.com/oauth/api_scope/sell.finances`? (không — return dùng Post-Order API,
scope riêng). Ghi nhận, chưa giao.

---

## Cách AI review (để Codex biết trước)
1. Chạy đủ lệnh kiểm tra chuẩn; so diff với phạm vi file của task.
2. Đọc test: phải mô tả hành vi thật (fixture theo ngữ nghĩa eBay, không mô tả hành vi cũ).
3. Không chấp nhận: thêm thư viện ngoài task; đổi DTO không ghi trong task; bịa số liệu; chữ Anh trên giao diện; `Date.now()`
   trong render; `export` không phải component trong file page (oxlint fast-refresh).
4. Ghi kết quả vào `LOI-CAN-SUA-20260904.md` mục mới, rồi `./scripts/deploy.sh --sync`.
