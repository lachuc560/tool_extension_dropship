# Hướng dẫn Quy trình Tool Manus Hub & Extension Crawl eBay

Tài liệu này hướng dẫn trọn quy trình sử dụng **Extension `CSV Studio Crawler (v1.4.3)`** kết hợp **Tool web Manus Hub**:

```text
[Amazon.com]
   │  1. Mở trang sản phẩm (US / USD) → bấm "Crawl AI trang này" trên Extension v1.4.3
   ▼
[Extension CSV Studio Crawler v1.4.3]  ──(ảnh + thông số + biến thể Màu × Size)──►  [CSV Studio :8790 + R2]
                                                                                          │
                                                                          Tự đồng bộ + gắn tag + rehost ảnh R2
                                                                                          ▼
[Tool Manus Hub :5173]  →  Kho sản phẩm (/dropship/products)
   │  2. Duyệt nội dung, danh mục lá eBay, Item Specifics & bảng Biến thể (Màu × Size)
   ▼
[Tool Manus Hub :5173]  →  Listing Dropship (/dropship/listings)
   │  3. Tạo bản nháp (tự điền sẵn mã danh mục) → Kiểm tra (Check) → Bấm Đăng (hoặc Xóa nháp thừa)
   ▼
[eBay Sandbox / Seller Hub]  (1 SKU hoặc tự động Multi-Variation khi ≥ 2 biến thể)
```

---

## 0. Chuẩn bị & Kết nối Tool với Extension

### 0.1. Kiểm tra các dịch vụ đang chạy
- **Docker Desktop** đang mở (`postgres` cổng `5432`, `redis` cổng `6379`).
- **Web Manus Hub**: `http://localhost:5173`
- **API Backend**: `http://localhost:5080/health` (`200 OK`)
- **CSV Studio (mirror ảnh R2 & đồng bộ)**: `http://127.0.0.1:8790/health` (`200 OK`)

### 0.2. Cài / cập nhật Extension Chrome (`CSV Studio Crawler v1.4.3`)
1. Mở `chrome://extensions` → bật **Developer mode** (góc trên bên phải).
2. Nếu đã cài bản cũ (`v1.4.2` trở xuống): bấm biểu tượng **Reload (⟳)** hoặc gỡ bản cũ rồi bấm **Load unpacked** chọn thư mục `csv-studio-extension`.
3. Mở **Side Panel** của extension → kiểm tra góc trên phải hiện đúng **`v1.4.3`**.
4. Bấm **Cấu hình** trong Side Panel:
   - **URL Tool**: `http://localhost:5173`
   - **API Key**: dán khóa `emk_live_...` lấy từ mục **Cài đặt → API Keys** trong Manus Hub.
   - Bấm lưu → kiểm tra trạng thái hiện chấm xanh **`Đã kết nối`**.

### 0.3. Kiểm tra cửa hàng eBay Sandbox
1. Vào `http://localhost:5173/ebay-accounts` → đảm bảo có ít nhất 1 cửa hàng **Sandbox** ở trạng thái **`Đang hoạt động`** (ví dụ `testuser_chucla1`).
2. **Nếu mới kết nối OAuth trên local bị `ERR_SSL_PROTOCOL_ERROR`**: sau khi bấm *I Agree* trên eBay, đổi `https://localhost:5080/...` thành `http://localhost:5080/...` ngay trên thanh địa chỉ rồi nhấn **Enter**.
3. **Nếu store Sandbox mới báo thiếu Business Policy (`20403`)**: gọi 1 lần `POST http://localhost:5080/api/ebay-accounts/<EBAY_ACCOUNT_ID>/sandbox-setup?marketplaceId=EBAY_US` để tự tạo sẵn 3 policy + kho `us-warehouse-1`.

---

## 1. Crawl sản phẩm từ Amazon bằng Extension (`v1.4.3`)

### Thao tác
1. Mở một trang sản phẩm thật trên Amazon:
   - **Mẫu 1 SKU (không biến thể)**: ví dụ `https://www.amazon.com/dp/B07GBZ4Q68` (Logitech G502 HERO).
   - **Mẫu nhiều biến thể (Màu × Size)**: ví dụ `https://www.amazon.com/dp/B09XJKF6JN` (áo 3rd Birthday) hoặc `https://www.amazon.com/dp/B09TXD81WY` (áo 5th Birthday).
