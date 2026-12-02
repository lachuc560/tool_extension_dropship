# Bắt đầu — eBay Manager

Mở Terminal:

```bash
cd ~/Projects/Ebay-Manager-Grok
grok
```

App local:

| Cửa sổ | Việc |
|---|---|
| Trình duyệt | http://127.0.0.1:5173 |
| API | http://localhost:5080/health |
| Extension | Chrome → Load unpacked → `~/Projects/Ebay-Manager-Grok/extension` |

Đăng nhập lần đầu: email `SEED_ADMIN_EMAIL` và mật khẩu `SEED_ADMIN_PASSWORD` trong file `.env`. Không gửi file đó vào chat.

Nếu app chưa chạy:

```bash
cd ~/Projects/Ebay-Manager-Grok
./scripts/dev-up.sh
```

Rồi bảo Grok: `chạy lại backend và frontend`.

Kết nối eBay Sandbox: điền `EBAY_CLIENT_ID`, `EBAY_CLIENT_SECRET`, `EBAY_RU_NAME` vào `.env` (cột Sandbox trên developer.ebay.com). Không dán secret vào chat.

Muốn làm lại cuộc cũ: `grok -c` trong thư mục này.
