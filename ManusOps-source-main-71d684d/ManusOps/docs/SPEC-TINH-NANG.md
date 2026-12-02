# SPEC TÍNH NĂNG — Tool quản lý đa tài khoản eBay NỘI BỘ

> **Cặp với file `spec-ui-ux-tool-noi-bo.md`**: file kia trả lời "trông thế nào, thao tác ra sao"; file này trả lời "hệ thống phải làm được gì, dữ liệu chảy thế nào, tính toán theo công thức nào".
> Cách giao cho AI Code: mỗi phiên làm 1 module ở mục 4, kèm mục 2 (data model) + mục 5 (công thức) làm ngữ cảnh cố định. Mỗi tính năng có **AC (acceptance criteria)** để nghiệm thu.

---

## 1. Bức tranh tổng thể

**Bài toán**: nhiều tài khoản eBay (10–20+) bán POD/dropship, một team nhân sự chia nhau vận hành. Tool phải làm được 6 việc:

1. **Kết nối & đồng bộ** nhiều account eBay về một chỗ (listing, đơn, tin nhắn, tiền).
2. **Đăng & quản lý listing hàng loạt** từ template.
3. **Xử lý đơn** từ lúc sàn báo có đơn → gửi nhà cung cấp fulfill → cập nhật tracking → hoàn tất, bám SLA của eBay.
4. **CSKH hợp nhất**: mọi tin nhắn/case/return của mọi account trong một inbox.
5. **Tài chính đúng**: đối chiếu settlement, giá vốn, lãi lỗ theo đơn / shop / nhân viên.
6. **Phân công & kiểm soát nhân sự**: ai phụ trách gì, ai làm gì lúc nào, quyền tới đâu.

**Kiến trúc chức năng** (mô hình khuyến nghị):

```
[eBay APIs / từng account] ⇄ [Sync Workers (queue, per-account)] ⇄ [DB trung tâm]
                                                                        ⇅
[Fulfillment providers (NCC in ấn)] ⇄ [Fulfill Worker]           [Web App + API nội bộ]
[Carrier tracking API]              ⇄ [Tracking Worker]                 ⇅
[Telegram/Email]                    ← [Alert Engine]              [Nhân viên]
```

Nguyên tắc: **web app không bao giờ gọi thẳng eBay khi user bấm** (trừ hành động chủ động như "Đồng bộ ngay") — mọi thứ chạy qua worker + queue, UI đọc từ DB, có cột "đồng bộ lần cuối".

## 2. Data model (các thực thể cốt lõi)

> AI Code dựng schema từ đây (Postgres khuyến nghị). Chỉ liệt kê trường nghiệp vụ chính, bỏ trường kỹ thuật hiển nhiên (id, created_at…).

**Shop** — tài khoản eBay: mã nội bộ (T1403AUNQ03…), marketplace (EBAY_US…), oauth tokens (access/refresh, hạn), trạng thái kết nối, múi giờ shop, người phụ trách (user_id), auto_fulfill (bool), cài đặt fulfill (NCC mặc định), số dư khả dụng/đang giữ (cache từ Finances API).

**User / Role / Permission**: user (tên, email, trạng thái); role = tập permission theo module (orders.view/orders.process, chat.view/chat.reply, listings.view/edit/sync, finance.view, admin.*); **ShopAccess** (user × shop) — mọi query dữ liệu đều lọc qua shop user được cấp.

**Template**: kênh, category sàn, thuộc tính item specifics, bảng size, hồ sơ shipping/return/payment, khung biến thể (size×màu) kèm giá niêm yết từng biến thể, mô tả mặc định, trạng thái (preset/ẩn/thùng rác).

