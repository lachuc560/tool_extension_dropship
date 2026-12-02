# Tiếp tục trên laptop khác (Grok Build)

Grok Build **không đồng bộ tự động** giữa hai máy. Mang cả thư mục `ebay-manager` sang laptop kia, rồi mở đúng thư mục đó làm workspace.

## Cách 1 — Copy gói (nhanh nhất)

1. Trên máy này đã có file: `~/Desktop/ebay-manager-handoff.tgz`
2. AirDrop / USB / iCloud Drive sang laptop kia.
3. Trên laptop kia:

```bash
cd ~
tar -xzf ~/Downloads/ebay-manager-handoff.tgz
# hoặc Desktop: tar -xzf ~/Desktop/ebay-manager-handoff.tgz
```

4. Mở Grok Build, **Open folder** → `~/Desktop/Ebay-Manager-Grok` (máy này cũng có shortcut `~/ebay-manager`)
5. Copy riêng file `.env` và `keys/token-encryption.key` từ máy cũ (AirDrop, không nhét vào chat).
6. Nếu chưa có `.env`:

```bash
cd ~/ebay-manager
cp .env.example .env
```

Rồi sửa mật khẩu admin trong `.env`. Không gửi file này vào chat.

7. Cài runtime rồi chạy (macOS):

```bash
brew install dotnet postgresql@16 redis
cd ~/ebay-manager
chmod +x scripts/*.sh
./scripts/dev-up.sh
```

Terminal 1:

```bash
export PATH="/opt/homebrew/opt/dotnet/bin:/opt/homebrew/opt/postgresql@16/bin:$PATH"
export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"
dotnet run --project src/EbayManager.Api
```

Terminal 2:

```bash
cd ~/ebay-manager/frontend
npm install
npm run dev
```

Mở http://127.0.0.1:5173

Extension: Chrome → Load unpacked → `~/ebay-manager/extension`

## Cách 2 — Git bundle (nếu thích Git)

File: `~/Desktop/ebay-manager.bundle`

Laptop kia:

```bash
git clone ~/Downloads/ebay-manager.bundle ~/ebay-manager
```

Rồi làm tiếp từ bước 4 ở trên.

## Không có trong gói (cố ý)

- `.env` — secret
- `keys/token-encryption.key` — mất file này thì token eBay đã lưu không giải mã được
- `node_modules`, `bin/`, `obj/` — cài lại bằng `npm install` / `dotnet restore`
- Database Postgres trên máy cũ — sản phẩm/team đã tạo **không** đi theo. Chỉ source code đi theo.

Muốn mang data local: trên máy cũ chạy `pg_dump`, copy file dump, không gửi vào chat.

## Nói với Grok Build trên máy mới

> Đọc README.md và HANDOFF.md. Project eBay Manager đã xong MVP 7 giai đoạn. Tiếp tục từ đây, đừng scaffold lại.
