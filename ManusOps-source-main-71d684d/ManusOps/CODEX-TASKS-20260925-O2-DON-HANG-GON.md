# ĐỀ BÀI CHO CODEX — O2: Đơn hàng gọn và "thông minh" (2026-09-25)

**Ai + model:** ~~Codex · GPT-6 Sol~~ → **AI · Opus 5.5 làm trực tiếp** (Minsu chốt 2026-09-25). Worktree `../Ebay-Manager-Grok-o2`, nhánh `ai/O2-don-hang-gon` (tạo từ `main`, đã `npm install` +
`dotnet restore`; dev `cd frontend && npm run dev -- --port 5191`). Một commit mỗi mục lớn (O2 bảng, OD chi tiết), không push. AI review.

Đọc trước: `AGENTS.md`; `HANDOFF-UX-TUNG-TRANG.md` (nguyên tắc "thông minh" + lời Minsu); `CODEX-TASKS-20260925-AVEN-UI.md` phần đầu (quy ước,
lệnh kiểm tra, phong cách Aven); `frontend/src/pages/OrdersPage.{tsx,css}`, `OrderDetailPage.{tsx,css}`, `frontend/src/lib/orders.ts`
(`orderSla`, `marketplaceStatus`, `fundsState`), `OrderFlowBoard.tsx` (không được làm hỏng chế độ Luồng).
**Vùng file:** `OrdersPage.*`, `OrderDetailPage.*`, `lib/orders.ts` (+ test), CSS trang khác chỉ khi sửa lỗi O2.1 cùng loại. Không đổi API/DTO,
quyền (`canViewFinance`), route, xuất CSV, bộ lọc chips, chế độ Luồng. Không thêm thư viện.

## Vì sao
Minsu xem trang Đơn hàng thật (2026-09-25): *"nhiều khoảng trống và thông tin không cần thiết, order ID hiển thị 2 lần không để làm gì, đã giao
thì ngày dự kiến hiển thị ở dưới chứ đâu cần ở 1 dòng… UI UX đang không thông minh"*. Chi tiết mục + nguyên nhân: `HANDOFF-UX-TUNG-TRANG.md`.

## O2 — Bảng Đơn hàng
1. **O2.1 Khoảng trắng (lỗi thật):** `.ui-table td.orders-internal { display: grid }` làm `td` mất tính ô bảng → dòng đổi nền (hover / chọn)
   thì phần dưới ô trắng. Đưa lưới vào `<div className="orders-internal">` bên trong `td`. Quét mọi `pages/*.css` + `components/*.css` có
   luật đặt `display: grid|flex` lên `td` và sửa cùng cách (ghi danh sách vào LOI).
2. **O2.2 Bỏ cột lặp:** xoá khỏi `COLUMN_OPTIONS` các cột `orderId` (mã đã ở ô Đơn hàng), `total` (đã ở dòng phụ Thực nhận), `tracking` (đã ở ô
   Xử lý), `shipBy` (gộp vào Tình trạng). `DEFAULT_COLUMNS = ['soldAt', 'funds', 'internal']`; đổi `COLUMNS_KEY` → `em.orders.columns.v9`
   (bộ cột cũ đã lưu về mặc định mới). Giữ các cột tiền chi tiết tùy chọn (`subtotal`, `fee`, `ads`, `discount`, `shipPaid`) và `buyer`,
   `paidAt`, `assignee`.