**Product (listing nội bộ)**: tiêu đề, mô tả riêng (nullable → dùng của template), tags, ảnh, template_id, SKU nội bộ (tự sinh), nguồn (tạo tay / crawl / kéo từ sàn), trạng thái.
**Variant**: product_id, size, màu, SKU biến thể, giá bán, giá niêm yết, giá vốn, tồn kho, ảnh riêng.
**ListingPush** (product × shop): item_id trên sàn, trạng thái (đang bán/đã kết thúc/lỗi), lỗi cuối, lần push cuối. → một product đăng được lên nhiều shop, mỗi nơi một bản ghi.
**ProductGroup**: gộp nhiều product thành 1 sản phẩm logic cho báo cáo + rule tự gộp listing mới.

**Order**: order_id sàn, shop_id, trạng thái sàn (paid/shipped/delivered/cancelled/refunded), **trạng thái pipeline nội bộ** (mục 4.3), buyer (tên, email alias, phone), địa chỉ giao, mốc SLA (ship_by, deliver_by — lấy từ eBay), assignee (user_id), cờ giữ tiền + lý do hold.
**OrderItem**: order_id, item_id/SKU sàn → map về variant_id, số lượng, đơn giá, personalization note.
**OrderFinance** (1-1 với order): tiền hàng, phí ship khách trả, thuế sàn thu, giảm giá, tổng nhận; phí sàn (tạm tính | đã đối chiếu), phí ship sàn, chi phí sản xuất (từ COGS hoặc phiếu NCC), nguồn từng con số (estimated/settled).
**FulfillmentRequest**: order_id, NCC, trạng thái (chờ gửi/đã gửi/đang sản xuất/đã ship/thất bại), chi phí NCC báo, tracking trả về.
**Shipment**: order_id, carrier, tracking_no, trạng thái tracking, đã đẩy lên eBay chưa.

**Settlement / SettlementLine**: kỳ payout eBay, từng dòng phí/thu theo order → đối chiếu vào OrderFinance.
**CogsEntry** (sổ giá vốn effective-dated): variant_id hoặc product_id, giá vốn, **effective_from** — tính COGS của đơn theo dòng có hiệu lực tại ngày đặt đơn; sửa hôm nay không đổi số tháng đã chốt.

**Conversation / Message**: shop_id, buyer, loại (chat / case / return / dispute / hệ thống), order liên kết, trạng thái (mở/chờ khách/đã xong), assignee, mốc tin cuối + hạn phản hồi; message: hướng (in/out), nội dung, đính kèm, người gửi (buyer/nhân viên nào), **internal note** (bool).
**Macro**: tên, nội dung có biến {buyer_name} {order_id} {tracking}…

**Task** ("Việc của tôi"): loại (xử lý đơn / trả lời chat / sửa listing lỗi / task từ cảnh báo), đối tượng liên kết, assignee, deadline, trạng thái.
**AlertRule**: sự kiện, điều kiện (ngưỡng giờ/số lượng), kênh gửi (telegram/email/push), template nội dung, bật/tắt.
**AuditLog**: user, hành động, loại + id đối tượng, diff trước/sau, thời điểm. **Mọi mutation đều ghi.**
**SyncJob**: shop_id, loại (orders/listings/messages/finances), phạm vi thời gian, trạng thái, lỗi, thời lượng — hiện lên UI "đồng bộ lần cuối".

## 3. Tích hợp eBay (nền của mọi thứ)

- **OAuth per-account**: luồng kết nối shop = OAuth eBay, lưu refresh token, worker tự refresh access token; cảnh báo trước khi refresh token hết hạn (18 tháng) — đây là lỗi chết người của tool multi-account, phải có màn "Sức khỏe tài khoản" hiển thị hạn token.
- **API dùng**: Sell Fulfillment (đơn + shipping fulfillment), Sell Inventory hoặc Trading (listing), Sell Finances (transaction/payout → settlement), Sell Account (policies), Trading `GetMyMessages`/`AddMemberMessage` (tin nhắn buyer), Post-Order (return/case/dispute), Marketplace Account Deletion + **Notification API/webhook** nếu khả dụng.
- **Chiến lược đồng bộ**:
  - Đơn & tin nhắn: polling incremental theo `lastModifiedDate` mỗi 2–5 phút/shop + đồng bộ sâu (backfill) chạy đêm; nút "Đồng bộ ngay" đẩy job ưu tiên.
  - Finances: kéo payout/transaction hàng ngày + khi user mở trang settlement.
  - **Rate limit theo từng account**, job xen kẽ để 20 account không nghẽn; retry exponential backoff; lỗi 3 lần liên tiếp → đánh dấu shop "sync lỗi" + bắn cảnh báo.
  - **Idempotent**: upsert theo (shop_id, id sàn); không bao giờ tạo trùng đơn/tin.
