# Đưa eBay Manager lên máy chủ thật

Tài liệu này dành cho bản đóng gói chính thức. Ứng dụng chạy ở môi trường web
`Production`, nhưng kết nối eBay vẫn mặc định là `Sandbox` để tránh tác động dữ liệu thật
ngoài ý muốn.

## 1. Chuẩn bị

- VPS Ubuntu 22.04/24.04, tối thiểu 2 CPU, 4 GB RAM và 30 GB SSD.
- Một tên miền đã trỏ bản ghi A/AAAA về VPS. HTTPS là bắt buộc.
- Mở cổng 22, 80 và 443; không mở PostgreSQL hoặc Redis ra Internet.
- Giữ riêng mọi mật khẩu, eBay Client Secret, API key và file `.env`.

## 2. Cài mới

Giải nén gói vào `/opt/ebay-manager`, sau đó trên VPS:

```bash
cd /opt/ebay-manager
chmod +x scripts/*.sh
sudo ./scripts/vps-install-docker.sh
./scripts/generate-vps-env.sh https://ebay.tenmiencuaban.com admin@tenmiencuaban.com
```

Mở `.env` ngay trên VPS và lưu lại `SEED_ADMIN_PASSWORD` vào trình quản lý mật khẩu.
Không gửi file này qua chat hoặc email.

Nếu dùng eBay Sandbox, điền ba giá trị sau:

```text
EBAY_CLIENT_ID=...
EBAY_CLIENT_SECRET=...
EBAY_RU_NAME=...
```

Accepted URL của RuName phải là:

```text
https://ebay.tenmiencuaban.com/api/integrations/ebay/oauth/callback
```

Khởi động hệ thống:

```bash
./scripts/vps-up.sh
```

Lần đầu có thể mất 5–15 phút. Script chỉ báo thành công khi API đã qua kiểm tra sức khỏe.
Mở `https://ebay.tenmiencuaban.com`, đăng nhập và xác nhận các trang Tổng quan, Cửa hàng,
Đơn hàng, Listing, Tin nhắn, Tài chính và Cảnh báo.

## 3. Cài Extension cho nhân viên

Extension được phát hành thành một gói riêng trong thư mục `releases/`. Giải nén file
`manusops-importer-extension-<phiên-bản>.zip`, mở `chrome://extensions`, bật Developer
mode và chọn **Load unpacked** vào thư mục vừa giải nén.

Mỗi nhân viên tạo API key riêng tại trang **Cài đặt → Extension**, sau đó nhập URL máy
chủ HTTPS và API key vào popup. Không dùng chung key giữa nhiều người; khi nhân viên nghỉ
việc phải thu hồi key của người đó. Không đặt API key trong file zip hoặc gửi qua chat.

Extension chỉ chọn kho **POD** hoặc **Dropship** lúc crawl. Chọn shop diễn ra trên website
sau khi Cloudflare và AI đã xử lý xong, nhân viên đã duyệt đề xuất và sản phẩm ở trạng thái
**Sẵn sàng listing**.

## 4. Cập nhật phiên bản

**Cách nhanh (từ 2026-09-04): một lệnh trên máy Mac, trong thư mục repo**

```bash
./scripts/deploy.sh --sync
```

Lệnh này tự đóng gói, đẩy lên VPS, sao lưu mã nguồn cũ, cập nhật (`vps-up.sh` tự backup DB, migration, tạo lại caddy),
kiểm `/health` và mã bundle, rồi kích kéo lại 90 ngày đơn / tài chính / tin nhắn. Bỏ `--sync` nếu không muốn kéo lại;
thêm `--sql scripts/<file>.sql` để chạy SQL hậu kỳ. Log build nằm ở `/root/releases/deploy-<id>.log` trên VPS.
Cách thủ công bên dưới vẫn đúng khi cần làm từng bước.


Không chạy lại `generate-vps-env.sh` trên máy chủ đang dùng. Phải giữ nguyên:

- `/opt/ebay-manager/.env`
- `/opt/ebay-manager/keys/token-encryption.key`
- `/opt/ebay-manager/backups/`
- Docker volume PostgreSQL và Redis

Giải nén phiên bản mới đè lên mã nguồn rồi chạy:

```bash
cd /opt/ebay-manager
./scripts/vps-up.sh
```

Nếu PostgreSQL đang chạy, script tự tạo một bản backup trước khi build và chạy migration.
Migration cơ sở dữ liệu được API tự áp dụng khi khởi động.

Lưu ý khi cập nhật (rút từ lần deploy 2026-09-03):

