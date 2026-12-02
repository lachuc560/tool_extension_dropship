# SPEC UI/UX — Tool quản lý đa tài khoản eBay NỘI BỘ

> **Cách dùng file này**: đưa nguyên file cho AI Code kèm yêu cầu kiểu: *"Đọc spec này và refactor/code lại UI theo đúng Design System (mục 2), Layout (mục 3), DataTable pattern (mục 4) và spec từng màn hình (mục 5). Làm theo thứ tự roadmap ở mục 8."*
>
> Spec được chắt lọc từ khảo sát thực tế DoctorX (doctorx.vn) — nhưng đã **lược bỏ toàn bộ phần SaaS thương mại** (gói cước, slot shop, bảng giá, hóa đơn, giới hạn ghế, upsell) vì tool này chỉ dùng nội bộ. Chỉ giữ và cải tiến những gì phục vụ vận hành: đơn hàng, listing, chat, tài chính, phân công nhân sự.

---

## 1. Nguyên tắc thiết kế cho tool nội bộ

1. **Vận hành trước, trang trí sau**: người dùng là nhân viên thao tác 8 tiếng/ngày → ưu tiên mật độ thông tin vừa phải, ít click, ít chuyển trang, phím tắt.
2. **Mọi màn hình trả lời được câu hỏi "hôm nay tôi phải làm gì?"** — số đếm việc tồn (đơn quá hạn, chat chưa trả lời, listing lỗi sync) hiển thị ngay trên sidebar và dashboard.
3. **Nhất quán tuyệt đối**: 1 design system, 1 component bảng, 1 kiểu filter, 1 kiểu badge trạng thái dùng chung toàn app. Không màn nào "tự chế".
4. **Không giấu vấn đề dữ liệu**: số liệu ước tính phải ghi rõ "tạm tính"; báo cáo thiếu dữ liệu phải có banner giải thích thiếu gì, sửa ở đâu (học từ DoctorX).
5. **Một ngôn ngữ**: toàn bộ UI tiếng Việt, thuật ngữ sàn giữ nguyên tiếng Anh có chọn lọc (listing, tracking, settlement) và dùng thống nhất — không trộn tùy tiện như DoctorX.
6. **Mọi thao tác ghi log**: tool nhiều người dùng chung account → audit log là tính năng bắt buộc, không phải nice-to-have.
7. **Bỏ hẳn**: đăng ký gói, bảng giá, hóa đơn, giới hạn slot/ghế, marketing upsell, multi-tenant switcher (nội bộ chỉ 1 workspace). Nếu cần môi trường test thì dùng flag môi trường, không cần tenant.

## 2. Design System (giao cho AI Code dựng trước tiên)

**Stack khuyến nghị**: React + Tailwind CSS + shadcn/ui (Radix), TanStack Table + TanStack Query, Recharts cho chart, lucide-react cho icon. Nếu codebase hiện tại đã khác stack thì giữ stack, chỉ áp token + pattern.

### 2.1 Token
- **Màu**: nền app `#F7F8FA` (light) / `#0B0E14` (dark); surface trắng/`#151A23`; 1 màu primary duy nhất (khuyên dùng xanh dương đậm hoặc xanh lá đậm), semantic: success xanh lá, warning hổ phách, danger đỏ, info xanh dương. Định nghĩa bằng CSS variables, hỗ trợ dark mode ngay từ đầu (nhân viên làm đêm).
- **Chữ**: Inter hoặc system-ui; scale: 12 (caption/mono số liệu), 13–14 (body bảng), 16 (section), 20–24 (page title). Số tiền dùng font tabular-nums, căn phải.
- **Khoảng cách**: grid 4px; card padding 16–20px; bo góc 8–12px; border 1px màu neutral-200 thay vì shadow đậm.
- **Badge trạng thái**: chấm tròn màu + nhãn, nền nhạt cùng tông. Bảng màu trạng thái đơn cố định toàn app: Chưa xử lý = hổ phách · Đang xử lý/hàng đợi = xanh dương · Đã gửi hàng = tím nhạt · Hoàn tất = xanh lá · Trả hàng/tranh chấp = cam · Hủy/thất bại = đỏ · Quá hạn = đỏ đậm kèm icon đồng hồ.
- **Logo kênh**: icon nhỏ 16px (eBay…) đặt trước mã shop ở mọi nơi shop xuất hiện.

