# Hướng dẫn cài & kết nối Chrome Extension **CSV Studio Crawler (v1.4.0)**

Extension đã được tách riêng ra khỏi mã nguồn web nhưng vẫn kết nối trực tiếp vào **Tool lấy dữ liệu** trong ManusOps (hoặc bản web chạy riêng nếu cần).

## 1. Các file đi kèm

- **`csv-studio-extension/`** — Thư mục extension đã giải nén sẵn, chọn trực tiếp để cài vào Chrome.
- **`csv-studio-extension-v1.4.0.zip`** — File nén gọn duy nhất để gửi cho nhân sự / máy khác (`manifest.json` nằm ngay ở gốc file ZIP).

## 2. Cài đặt lên Chrome / Edge

1. Nếu dùng file ZIP trên máy khác: giải nén `csv-studio-extension-v1.4.0.zip` ra một thư mục (hoặc dùng trực tiếp thư mục `csv-studio-extension/`).
2. Mở Chrome/Edge, gõ vào thanh địa chỉ: `chrome://extensions` (hoặc `edge://extensions`).
3. Bật **Developer mode** (Chế độ dành cho nhà phát triển) ở góc phải trên.
4. Bấm **Load unpacked** (Tải tiện ích đã giải nén) và chọn thư mục **`csv-studio-extension`**.
5. Ghim icon **CSV Studio Crawler** lên thanh công cụ Chrome.

## 3. Kết nối Extension với Tool lấy dữ liệu (ManusOps)

1. Mở ManusOps (`http://127.0.0.1:5173` khi chạy máy cục bộ, hoặc domain công ty khi lên VPS) và đăng nhập.
2. Tạo khóa kết nối bằng **1 trong 2 cách** (cả 2 đều dùng được):
   - **Cách 1 (dùng chung API key ManusOps):** vào **Cài đặt** (góc dưới menu trái) → bấm **Tạo API key** → sao chép chuỗi `emk_live_...`.
   - **Cách 2 (khóa crawl riêng, tài khoản Admin):** vào **Kinh doanh → Tool lấy dữ liệu → Cài đặt → Khóa crawl** → bấm **Tạo khóa** → sao chép chuỗi `csvk_...`.
3. Bấm icon **CSV Studio Crawler** trên Chrome để mở **Bảng bên cạnh (Side Panel)** → bấm **Cấu hình**:
   - **Địa chỉ tool:** nhập `http://127.0.0.1:5173` (máy local) hoặc `https://tenmien-manusops.com` (VPS).
   - **Khóa crawl / API key:** dán chuỗi `emk_live_...` hoặc `csvk_...` vừa tạo.
4. Bấm **Lưu và kiểm tra** → hiện chấm xanh **"Đã kết nối, khóa: ..."** là xong.

## 4. Cách sử dụng hằng ngày

- Mở trang chi tiết 1 sản phẩm → bấm **Crawl AI trang này** trong Side Panel.
- Side Panel **không tự tắt khi chuyển tab/chuyển trang**, tự theo dõi trang đang xem và giữ kết quả từng sản phẩm đã cào.
- Lần đầu crawl một website mới, Chrome sẽ hỏi quyền đọc trang web đó — chọn **Cho phép** (chỉ hỏi 1 lần cho mỗi website).
- Bấm **Mở tool CSV Listing eBay** sẽ nhảy thẳng tới mục **Tool lấy dữ liệu** (`/dropship/csv-studio`) trong ManusOps.
