# Phạm vi bản phát hành máy chủ

## Đã sẵn sàng

- Quản lý team, thành viên, vai trò và phạm vi cửa hàng.
- Kết nối eBay OAuth; theo dõi token, trạng thái đồng bộ và sức khỏe tài khoản.
- Quản lý nguồn sản phẩm, sản phẩm, template, listing và thao tác hàng loạt.
- Extension Chrome Manifest V3 nhập trực tiếp vào kho dùng chung theo hai luồng POD và
  Dropship. POD hỗ trợ eBay, Etsy, Amazon và website; Dropship hỗ trợ Walmart, Amazon,
  Zoro, AliExpress, Staples và eBay.
- Giữ URL nguồn, mã sản phẩm nguồn, người nhập và thời điểm nhập để truy vết sau crawl.
- Ảnh crawl được đưa vào hàng đợi Cloudflare; AI tạo đề xuất tiêu đề, mô tả và item
  specifics. Nhân viên phải duyệt rồi mới áp dụng đề xuất.
- Chỉ cho chọn một hoặc nhiều shop sau khi ảnh và nội dung đã xử lý xong. Hệ thống tạo
  listing nháp để nhân viên kiểm tra, không tự publish lên eBay.
- Đồng bộ đơn hàng, quy trình xử lý, tracking, tin nhắn và công việc được giao.
- Settlement, payout, giá vốn và báo cáo lãi/lỗ theo dữ liệu hiện có.
- Tìm kiếm toàn cục phía máy chủ theo cửa hàng, đơn, khách, SKU và tracking.
- Nhật ký hệ thống có bộ lọc, phân trang và giới hạn đúng theo team.
- Sáu tín hiệu cảnh báo vận hành; hiển thị trên website, trạng thái đọc riêng từng người.
- Giao diện responsive, chế độ sáng/tối, nội dung tiếng Việt và bảng dữ liệu mật độ cao.
- Docker Compose Production gồm Caddy HTTPS, web, API, PostgreSQL và Redis.
- Tự migration khi API khởi động, tự backup trước khi cập nhật và script đóng gói sạch.
- Script đóng gói Extension và máy chủ tách riêng, không chứa `.env`, API key, khóa mã
  hóa, thư mục build cũ hoặc dependency phát triển.

## Chủ đích chưa đưa vào bản này

Những mục dưới đây không được làm giả bằng dữ liệu mẫu vì còn phụ thuộc API eBay,
dịch vụ ngoài hoặc quyết định nghiệp vụ:

- Return/dispute Post-Order và hoàn tiền tự động trong báo cáo lãi/lỗ.
- Nhập toàn bộ listing đang có sẵn trên eBay vào catalog nội bộ.
- Publish nhóm biến thể InventoryItemGroup nâng cao.
- Theo dõi trạng thái giao thành công từ API hãng vận chuyển bên thứ ba.
- Cảnh báo tăng đột biến tiền bị giữ (cần lịch sử số dư theo thời gian).
- Ma trận quyền tùy chỉnh ngoài bốn vai trò hiện tại.
- Email, Telegram và browser Push. Quyết định hiện tại là chỉ dùng thông báo website.

Các URL cũ như kho hàng, nhóm sản phẩm, lịch, analytics riêng và một số trang cấu hình
được chuyển về màn hình đang hoạt động tương ứng. Vì vậy người dùng không gặp trang
“sắp ra mắt” trong bản phát hành máy chủ này.

## 2026-09-03 — Review fixes (AI)

Đã deploy lên `manusops.com` ngày 2026-09-03 (gói `20260903T072814Z`, mã nguồn commit `f36dd3c`): migration `AddUserSecurityStamp` đã áp, Caddy đã nạp security headers.