2. Ở góc trên bên trái trang Amazon, đổi **Deliver to** sang **US** (ZIP `95131` hoặc `10001`) và tiền tệ **USD**.
   - *(Nếu để Việt Nam / VND vẫn cào được, nhưng hệ thống sẽ tự gắn tag `VND-Check` để nhắc bạn đổi sang giá USD trước khi đăng.)*
3. Mở Side Panel **CSV Studio Crawler (`v1.4.3`)** → bấm **Crawl AI trang này**.

### Checklist đạt yêu cầu — Trên Side Panel Extension
- [ ] Hiện đúng **Tiêu đề, Giá, Số ảnh, Mô tả, Thương hiệu** và các thông số kỹ thuật thật có trên trang.
- [ ] **Không** hiện các dòng trống/lỗi (`Bóng đèn: chưa có`, `Chăm sóc: chưa có`, thông số bảng so sánh đối thủ).
- [ ] Với sản phẩm nhiều màu/size: hiện mục **Biến thể** gồm đủ các tổ hợp **Màu × Size** và ảnh riêng từng màu.
- [ ] Hiện **Mã danh mục eBay** gợi ý và thông báo **Đã chuyển vào Kho sản phẩm Dropship**.

### Checklist đạt yêu cầu — Trên Kho sản phẩm (`http://localhost:5173/dropship/products`)
Bấm **F5** để tải lại bảng:
- [ ] Xuất hiện sản phẩm mới với ảnh thật trên R2, SKU `AMZ-<ASIN>`, số ảnh và chip mã danh mục `#<categoryId>`.
- [ ] Cột **Nguồn** hiển thị `Amazon` và link chuẩn `https://www.amazon.com/dp/<ASIN>`.
- [ ] Cột **Tag** tự gắn tối đa 3 tag từ dữ liệu thật: **Loại hàng/Danh mục**, **Thương hiệu**, và **`VND-Check`** *(chỉ hiện khi cào giá VND; nếu đổi Amazon sang USD rồi cào lại thì tự gỡ)*.

---

## 2. Chỉnh sửa sản phẩm & Biến thể trên Tool Web

### Thao tác
1. Bấm vào sản phẩm vừa crawl để mở `http://localhost:5173/dropship/products/<id>`.
2. **Thông tin cơ bản & SEO**:
   - Kiểm tra **Tiêu đề** (tối đa **80 ký tự**), **Mô tả**, và danh sách **Ảnh R2**.
   - Chỉnh **Giá vốn / Giá bán (USD)** và **Số lượng**; gỡ tag `VND-Check` (nếu đã đổi sang USD).
   - Có thể bấm **Duyệt & áp dụng đề xuất AI** hoặc tự chỉnh tay.
3. **Mã danh mục eBay (danh mục lá) & Item Specifics**:
   - Chọn đúng **danh mục lá eBay** khớp với sản phẩm & dải size:
     - Ví dụ áo **Baby & Toddler** (size tối đa tới `5T`): **`260031`**.
     - Ví dụ áo **Girls' Clothing Sizes 4 & Up** (có size `4T`, `5T`, `6`, `7`...): **`260965`**.
     - Ví dụ chuột máy tính: **`23160`**.
   - Điền đủ các **Item Specifics bắt buộc** theo danh mục (`Brand`, `Department`, `Type`, `Color`, `Size`, `Model`...).
   - **Không bịa mã định danh** (`UPC`, `EAN`, `MPN`): chỉ dùng thông số thật trên trang gốc.
   - *(Các trường nội bộ nguồn Amazon như `ASIN`, `Date First Available`, `Best Sellers Rank`, `Customer Reviews` sẽ được hệ thống tự lọc bỏ khi gửi lên eBay.)*