### 2.2 Component bắt buộc dùng chung
`PageHeader` (title + mô tả 1 câu + actions) · `StatCard` (nhãn, giá trị, delta %, chú thích) · `StatusBadge` · `ChannelIcon + ShopCode` · `DataTable` (mục 4) · `FilterChip` · `EmptyState` (icon + giải thích + CTA) · `WarningBanner` (dữ liệu thiếu/cấu hình sai) · `SidePanel/Drawer` (xem nhanh không rời danh sách) · `ConfirmDialog` (mọi hành động phá hủy) · `Timeline` (audit log) · `MoneyCell` (tabular, âm màu đỏ, kèm đơn vị) · `RelativeTime` (tooltip hiện giờ tuyệt đối + múi giờ).

## 3. Layout & điều hướng

- **Sidebar trái** (thu gọn được, nhớ trạng thái), nhóm section có label mờ. Cây menu cho bản nội bộ:
  - **Tổng quan**: Dashboard
  - **Vận hành**: Đơn hàng (badge: số quá hạn + đến hạn) · Chat (badge: chưa trả lời) · Việc của tôi (badge: task được giao)
  - **Sản phẩm**: Listing · Template · Nhóm sản phẩm
  - **Cửa hàng**: Quản lý tài khoản eBay · Sức khỏe tài khoản
  - **Tài chính**: Settlement · Báo cáo lãi lỗ · Giá vốn (COGS) · Số dư & Payout
  - **Phân tích**: Báo cáo · Hiệu suất nhân viên
  - **Quản trị**: Nhân sự & Phân quyền · Cảnh báo · Nhật ký hệ thống (audit) · Cài đặt
- **Header**: breadcrumb · tìm kiếm toàn cục **⌘K** (tìm đơn theo mã/tên khách/tracking, listing theo SKU/tiêu đề, shop, khách) · chuông thông báo · avatar.
- **Badge số đếm việc tồn trên sidebar** — đây là "bảng việc" của cả team, cập nhật realtime.
- Mỗi trang: PageHeader với đúng 1 câu mô tả nghiệp vụ + icon ⓘ tooltip chi tiết hơn.
- **Mọi mốc thời gian hiển thị theo múi giờ VN (Asia/Ho_Chi_Minh), ghi rõ nhãn "GMT+7"**; deadline của sàn hiển thị kèm giờ gốc sàn trong tooltip. (DoctorX bắt user nhìn UTC — sửa điểm này.)

## 4. DataTable pattern chuẩn (xương sống toàn app)

Dựng **một** component, mọi màn hình dùng lại:

1. Hàng công cụ trên bảng: ô tìm kiếm bên trái → dãy **filter chip "⊕ Kênh / Shop / Trạng thái / Nhân viên / Thời gian"** (multi-select, chip hiện giá trị đã chọn, có nút xóa nhanh) → bên phải: nút "Cột hiển thị", Xuất CSV, nút hành động chính (primary).
2. **Saved views** (DoctorX không có — điểm cộng lớn): lưu bộ lọc + cột + sort thành view đặt tên ("Đơn US chưa ship", "Listing lỗi sync"), hiện thành tab phụ trên bảng, chia sẻ được cho team.
3. Tick chọn dòng → **bulk bar** trượt vào (không đẩy layout nhảy như DoctorX — dùng overlay cố định trên đầu bảng), hiển thị "Đã chọn N" + các hành động hàng loạt + nút bỏ chọn.
4. Cột hành động ⋮ pinned phải; cột định danh (mã đơn/tên sp) pinned trái khi cuộn ngang.
5. Footer: tổng số dòng · chọn dòng/trang (25/50/100 — mặc định 25, nội bộ nên cao hơn DoctorX) · phân trang.
6. Sort đa cột cơ bản; click dòng mở **Drawer xem nhanh** (không rời trang), double-click hoặc nút "Mở" đi tới trang chi tiết.
7. Phím tắt: `/` focus tìm kiếm, `j/k` di chuyển dòng, `x` chọn, `Enter` mở drawer, `Esc` đóng.
8. Trạng thái bảng: skeleton khi tải, EmptyState có CTA khi rỗng, dòng lỗi sync có nền đỏ nhạt.

## 5. Spec từng màn hình