- **AC chung**: rút mạng 1 giờ rồi bật lại → hệ thống tự đuổi kịp không sót đơn; một account bị eBay throttle không làm chậm account khác.

## 4. Spec tính năng theo module

### 4.1 Quản lý tài khoản eBay
- Kết nối shop qua OAuth; đặt mã nội bộ, múi giờ, người phụ trách; gỡ shop (soft-delete, giữ dữ liệu lịch sử).
- Đồng bộ lại theo phạm vi (listing / đơn N ngày / tin nhắn).
- **Sức khỏe tài khoản**: token còn hạn?, sync lỗi?, tiền đang giữ + lý do (map mã hold của eBay như `New_Seller_Ext_graduation` sang tiếng Việt), case/dispute mở, tỷ lệ trả hàng 30 ngày.
- AC: shop mất kết nối → badge đỏ trên sidebar + cảnh báo Telegram trong ≤5 phút.

### 4.2 Listing engine
- **Template → Product → Push**: tạo product từ template (kế thừa category/thuộc tính/size/giá khung); nội dung riêng ghi đè; đổi template giữ chỉnh sửa biến thể nếu size/màu còn tồn tại.
- Push lên n shop cùng lúc → tạo n ListingPush, chạy queue, kết quả từng shop (thành công/lỗi + thông điệp lỗi eBay nguyên văn + nút retry). **Không có chuyện "đăng thành công" chung chung khi 2/20 shop lỗi.**
- Bulk: đổi giá theo công thức (%/±$/set, chọn áp giá bán hay giá niêm yết), đổi template, thay thế văn bản theo rule (find/replace có regex, preview trước khi áp), tiêu đề SEO AI, xóa phông nền AI, kết thúc listing trên sàn.
- Kéo listing từ sàn về (import) → map vào template gần nhất hoặc để "chưa gắn template".
- Kiểm tra trước khi push: tiêu đề ≤80 ký tự, đủ ảnh, đủ item specifics bắt buộc, có hồ sơ shipping — chặn push kèm danh sách lỗi.
- AC: push 500 listing lên 10 shop → theo dõi được tiến độ, tỷ lệ lỗi, retry riêng phần lỗi; không tạo listing trùng khi bấm push 2 lần (idempotency key).

### 4.3 Order pipeline (trái tim của tool)
- **Hai lớp trạng thái độc lập**: trạng thái sàn (eBay trả về) và pipeline nội bộ: `Chưa xử lý → Trong hàng đợi → Đã gửi NCC → Đang sản xuất → Đã ship → Hoàn tất / Thất bại / Hủy`.
- **SLA**: ship_by & deliver_by lấy từ eBay, đếm ngược; tab "Quá hạn"/"Đến hạn hôm nay" tính theo ship_by. Đơn quá hạn chưa xử lý → tự tạo Task + cảnh báo.
- **Auto-fulfill theo shop**: đơn mới của shop bật auto → tự tạo FulfillmentRequest gửi NCC (map variant → SKU NCC qua Fulfill Info); thiếu Fulfill Info → rơi vào "Chưa xử lý" kèm lý do. Shop tắt auto → nhân viên bấm "Xử lý đơn hàng".
- **Tracking**: NCC trả tracking → tự đẩy lên eBay (createShippingFulfillment) → chuyển "Đã ship"; nhập tay hoặc import CSV vận đơn; tracking worker theo dõi trạng thái carrier → "Hoàn tất" khi delivered.
- **Gán người phụ trách đơn**: tay, hoặc rule (theo shop mặc định = người phụ trách shop); bulk gán.
- Hủy đơn, xử lý return/refund: return request từ Post-Order API tạo Conversation loại "return" + Task; cập nhật trạng thái đơn khi refund.
- Phục hồi ảnh thiếu (đơn kéo về không có ảnh → lấy lại từ listing).
- AC: một đơn đi hết vòng đời không cần rời trang chi tiết đơn; mọi bước đổi trạng thái đều hiện trên timeline kèm ai/lúc nào; đơn có personalization hiển thị note nổi bật trước khi gửi NCC.

