# AI Studio — viết lại title / description + mockup ảnh main photo

Ngày: 2026-10-11 · Người viết: AI (Opus 5.5) · Trạng thái: **Minsu duyệt thiết kế 2026-10-11** ("OK duyệt, template dùng chung như thư viện, cho phép up template mới vào giống Canva").
Nền: trang `/dropship/ai` ("AI Studio") hiện chỉ là danh sách sản phẩm chưa chỉnh; đã có `IAiTextClient` / `HttpAiTextClient` (OpenAI-compatible, JSON mode),
`POST api/products/{id}/ai/seo|description|aspects`, `POST api/products/{id}/ai/apply`, ảnh `ProductImage` (Original / Pending / Failed / Cloudflare / AiMain), ImageSharp.
Production chưa cấu hình khóa AI nào (`AI_API_KEY` rỗng → đang dùng bản heuristic).

## 1. Minsu chốt
1. Dịch vụ AI **chọn được**; Minsu dùng **DeepSeek** cho rẻ.
2. Mockup: **nền trắng studio**, cho thêm **badge nhỏ**; Minsu **tự custom template như Canva**.
3. Template là **thư viện dùng chung**, **tải template mới lên** được.
4. Ảnh lưu **trên VPS manusops.com**.
5. Giữ luật chung: AI chỉ đề xuất, người bấm "Dùng" mới lưu; sửa listing đang chạy vẫn do người bấm Revise trên app; khóa chỉ nằm trong `.env`.

## 2. Phạm vi
Có: (A) title 3 phương án + description, chọn dịch vụ AI, hạn mức ngày; (B) thư viện template + trình sửa kiểu Canva + dựng ảnh main 1600×1600 + lưu VPS;
(C) làm hàng loạt (chữ và ảnh).
Không làm (để sau): xóa nền ảnh không trắng (cần mô hình tách nền), AI vẽ ảnh, sửa listing đang chạy tự động, biến chữ trong template (giá, % giảm).

## 3. Chữ — title và description
### 3.1 Dịch vụ AI
- Bảng một dòng `AiStudioSettings`: `TextProvider` (`DeepSeek` | `OpenAI` | `Custom`), `TextModel`, `DailyTextLimit` (mặc định 500), đếm `TextCallsDate` / `TextCallsToday`.
- Địa chỉ cố định theo dịch vụ: DeepSeek `https://api.deepseek.com/chat/completions` (mặc định `deepseek-chat`), OpenAI `https://api.openai.com/v1/chat/completions` (`gpt-4o-mini`),
  Custom = `AI_TEXT_ENDPOINT` / `AI_ENDPOINT` cũ.
- Khóa trong `.env`: `DEEPSEEK_API_KEY`, `OPENAI_API_KEY`, Custom dùng `AI_API_KEY` cũ. Trang cài đặt chỉ hiện "đã có khóa / chưa có khóa", không bao giờ trả khóa ra.
- Minsu nhập khóa bằng `scripts/set-ai-key.sh deepseek|openai` (giống `set-zik-login.sh`: hỏi khóa ẩn, ghi `.env` trên VPS, kiểm băm, khởi động lại api).
- `HttpAiTextClient` đọc dịch vụ đang chọn thay vì chỉ `AI_*`; dịch vụ chưa có khóa → báo lỗi rõ "Chưa có khóa DeepSeek — chạy scripts/set-ai-key.sh"
  (nút AI Studio không âm thầm rơi về heuristic; các chỗ cũ giữ hành vi rơi về heuristic).
- Quá `DailyTextLimit` → 429 "Hết hạn mức AI hôm nay (n/n)". Đổi hạn mức trong cài đặt (Admin).

### 3.2 Title — 3 phương án
- Đầu vào: title / mô tả / thông số sản phẩm, title Amazon/Walmart của sản phẩm nguồn (nếu có),
  và **tới 10 keyword nóng** từ kho nghiên cứu (`ResearchKeywords`) khớp nhiều từ nhất với sản phẩm, xếp theo điểm.
- AI trả 3 phương án tiếng Anh, mỗi cái ≤ 80 ký tự, kiểu khác nhau (đủ keyword chính / nhấn công dụng / nhấn thông số).
- Máy chủ kiểm lại: cắt về ≤ 80, bỏ ký tự cấm, không tên Amazon / Walmart / "dropship", không viết HOA cả câu, không thương hiệu lạ không có trong dữ liệu gốc
  (cảnh báo VeRO), qua `MarketplaceTextGuard`.
- Mỗi phương án hiện: số ký tự, keyword nóng nào đã có, keyword nào còn thiếu.

### 3.3 Description
- AI viết lại theo khung HTML sạch: đoạn giới thiệu ngắn → "Features" (gạch đầu dòng) → "Specifications" (bảng từ thông số đã có) → "Package includes" (chỉ khi dữ liệu có).
- Chỉ dùng thẻ an toàn (`p, h3, ul, ol, li, strong, em, br, table, tr, td, th`); máy chủ lọc thẻ / thuộc tính khác, không link ngoài, không email/điện thoại,
  không nhắc nhà cung cấp. Xem trước trong khung cách ly.