3. **O2.3 Một cột "Tình trạng"** thay cột Trạng thái + Hạn gửi. Hàm mới `orderStatusSummary(order, now)` trong `lib/orders.ts` →
   `{ label, tone, sub?, title }`, **một viên + một dòng phụ**:
   - Chưa gửi, còn hạn: viên = nhãn `orderSla` ("Còn 18 giờ"; `warning` khi < 24 giờ, còn lại `neutral`); phụ: "Gửi trước 26/09 09:00".
   - Quá hạn: viên `critical` "Quá hạn 3 giờ"; phụ: "Hạn 26/09 09:00".
   - Đã gửi (pipeline `Shipped`/`Completed` hoặc eBay `FULFILLED`): viên `success` "Đã gửi"; phụ **"Giao dự kiến 30/09"** từ `deliverByDate`
     (không có thì bỏ dòng phụ).
   - Hủy / hoàn tiền / khách xin hủy: viên theo nhãn hiện có (`Đã hủy`, `Đã hoàn tiền`, …), không dòng phụ; dòng vẫn mờ như cũ.
   - Chữ trạng thái sàn của `marketplaceStatus` chỉ nằm trong `title` (tooltip). Sắp xếp cột: quá hạn trước, rồi giờ còn lại tăng dần, đã gửi cuối.
4. **O2.4 Cột Xử lý theo giai đoạn:** chưa kéo → viên "Chưa kéo đơn" + người phụ trách + nút "Đã kéo đơn"; đang làm → viên bước + "Kéo 25/09 ·
   Thanh Hà" + nút "Đã gửi"; **đã gửi / hoàn tất → chỉ mã vận đơn (link)**, không lặp viên "Đã gửi hàng" (thiếu vận đơn thì chữ nhỏ "Chưa có vận
   đơn"); hủy / hoàn → ô trống.
5. **O2.5** Thực nhận giữ như O1; ghi chú "không gồm thuế eBay thu hộ" (và các ghi chú giải thích khác dưới số) chuyển vào `title` của tiêu đề cột.
6. **O2.6 Mục tiêu đo:** bộ mặc định = Ngày · Đơn hàng · Tình trạng · Tiền về · Xử lý · Thực nhận · menu, **1440 không cuộn ngang**
   (`scrollWidth <= clientWidth` của khung bảng), dòng đơn đã gửi cao ≤ 72px, 390 không tràn trang. Mã đơn xuất hiện **đúng 1 lần** mỗi dòng.
7. **Xem nhanh** dùng cùng `orderStatusSummary` cho dòng "Hạn gửi" (đổi nhãn thành "Tình trạng").

## OD — Chi tiết đơn
- **OD.1** Bỏ dòng "Mã đơn" trong khối Thông tin từ eBay (đã ở tiêu đề trang, có nút sao chép).
- **OD.2** Khi chưa có lịch sử và chưa có task: thay hai thẻ trống to bằng **một dòng gọn** trong cột trái ("Chưa có thao tác nội bộ · Chưa có
  task" + nút "Báo Fulfillment"); có dữ liệu thì giữ thẻ như cũ.
- **OD.3** Chú thích "Số tạm tính có thể thay đổi…" chỉ hiện khi có số `Estimated`; giá vốn chưa nhập → "Chưa nhập giá vốn" (không "−$0.00");
  giá vốn = 0 thật → "$0.00" không dấu trừ.

## Nghiệm thu
- Lệnh kiểm tra chuẩn xanh (như đề Aven). Test mới: đơn đã gửi hiện "Đã gửi" + "Giao dự kiến …" đúng một lần và ô Xử lý không có viên
  "Đã gửi hàng"; mã đơn xuất hiện đúng 1 lần trong dòng; đơn quá hạn hiện viên critical ở Tình trạng; cột bị bỏ không còn trong "Cột dữ liệu";
  khóa `v9`; OD.1–OD.3.
- Ảnh 1440 + 390 vào `~/Desktop/Ebay-Manager-Grok/releases/aven-shots/o2/`: bảng có đủ 4 loại dòng (chưa kéo, đang làm, đã gửi, hủy), **một ảnh
  đang rê chuột lên dòng đã gửi** (chứng minh hết khoảng trắng), Xem nhanh, chi tiết đơn khi chưa có lịch sử. Đo `scrollWidth` bảng ở 1440.
- Ghi mục `O2` vào `LOI-CAN-SUA-20260904.md` và đánh ✅ các mục trong `HANDOFF-UX-TUNG-TRANG.md`.
