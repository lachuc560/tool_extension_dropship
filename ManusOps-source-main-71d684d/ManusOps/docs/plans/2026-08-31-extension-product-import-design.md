# Extension Import trực tiếp vào Kho sản phẩm

**Ngày:** 2026-08-31  
**Trạng thái:** Đã được duyệt trong hội thoại

## Mục tiêu

Thiết kế lại Chrome Extension để nhiều nhân sự có thể crawl sản phẩm vào kho dùng chung. POD và Dropship là hai workspace tách biệt. Mỗi lần import tạo ngay một sản phẩm nháp; dữ liệu trùng được chấp nhận và chỉ đánh dấu để lọc sau.

## Luồng đã duyệt

1. Extension đọc và cho nhân viên xem trước dữ liệu trang hiện tại.
2. Nhân viên chọn POD hoặc Dropship rồi bấm **Nhập vào kho**.
3. API lưu snapshot nguồn và tạo ngay một `Product` nháp trong đúng workspace.
4. Background job rehost ảnh lên Cloudflare và chuẩn bị đề xuất AI.
5. Nhân viên xem bản gốc/bản AI, chỉnh sửa và bấm áp dụng.
6. Khi ảnh đã xử lý và nội dung đã được duyệt, sản phẩm chuyển sang **Sẵn sàng listing**.
7. Trong Kho sản phẩm, nhân viên chọn nhiều sản phẩm và nhiều shop eBay để tạo listing nháp. Không tự publish.

## Dữ liệu crawl

### POD

- Nguồn chính: eBay, Etsy, Amazon và website khác có Product JSON-LD/Open Graph.
- URL/mã nguồn, title, description nếu có, giá tham khảo, ảnh và loại POD.
- Ảnh gốc được giữ để audit; URL sử dụng trong sản phẩm được thay bằng Cloudflare sau xử lý.
- AI tự chuẩn bị title và description nhưng không tự ghi đè.

### Dropship

- Nguồn chính: Walmart, Amazon, Zoro và AliExpress.
- Toàn bộ trường chung của POD cộng thêm brand, MPN, UPC/GTIN, model, specifications, variants, availability và item specifics.
- AI chuẩn bị title, description và item specifics bổ sung. Dữ liệu crawl có độ tin cậy cao hơn đề xuất AI và được giữ để nhân viên đối chiếu.

## Trạng thái xử lý

- `Pending`: vừa nhập, đang chờ.
- `Processing`: job đang chạy.
- `Ready`: đầu việc đã hoàn tất.
- `Failed`: lỗi có thể xem và thử lại.

Trạng thái tổng hợp:

- **Đang xử lý** khi ảnh hoặc AI còn Pending/Processing.
- **Cần xử lý lỗi** khi ảnh hoặc AI Failed.
- **Cần kiểm tra** khi ảnh và AI Ready nhưng AI chưa được áp dụng.
- **Sẵn sàng listing** khi ảnh Ready và nhân viên đã áp dụng/xác nhận nội dung.

## Quy tắc an toàn

- AI chỉ đề xuất; nhân viên bấm áp dụng/lưu.
- Tạo listing chỉ tạo bản nháp nội bộ.
- Publish eBay luôn là hành động thủ công riêng.
- Extension không giữ Cloudflare/AI secret; mọi xử lý nhạy cảm chạy ở server.
- API key xác định nhân viên và team; kho hiển thị chung trong team.

## UI Extension

- Popup khoảng 400px, typography và token đồng bộ dashboard.
- Header hiển thị trạng thái kết nối/team; cấu hình kỹ thuật nằm trong vùng thu gọn.
- Segmented control POD/Dropship và lựa chọn loại POD khi cần.
- Source badge có nhận diện riêng theo Amazon, AliExpress, Walmart, eBay, Etsy, Zoro và Website.
- Preview gồm ảnh chính, title, giá, số ảnh, số item specifics/biến thể.
- Một CTA chính **Nhập vào kho**; có trạng thái đọc trang, gửi dữ liệu, thành công/lỗi và liên kết mở sản phẩm.

## UI Kho sản phẩm

- Status badge/tổng quan xử lý rõ ràng, có bộ lọc nguồn và trạng thái.
- Product detail có so sánh bản gốc với đề xuất AI, cảnh báo và nút áp dụng.
- Panel tạo listing hiển thị công thức `sản phẩm × shop = listing nháp`, policy theo từng shop và kết quả từng cặp.
- Chỉ sản phẩm **Sẵn sàng listing** mới được đưa vào luồng chọn shop.

