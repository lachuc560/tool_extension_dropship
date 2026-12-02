# HANDOFF — KÉO ĐƠN HÀNG + TÀI CHÍNH VỀ WEB (2026-09-04)

**Mục tiêu Minsu chốt:** hoàn thiện phần kéo đơn hàng và tài chính eBay về web trước, Extension để sau (xem `extension/HANDOFF-EXTENSION-P2-20260904.md`).  
**Trạng thái:** đã commit (`f75fe72`) và **đã deploy lên `manusops.com` ngày 2026-09-04** (gói `20260904T031516Z`, backup `backups/20260904T031548Z`, `/health` 200, không lỗi log). Không bật/tắt gì trên production. **Chưa có cửa hàng eBay nào kết nối** → mục 4 vẫn là việc Minsu cần làm.

## 1. Phát hiện trên production (đọc-only, 2026-09-04)

Kiểm tra `manusops.com` qua SSH chỉ đọc (Docker ps, log API 48h, psql):

| Mục | Kết quả |
|---|---|
| Container | api/web/caddy up 19h, postgres/redis up 5 ngày, healthy |
| Hangfire | 5 job định kỳ đăng ký đúng: `orders-sync` */5, `inbox-poll` */5, `listings-sync` */15, `finance-sync` mỗi giờ, `alert-evaluation` */5; 1000 job gần nhất đều `Succeeded`, không job lỗi |
| Dữ liệu | **0 EbayAccounts**, 0 đơn, 0 payout, 0 transaction, 0 SyncCheckpoints; 1 team, 1 user, 0 sản phẩm/listing/hội thoại |
| Env | `EBAY_ENVIRONMENT=Production`, `EBAY_SCOPES` có `sell.fulfillment`, `sell.finances`, `commerce.message`… (giá trị trong container sạch, Compose đã bỏ dấu nháy trong `.env`) |
| Log | Không có lỗi sync nào — vì không có cửa hàng để sync |

**Kết luận:** hệ thống kéo đơn/tài chính chạy đúng lịch nhưng chưa có gì để kéo vì **chưa cửa hàng eBay nào được kết nối OAuth trên production**. Việc kết nối cần Minsu đăng nhập eBay (mục 4). Code không thể "kéo" khi chưa có token.

Dev local: `.env` dev thiếu scope `sell.finances` (production có) → kết nối Sandbox ở dev sẽ không kéo được tài chính. Muốn test tài chính ở dev, thêm scope vào `.env` dev rồi kết nối lại store Sandbox.

## 2. Đã làm trong đợt này (để lần kết nối đầu tiên "thấy dữ liệu ngay")

| Thay đổi | File | Ghi chú |
|---|---|---|
| **Sync ngay sau OAuth**: callback thành công → enqueue Hangfire `AccountSyncNowJob(accountId)` kéo đơn (90 ngày) + tài chính + tin nhắn cho cửa hàng vừa kết nối, không chờ cron 5 phút / 1 giờ | `Features/EbayAccounts/EbayAccountService.cs` (inject `IBackgroundJobClient`), `AccountSyncNowService.cs` (mới) | Mỗi job try/catch riêng, lỗi ghi vào `SyncCheckpoints` qua `SyncHealthTracker`; retry 1 lần |
| **`POST /api/ebay-accounts/{id}/sync`** — "Đồng bộ ngay" một cửa hàng: đơn + tài chính inline, trả `{orders, newOrders, payouts, transactions, matched, errors{job:msg}}`; 409 khi cửa hàng chưa Active; Kế toán bị chặn (`EnsureCanOperate`); ghi audit `ebay.sync-now` | `EbayAccountsController.cs`, `EbayAccountService.SyncNowAsync` | Lượt đầu của cửa hàng nhiều đơn có thể mất vài phút (backfill 90 ngày, 100 đơn/trang) — job nền sau OAuth đã lo phần này |
| **Sức khỏe sync theo job** trong `GET /api/ebay-accounts`: `syncHealth[] {job, cursorTime, lastSucceededAt, lastFailedAt, consecutiveFailures, lastError}` từ `SyncCheckpoints` (1 query gộp) | `EbayAccountDtos.cs`, `EbayAccountService.ListAsync` | Trước đây chỉ có `lastError` chung của store, không biết job nào lỗi |
| `OrderService.SyncAccountAsync` trả `OrderSyncResult {Fetched, Created}` thay `void` | `Features/Orders/OrderService.cs` | Không đổi logic kéo đơn |
| DI: `AccountSyncNowService`, `AccountSyncNowJob` | `Program.cs` | |
| **UI Cửa hàng**: cột "Đồng bộ gần nhất" thêm pill từng job (Đơn hàng / Tin nhắn / Tài chính / Listing — xanh khi thành công, đỏ `×N` khi chuỗi lỗi, tooltip có giờ và thông báo lỗi) + nút **Đồng bộ ngay** cho người vận hành/quản trị khi cửa hàng Active; toast sau OAuth nói rõ đang kéo dữ liệu 90 ngày về nền; toast kết quả sync ghi số đơn/payout/giao dịch và job lỗi | `frontend/src/pages/EbayAccountsPage.tsx`, `types.ts`, `index.css` | |
| Test | `tests/EbayManager.Api.Tests/AccountSyncNowTests.cs` (2 test): sync-now kéo 2 đơn + 1 payout + 1 transaction, phí sàn chuyển `Settled`, lần 2 `newOrders=0`, `syncHealth` có `orders` và `finance-sync` không lỗi; 409 khi `NeedsReconnect` | Toàn bộ backend **139/139** |
| Dọn dẹp | `qa-artifacts/scripts/cleanup-ui-qa.sql` xóa cả `SyncCheckpoints` của cửa hàng seed (không có FK cascade; DB dev đã dọn 4 dòng mồ côi) | |

