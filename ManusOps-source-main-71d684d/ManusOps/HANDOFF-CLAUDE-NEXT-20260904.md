# HANDOFF — eBay Manager / ManusOps, phiên 2026-09-04 → 05 (AI)

> **Đợt giao diện mới (2026-09-05 tối):** Minsu chốt làm lại toàn bộ UI theo kiểu Shopify — handoff riêng `HANDOFF-UI-SHOPIFY-20260905.md`, chia P0–P8, ghi rõ model từng phần. Bắt đầu bằng P0 (Fable).
>
> **Cập nhật 2026-09-05:** quy trình Codex code / AI review đang chạy tốt. **T1–T5 đã ghép** vào `main`, mỗi task một commit,
> đều có test và đã soát mắt phần giao diện. **T5 (trang Phân tích) đã ghép** (commit T5) — AI sửa thêm 5 điểm khi review, ghi ở
> `LOI-CAN-SUA-20260904.md` mục T5. **Máy chủ đã lên `377fa9b` (02:08Z, có đủ L14–L17 + T1–T6) và đang lên tiếp bản L18** (sửa hộp thư 23505); GitHub đã push.
>
> **T5 đã duyệt thế nào (để review đúng):** bỏ bảng SyncRun/migration; thẻ thứ tư = "Thực nhận" (`FinanceMath.NetReceived`);
> phân bổ đơn nhiều sản phẩm theo Price×Quantity, tổng 0 thì chia đều; phí cửa hàng cộng vào lợi nhuận theo ngày giao dịch;
> (1) điều kiện loại đơn hủy/hoàn tách thành hàm dùng chung với Lãi lỗ + test Analytics tổng quan = dòng Tất cả Lãi lỗ cùng kỳ;
> (2) ZIP `55330-6241` cắt 5 số trước khi lấy 3 số đầu, ZIP lạ → "Không xác định"; (3) `days` chỉ 7/30/90, khác → 30, `shopId`
> ngoài quyền → 403. Endpoint: `/api/analytics/overview|top-products|regions`; trang `/analytics`, 3 tab (Tổng quan · Sản phẩm
> hàng đầu · Khu vực); dùng lại `TrendCharts` (RevenueProfitChart, OrdersBarChart), `.stats-row`, `TableShell`; không thư viện mới.
> Khi review T5: dựng bản xem thử 3 tab (mẫu `frontend/qa-pages.html` + `src/qa-pages.tsx`, xóa sau khi chụp), rồi commit, ghi
> `LOI-CAN-SUA-20260904.md`, đánh dấu ✅ trong `CODEX-TASKS-20260904.md`.
>
> **T6 đợt 1 đã ghép** (extension 0.9.0: cảnh báo tiền tệ, fixture Amazon, lọc thêm ảnh video/spec rác — mục T6 trong `LOI-CAN-SUA-20260904.md`). **T6b eBay đã ghép** (Codex + AI sửa thêm biến thể `.x-sku` và Item specifics dạng `dl` theo DOM thật — mục T6b trong LOI). **T6c–T6h đã xong** (AI, mỗi nguồn một commit, 25/25 test; lỗi thật ở Zoro, Etsy, Shopify — LOI mục T6c–T6h). **T6 đóng.** Việc còn lại của extension: Minsu Load unpacked kiểm popup thật, chạy `scripts/package-extension-release.sh` khi muốn gửi nhân viên. **L17 + L19 + L20 đã làm** (L19: gợi ý danh mục lá + chặn danh mục cha; L20: trang Đơn hàng theo mockup Genspark — quy trình ở `docs/GENSPARK-MOCKUP-BRIEF.md`, trang kế tiếp Chi tiết đơn) (duyệt + đăng listing hàng loạt, mẫu listing Dropship, payload eBay thêm brand/mpn/upc/ean — LOI mục L17, yêu cầu eBay ở `docs/EBAY-LISTING-CHECKLIST.md`). Kế tiếp: Minsu deploy rồi crawl 1 sản phẩm → áp mẫu → tạo nháp → Kiểm tra → đăng thử 1 listing giá cao trên Beach Auto Shop và kết thúc ngay; lỗi eBay trả mã nào ghi vào LOI. T7 Trả hàng chờ Minsu chốt. Extension chưa đóng gói gửi nhân viên. Nhắc Minsu deploy và push GitHub (28+ commit chưa push).
> Lưu ý khi deploy T5: Lãi lỗ và độ phủ COGS từ nay loại thêm đơn `FULLY_REFUNDED` — số production có thể giảm, không phải lỗi.

- Ngày giờ: 2026-09-04 17:00 (Asia/Ho_Chi_Minh)
- AI thực hiện: AI Fable 5.1 (phiên dài cả ngày; tài khoản AI của Minsu đang chạm giới hạn → **phiên sau: Codex code theo `CODEX-TASKS-20260904.md`, AI chỉ review và ghép vào dự án**)
- Đường dẫn: `~/Desktop/Ebay-Manager-Grok`, nhánh `main`, HEAD `ede79e0` (22 commit chưa push lên `origin/main` = `github.com/gstarsabo56/Ebay-Manager-Grok`, remote private)
- Máy chủ: `https://manusops.com` (VPS `207.148.118.241`, `/opt/ebay-manager`), đang chạy gói `20260904T092225Z` = commit `e4c14dd` — **thiếu 5 commit cuối (L14 → L16)**
- Mục tiêu hôm nay: kết nối cửa hàng eBay Production đầu tiên, đưa dữ liệu thật về, sửa lỗi phát hiện với dữ liệu thật, làm giao diện theo góp ý của Minsu (tham chiếu eBay + app đối thủ DoctorX)

