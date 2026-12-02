# Kế hoạch triển khai Extension Import trực tiếp

**Mục tiêu:** Crawl từ Extension vào thẳng kho POD/Dropship, xử lý Cloudflare và AI ở background, nhân viên duyệt AI rồi tạo listing nháp đa shop.

## 1. Backend và migration

- Bổ sung trạng thái xử lý ảnh/AI, nội dung AI đề xuất, cảnh báo và thời điểm áp dụng trên `Product`.
- Bổ sung fingerprint và item specifics trên snapshot nguồn.
- Bỏ unique constraint chặn import trùng.
- Mở rộng DTO import/response và Product DTO.

## 2. Import trực tiếp

- Viết test thất bại trước cho: tạo Product ngay, hai import giống nhau vẫn tạo hai bản ghi, giữ người import/team/channel/aspects.
- Refactor `SourceProductService.ImportAsync` thành transaction tạo SourceProduct + Product.
- Enqueue background enrichment job sau commit.

## 3. Cloudflare và AI background job

- Tách image processing core để job và endpoint thủ công dùng chung.
- Job rehost ảnh, tạo đề xuất title/description/aspects và lưu trạng thái/cảnh báo.
- Thêm retry endpoint và apply-AI endpoint; apply là hành động có audit.

## 4. Listing guard

- Viết test và chặn tạo listing khi ảnh chưa Ready hoặc nội dung AI chưa được duyệt.
- Giữ bulk create idempotent theo product/shop và không auto-publish.

## 5. Extension

- Mở rộng extractor với item specifics/specification/brand/model/availability/variants.
- Viết test DOM fixture cho các helper trích xuất có thể kiểm thử độc lập.
- Thiết kế lại popup bằng HTML/CSS/TypeScript MV3, không CDN/inline script.
- Preview trang hiện tại, source badge, progress states, settings thu gọn, link mở sản phẩm.

## 6. Frontend kho sản phẩm

- Hiển thị status tổng hợp, source/import metadata và action retry.
- Product detail: original vs AI proposal, apply/chỉnh sửa.
- Cập nhật bulk listing panel bằng tiếng Việt, count matrix và readiness guard.

## 7. Xác minh và đóng gói

- Chạy backend tests, frontend lint/test/build và extension typecheck/build.
- Kiểm tra popup ở các trạng thái 400px, keyboard focus và reduced motion.
- Tạo gói Extension load-unpacked/release và ghi chú migration/deploy.