### 5.1 Dashboard
- Filter đầu trang: khoảng thời gian (mặc định 30 ngày, GMT+7) + nhân viên + shop.
- Hàng 1 — **KPI vận hành** (khác DoctorX: ưu tiên việc phải làm): Đơn cần xử lý hôm nay · Đơn quá hạn · Chat chưa trả lời · Listing lỗi đồng bộ. Mỗi card click được → nhảy thẳng tới danh sách đã lọc sẵn.
- Hàng 2 — **KPI kinh doanh**: Doanh thu · Lợi nhuận ròng (ghi chú "tạm tính" nếu dữ liệu chưa đủ) · Số đơn · Giá trị đơn TB; delta % so kỳ trước.
- Hàng 3: chart Doanh thu & Lợi nhuận theo ngày · donut đơn theo shop/kênh · pipeline xử lý đơn (Chưa xử lý → Hàng đợi → Đã gửi NCC → Đang sản xuất → Hoàn tất → Thất bại, mỗi bước click được).
- Hàng 4: Đơn mới nhất (8 dòng) · **Leaderboard nhân viên** (doanh thu + số đơn xử lý + tốc độ phản hồi chat) · feed đồng bộ listing gần nhất.
- Banner cảnh báo cấu hình khi có (shop chưa gán người phụ trách, shop mất kết nối, COGS phủ thấp).

### 5.2 Đơn hàng
- **Tab trạng thái kèm số đếm**, thêm nhóm SLA lên đầu: `Quá hạn · Đến hạn hôm nay · Chưa xử lý · Chờ giao · Đã gửi hàng · Trả hàng/Case · Hoàn tất · Đã hủy · Tất cả`.
- Cột: Mã đơn (+ copy) · Shop (icon kênh + mã nội bộ) · Sản phẩm (ảnh 40px + "1x Tên" + biến thể) · SL · Khách (tên + bang/nước) · Tổng tiền · **Lợi nhuận ước tính** · **Hạn ship (đếm ngược, đỏ khi <24h)** · **Người phụ trách (avatar)** · Trạng thái · Cập nhật.
- Bulk: gán người phụ trách · xử lý/gửi NCC · in vận đơn/nhập tracking CSV · xuất CSV · hủy.
- Công cụ: bật/tắt Auto-Fulfill theo shop (hiển thị x/y shop đang bật) · Đồng bộ lại đơn cũ.
- **Chi tiết đơn** (giữ cấu trúc 2 cột như DoctorX, bổ sung):
  - Trái: Items · Thông tin từ kênh (lý do giữ tiền eBay…) · **P&L per-order**: tiền hàng, ship, thuế sàn thu, giảm giá → tổng nhận; người mua trả, phí sàn (ghi "tạm tính" hay "đã đối chiếu settlement"), chi phí sản xuất, **biên lợi nhuận** · **Timeline/audit**: mọi sự kiện (đồng bộ, đổi trạng thái, gửi NCC, nhắn khách) kèm ai + lúc nào + ghi chú nội bộ.
  - Phải: Người mua + địa chỉ (copy 1 click cả khối theo format NCC) · **SLA**: giao cho vận chuyển trước / giao đến trước, đếm ngược · Vận đơn (thêm/sửa tracking, trạng thái carrier) · **Người phụ trách + nút giao việc** · Đơn khác của cùng khách.
  - Header: Liên hệ người mua (mở Chat đúng thread) · Xử lý đơn (primary) · Hủy.

