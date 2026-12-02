# Hướng dẫn cấu hình: API key theo nhân viên, Cloudflare Images, AI (2026-09-14)

Người viết: AI. Dành cho Minsu. Không dán token, secret, mật khẩu vào chat hay vào tài liệu này.

## 1. Tách hàng crawl theo nhân viên (seller)

Hệ thống không có "seller" riêng: **mỗi nhân viên là một tài khoản đăng nhập**, và API key của Extension gắn với người tạo key.
Hàng crawl bằng key nào thì ghi tên người đó là *Người nhập* (trang Nguồn đã crawl) và *Người phụ trách* (Kho sản phẩm).

Cách làm với mỗi nhân viên:

1. Admin vào **Thành viên** (`/users`) → tạo tài khoản cho nhân viên, vai trò *Employee*, **chọn team "Cửa hàng chính"**.
   (Người phụ trách bắt buộc cùng team với sản phẩm; tài khoản System Admin không team vẫn được chấp nhận từ bản này.)
2. Nhân viên **tự đăng nhập** manusops.com bằng tài khoản của mình → **Cài đặt** (`/settings`) → *API key cho Chrome extension*
   → **Tạo API key** → sao chép ngay (khóa chỉ hiện một lần).
   - Chỉ TeamAdmin/SystemAdmin thấy nút tạo key. Nhân viên Employee chưa tạo được key: admin đăng nhập **bằng tài khoản của nhân viên**
     (hoặc tạm nâng vai trò) để tạo, rồi đưa key cho họ. Nếu muốn Employee tự tạo key, báo AI nới quyền (một dòng ở `SettingsPage.tsx` và
     `ApiKeyService.CreateAsync`).
3. Nhân viên mở Extension 0.9.2 → dán key → popup hiện "Đã kết nối · Cửa hàng chính".
4. Kiểm: **Nguồn đã crawl** có cột *Người nhập* và chip lọc *Người nhập* (Tôi / từng người); **Kho sản phẩm** lọc *Người phụ trách*.
   Cài đặt hiện mỗi key kèm "của <tên>" để biết key nào của ai; key cũ không dùng thì bấm **Thu hồi**.

Hiện production chỉ có `admin@manusops.com`, nên toàn bộ hàng đang đứng tên admin và 2 key đều của admin.

## 2. Cloudflare Images (rehost ảnh, bắt buộc để tạo listing)

Giá: gói Images 5 USD/tháng cho 100.000 ảnh lưu + 500.000 lượt phân phối. Cần thẻ trên tài khoản Cloudflare.

1. Đăng nhập `dash.cloudflare.com` → menu trái **Images** → bấm bật dịch vụ (Subscribe).
2. **Account ID**: trang Images (hoặc bất kỳ trang tổng quan nào) cột phải có *Account ID*; hoặc lấy từ URL
   `dash.cloudflare.com/<account-id>/images`.
3. **Account hash** (để ghép URL ảnh): Images → *Overview* → mục *Developer Resources* có dòng
   `https://imagedelivery.net/<account-hash>/<image-id>/<variant>`. Lấy phần `<account-hash>`.
4. **API token**: góc phải trên → *My Profile* → **API Tokens** → *Create Token* → *Create Custom Token*:
   - Permissions: `Account` · `Cloudflare Images` · `Edit`
   - Account Resources: `Include` · tài khoản của bạn
   - Continue → Create Token → sao chép token (chỉ hiện một lần).
5. Trên VPS, sửa `/opt/ebay-manager/.env` (AI không mở file này):
   ```
   CLOUDFLARE_ACCOUNT_ID=<account-id>
   CLOUDFLARE_IMAGES_TOKEN=<token vừa tạo>
   CLOUDFLARE_IMAGES_DELIVERY_BASE=https://imagedelivery.net/<account-hash>
   ```
   Ảnh được tải về máy chủ, chuẩn hoá JPEG, upload lên Cloudflare và **URL gốc vẫn giữ để đối chiếu**. Cloudflare phải trả biến thể
   `public` (mặc định có sẵn) — không cần tạo variant thêm.

## 3. AI viết tiêu đề/mô tả/item specifics

Mã dùng chuẩn **OpenAI chat completions** (`messages`, `response_format=json_object`), nên dùng được OpenAI hoặc bất kỳ dịch vụ
tương thích OpenAI (OpenRouter, Groq, DeepSeek, Azure OpenAI với URL đầy đủ…). Bearer token ở header `Authorization`.

Trên VPS, `/opt/ebay-manager/.env`:
```
AI_PROVIDER=openai                 # chỉ để ghi nhớ, mã không đọc biến này
AI_API_KEY=<api key>
AI_MODEL=gpt-4o-mini               # hoặc model rẻ tương đương của dịch vụ bạn chọn
AI_TEXT_ENDPOINT=https://api.openai.com/v1/chat/completions
AI_IMAGE_ENDPOINT=                 # để trống: bước làm sạch ảnh chính bằng AI sẽ bỏ qua, không lỗi
```
`AI_IMAGE_ENDPOINT` cần một endpoint nhận `{model, prompt, image(base64)}` và trả `b64_json` — chưa có dịch vụ chuẩn nào khớp sẵn,
nên **để trống** cho tới khi cần. Ảnh vẫn được rehost bình thường; chỉ bước "làm sạch nền" bị bỏ qua.

## 4. Sau khi điền `.env` — báo AI làm, hoặc tự chạy

```bash
ssh root@207.148.118.241 "cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml up -d api"
```
(`restart` không đọc lại `.env`; phải `up -d`.) Rồi kiểm tên biến đã có giá trị, không in giá trị:
```bash
ssh root@207.148.118.241 "cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml exec -T api printenv | grep -iE '^(CLOUDFLARE|AI_)' | awk -F= '{v=substr(\$0,index(\$0,\"=\")+1); print \$1, (length(v)>0?\"(có)\":\"(RỖNG)\")}'"
```
Cuối cùng mở sản phẩm `WMT-5383863898` → **Thử xử lý lại**. Ảnh phải chuyển sang *Ready* (URL `imagedelivery.net`), khung vàng
"đề xuất heuristic" biến mất, và nút chọn cửa hàng mở khi bạn đã bấm **Lưu thay đổi** một lần (đánh dấu đã duyệt nội dung).

## 5. Giá bán mặc định theo nguồn

**Team** (`/teams`) → thẻ team → *Giá bán mặc định*: mức chung (%) + làm tròn, và **mức riêng theo nguồn** (ví dụ Walmart −5 = giảm 5%
so với giá gốc, Amazon 10 = tăng 10%). Nguồn không có mức riêng dùng mức chung. Chỉ áp dụng cho hàng **USD nhập sau khi lưu**;
hàng đã có trong kho không đổi giá. Hàng VND (Amazon theo IP Việt Nam) vẫn giữ giá vốn và cần đặt giá USD khi listing.
