# Chrome extension — eBay Manager Importer

Manifest V3. Load unpacked thư mục `extension` (sau khi `npm run build`).

## Trang được hỗ trợ

**Dropship:** AliExpress · Amazon · Walmart · Zoro · Staples · eBay
**POD:** Etsy · Amazon · eBay · Website bất kỳ chạy Shopify/WooCommerce (nguồn `Website`)

Chọn đúng **Hệ thống** (POD/Dropship) trong popup — import nguồn không thuộc hệ sẽ bị chặn ngay trong popup (và server cũng trả 400).

Ưu tiên JSON-LD / Open Graph, rồi mới fallback selector. Ảnh được nâng lên bản gốc
(Amazon bỏ `_AC_US40_`, Etsy → `il_fullxfull`, eBay → `s-l1600.jpg`, Shopify bỏ hậu tố size),
dedupe và giới hạn 12 URL.

**Website Shopify/Woo không cần khai báo domain trước:** popup dùng quyền `activeTab` để
inject script vào trang đang mở khi bấm Import — mọi shop Shopify/Woo đều crawl được.

## Cài trên Chrome (nhân viên — bản production)

1. Đăng nhập https://manusops.com, mở **Cài đặt / Extension**, bấm **Tạo API key**, copy key (bắt đầu bằng `emk_live_`)
2. Giải nén file zip được gửi → Chrome → `chrome://extensions` → Developer mode → Load unpacked → chọn thư mục `manusops-importer-extension-...`
3. Popup: Backend URL để nguyên `https://manusops.com`, dán API key, chọn Hệ thống (POD/Dropship), **Kiểm tra kết nối**, rồi mở trang sản phẩm nguồn và bấm **Import sản phẩm này**

## Gửi vào Xuất CSV eBay (từ 0.12.0)

Chọn **Xuất CSV** ở bước 1, mở trang sản phẩm rồi bấm nút. Extension đọc đủ bảng biến thể, gửi vào trang **Dropship / Xuất CSV eBay** của team theo API key. Nhập lại cùng sản phẩm thì cập nhật giá và tồn kho, phần seller đã sửa vẫn giữ.

| Trang | Cách đọc biến thể | Độ tin cậy |
|---|---|---|
| Shopify (OGL Move...) | `/products/<handle>.js` của site | Đúng từng biến thể |
| Walmart | `variantsMap` trong `__NEXT_DATA__` | Đúng từng biến thể |
| eBay | Khối `MSKU` trong script trang | Đúng từng biến thể |
| AliExpress | Bấm lần lượt từng lựa chọn | Như trang hiển thị |
| Salesforce Commerce (prAna, Eileen Fisher) | Bấm từng màu, đọc size tại chỗ | Như trang hiển thị |
| Amazon | `dimensionValuesDisplayData` | Giá theo biến thể đang chọn, tool cảnh báo |
| Trang khác (Azazie...) | Chỉ biến thể đang hiện | Tool cảnh báo |

Trang chặn truy cập hoặc đòi xác minh thì extension báo lỗi, không vượt: seller tự xử lý trong tab rồi bấm lại. Trang hiện giá khác USD thì đổi tiền tệ về USD trước khi gửi, vì tool chặn xuất giá khác USD.

## Tự tra Terapeak (từ 0.10.0)

Trong **Cấu hình kết nối** có công tắc **Tự tra Terapeak cho Sản phẩm trending**. Bật lên thì mỗi phút extension nhận tối đa
3 việc "terapeak" từ ManusOps (keyword nóng/ấm cần số bán 90 ngày), tra trong một tab `www.ebay.com` đã đăng nhập
(chưa có tab thì mở một tab ghim chạy nền), mỗi lệnh cách nhau 10 giây, rồi gửi kết quả về máy chủ.

