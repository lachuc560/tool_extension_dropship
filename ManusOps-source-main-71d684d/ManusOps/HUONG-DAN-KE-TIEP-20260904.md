# HƯỚNG DẪN KẾ TIẾP — DEPLOY VÀ TEST KÉO DỮ LIỆU EBAY (2026-09-04)

Dán cho phiên AI mới: *"Đọc `HUONG-DAN-KE-TIEP-20260904.md` rồi làm theo."*

## 0. Cập nhật 2026-09-04 (phiên AI sau khi viết file này)

- **Mục 2 đã xong:** baseline đạt (backend 139/139, frontend lint/13 test/build, extension 9 test/build); 3 commit `ac026f6` (UI/UX), `ac61ede` (Extension), `f75fe72` (Orders/Finance). `releases/` và `extension/dist/` nằm trong `.gitignore` nên không vào commit. Còn để Minsu quyết: `HANDOFF-AI-REVIEW.md`, `HANDOFF-UI-UX-AI-REVIEW.md`, `scripts/package-AI-review.sh`.
- **Mục 3 đã xong:** gói `20260904T031516Z` → `manusops.com`; backup DB `backups/20260904T031548Z`; `/health` 200, `/api/config` Production, `POST /api/ebay-accounts/{id}/sync` trả 401 khi chưa đăng nhập (endpoint có), bundle frontend mới được phục vụ, log API/web không lỗi. Rollback: `/root/releases/pre-20260904-src.tar.gz`; log deploy `/root/releases/deploy-20260904.log`.
- **Mục 4 trở đi chưa làm** — cần Minsu đăng nhập eBay seller Production. Bắt đầu từ mục 4.

## 1. Trạng thái lúc viết file (working tree `~/Desktop/Ebay-Manager-Grok`, nhánh `main`, chưa commit)

Ba đợt việc nằm chung, đều đã qua lint/test/build:

| Đợt | Tài liệu | Kiểm tra |
|---|---|---|
| UI/UX đợt 1+2 (43 file frontend) | `releases/AI-UIUX-HANDOFF-20260903/UI-UX-P1-REPORT-20260903.md` | frontend lint/13 test/build đạt |
| Extension 0.9.0 (tạm dừng) | `extension/HANDOFF-EXTENSION-P2-20260904.md` | 9/9 test, tsc, build |
| Kéo đơn + tài chính: sync ngay sau OAuth, nút Đồng bộ ngay, sức khỏe sync | `HANDOFF-ORDERS-FINANCE-20260904.md` | backend 139/139 test |

Production `manusops.com` đang chạy bản 2026-09-03, **chưa có cửa hàng eBay nào kết nối** → chưa có đơn/payout.

## 2. Commit (3 commit, đúng thứ tự)

```bash
cd ~/Desktop/Ebay-Manager-Grok && git status --short
```

1. **UI/UX**: `frontend/`, `extension/popup.css`, `releases/AI-UIUX-HANDOFF-20260903/`, `docs/RELEASE-NOTES.md`.
2. **Extension**: `extension/src/`, `extension/dist/`, `extension/HANDOFF-EXTENSION-P2-20260904.md`.
3. **Orders/Finance**: `src/EbayManager.Api/Features/EbayAccounts/`, `src/EbayManager.Api/Features/Orders/OrderService.cs`, `src/EbayManager.Api/Program.cs`, `tests/EbayManager.Api.Tests/AccountSyncNowTests.cs`, `HANDOFF-ORDERS-FINANCE-20260904.md`, file này.

`HANDOFF-AI-REVIEW.md`, `HANDOFF-UI-UX-AI-REVIEW.md`, `scripts/package-AI-review.sh` là thay đổi cũ có sẵn — Minsu quyết định gộp hay bỏ.

Trước commit chạy lại baseline một lần:

```bash
dotnet test EbayManager.slnx --no-restore && (cd frontend && npm run lint && npm test -- --run && npm run build) && (cd extension && npm test -- --run && npm run build)
```

## 3. Deploy lên manusops.com

Theo `docs/DEPLOY-SERVER.md` (script tự backup DB trước khi cập nhật; đợt này **không có migration mới**):

```bash
./scripts/package-server-release.sh        # tạo gói, đã loại ._* của macOS
# rsync gói lên VPS rồi chạy vps-up.sh theo docs/DEPLOY-SERVER.md
```

Sau deploy: mở `https://manusops.com/health` → 200; đăng nhập lại (JWT đổi stamp từ đợt trước có thể đã xong, nếu bị 401 thì đăng nhập lại là đúng).

## 4. Kết nối cửa hàng thật và test kéo dữ liệu

1. **Cài đặt → Cửa hàng** → chọn team → **Kết nối eBay** → đăng nhập seller **Production**, chấp thuận đủ quyền.
2. Quay lại web thấy toast "Đang kéo đơn hàng, tài chính và tin nhắn 90 ngày…". Chờ 1–5 phút, bấm Tải lại.
3. Cột **Đồng bộ gần nhất**: 3 pill *Đơn hàng / Tin nhắn / Tài chính* phải xanh. Pill đỏ `×N` → di chuột đọc lỗi.
4. Đối chiếu nhanh với Seller Hub: số đơn 90 ngày, 3 đơn ngẫu nhiên (tiền, trạng thái, tracking), payout gần nhất, số dư. Ghi lệch vào mục 5.
5. Bấm **Đồng bộ ngay** một lần để kiểm nút hoạt động (vài giây).
6. Đi qua các màn có dữ liệu thật: Đơn hàng (tab Quá hạn/Đến hạn, lọc, xem nhanh, chi tiết), Tài chính (Settlement, Lãi lỗ, Payout, Số dư), Tin nhắn, Dashboard. Chụp màn hình chỗ nào sai/xấu.

Sandbox không có dữ liệu Finances; chỉ Production mới kiểm được tài chính.

## 5. Ghi lỗi để phiên sau xử lý một lượt

Mỗi lỗi ghi: màn hình · thao tác · hiện tượng (ảnh) · giờ (để tra log API) · mã đơn eBay nếu liên quan số liệu. Không dán token/API key.

Tra log nhanh trên VPS (chỉ đọc):

```bash
ssh root@207.148.118.241 'cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml logs --since 2h api | grep -i "warn\|fail\|error" | grep -v ExpirationManager | tail -40'
```

## 6. Sau khi có dữ liệu thật

- Sửa lỗi UI/UX/hệ thống theo danh sách mục 5 (ưu tiên số liệu sai > luồng vỡ > hiển thị).
- Rồi mới quay lại Extension theo `extension/HANDOFF-EXTENSION-P2-20260904.md`, làm từng nguồn.

Ràng buộc giữ nguyên: không tự Publish/List, không đổi cờ Production, không ghi secret vào tài liệu.