4. **Khối Biến thể (`Màu × Size`)** *(áp dụng cho sản phẩm nhiều màu/size)*:
   - Cuộn xuống khối **Biến thể**: kiểm tra bảng các tổ hợp **Màu × Size**, **SKU**, **Giá bán USD**, **Giá vốn**, **Số lượng (`≥ 1`)** và **Ảnh từng màu**.
   - Nếu không muốn bán một số màu/size nào đó → bấm **Xóa** dòng đó.
   - Nếu nhãn size từ Amazon khác chuẩn eBay của danh mục (ví dụ `6 Years`, `7 Years` trên danh mục `260965`) → chuẩn hóa sang giá trị chuẩn eBay (`6`, `7`) ở cả bảng **Biến thể** và **Item Specifics**.
   - Bấm **Lưu biến thể**.
5. Bấm **Lưu thay đổi** ở đầu/cuối trang sản phẩm.

### Checklist đạt yêu cầu
- [ ] Lưu thành công (`200 OK`), trạng thái là **`Sẵn sàng đăng`**.
- [ ] Toàn bộ ảnh sản phẩm & ảnh biến thể trên Cloudflare R2 tải đủ, không vỡ ảnh.
- [ ] *(Kiểm tra không ghi đè dữ liệu sửa tay)*: nếu cào lại đúng link Amazon đó, tiêu đề / giá / tag bạn đã chỉnh tay **vẫn được giữ nguyên**.

---

## 3. Tạo bản nháp, Kiểm tra (`Check`), Đăng & Xóa nháp thừa

### 3.1. Tạo bản nháp listing
1. Từ trang chi tiết sản phẩm bấm **Tạo listing nháp** *(hoặc mở `http://localhost:5173/dropship/listings` → bấm **Tạo bản nháp**)*.
2. Chọn **Sản phẩm** (nếu đi từ nút trên trang sản phẩm thì đã chọn sẵn):
   - Ô **ID danh mục (danh mục lá)** sẽ **tự động điền sẵn** theo `categoryId` đã lưu trên sản phẩm (bạn vẫn có thể sửa tay hoặc chọn từ *Gợi ý danh mục eBay* nếu muốn).
3. Chọn **Cửa hàng eBay** (ví dụ `testuser_chucla1`):
   - Hệ thống tự điền **Vị trí tồn kho** (`us-warehouse-1`) và đủ **3 chính sách** (Giao hàng / Thanh toán / Đổi trả).
4. Kiểm tra **Giá bán USD** *(bắt buộc nhập nếu sản phẩm còn để tiền tệ khác USD)* và **Số lượng** → bấm **Tạo bản nháp**.
   - *(Lưu ý: hệ thống **không bao giờ tự động đăng** — chỉ tạo bản nháp để nhân viên duyệt.)*

### 3.2. Kiểm tra (`Check`) & Đăng (`Publish`)
1. Tick dòng bản nháp vừa tạo → bấm **Kiểm tra 1** ở thanh công cụ dưới cùng:
   - Nếu cột **Kiểm tra** báo thiếu trường hoặc thiếu *required aspects*, quay lại trang sản phẩm bổ sung, lưu lại rồi bấm **Kiểm tra** lại.
2. Khi dòng báo **`Sẵn sàng`**, bấm **Đăng** (từng dòng) hoặc **Đăng N lên eBay** (hàng loạt) → bấm xác nhận trong hộp thoại.
3. Theo dõi trạng thái: `Đang xếp hàng` → `Đang đăng` → **`Đã đăng` (`Published`)** và sinh mã **`eBay ID`** (12 chữ số):
   - **Sản phẩm đơn (0–1 biến thể)**: chạy 3 bước `inventory.upsert` → `offer.create` → `offer.publish`.
   - **Sản phẩm nhiều biến thể (`≥ 2` biến thể có tồn kho > 0)**: tự động chạy `inventory.upsert` + `offer.create` cho từng biến thể → `inventory_group.upsert` → `offer.publish_group`.

