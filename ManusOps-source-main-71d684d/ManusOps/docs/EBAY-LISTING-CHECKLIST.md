# eBay Inventory API — hệ thống cần gì để một listing lên được sàn (2026-09-05)

> Ghi từ hiểu biết về Sell Inventory API v1 + Account API. Trang tài liệu `developer.ebay.com` chặn máy này (403) nên **chưa đối chiếu
> lại nguyên văn** trong ngày; mục nào Minsu thấy eBay từ chối với mã lỗi cụ thể thì ghi vào LOI để chỉnh lại bảng này.

## Luồng 3 lệnh khi bấm Đăng (`ListingPublishJob`)
1. `PUT /sell/inventory/v1/inventory_item/{sku}` — tạo/cập nhật hàng trong kho eBay (header `Content-Language: en-US`, đã có).
2. `POST /sell/inventory/v1/offer` (hoặc `PUT …/offer/{offerId}` khi đã có) — gắn hàng vào một sàn với giá, danh mục, chính sách.
3. `POST /sell/inventory/v1/offer/{offerId}/publish` — eBay kiểm tra toàn bộ rồi tạo listing thật, trả `listingId`.

## Bắt buộc ở bước 1 — inventory item
| Trường | Yêu cầu | App lấy từ đâu | Kiểm trước khi đăng |
|---|---|---|---|
| `sku` | 1–50 ký tự, không dấu cách đầu/cuối | `Listing.Sku` (mặc định SKU sản phẩm) | ✅ 3–50 ký tự |
| `product.title` | ≤ 80 ký tự | `Product.Title` | ✅ |
| `product.description` | có nội dung; ≤ 4000 ký tự cho inventory (mô tả dài để ở offer) | `Product.Description` | ✅ bắt buộc (mới) |
| `product.imageUrls` | 1–24 URL https, eBay tải được (Cloudflare) | ảnh đã rehost | ✅ 1–24, https, không còn ảnh Extension chưa rehost |
| `product.aspects` | đủ **required aspects** của danh mục (Brand, Type, …) | `ProductAspect` (crawl + AI + mẫu) | ✅ hỏi `getItemAspectsForCategory` |
| `product.brand` / `product.mpn` | nhiều danh mục đòi Brand + MPN **hoặc** UPC/EAN | aspects Brand, MPN/Model/Item model number | ✅ gửi khi có (mới) |
| `product.upc` / `product.ean` | mã số 12–14 chữ số; "Does not apply" thì bỏ | aspects UPC/GTIN/EAN | ✅ chỉ gửi khi đúng dạng số (mới) |
| `condition` | enum: NEW, NEW_OTHER, LIKE_NEW, USED_EXCELLENT, … | cố định `NEW` | ⚠️ chưa có ô chọn; hàng đã dùng chưa đăng được |
| `availability.shipToLocationAvailability.quantity` | ≥ 1 để lên được | `Listing.Quantity` | ✅ ≥ 1 (mới) |
| `packageWeightAndSize` | **bắt buộc khi chính sách giao hàng dùng phí tính theo cân** (calculated shipping) | chưa có | ⚠️ chưa gửi → chỉ dùng chính sách phí cố định (flat rate) hoặc miễn phí ship |

## Bắt buộc ở bước 2 — offer
| Trường | Yêu cầu | App |
|---|---|---|
| `marketplaceId` | `EBAY_US` (mỗi sàn một offer) | `Listing.MarketplaceId` |
| `format` | `FIXED_PRICE` | cố định |
| `categoryId` | **leaf category** (danh mục lá) của sàn đó | từ mẫu listing (`DefaultCategoryId`), nhập tay, hoặc nút **Gợi ý danh mục** (Taxonomy API); ✅ kiểm là lá + tồn tại trước khi đăng (L19) |
| `listingDescription` | HTML, ≤ 500.000 ký tự; hiện là mô tả listing trên sàn | `Product.Description` |
| `pricingSummary.price` | > 0, tiền tệ của sàn (USD cho EBAY_US) | `Listing.Price/Currency`; ⚠️ giá crawl VND phải đổi sang USD trước |
| `availableQuantity` | ≥ 1 | `Listing.Quantity` |
| `merchantLocationKey` | inventory location đã tạo và ENABLED trên tài khoản (`createInventoryLocation`, cần ít nhất country + postal code/city) | chọn từ Seller Hub; ✅ kiểm ENABLED |
| `listingPolicies.fulfillmentPolicyId / paymentPolicyId / returnPolicyId` | tài khoản phải bật **Business Policies**; 3 hồ sơ thuộc đúng sàn | chọn từ Account API; ✅ kiểm tồn tại |
| `listingDuration` | `GTC` cho fixed price (mặc định) | mặc định |