- Gói phải được đóng bằng `scripts/package-server-release.sh` phiên bản mới (đã loại file
  AppleDouble `._*` của macOS). Nếu build API báo `CS2015 ... is a binary file`, xoá các file
  `._*` trong `/opt/ebay-manager` rồi chạy lại `vps-up.sh`.
- Khi giải nén đè, dùng `rsync -a --delete` và loại trừ `.env`, `keys/`, `backups/` để file cũ
  đã bị xoá khỏi mã nguồn không còn nằm lại trên máy chủ.
- `vps-up.sh` tự tạo lại container Caddy để nạp `deploy/Caddyfile` mới; nếu chạy tay thì
  `docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate --no-deps caddy`.
- Sau bản có migration `AddUserSecurityStamp`, mọi người phải đăng nhập lại một lần.

## 5. Kiểm tra sau triển khai

```bash
docker compose -f docker-compose.prod.yml --env-file .env ps
curl -fsS https://ebay.tenmiencuaban.com/health
docker compose -f docker-compose.prod.yml --env-file .env logs --tail=100 api
```

Kết quả `health` phải thành công; các container `postgres`, `redis`, `api`, `web` và
`caddy` phải ở trạng thái chạy/healthy.

Kiểm tra thêm trên website:

1. Chuông cảnh báo tải được và có thể đánh dấu đã đọc.
2. Tìm kiếm toàn cục tìm được đơn bằng mã tracking.
3. Trang Nhật ký hệ thống chỉ mở được với quản trị viên.
4. Nhân viên chỉ thấy cửa hàng, đơn và cảnh báo thuộc phạm vi được giao.
5. OAuth eBay quay về đúng tên miền HTTPS.
6. Extension nhập được một sản phẩm POD và một sản phẩm Dropship vào đúng kho dùng chung.
7. Sản phẩm crawl giữ được nguồn, URL nguồn và người nhập; ảnh/AI chuyển qua các trạng
   thái xử lý mà không chặn giao diện.
8. Đề xuất AI chỉ thay đổi dữ liệu sau khi nhân viên bấm **Duyệt & áp dụng**.
9. Nút chọn shop chỉ xuất hiện khi sản phẩm sẵn sàng; tạo một listing nháp cho nhiều shop
   không tự publish lên eBay.

## 6. Backup hằng ngày

```bash
cd /opt/ebay-manager
./scripts/vps-backup.sh
```

Mỗi bản backup chứa database, `.env` và khóa mã hóa token nên phải lưu ở nơi riêng tư,
tốt nhất có thêm một bản ngoài VPS. Mất `token-encryption.key` sẽ khiến token eBay đã lưu
không thể giải mã.

Cron mẫu chạy lúc 02:00:

```text
0 2 * * * /opt/ebay-manager/scripts/vps-backup.sh >> /opt/ebay-manager/backups/cron.log 2>&1
```

## 7. Khôi phục khi cập nhật lỗi

1. Không xóa volume và không chạy `docker compose down -v`.
2. Lưu log API, sau đó dừng app bằng `docker compose -f docker-compose.prod.yml down`.
3. Khôi phục gói mã nguồn trước đó.
4. Nếu lỗi liên quan dữ liệu/migration, khôi phục file dump PostgreSQL và
   `token-encryption.key` từ cùng một thư mục backup.
5. Chạy lại `./scripts/vps-up.sh` và kiểm tra `/health`.

Không dùng `git reset --hard`, không xóa volume và không tạo `.env` mới để sửa sự cố.

## 8. Chuyển eBay sang Production

Chỉ thực hiện sau khi Sandbox đã kiểm tra xong. Tạo keyset và RuName Production riêng,
backup trước, rồi sửa thủ công trên VPS:

```text
EBAY_ENVIRONMENT=Production
ALLOW_EBAY_PRODUCTION=true
EBAY_CLIENT_ID=<Production App ID>
EBAY_CLIENT_SECRET=<Production Cert ID>
EBAY_RU_NAME=<Production RuName>
```

Sau đó chạy `./scripts/vps-up.sh`. Ứng dụng không tự chuyển sang eBay Production.

Khi đã bật `ALLOW_EBAY_PRODUCTION=true`:

- Chỉ store kết nối lại dưới Production mới đăng được listing. Store Sandbox cũ bị chặn đăng
  (lỗi `environment`), và ngược lại store Production bị chặn khi cờ tắt.
- Nút "Đăng lên eBay" tạo listing thật và có thể phát sinh phí eBay. Hộp xác nhận hiện rõ
  chữ PRODUCTION; người dùng vẫn phải bấm xác nhận, hệ thống không tự đăng.