## Đã hoàn thành (theo thứ tự trong ngày)
- Deploy sáng: UI/UX đợt 1+2, Extension 0.9.0 extractor, kéo đơn + tài chính (sync ngay sau OAuth, Đồng bộ ngay, sức khỏe sync).
- **Cửa hàng thật đầu tiên đã kết nối: Beach Auto Shop** (25 đơn, 30 settlement, 2 payout, 132+ thư eBay, hội thoại khách).
- Lỗi sửa với dữ liệu thật (chi tiết từng mục ở `LOI-CAN-SUA-20260904.md`, L1–L16 + S1–S3):
  - L1–L4: nút Kết nối eBay im lặng (AppSelect required ẩn), chữ OAuth sai, bố cục thẻ kết nối, tự chọn team duy nhất.
  - L5–L6: callback OAuth hỏng không rõ lý do → log rõ; **cho phép mở link OAuth ở hồ sơ Chrome khác** (Minsu luôn làm vậy), có audit.
  - **S1 số liệu sai**: "Thực nhận" trừ phí hai lần (eBay `amount` đã net) → sửa; hoàn tiền tách 3 dòng.
  - **S2 số liệu sai**: hộp thư ánh xạ sai sơ đồ eBay Message API (senderUsername, conversationId thiếu ở endpoint chi tiết) → gộp mọi khách vào một hội thoại, thư eBay nhân đôi mỗi 5 phút, mọi tin thành Inbound → sửa theo OpenAPI thật; script `reset-inbox-after-mapping-fix.sql`.
  - L7–L13: bố cục Đơn hàng / Chi tiết đơn / Tin nhắn theo eBay, rồi bảng đơn gọn kiểu DoctorX; ảnh sản phẩm qua Browse API chịu được listing nhiều biến thể + tự lấp sau mỗi lượt sync; **Đồng bộ ngay kéo lại 90 ngày**; token Inter/slate/bóng mềm; cập nhật lạc quan; thẻ số liệu kiểu DoctorX toàn app.
  - **L14**: khoản eBay không gắn mã đơn (phí thuê shop…) tự xếp "Chi phí cửa hàng", bỏ đối chiếu tay; SALE/REFUND thiếu mã đơn vẫn cần người xem.
  - **L15**: sàn là nguồn sự thật — eBay FULFILLED/CANCELED thì quy trình nội bộ tự tiến (audit actor = hệ thống).
  - **L16**: chữ theo cách đội làm (Chưa kéo đơn → Đã kéo đơn → Đang sản xuất → Đã gửi hàng); nút "Đã kéo đơn" kèm ghi chú, ghi ngày/người kéo (migration `AddOrderPullTracking`); dọn phần nhìn (bulk bar, dải ghi chú, cột ngày).
- **Deploy một lệnh**: `./scripts/deploy.sh --sync` (đóng gói → đẩy → sao lưu → cập nhật → kiểm tra → kích kéo lại 90 ngày).
- Tham chiếu giao diện: 8 trang DoctorX Minsu lưu ở `releases/doctorx-ref/` (ngoài Git). Token thật rút từ CSS của họ đã áp vào `frontend/src/tokens.css`.

## Kiểm tra đã chạy (lần cuối, HEAD ede79e0)
- `dotnet test EbayManager.slnx` → **146/146**; frontend `npm run lint` 0 cảnh báo, `tsc -b`, `npm test` 13/13, `npm run build`; extension 9/9.
- Mọi đợt giao diện đều soát bằng mắt trên bản dựng tạm (`frontend/qa-pages.html` + `src/qa-pages.tsx`, API giả lập, đã xóa) ở 1440–1600px.

## Quyết định và lý do
- Giữ màu chủ đạo xanh dương của Manus Hub, chỉ mượn cách dùng màu trạng thái/độ dày của DoctorX.
- Không lưu địa chỉ đầy đủ người mua (chỉ tên + ZIP) — giữ quyết định bảo mật cũ.
- Link OAuth mở ở hồ sơ khác là lựa chọn có chủ đích, mặc định vẫn chặt, có audit `ebay.connect-link.cross-browser`.
- Quy trình nội bộ chỉ tự tiến theo sàn, không bao giờ hạ cấp.

## Chưa làm / rủi ro
- **Máy chủ chưa có L14–L16** (chi phí cửa hàng tự xếp, Đã gửi tự theo eBay, nút Đã kéo đơn). Chạy `./scripts/deploy.sh --sync`.
- **Ảnh sản phẩm** chưa xác nhận về được sau `--sync` (0/25 lúc 09:25Z). Nếu vẫn trống: log API giờ ghi rõ eBay trả gì cho từng listing.
- 22 commit **chưa push GitHub**. 3 file dirty cũ chờ Minsu quyết: `HANDOFF-AI-REVIEW.md`, `HANDOFF-UI-UX-AI-REVIEW.md`, `scripts/package-AI-review.sh`.
- Extension 0.9.0 tạm dừng (`extension/HANDOFF-EXTENSION-P2-20260904.md`).
- Các phần chưa hoàn thiện được ghi thành đề bài cho Codex ở **`CODEX-TASKS-20260904.md`** (ưu tiên từ trên xuống).

## Bước kế tiếp duy nhất
Minsu chạy `./scripts/deploy.sh --sync`, kiểm ảnh + cột Xử lý trên production; rồi giao `CODEX-TASKS-20260904.md` cho Codex làm **từng task một**, mỗi task một nhánh/patch; AI review theo tiêu chí nghiệm thu trong file, ghép và deploy.

## Lưu ý an toàn
- Không chứa secret, token, dữ liệu buyer/employee/KYC. Không tự Publish/List, không đổi cờ Production.