### 3.4 Duyệt và lưu
- Đề xuất lưu vào sản phẩm như hiện nay (`AiSuggestedTitle`, `AiSuggestedDescription`) + mới `AiTitleOptionsJson` (3 phương án + keyword).
- Người dùng chọn phương án, sửa được, bấm **"Dùng"** → ghi `Title` / `Description` của sản phẩm (đường `ai/apply` hiện có). Không có gì tự ghi.
- Sản phẩm đã có listing: listing nhận nội dung mới ở bản nháp; đẩy lên eBay vẫn bằng nút Revise người bấm.

## 4. Ảnh main photo — thư viện template kiểu Canva
### 4.1 Thư viện (dùng chung)
- Bảng `MockupTemplates`: `Name`, `Tags`, `LayersJson`, `ThumbnailUrl`, `IsDefault`, `IsBuiltIn`, `CreatedByUserId`, `UsageCount`, thời điểm tạo/sửa.
  **Dùng chung toàn hệ thống** (mọi team đều thấy và dùng). Ai cũng tạo / nhân bản / tải lên được; sửa / xóa: người tạo hoặc Admin; template có sẵn chỉ nhân bản.
- 6 template có sẵn: Trắng trơn (mặc định) · Badge "Free Shipping" góc trên · Ruy băng "Fast & Free" · Badge tròn "Best Seller" · Thanh chữ dưới · Viền mảnh nhạt.
- **Tải template lên** (giống đưa thiết kế Canva vào):
  - Tải một **PNG nền trong 1600×1600** (xuất từ Canva) → thành template mới: PNG là lớp trên cùng, ô ảnh sản phẩm đặt sẵn ở giữa, người dùng kéo cho khớp.
  - Tải **PNG / JPG / SVG nhỏ** (logo, badge, icon) vào thư viện tài sản → kéo vào template nào cũng được.
  - Xuất / nhập template dạng file `.json` (kèm ảnh tài sản) để chép giữa máy / chia sẻ.

### 4.2 Trình sửa (trang AI Studio → "Thư viện template")
- Khung vuông 1600×1600 nền trắng (đổi được màu nền), thu phóng theo màn hình.
- Lớp: **ô ảnh sản phẩm** (đúng 1, kiểu vừa khung + lề), **chữ** (nội dung, font, cỡ, đậm, màu, căn lề, nền, bo góc, viền, đệm),
  **hình** (chữ nhật, bo góc, tròn, ruy băng; màu nền, viền), **ảnh** (từ thư viện tài sản).
- Thao tác: kéo, đổi cỡ, xoay, căn giữa / căn mép, khóa lớp, ẩn lớp, đổi thứ tự lớp, nhân bản, xóa, hoàn tác / làm lại, phím tắt cơ bản.
- Font: 6 font mở (OFL) đóng gói cùng app: Inter, Montserrat, Poppins, Roboto Condensed, Bebas Neue, Oswald.
- Xem trước bằng ảnh sản phẩm mẫu hoặc sản phẩm đang chọn.
- Dựng bằng **Konva (react-konva)** trên trình duyệt — xem sao xuất vậy, chữ và font giống hệt.

### 4.3 Dựng ảnh cho sản phẩm
1. Máy chủ tải ảnh gốc sản phẩm (`GET api/ai-studio/product-image?productId=&imageId=` — chỉ ảnh của sản phẩm trong team, chống SSRF như `ImageDownloader`),
   **cắt viền trắng thừa** (ImageSharp, ngưỡng gần trắng), trả PNG cùng nguồn (canvas không bị khóa vì ảnh khác domain).
2. Trình duyệt ghép ảnh vào ô sản phẩm của template, xuất **JPEG 1600×1600** (chất lượng 0,92).
3. Người dùng xem trước, bấm **"Dùng làm ảnh chính"** → `POST api/products/{id}/mockup` (multipart: ảnh + templateId + imageId gốc).
   Máy chủ kiểm: JPEG thật, đúng 1600×1600, ≤ 5 MB; lưu `/app/media/mockups/yyyy/MM/{guid}.jpg`; thêm `ProductImage` `Processing = "Mockup"`,
   `OriginalUrl` = ảnh gốc, `SortOrder = 0`; ảnh cũ lùi xuống — **ảnh gốc vẫn giữ**. Bấm "Bỏ mockup" → xóa ảnh mockup, thứ tự trở lại như cũ.
4. Ảnh gốc không nền trắng (góc ảnh không gần trắng) → cảnh báo "ảnh gốc không phải nền trắng, kết quả có thể xấu".

### 4.4 Lưu trữ trên VPS
- Thư mục `./media` trên VPS gắn vào api (`/app/media`). api phục vụ `/media/**` (tệp tĩnh, cache 30 ngày, tên tệp GUID không đoán được);
  nginx thêm `location /media/` chuyển cho api. Link công khai `https://manusops.com/media/…` để eBay tải ảnh khi đăng.