### 4.4 Chat & CSKH
- Đồng bộ 2 chiều tin nhắn buyer mọi shop; gửi trả lời qua API đúng account.
- Tự liên kết hội thoại ↔ đơn (match buyer + thời gian); đổi tay được.
- Gán hội thoại, trạng thái, tab "Của tôi"; **SLA phản hồi** (mặc định 12h, cảnh báo khi sắp trễ).
- Macros có biến; **internal note** không gửi khách; đánh dấu đã đọc hàng loạt.
- Case / payment dispute / return từ eBay hiển thị như hội thoại loại đặc biệt (màu riêng) + tự tạo Task deadline theo hạn phản hồi của eBay.
- (Phase sau) AI soạn trả lời từ ngữ cảnh thread + đơn; luôn để nhân viên sửa trước khi gửi.
- AC: khách nhắn vào bất kỳ account nào → xuất hiện trong inbox ≤5 phút; trả lời từ tool → hiện trong eBay message của đúng account.

### 4.5 Tài chính
- **Per-order P&L** (công thức mục 5); nhãn rõ "tạm tính" vs "đã đối chiếu".
- **Settlement**: kéo payout/transaction từ Finances API → match từng dòng phí vào order → OrderFinance chuyển nguồn `settled`; số không match được → màn "chưa đối chiếu" xử lý tay.
- **COGS**: sổ effective-dated (mục 2); màn "cần nhập giá vốn" = variant đã bán chưa có COGS, sort theo doanh thu; import CSV; đơn chưa có COGS dùng ước tính theo % cấu hình (mặc định 42%? — cho phép đổi) và **luôn ghi nhãn ước tính**.
- **Báo cáo lãi lỗ** theo shop / nhân viên / nhóm sản phẩm / thời gian; hàng Unassigned; banner độ phủ dữ liệu (x% đơn có COGS, y% phí sàn đã đối chiếu).
- Số dư: khả dụng / đang giữ theo shop, tổng toàn hệ thống.
- AC: tổng lợi nhuận kỳ đã đối chiếu = tổng payout eBay − COGS − chi phí NCC (chênh lệch = 0 hoặc giải thích được từng dòng).

### 4.6 Phân công & phân quyền
- RBAC: role = ma trận permission per-module (mục 2) × ShopAccess. Mọi API endpoint kiểm tra cả hai.
- 3 preset: Quản lý / Vận hành / Kế toán; tạo role tùy biến.
- **"Việc của tôi"**: gom task + đơn được gán + chat được gán, sort deadline; đếm trên sidebar.
- Hiệu suất nhân viên: số đơn xử lý, thời gian từ "Chưa xử lý"→"Đã gửi NCC", số chat trả lời, thời gian phản hồi TB, doanh thu shop phụ trách.
- AC: user Vận hành chỉ thấy đơn/chat/listing của shop được cấp; không mở được trang tài chính (403 + UI ẩn menu).

### 4.7 Cảnh báo & tự động hóa
- Alert engine chạy trên sự kiện hệ thống: đơn quá X giờ chưa xử lý, return/dispute mở, shop mất kết nối/sync lỗi, token sắp hết hạn, tiền giữ tăng đột biến, push listing lỗi hàng loạt, chat sắp trễ SLA.
- Kênh: **Telegram bot** (chính), email, push trình duyệt; template nội dung có biến; gửi thử; log đã gửi.
- AC: rule "đơn trễ sau 24h" bật → đơn chạm ngưỡng nhận đúng 1 thông báo (không spam lặp), kèm link mở thẳng đơn.

