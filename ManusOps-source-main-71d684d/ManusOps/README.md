# eBay Manager

Ứng dụng web quản lý bán hàng eBay cho team nhỏ. MVP chạy **eBay Sandbox trước**, Production chỉ bật khi giai đoạn 7 sẵn sàng.

Bạn không cần viết code. Làm theo từng bước bên dưới.

## Trạng thái hiện tại

- **Đã chạy:** đăng nhập, team, phân quyền, OAuth Sandbox (khi có key), import, product editor, AI đề xuất (không tự lưu), listing Sandbox (Hangfire + SignalR), đơn hàng, inbox webhook/poll, health/backup.
- **Test dùng fake eBay HTTP client.** Không gọi eBay Production.
- **Production eBay không tự bật.** Xem `docs/DEPLOY.md`.

## Bạn cần cài trên máy

1. macOS
2. [Homebrew](https://brew.sh)
3. Node.js (đã có nếu `node -v` chạy được)
4. .NET SDK, PostgreSQL 16, Redis:

```bash
brew install dotnet postgresql@16 redis
```

Docker Compose có sẵn trong repo. Nếu máy chưa có Docker, app vẫn chạy bằng PostgreSQL/Redis cài qua Homebrew.

## Chạy lần đầu

Mở Terminal, chạy từng lệnh:

```bash
cd ~/Projects/Ebay-Manager-Grok
```

1. File `.env` đã được tạo sẵn. **Không commit file này. Không gửi mật khẩu trong chat.**
2. Mở `.env` bằng TextEdit hoặc VS Code.
3. Sao chép giá trị `SEED_ADMIN_EMAIL` và `SEED_ADMIN_PASSWORD`. Đó là tài khoản đăng nhập đầu tiên.

Khởi động database:

```bash
chmod +x scripts/dev-up.sh
./scripts/dev-up.sh
```

Cách kiểm tra thành công: Terminal in `Infrastructure is ready.`

Chạy backend (cửa sổ Terminal 1):

```bash
cd ~/Projects/Ebay-Manager-Grok
export PATH="/opt/homebrew/opt/dotnet/bin:/opt/homebrew/opt/postgresql@16/bin:$PATH"
export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"
dotnet run --project src/EbayManager.Api
```

Cách kiểm tra thành công: mở http://localhost:5080/health thấy `Healthy`.

Chạy giao diện (cửa sổ Terminal 2):

```bash
cd ~/Projects/Ebay-Manager-Grok/frontend
npm install
npm run dev
```

Cách kiểm tra thành công: mở http://localhost:5173 thấy trang Đăng nhập.

Đăng nhập:

1. Email: giá trị `SEED_ADMIN_EMAIL` trong `.env`
2. Mật khẩu: giá trị `SEED_ADMIN_PASSWORD` trong `.env`

Nếu vào được màn Tổng quan thì Giai đoạn 1 thành công.

## Kết nối eBay Sandbox

Không gửi Client Secret hay token vào chat. Chỉ lưu trong `.env`.

1. Mở https://developer.ebay.com/signin
2. Đăng nhập tài khoản eBay Developer.
3. Mở https://developer.ebay.com/my/keys
4. Ở cột **Sandbox**, nếu chưa có key: bấm **Create a keyset**.
5. Sao chép **App ID (Client ID)** vào `.env` tại `EBAY_CLIENT_ID`.
6. Sao chép **Cert ID (Client Secret)** vào `.env` tại `EBAY_CLIENT_SECRET`.
7. Trên cùng trang Sandbox, bấm **User Tokens** / **Get a Token from eBay via Your Application**.
8. Tạo **RuName**:
   - Auth Accepted URL: `http://localhost:5080/api/integrations/ebay/oauth/callback`
   - Auth Declined URL: `http://localhost:5173/ebay-accounts?error=denied`
9. Sao chép giá trị **RuName** vào `.env` tại `EBAY_RU_NAME`.
10. Để `EBAY_ENVIRONMENT=Sandbox`.
11. Lưu file `.env`.
12. Dừng backend (Terminal đang chạy `dotnet run`, bấm Ctrl+C) rồi chạy lại để nạp key mới.
13. Mở http://localhost:5173/ebay-accounts
14. Chọn team (nếu là System Admin) rồi bấm **Kết nối eBay**.
15. Đăng nhập **Sandbox seller** (không dùng tài khoản eBay production).
16. Cách biết thành công: eBay đưa bạn về trang Stores, toast báo đã kết nối, thấy tên store, Seller ID, trạng thái Active.

Tạo Sandbox seller nếu chưa có: https://developer.ebay.com/sandbox → **Register a new Sandbox user**.

## Cài Chrome extension

1. Đăng nhập http://127.0.0.1:5173
2. Tạo một team.
3. Mở **Cài đặt / Extension**, chọn team, bấm **Tạo API key**, copy key.
4. Chrome mở `chrome://extensions`
5. Bật **Developer mode** (góc phải).
6. Bấm **Load unpacked**.
7. Chọn thư mục `~/Projects/Ebay-Manager-Grok/extension`
8. Mở trang sản phẩm **AliExpress / Amazon / Walmart / Zoro / Staples / eBay**.
9. Bấm icon extension. Backend URL: `http://127.0.0.1:5080`. Dán API key. Bấm **Kiểm tra kết nối**, rồi **Import sản phẩm này**.
10. Thành công khi trang **Sản phẩm nguồn** hiện sản phẩm vừa import.
11. Chuyển thành product, mở product, bấm **Xử lý ảnh AI + Cloudflare**.
    - Ảnh chính: AI (nếu đã cấu hình `AI_IMAGE_ENDPOINT`)
    - Ảnh phụ: rehost Cloudflare Images, bỏ URL/metadata gốc

### Cloudflare Images

1. Mở https://dash.cloudflare.com → Images
2. Tạo API token quyền `Account.Cloudflare Images Edit`
3. Copy Account ID và token vào `.env`: `CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_IMAGES_TOKEN`, `CLOUDFLARE_IMAGES_DELIVERY_BASE`
4. Không gửi token vào chat. Restart backend sau khi lưu `.env`.

## Đưa lên VPS cho công ty test

Hướng dẫn từng bước, không cần viết code: [docs/VPS.md](docs/VPS.md)

Tóm tắt: cài Docker trên Ubuntu → copy thư mục `ebay-manager` → `./scripts/generate-vps-env.sh http://VPS_IP admin@congty.com` → `./scripts/vps-up.sh`.

eBay vẫn Sandbox. Không tự bật Production.

## Kiểm tra tự động

```bash
cd ~/Projects/Ebay-Manager-Grok
dotnet test
cd frontend && npm run build && npm run lint
```

## Cấu trúc

```text
Chrome Extension -----> ASP.NET Core API -----> PostgreSQL
                              |                    |
React Admin ---------->       |                    |
                              +----> Redis          |
                              +----> Hangfire ------+   (Giai đoạn 5)
                              +----> eBay APIs          (Giai đoạn 2+)
                              +----> SignalR            (Giai đoạn 5)
```

## 7 giai đoạn

1. Khởi tạo, login, phân quyền — xong
2. Team/store và eBay Sandbox OAuth — xong (cần eBay key để connect thật)
3. Import sản phẩm + Chrome extension — xong
4. AI đề xuất (người duyệt mới lưu) — xong
5. Listing Sandbox — xong (Hangfire + SignalR; test dùng fake eBay)
6. Orders và Inbox — xong
7. Production readiness — xong hướng dẫn; **không tự chuyển Production**

## Bảo mật

- Secret nằm trong `.env`, không nằm trong source code.
- Mật khẩu được hash.
- Token eBay được mã hóa AES-GCM; khóa nằm trong `.env` và được sao lưu vào `keys/token-encryption.key`.
- Team A không xem được Team B.