- Thư mục con: `mockups/` (ảnh đã dựng), `templates/` (ảnh thu nhỏ, PNG tải lên), `assets/` (logo / badge).
- Giới hạn tải lên: 8 MB / tệp; chỉ PNG / JPG / WebP / SVG (SVG lọc script, đổi sang PNG khi lưu).
- Sao lưu: `vps-up.sh` hiện chỉ sao lưu DB — thêm nén `media/` vào bản sao lưu hằng ngày (giữ 7 bản).

### 4.5 Chính sách ảnh eBay
eBay không khuyến khích chữ / khung trên ảnh chính. Minsu đã chấp nhận badge nhỏ. App: template mặc định là trắng trơn;
template có chữ / badge hiện nhãn nhỏ "Có chữ trên ảnh — eBay có thể nhắc"; đổi template thì dựng lại hàng loạt được.

## 5. Hàng loạt
- **Chữ**: chọn tới 50 sản phẩm → "AI viết title + mô tả" → job nền (Hangfire, 1 lệnh / 2 giây, tính vào hạn mức ngày) → hàng chờ duyệt:
  mỗi dòng có phương án 1 chọn sẵn, sửa được; "Dùng" từng dòng hoặc "Dùng tất cả đã chọn".
- **Ảnh**: chọn tới 50 sản phẩm + một template → lưới xem trước → "Áp dụng tất cả": trình duyệt dựng và tải lên lần lượt, có thanh tiến độ, lỗi dòng nào ghi dòng đó;
  đóng trang thì dừng (đã lưu cái nào giữ cái đó).

## 6. Giao diện — trang AI Studio (`/dropship/ai`, `/pod/ai`)
Bốn tab:
1. **Tiêu đề & mô tả**: bảng sản phẩm (lọc: chưa chỉnh / có đề xuất chờ duyệt / đã dùng) → khung bên phải: 3 phương án title, mô tả xem trước, nút "Dùng". Chọn nhiều → hàng loạt.
2. **Ảnh main**: chọn sản phẩm (một hoặc nhiều) + template → xem trước trước/sau → "Dùng làm ảnh chính" / "Áp dụng tất cả".
3. **Thư viện template**: lưới thẻ (ảnh thu nhỏ, tên, tag, số lần dùng, "Mặc định") · Tạo mới · Tải lên PNG từ Canva · Nhập .json · Tài sản (logo / badge) → mở trình sửa.
4. **Cài đặt AI** (Admin): chọn dịch vụ + model, trạng thái khóa, hạn mức ngày, đã dùng hôm nay.
Trang sản phẩm: thêm nút "Mở trong AI Studio". Đủ 5 trạng thái (đang tải / lỗi / trống / một phần / đủ) theo `od-craft`.

## 7. Bảo mật / lỗi
- Khóa AI chỉ ở `.env`; log che khóa (`SensitiveDataRedactor` đã có). Dữ liệu sản phẩm gửi AI được bọc "untrusted data" như hiện nay.
- Tải lên: kiểm loại tệp bằng nội dung (không tin đuôi tệp), giới hạn kích thước, tên tệp do máy chủ đặt.
- `/media` chỉ phục vụ tệp trong thư mục media, không liệt kê thư mục.
- Lỗi AI: 502 / 504 kèm lời nhắn tiếng Việt, không lưu gì; lỗi dựng ảnh: báo dòng đó, không động tới ảnh cũ.

## 8. Kiểm thử
- BE (xUnit): chọn dịch vụ / thiếu khóa / hạn mức; kiểm title (≤ 80, cấm tên nhà cung cấp, keyword khớp); lọc HTML mô tả; template CRUD + quyền sửa;
  tải ảnh sản phẩm (cắt viền, chặn ảnh ngoài team); lưu mockup (kiểm JPEG/kích thước, thứ tự ảnh, bỏ mockup); job hàng loạt.
- FE (Vitest): bốn tab đủ trạng thái; trình sửa (thêm / kéo / xóa lớp bằng logic thuần, không cần canvas thật); hàng loạt tiến độ.
- Thử thật trên production sau khi Minsu nhập khóa DeepSeek: 3 sản phẩm thật, xem ảnh mockup tải được qua `https://manusops.com/media/…`.

## 9. Thứ tự làm
- **AI1** — Chữ: cài đặt dịch vụ + `set-ai-key.sh` + title 3 phương án + mô tả + duyệt, tab 1 và 4.
- **AI2** — Ảnh: media trên VPS + bảng template + trình sửa Konva + thư viện / tải lên + dựng ảnh một sản phẩm, tab 2 và 3.
- **AI3** — Hàng loạt chữ và ảnh + sao lưu media.
Mỗi phần: nhánh `ai/ai-studio-…`, test, review, ghép `main`, deploy khi Minsu đồng ý.