Kiểm tra: `dotnet test` 139/139 · frontend lint 0 cảnh báo, tsc đạt, build đạt · QA trình duyệt trang Cửa hàng với seed (ảnh `qa-artifacts/screenshots/orders-finance/`): nút hiện đúng cho 2 cửa hàng Active, bấm Đồng bộ ngay với token giả → HTTP 200, lỗi theo job, pill đỏ ×1 kèm tooltip, không console error.

## 3. Chưa làm / ngoài phạm vi đợt này

- Chưa kiểm chứng với **dữ liệu eBay thật** (không có store nào kết nối ở cả production và dev). Mọi khẳng định về "kéo được" chỉ dựa trên test với client giả.
- Đã deploy 2026-09-04 (xem trạng thái đầu file). Không có migration mới.
- Return/dispute, tracking đẩy lên eBay, import listing có sẵn, cảnh báo tiền giữ: vẫn thuộc "chủ đích chưa đưa vào" của release notes.
- Backfill sâu hơn 90 ngày: xóa `SyncCheckpoints` của store rồi chỉnh hằng số `AddDays(-90)` trong `OrderService`/`FinanceSyncService` (eBay Fulfillment trả tối đa ~2 năm; Finances API giới hạn theo khoảng ngày).

## 4. Việc Minsu cần làm để dữ liệu thật về web (sau khi deploy đợt này)

1. Đăng nhập `https://manusops.com` (SystemAdmin), vào **Cài đặt → Cửa hàng**, chọn team, bấm **Kết nối eBay** → đăng nhập tài khoản seller **Production** trên eBay và chấp thuận quyền (danh sách quyền gồm Fulfillment, Finances, Messages…).
2. Sau khi quay lại web: toast "Đã kết nối cửa hàng … Đang kéo đơn hàng, tài chính và tin nhắn 90 ngày gần nhất về nền". Chờ 1–5 phút tùy số đơn; bấm **Tải lại** trang Cửa hàng.
3. Kiểm tra cột **Đồng bộ gần nhất**: 3 pill Đơn hàng / Tin nhắn / Tài chính phải xanh. Pill đỏ → di chuột xem lỗi; phổ biến nhất là store thiếu quyền Finances (kết nối lại và chấp thuận đủ quyền) hoặc token hết hạn (Kết nối lại OAuth).
4. Mở **Đơn hàng**: có đơn 90 ngày, tab Quá hạn/Đến hạn tính theo `shipByDate`; **Tài chính → Settlement/Payout**: có payout và giao dịch, đơn nào khớp sẽ có "Phí sàn (đã quyết toán)". Sandbox không có dữ liệu Finances — chỉ Production mới có.
5. Muốn kéo lại ngay: nút **Đồng bộ ngay** trên dòng cửa hàng (đơn + tài chính, vài giây khi đã có checkpoint).
6. Nếu có gì sai lệch (thiếu đơn, số tiền khác Seller Hub), ghi lại mã đơn eBay + ảnh Seller Hub để phiên sau đối chiếu với `raw` từ API.

## 5. Gợi ý commit (working tree hiện chứa 3 đợt chưa commit)

1. UI/UX đợt 1+2 — theo `releases/AI-UIUX-HANDOFF-20260903/qa-artifacts/ui-ux-fixes-all-20260903.patch` (43 file frontend).
2. Extension 0.9.0 — `extension/src/extract.ts`, `extract.test.ts`, `dist/*`, `HANDOFF-EXTENSION-P2-20260904.md`.
3. Orders/Finance sync-now — các file mục 2 ở trên + `AccountSyncNowTests.cs` + file này.

Không có secret trong tài liệu này.
