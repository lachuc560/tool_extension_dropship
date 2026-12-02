# Chạy thử v1.1 — eBay Manager (Manus Hub)

> Bản chạy thử nội bộ: v1.0 + Phase 1–6 + UI v3 light-first. Phase 7 (alert) và Phase 8 (AI nâng cao) hoãn — làm sau khi có phản hồi chạy thử.

## Khởi động (máy local)

```bash
cd /Users/loveminsu/Projects/Ebay-Manager-Grok
./scripts/dev-up.sh                      # Postgres + Redis

export PATH="/opt/homebrew/opt/dotnet/bin:/opt/homebrew/opt/postgresql@16/bin:$PATH"
export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"
dotnet run --project src/EbayManager.Api          # API :5080
cd frontend && npm run dev                        # UI :5173
```

Đăng nhập bằng `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` trong `.env`. Tạo thêm user Vận hành / Kế toán trong **Account → Nhân sự** để test phân quyền.

## Những gì test được ngay (Sandbox)

| Khu vực | Test gì |
|---|---|
| Kết nối shop | OAuth Sandbox, connect/disconnect, token tự refresh |
| Crawler | Extension crawl 7 nguồn → import → convert thành product |
| Listing | Template POD, push đa shop (draft — người bấm mới publish), bulk giá/văn bản, biến thể size×màu |
| Đơn hàng | Sync 5phút/lần, tab SLA, pipeline 8 trạng thái, gán người, bulk bar, saved views, timeline audit |
| Chat | Gán, trạng thái, SLA 12h, macro có biến, ghi chú nội bộ |
| Tài chính | 4 màn: Settlement (+ đối chiếu tay), Lãi lỗ + banner độ phủ, COGS effective-dated, Số dư & Payout |
| Phân quyền | Employee bị chặn tài chính; Accountant read-only vận hành |

## Giới hạn đã biết của bản chạy thử

1. **Sandbox trả dữ liệu Finances gần như rỗng** — màn Settlement/Payout chỉ có số thật khi chạy account Production có giao dịch. Muốn bật Production: sửa `.env` (`EBAY_ENVIRONMENT=Production`, `ALLOW_EBAY_PRODUCTION=true`) — **quyết định của chủ dự án, tool không tự bật**.
2. **Chưa có cảnh báo tự động** (Phase 7): token sắp hết hạn, đơn quá hạn, sync lỗi — phải tự xem trên UI. Refresh token sống 18 tháng nên không gấp.
3. **Chưa có AI gợi ý chat / chấm điểm listing** (Phase 8).
4. Variant mới là dữ liệu nội bộ — chưa push InventoryItemGroup lên eBay.

## Deploy lên VPS (khi muốn cả team dùng chung)

Theo `docs/VPS.md`: VPS Ubuntu 2GB → cài docker → rsync code → `generate-vps-env.sh` → `vps-up.sh` (Caddy tự lo HTTPS). Domain dự kiến `manusthub.com` (chưa mua; phương án 0đ: `hub.manustic.com`).

## Báo lỗi khi chạy thử

Ghi lại: màn hình nào · thao tác gì · hiện tượng (chụp màn hình) · giờ xảy ra (để tra log API). Gom về một chỗ để phiên code sau xử lý một lượt.