### 3.3. Xóa bản nháp / listing lỗi không cần dùng
- **Xóa từng dòng**: bấm nút **`Xóa`** (viền đỏ) ngay trên dòng có trạng thái **Bản nháp** hoặc **Bị lỗi** → xác nhận **Xóa bản nháp**. *(Hoặc mở trang **Chi tiết** của bản nháp đó rồi bấm **Xóa bản nháp**.)*
- **Xóa hàng loạt**: tick nhiều dòng **Bản nháp / Bị lỗi** → bấm nút **`Xóa N`** trên thanh nổi ở đáy màn hình → xác nhận **Xóa đã chọn**.
- **An toàn dữ liệu**:
  - Chỉ xóa được bản nháp/listing lỗi **chưa lên eBay**; listing **Đã đăng** không hiện nút xóa (muốn gỡ khỏi eBay phải vào Chi tiết → **Kết thúc listing**).
  - Xóa bản nháp **không xóa sản phẩm gốc** trong kho và tự giải phóng **SKU** để bạn tạo lại bản nháp mới trên cùng cửa hàng.

---

## 4. Xác minh trực tiếp trên eBay Sandbox

Mở **`https://www.sandbox.ebay.com/itm/<ebayListingId>`** và kiểm tra:

### Với mọi listing
- [ ] **Tiêu đề**, **Giá bán USD**, **Tình trạng**, **Số lượng còn (`N available`)**.
- [ ] **Bộ ảnh** tải rõ nét từ Cloudflare R2, không ảnh vỡ.
- [ ] **Vận chuyển & Vị trí kho** (`San Jose, CA`), **Chính sách đổi trả** (`30 days`).
- [ ] **About this item → Item specifics**: hiển thị đúng `Brand`, `Department`, `Type`, `Model`... và **không lộ `ASIN` hay `Date First Available`**.
- [ ] **Item description from the seller**: hiển thị đúng mô tả sản phẩm.

### Kiểm tra thêm với listing Nhiều biến thể (Multi-Variation)
- [ ] Hiện đủ các dropdown **Color** và **Size** khớp bảng Biến thể trên Manus Hub.
- [ ] Chọn từng **Color** khác nhau: **ảnh chính tự động đổi** đúng ảnh màu đó và **giá bán tự động cập nhật** đúng giá của biến thể đó.

---

## 5. Xử lý nhanh các lỗi hay gặp

| Lỗi gặp phải | Nguyên nhân & Cách xử lý nhanh |
|---|---|
| Không cào được danh sách Màu / Size hoặc hiện `Bóng đèn: chưa có` | Extension đang ở bản cũ → mở `chrome://extensions`, bấm **Reload (⟳)** hoặc gỡ cài lại thư mục `csv-studio-extension`, đảm bảo góc trên Side Panel hiện **`v1.4.3`**. |
| Cào về ra giá `₫` (`VND`) và tự gắn tag `VND-Check` | Trang Amazon đang để `Deliver to Vietnam` → chuyển sang `Deliver to US` + `USD` rồi cào lại, hoặc chỉnh giá bán USD trên trang sản phẩm/bảng Biến thể và gỡ tag `VND-Check`. |
| eBay báo `no longer support custom values for 6 Years` (hoặc lỗi size khác) | Danh mục đang chọn không hỗ trợ nhãn size đó (ví dụ `260031` chỉ nhận tới `5T`) → đổi sang danh mục phù hợp (như `260965`) và chuẩn hóa nhãn size chuẩn eBay (`6`, `7`), hoặc xóa các size ngoài danh mục ở bảng Biến thể. |
| Tạo bản nháp báo `SKU này đã có listing trên store` | Đang còn bản nháp hoặc listing lỗi cũ cùng SKU trên cửa hàng đó → bấm nút **`Xóa`** dòng cũ trên `/dropship/listings` rồi tạo lại. |
| eBay báo `ERR_SSL_PROTOCOL_ERROR` lúc kết nối cửa hàng | Trên tab đang lỗi, sửa `https://localhost:5080/...` → `http://localhost:5080/...` rồi nhấn **Enter**. |
| Không tải được Policy (`20403: not eligible for Business Policy`) | Store Sandbox mới chưa bật Business Policy → gọi 1 lần `POST /api/ebay-accounts/<id>/sandbox-setup?marketplaceId=EBAY_US`. |
| Check báo `Thiếu required aspects: ...` | Mở trang chi tiết sản phẩm → bổ sung đúng thông số thật ở khối **Item specifics** → **Lưu thay đổi** rồi bấm **Kiểm tra** lại. |