- Dùng Chrome đang đăng nhập **tài khoản eBay research** (Minsu chỉ định), không dùng tài khoản đang bán hàng.
- eBay đăng xuất / đòi kiểm tra → extension tự tắt công tắc, hiện lỗi trên popup và dấu `!` trên biểu tượng; các việc dở trả về hàng.
- Không vượt captcha: gặp kiểm tra thì người tự xử lý trong tab eBay rồi bật lại.
- Lệnh GraphQL chạy **bên trong trang eBay** (CSP của eBay chặn trang gửi sang domain khác), service worker nhận kết quả rồi mới gửi về ManusOps.

## Tự nhập sản phẩm "Đã chọn" vào Kho nguồn (từ 0.11.0)

Trong **Cấu hình kết nối** có công tắc **Tự nhập sản phẩm "Đã chọn" vào Kho nguồn** (mặc định bật). Khi bạn bấm **Chọn** một sản
phẩm ở trang Sản phẩm trending mà máy chủ đã tìm được link Amazon / Walmart, máy chủ xếp việc `import` cho **chính API key của bạn**.
Mỗi phút extension nhận tối đa 2 việc (cách nhau 20 giây): mở trang nguồn trong tab nền, đọc sản phẩm như nút Import, nhập vào kho
**Dropship**, đóng tab, báo máy chủ → dòng trending sang **Đã nhập**. Đăng lên eBay vẫn do bạn tự bấm.

Gặp trang kiểm tra người thật (captcha, "Press & Hold") thì extension **dừng, trả việc về hàng, nghỉ 30 phút** và báo trong popup —
extension không vượt qua; bạn tự mở trang đó, xác minh rồi bấm "Chạy ngay". Link ngoài amazon.com / walmart.com bị từ chối.

**Amazon cần zipcode Mỹ (từ 0.11.2):** trên Chrome chạy extension, mở amazon.com → bấm **Deliver to** → nhập zipcode US (vd `10001`) → Apply.
Amazon giao tới nước khác (vd "Vietnam") thì giá / còn hàng không đúng cho khách Mỹ — extension dừng, trả việc về hàng, nghỉ 30 phút và nhắc trong popup.

**Walmart:** walmart.com chặn truy cập từ Việt Nam, nên sản phẩm Walmart "Đã chọn" **không** giao cho extension — máy chủ tự nhập vào Kho nguồn
bằng dữ liệu ZIK (tên, giá, ảnh Walmart lúc tìm), trong vòng 1 phút.

## Lưu ý giá tiền theo vùng

Amazon, Etsy và AliExpress đều có thể quy đổi giá sang **VND** theo IP người xem ở Việt Nam.
Popup sẽ cảnh báo khi tiền tệ khác **USD**; giá vốn vẫn lưu nguyên số tiền và tiền tệ đang
hiển thị, cảnh báo không chặn nhập sản phẩm.

Để lưu giá vốn bằng USD, đổi tiền tệ trang về **USD**, rồi bấm **Đọc lại** trong popup:

- **Amazon:** menu ngôn ngữ/tiền tệ cạnh ô tìm kiếm, hoặc `amazon.com/customer-preferences/edit`.
- **Etsy:** chọn vùng/tiền tệ ở cuối trang.
- **AliExpress:** chọn tiền tệ ở góc trên phải.

Với eBay, extension lấy giá niêm yết gốc trên trang sản phẩm.

## Dev

1. `cd ~/Projects/Ebay-Manager-Grok/extension && npm install && npm run build`
2. Sau mỗi lần sửa code: `npm run build` rồi bấm Reload trên `chrome://extensions`, F5 tab sản phẩm.
3. Kiểm thử: `npm test -- --run && npx tsc --noEmit`.
4. Đóng gói sạch để gửi nhân viên: chạy `../scripts/package-extension-release.sh`; script tạo cả thư mục Load unpacked và file ZIP trong `releases/`, không chứa source code, `node_modules` hoặc API key.

## Không làm

- Không tự Submit / Publish listing
- Không gửi API key vào chat
- POD: chỉ crawl design của team mình hoặc đã có license — relist design người khác là rủi ro trademark/takedown
