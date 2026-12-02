# Triển khai VPS

Hướng dẫn VPS cũ đã được thay thế để phù hợp với bản máy chủ Production hiện tại.

Đọc và làm theo: [`DEPLOY-SERVER.md`](./DEPLOY-SERVER.md).

Các nguyên tắc bắt buộc:

- Website Production phải dùng domain HTTPS.
- eBay vẫn là Sandbox cho tới khi chủ hệ thống chủ động bật Production.
- Không chép đè `.env`, `keys/token-encryption.key` hoặc thư mục `backups` khi cập nhật.
- Chạy `./scripts/vps-up.sh`; script sẽ backup hệ thống đang chạy trước khi nâng phiên bản.
- Không bao giờ chạy `docker compose down -v` trên máy chủ có dữ liệu thật.