### 5.3 Chat (hộp thư hợp nhất)
- Layout 3 cột như DoctorX: danh sách hội thoại (filter kênh/shop/trạng thái/**người được gán**; badge chưa đọc; mark-all-read) · luồng tin · panel phải **đơn hàng & listing liên kết** (đủ P&L rút gọn, địa chỉ, tracking, nút mở đơn, nút đổi đơn liên kết).
- Bổ sung so với DoctorX:
  - **Gán hội thoại cho nhân viên** + trạng thái (Mở / Đang chờ khách / Đã xong) + tab "Của tôi".
  - **Câu trả lời mẫu (macros)**: thư viện template có biến `{buyer_name}` `{tracking}` `{order_id}`, gọi nhanh bằng `/`.
  - **AI gợi ý trả lời** dựa trên thread + dữ liệu đơn (nút "Soạn giúp", editable trước khi gửi).
  - **Ghi chú nội bộ** (màu vàng, không gửi cho khách) trong thread.
  - Đồng hồ **SLA phản hồi** trên mỗi hội thoại chưa trả lời.
  - Cảnh báo riêng cho tin hệ thống nguy hiểm: case, payment dispute, return request → tự tạo task.

### 5.4 Listing
- Tab: Tất cả · Đã kéo từ sàn · **Lỗi đồng bộ** (DoctorX giấu trong filter — kéo ra tab).
- Cột: ảnh + tiêu đề (+ thanh đếm ký tự 80) · Shop đã đăng (stack icon) · Template · SKU nội bộ · Giá (range) + giá vốn · Trạng thái sync · Cập nhật.
- Bulk: đồng bộ / đồng bộ lại · đổi template · sửa giá theo công thức (% / ±$ / đặt giá) · tiêu đề SEO (AI) · xóa phông nền (AI) · thay thế văn bản theo rule · kết thúc listing · xóa.
- **Chi tiết listing** tab: Tổng quan (tiêu đề/mô tả/tag, nút AI tiêu đề & AI mô tả, giải thích template-vs-listing) · Biến thể (ma trận size×màu, sửa inline giá/giá niêm yết/giá vốn/tồn, bulk theo công thức, ảnh theo màu) · Media · Fulfill Info (cảnh báo khi thiếu) · Trạng thái đồng bộ theo shop (kèm lỗi cụ thể + nút retry) · Chất lượng (AI chấm điểm + checklist sửa).
- **Template**: bảng blueprint theo kênh/danh mục (category, thuộc tính, bảng size, shipping, khung giá theo biến thể, mô tả mặc định), preset/ẩn/thùng rác, "dùng chung" toàn team.
- **Nhóm sản phẩm**: gộp nhiều listing thành 1 sản phẩm logic cho báo cáo; rule tự bắt listing mới vào nhóm.

### 5.5 Cửa hàng (tài khoản eBay)
- Bảng: Tên account + marketplace + badge kết nối · Mã nội bộ · **Người phụ trách** · Số dư khả dụng / đang giữ · Đơn 30 ngày · Listing đã đồng bộ · Lần sync cuối.
- Menu dòng: kéo sản phẩm · đồng bộ lại · múi giờ shop · mở trang sàn · **giao phụ trách & quyền truy cập** · auto-fulfill · gỡ.
- **Trang "Sức khỏe tài khoản"** (mới — DoctorX không có): mỗi account 1 card: trạng thái kết nối/token, tiền đang bị giữ + lý do, case/dispute mở, return rate, cảnh báo hiệu suất seller, ngày hết hạn OAuth → đây là màn hình phòng rủi ro khóa account.

### 5.6 Tài chính
- **Settlement**: KPI gộp/thực nhận/khấu trừ/số đơn đã quyết toán; bảng số dư theo shop (khả dụng / đang giữ, số âm đỏ); import + đối chiếu sao kê eBay; đánh dấu đơn "đã đối chiếu".
- **Báo cáo lãi lỗ theo nhân viên/shop**: bảng Đơn · Doanh thu · Thuế · COGS · Ship · Phí sàn · Lợi nhuận · Biên %; hàng "Unassigned" + banner nhắc gán người; **luôn kèm banner độ phủ dữ liệu** ("x% đơn có giá vốn, y% có phí sàn đối chiếu").
- **COGS**: độ phủ %, danh sách "cần nhập giá vốn" sort theo doanh thu, sổ giá vốn effective-dated (sửa hôm nay không ghi đè tháng đã chốt), import CSV.
- **Số dư & Payout**: tổng hợp tiền toàn hệ thống: tổng số dư · đang giữ · khả dụng rút; theo shop; nút sync.

### 5.7 Phân tích
- Tab: Tổng quan · Theo shop · Sản phẩm bán chạy (theo nhóm sản phẩm) · Khu vực · **Hiệu suất nhân viên** (đơn xử lý, thời gian xử lý TB, chat đã trả lời, thời gian phản hồi TB, doanh thu phụ trách) · Doanh số sản phẩm. Filter chung thời gian/kênh/shop/nhân viên, xuất CSV mọi bảng.

### 5.8 Nhân sự & Phân quyền
- Bảng thành viên: tên/email · vai trò · trạng thái · số shop truy cập · hoạt động gần nhất; mời qua email nội bộ; đổi vai trò / vô hiệu hóa / xóa.
- **Ma trận quyền theo module** (thay 4 role cứng của DoctorX): mỗi vai trò = tập quyền per-module (Đơn: xem/xử lý; Chat: xem/trả lời; Listing: xem/sửa/đồng bộ; Tài chính: xem; Quản trị: full) × **phạm vi shop**. Có 3 preset sẵn: Quản lý (full) · Vận hành (đơn+chat+listing theo shop được gán) · Kế toán (tài chính + báo cáo, read-only vận hành).
- **Việc của tôi**: trang tổng hợp mọi thứ được gán cho user hiện tại (đơn, hội thoại, task từ cảnh báo), sort theo deadline.

### 5.9 Cảnh báo & Audit
- **Quy tắc cảnh báo**: rule theo sự kiện (đơn trễ sau N giờ, return/dispute mở, shop mất kết nối, số dư bị giữ tăng, listing sync lỗi hàng loạt) × kênh gửi (Email / **Telegram** / push trình duyệt) × template nội dung chỉnh được + nút gửi thử. (Telegram là kênh chính cho team VN.)
- **Nhật ký hệ thống**: bảng audit toàn cục: thời gian · người · hành động · đối tượng (link) · chi tiết trước/sau; filter theo người/loại/đối tượng.

## 6. Những gì CẮT BỎ so với DoctorX (nội bộ không cần)

- Bảng giá, Hóa đơn, gói Pack/slot shop, giới hạn ghế, nút "Nâng cấp gói", card gói ở sidebar.
- Multi-tenant switcher; chuyển ngôn ngữ (chỉ tiếng Việt); trang marketing.
- Public API + API keys + docs (nếu sau này cần tích hợp thì thêm API nội bộ đơn giản, không cần scope/billing).
- Lịch Ecom, POD & Drops marketplace, Khuyến mãi TikTok (Giảm giá/Flash Deal), CrawlBot extension — **chỉ thêm lại nếu team thực sự dùng**; mặc định bỏ để UI gọn.
- Kho hàng (nếu mô hình là dropship/POD thuần thì không cần màn kho riêng).

## 7. Quy ước UX bắt buộc (checklist review mỗi màn hình)

- [ ] Có PageHeader + 1 câu mô tả nghiệp vụ.
- [ ] Dùng DataTable chuẩn (mục 4), không tự chế bảng.
- [ ] Mọi trạng thái dùng StatusBadge với bảng màu cố định (mục 2.1).
- [ ] Tiền: tabular-nums, căn phải, âm màu đỏ; % kèm dấu ±.
- [ ] Thời gian: tương đối + tooltip tuyệt đối GMT+7; deadline có đếm ngược.
- [ ] Empty state có giải thích + CTA; loading có skeleton; lỗi có hướng dẫn sửa.
- [ ] Hành động phá hủy có ConfirmDialog nêu rõ hậu quả.
- [ ] Số liệu ước tính ghi nhãn "tạm tính"; báo cáo thiếu dữ liệu có WarningBanner nói thiếu gì + link sửa.
- [ ] Thao tác nhiều bước có toast kết quả (thành công/thất bại từng phần: "Đồng bộ 18/20 listing, 2 lỗi — xem chi tiết").
- [ ] Mọi mutation ghi vào audit log.
- [ ] Responsive tối thiểu 1280px thoải mái, 1024px không vỡ; dark mode hoạt động.

## 8. Roadmap thực thi cho AI Code (theo thứ tự)

1. **Nền tảng**: design tokens + dark mode + bộ component mục 2.2; layout sidebar/header + ⌘K; **DataTable chuẩn** (kèm saved views, bulk bar, drawer).
2. **Đơn hàng**: danh sách theo spec 5.2 (tab SLA, cột lợi nhuận + hạn ship + người phụ trách) → chi tiết đơn (P&L + timeline audit + giao việc).
3. **Chat**: 3 cột + panel đơn liên kết → gán hội thoại + macros + ghi chú nội bộ (AI gợi ý trả lời làm sau).
4. **Listing**: danh sách + bulk actions + chi tiết (biến thể inline edit, trạng thái sync per-shop) + Template.
5. **Phân công & nhân sự**: ma trận quyền + "Việc của tôi" + leaderboard trên dashboard.
6. **Tài chính**: COGS → Settlement/đối chiếu → Báo cáo lãi lỗ (kèm banner độ phủ dữ liệu).
7. **Cảnh báo (Telegram/Email) + Sức khỏe tài khoản + Audit log toàn cục**.
8. **Đánh bóng**: phím tắt, AI (tiêu đề/mô tả/gợi ý chat/chấm điểm listing), phân tích nâng cao.

> Mẹo giao việc cho AI Code: mỗi lần chỉ yêu cầu 1 mục roadmap, đính kèm mục 2 + 4 + 7 (design system, DataTable, checklist) làm ngữ cảnh cố định; sau mỗi màn hình yêu cầu tự rà lại theo checklist mục 7 trước khi báo xong.