- Bảo mật/phân quyền: JWT mang `SecurityStamp` (đổi mật khẩu, đổi role/team, vô hiệu hoá đều đăng xuất mọi phiên cũ — **sau khi deploy mọi người đăng nhập lại một lần**); thêm `POST /api/auth/change-password` và `POST /api/users/{id}/reset-password`; Nhân viên không còn nhận lợi nhuận/COGS/doanh thu nhân sự từ Dashboard; Kế toán không tạo API key/import/template; sửa endpoint gán store cho nhân viên (trước đây luôn 500).
- Vận hành: rate limit theo đúng IP client sau Caddy/nginx; job đồng bộ đơn/tin nhắn/listing chạy theo scope riêng và có khoá chống chồng; inbox không quét lại toàn bộ mỗi 5 phút; PageSize đơn 100.
- eBay: parse tiền/ngày invariant; lỗi token tạm thời retry được; taxonomy theo marketplace; OAuth state gắn trình duyệt; reconnect bằng seller khác bị chặn; redactor che giá trị token.
- Ảnh/Extension: ảnh rehost lỗi một phần không còn thành "sẵn sàng"; publish chặn ảnh chưa rehost; extension nhận diện CAD/AUD, không đoán giá từ trang, lọc ảnh/select rác.
- Tài chính: thuế eBay thu hộ không tính vào thực nhận; cảnh báo khi trộn nhiều tiền tệ; re-match settlement tính lại đơn cũ.
- Giao diện: xác nhận trước khi Đăng eBay; 401 đăng xuất ngay; không hiện 0/$0.00 khi lỗi tải; nhãn Orders tiếng Việt; đổi mật khẩu trong Cài đặt.
- Migration mới: `AddUserSecurityStamp`.
- Quyết định chủ dự án (2026-09-03): (1) store Production đăng được listing khi máy chủ bật `ALLOW_EBAY_PRODUCTION=true`, không đăng chéo môi trường, hộp xác nhận ghi rõ PRODUCTION; (2) marketplace theo từng store (bỏ hard-code `EBAY_US`) để đợt sau; (3) Kế toán được tạo/sửa công việc nội bộ là chủ ý.

## 2026-09-04 — Kéo đơn hàng + tài chính: đồng bộ ngay và sức khỏe sync (đã deploy manusops.com)

- Kết nối OAuth xong → tự kéo ngay đơn hàng (90 ngày), tài chính và tin nhắn của cửa hàng vừa kết nối (job nền Hangfire), không chờ cron 5 phút / 1 giờ.
- `POST /api/ebay-accounts/{id}/sync`: "Đồng bộ ngay" một cửa hàng (đơn + tài chính), trả số thật; 409 khi cửa hàng chưa hoạt động; Kế toán bị chặn; ghi audit.
- `GET /api/ebay-accounts` trả `syncHealth[]` theo từng job (đơn hàng / tin nhắn / tài chính / listing) từ `SyncCheckpoints`.
- Trang Cửa hàng: pill trạng thái từng job (xanh/đỏ ×N, tooltip lỗi), nút Đồng bộ ngay, toast sau OAuth nói rõ đang kéo dữ liệu nền.
- Kiểm chứng production 2026-09-04 (đọc-only): job định kỳ chạy đúng nhưng chưa có cửa hàng eBay nào được kết nối → chưa có đơn/payout; xem `HANDOFF-ORDERS-FINANCE-20260904.md`.
- UI/UX đợt 1+2 (commit `ac026f6`) và Extension 0.9.0 (commit `ac61ede`, extractor, chưa phát hành gói) đi cùng đợt này: xem `releases/AI-UIUX-HANDOFF-20260903/` (ngoài repo) và `extension/HANDOFF-EXTENSION-P2-20260904.md`.
- Deploy 2026-09-04: gói `20260904T031516Z` (commit `f75fe72`) lên `manusops.com`; backup trước cập nhật `backups/20260904T031548Z`; `/health` 200, `/api/config` Production, bundle mới được phục vụ, log API không lỗi. Không có migration mới. Rollback: `/root/releases/pre-20260904-src.tar.gz` (chỉ root) hoặc gói `20260903T072814Z`.