### 4.8 Audit & tìm kiếm
- AuditLog mọi mutation (ai, gì, trước/sau); trang Nhật ký lọc theo người/loại/đối tượng; timeline trong chi tiết đơn/listing.
- ⌘K tìm toàn cục: mã đơn, tracking, tên/username khách, SKU, tiêu đề listing, mã shop → nhảy thẳng.

## 5. Công thức tính toán (chuẩn hóa một chỗ, mọi màn hình dùng chung)

```
Tổng người bán nhận (order)  = tiền hàng + phí ship khách trả − giảm giá   (thuế sàn thu không cộng)
Thực nhận                    = người mua đã trả − phí sàn − phí ship sàn (nếu có)
Chi phí sản xuất             = Σ chi phí NCC thực tế; nếu chưa có → COGS effective-dated; nếu chưa có → ước tính % cấu hình (đánh dấu estimated)
Lợi nhuận ròng (order)       = thực nhận − chi phí sản xuất − chi phí ship mình chịu
Biên %                       = lợi nhuận ròng / tổng người bán nhận
Độ phủ dữ liệu (kỳ)          = % đơn có COGS thật · % đơn có phí sàn đã đối chiếu · % đơn có phí ship sàn
SLA đơn                      = ship_by − now (quá hạn khi <0 và pipeline chưa tới "Đã ship")
SLA chat                     = hạn phản hồi − thời điểm tin nhắn khách cuối chưa được trả lời
```

Quy tắc: số nào nguồn `estimated` thì UI phải hiện nhãn; báo cáo tổng luôn kèm độ phủ.

## 6. Yêu cầu phi chức năng

- **Background jobs**: queue (BullMQ/Sidekiq/Celery tùy stack), job có trạng thái xem được trên UI; cron: sync đơn 2–5', tin nhắn 5', finances hàng ngày, tracking 6h, health-check shop 5'.
- Realtime cập nhật badge/danh sách (SSE hoặc websocket) — tối thiểu: poll 30s.
- Xuất/nhập CSV mọi bảng chính (đơn, listing, COGS, tracking, P&L).
- Backup DB hàng ngày; soft-delete cho dữ liệu nghiệp vụ.
- Bảo mật nội bộ: đăng nhập email+mật khẩu (hoặc SSO Google Workspace), session timeout, không lưu token eBay dạng plain (mã hóa at-rest).
- Hiệu năng: bảng 60k listing / 100k đơn phải phân trang server-side, filter đẩy xuống query, p95 tải trang <1.5s.

## 7. Roadmap tính năng (ghép với roadmap UI ở file kia)

| Phase | Tính năng | Nghiệm thu chính |
|---|---|---|
| 1 | OAuth multi-account + sync đơn/listing về DB + schema mục 2 | 20 account sync ổn định, không trùng, không sót |
| 2 | Order pipeline + SLA + tracking + gán người + timeline audit | AC mục 4.3 |
| 3 | Chat hợp nhất + gán + macros + note + case/return | AC mục 4.4 |
| 4 | Listing engine: template, push đa shop, bulk, validate | AC mục 4.2 |
| 5 | RBAC + ShopAccess + Việc của tôi + hiệu suất nhân viên | AC mục 4.6 |
| 6 | COGS + Settlement đối chiếu + P&L + độ phủ dữ liệu | AC mục 4.5 |
| 7 | Alert engine (Telegram) + Sức khỏe tài khoản + audit toàn cục | AC mục 4.1, 4.7 |
| 8 | AI (tiêu đề/mô tả/gợi ý chat/chấm listing) + tự động hóa nâng cao | — |

> Lưu ý thứ tự: tài chính (phase 6) đặt sau vận hành vì cần dữ liệu settlement tích lũy; nhưng **schema OrderFinance + CogsEntry phải dựng từ phase 1** để không phải migrate đau đớn về sau.