## Bước 3 — publish: lỗi hay gặp và cách xử lý trong app
| Mã eBay | Nghĩa | Việc cần làm |
|---|---|---|
| 25002 | thiếu item specifics bắt buộc / sai giá trị | mở sản phẩm điền thuộc tính; app đã chặn trước khi gửi |
| 25709 | `categoryId` không hợp lệ hoặc không phải danh mục lá | chọn lại danh mục trong mẫu listing |
| 25007 / 25008 | chính sách không hợp lệ cho sàn | chọn lại 3 chính sách |
| 25604 / 25710 | thiếu ảnh, ảnh không tải được, mô tả trống | ảnh phải là https Cloudflare; mô tả không trống |
| 25019 | `condition` không hợp lệ cho danh mục | danh mục hàng đã dùng cần condition khác NEW (chưa hỗ trợ) |
| 25001 | lỗi hệ thống eBay | nút Thử lại (giữ nguyên offer, không tạo trùng) |

## Hàng nhiều biến thể (Color/Size)
Inventory API cần **mỗi biến thể một inventory item + một offer**, rồi `createOrReplaceInventoryItemGroup` (`variantSKUs`, `variesBy`)
và `publishOfferByInventoryItemGroup`. App hiện đăng **một SKU / một offer**; biến thể crawl về chỉ lưu để tham khảo. Muốn đăng
hàng nhiều biến thể phải làm thêm (đề bài riêng).

## Dropship: chính sách eBay cần biết trước khi đăng
- eBay cho phép dropship khi hàng gửi từ **nhà cung cấp sỉ**; **cấm** đăng trên eBay rồi mua từ sàn bán lẻ khác (Amazon, Walmart…) để
  họ gửi thẳng cho khách. Vi phạm bị hạ listing/khóa tài khoản. Nguồn crawl Amazon/Walmart chỉ nên dùng để lấy nội dung, còn nguồn
  hàng thật phải là nhà cung cấp mình chịu trách nhiệm giao.
- `merchantLocationKey`/vị trí hàng phải đúng nơi hàng thật sự xuất đi; hàng từ Trung Quốc (AliExpress) thì handling time và vị trí
  phải khai đúng, nếu không eBay tính là "item location misrepresentation".
- Giá vốn crawl về theo VND (quy đổi theo IP) → giá bán listing phải đặt bằng USD; app chưa tự quy đổi.

## Đã làm 2026-09-05 (AI)
- Màn Listing: tick từng dòng hoặc tất cả dòng đang lọc (lọc theo cửa hàng để "chọn store rồi đăng"), nút **Kiểm tra** trả về từng
  lỗi theo listing (`POST /api/listings/check`), nút **Đăng N** đăng hàng loạt sau xác nhận (`POST /api/listings/bulk-publish`): sẵn sàng
  thì vào hàng đợi, thiếu thì báo riêng, Đã đăng/Đang đăng bị bỏ qua. Hệ thống vẫn không tự đăng.
- Kiểm trước khi đăng thêm: SKU ≤ 50, mô tả bắt buộc, số lượng ≥ 1, ≤ 24 ảnh https; thiếu danh mục thì không hỏi eBay tiếp để tránh lỗi nối tiếp.
- Payload inventory item gửi thêm `brand`, `mpn`, `upc`, `ean` từ thuộc tính đã crawl.
- **Mẫu listing cho Dropship**: mỗi dạng hàng một mẫu (danh mục eBay mặc định + thuộc tính chung + khung tiêu đề/mô tả), áp dụng hàng
  loạt ở Kho sản phẩm; tạo nháp không ghi danh mục thì lấy từ mẫu. Menu "Mẫu listing" có ở cả hai kho.

## Chưa làm (cần Minsu chốt hoặc đề bài riêng)
1. Ô chọn `condition` (hàng đã dùng) và `packageWeightAndSize` (cân nặng/kích thước) — cần thêm cột trên Product + migration.
3. Đăng hàng nhiều biến thể (inventory item group).
4. Quy đổi giá vốn VND → USD và công thức giá bán (giá vốn × hệ số + phí eBay).
