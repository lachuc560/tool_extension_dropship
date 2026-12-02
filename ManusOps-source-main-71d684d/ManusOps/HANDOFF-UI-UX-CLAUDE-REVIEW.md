# HANDOFF UI/UX CHÍNH THỨC CHO AI CODE — MANUSOPS

**Ngày tạo:** 2026-09-03  
**Phạm vi:** review và sửa UI/UX toàn bộ web app + Chrome Extension  
**Source of truth:** source snapshot đi cùng handoff này  
**Ngôn ngữ giao diện:** tiếng Việt

## 1. Context và mục tiêu

**Design intent:** dashboard SaaS B2B nhiều dữ liệu, clean, modern, dễ đọc, vận hành
nhanh; dùng Ant Design làm nền tương tác, học DoctorX ở mật độ thông tin và phân cấp,
nhưng giữ nhận diện ManusOps và không sao chép thương hiệu đối thủ.

Các “design dial” đã chốt:

- `DESIGN_VARIANCE: 3/10` — cấu trúc ổn định, ít bất đối xứng.
- `MOTION_INTENSITY: 3/10` — micro-interaction nhẹ, không trang trí phô trương.
- `VISUAL_DENSITY: 8/10` — nhiều dữ liệu nhưng không giảm khả năng đọc.

“Khớp” trong yêu cầu này nghĩa là:

1. Các trang cùng dùng một typography, spacing, radius, màu semantic và control height.
2. Cùng một loại dữ liệu phải dùng cùng component và trạng thái ở mọi nơi.
3. Các workflow quan trọng có phân cấp thị giác nhất quán từ danh sách → chi tiết → hành động.
4. Light/dark, desktop/tablet và các trạng thái loading/empty/error đều có chất lượng tương đương.

AI phải **audit trước, sửa sau**. Không redesign từ đầu khi primitive hiện có đã giải quyết
được vấn đề. Mọi sửa đổi phải ưu tiên component/token dùng chung trước CSS riêng từng trang.

## 2. Ràng buộc bắt buộc

- Đọc `AGENTS.md` và `HANDOFF-AI-REVIEW.md` trước file này.
- Giữ nguyên route, API, DTO, quyền, query/mutation, business logic và data flow.
- Không xóa chức năng hiện có để làm giao diện gọn hơn.
- AI chỉ đề xuất; nhân viên duyệt và áp dụng.
- Chỉ cho chọn shop sau khi ảnh Cloudflare + AI hoàn tất và người dùng duyệt.
- Listing được tạo ở trạng thái nháp; không tự publish eBay.
- Không bịa metric, trend, chart, progress hoặc trạng thái thành công.
- Không thêm Tailwind, shadcn hoặc một design system thứ hai.
- Không dùng emoji làm icon hệ thống. Dùng Phosphor Icons hoặc icon Ant phù hợp.
- Không đưa LotusBay hoặc Williams Sonoma trở lại UI.
- Không hiển thị secret, token hoặc dữ liệu cá nhân nhạy cảm trong screenshot/log.
- Working tree của source gốc có thay đổi chưa commit; không reset hoặc checkout đè.

## 3. Nền UI hiện có — không được viết lại mù

Stack frontend:

- React 19, TypeScript 6, Vite 8.
- Ant Design 6.6.2.
- TanStack Query cho server state.
- Plus Jakarta Sans Variable.
- Phosphor Icons.
- CSS variables trong `frontend/src/tokens.css`.
- CSS component/layout trong `frontend/src/index.css` và `frontend/src/features/tasks/tasks.css`.

Primitive đã có:

| Component | Vai trò | Quy tắc |
|---|---|---|
| `DesignSystemProvider` | Đồng bộ Ant theme với light/dark | Không tạo ConfigProvider riêng từng trang |
| `AppSelect` | Wrapper Ant Select, tương thích handler cũ | Không quay lại native `<select>` |
| `MetricCard` | KPI có icon, metric, helper, trend thật | Không tự sinh trend |
| `SourceIdentity` | Tên đầy đủ + accent nguồn | Không chỉ dùng chữ viết tắt hoặc màu |
| `TableShell` | Sort client, pagination, footer | Giữ `aria-sort`, caption và điều khiển trang |
| `FilterChip` | Filter multi-select | Trạng thái chọn phải rõ bằng text + state semantic |
| `RowMenu` | Hành động phụ theo dòng | Không nhồi nhiều nút vào mỗi row |
| `InfoPanel` | Hướng dẫn/cảnh báo theo ngữ cảnh | Nội dung ngắn, có hướng xử lý |
| `ConfirmDialog` | Xác nhận hành động nguy hiểm | Quản lý focus, Escape và nút danger rõ |
| `BulkPushPanel` | Product × shop → listing nháp | Luôn hiển thị số cặp và kết quả riêng |
| `TaskCard/Composer/DetailDrawer` | Task List/Kanban/workflow | Không thay đổi workflow nghiệp vụ |

Audit tại thời điểm tạo handoff:

- Không còn native `<select>` trong `frontend/src/**/*.tsx`.
- Không có màu hex/rgb hardcode trực tiếp trong TSX.
- Có 16 file TSX dùng inline style; chỉ chuyển sang class/token khi đó là style trình bày
  lặp lại. Inline style dữ liệu động hợp lý được giữ.
- `frontend/src/index.css` lớn; khi sửa phải gom theo primitive/section, không thêm selector
  vá chồng chéo ở cuối file nếu đã có class nguồn.

## 4. Design tokens và foundation

### 4.1 Typography

| Vai trò | Token | Cỡ / line-height | Weight đề xuất |
|---|---|---:|---:|
| Page title / H1 | `--font-h1`, `--line-h1` | 24 / 32px | 700–750 |
| Section title / H2 | `--font-h2`, `--line-h2` | 20 / 28px | 650–700 |
| Body chính | `--font-base`, `--line-base` | 16 / 24px | 400–550 |
| UI compact / table / control | `--font-compact`, `--line-compact` | 14 / 20px | 450–650 |
| Metadata / helper | `--font-note`, `--line-note` | 12 / 18px | 450–650 |

Quy tắc:

- Nội dung chính không nhỏ hơn 14px; 12px chỉ dùng cho metadata/helper.
- Mỗi trang đúng một `h1`; heading không nhảy cấp.
- Số KPI/tiền dùng `font-variant-numeric: tabular-nums`.
- Không dùng uppercase dài cho body. Eyebrow ngắn được uppercase với tracking nhẹ.
- Tránh text xám nhạt trên nền xám. Secondary text vẫn phải đọc được ở 100% zoom.

### 4.2 Color semantic

| Vai trò | Light | Dark |
|---|---|---|
| Canvas | `#f5f7fa` | `#0e131d` |
| Surface | `#ffffff` | `#171f2d` |
| Text primary | `#182033` | `#edf2f8` |
| Text secondary | `#475467` | `#c6cfdd` |
| Text tertiary | `#667085` | `#a7b2c3` |
| Border | `#e3e7ee` | `#2a3547` |
| Primary accent | `#2f63d7` | `#79a7ff` |

Semantic tone:

- Blue: thông tin/tổng số/navigation.
- Green: thành công/active/doanh thu hoàn tất.
- Amber: đang chờ/tạm tính/cần chú ý.
- Red: lỗi/quá hạn/nguy hiểm.
- Violet: hiệu suất/AI/revenue khi cần tách khỏi trạng thái success.

Màu chỉ bổ trợ, không được là dấu hiệu duy nhất. Status luôn có label hoặc icon semantic.

Platform accent chỉ dùng ở icon, badge, border hoặc tint nhỏ:

- Amazon `--source-amazon`
- AliExpress `--source-aliexpress`
- Walmart `--source-walmart`
- eBay `--source-ebay`
- Etsy `--source-etsy`
- Zoro `--source-zoro`
- Staples `--source-staples`
- Website `--source-website`

Không tô cả card/table row bằng màu brand.

### 4.3 Spacing, radius, size và motion

- Spacing scale: 4, 8, 12, 16, 20, 24, 32, 40px.
- Radius: 6px nhỏ, 8px control, 12px card/drawer section, pill chỉ cho badge/status.
- Control chuẩn: 40px; compact: 36px; control lớn: 44px.
- Table row: 42px compact, 50px row có nhiều metadata.
- Sidebar: 248px; topbar: 56px.
- Motion: 120ms nhanh, 180ms chuẩn, 240ms panel; dùng easing token hiện có.
- `prefers-reduced-motion: reduce` phải tắt chuyển động không thiết yếu.
- Không animate width/height của layout lớn và không dùng transform gây rung row/card.

## 5. Quy tắc component

### 5.1 Page shell và visual hierarchy

Mỗi page phải có:

1. Breadcrumb khi sâu từ ba cấp hoặc cần định hướng workspace.
2. Một H1 24px.
3. Subtitle ngắn giải thích trang làm gì, không lặp lại H1.
4. Primary action nằm bên phải header; hành động phụ vào group/overflow.
5. Toolbar/filter nằm gần dữ liệu mà nó điều khiển.
6. Empty/error/loading nằm trong cùng vùng dữ liệu, không để khoảng trắng trống vô nghĩa.

Không dùng một grid các card giống hệt nhau nếu nội dung có mức ưu tiên khác nhau.

### 5.2 Sidebar và topbar

- Sidebar gom nhóm: Tổng quan, Kinh doanh, Vận hành, Tài chính & Phân tích, Cài đặt.
- Item dùng icon + label đầy đủ; active mạnh hơn hover bằng tint, weight và indicator.
- Hover underline chạy trái → phải trong 150–250ms; không làm layout dịch chuyển.
- Badge chỉ dùng cho việc cần chú ý như unread/overdue; không badge mọi menu.
- Topbar giữ search, workspace/user và thông báo; không nhồi action riêng của page.
- Ở tablet, sidebar phải đóng/mở rõ và focus không đi vào menu đang ẩn.

### 5.3 Button, input, select và filter

- Một vùng chỉ có một primary CTA.
- Button phải có default/hover/focus-visible/active/disabled/loading.
- Icon-only button có `aria-label`, tooltip khi ý nghĩa không hiển nhiên và vùng bấm tối thiểu
  36×36 desktop; ở giao diện cảm ứng mở rộng hit target tới 44×44.
- Form luôn có label; placeholder không thay label.
- Error đặt cạnh field, nói rõ nguyên nhân + cách sửa; không chỉ toast chung chung.
- `AppSelect` full-width trong grid/form, tự search cho danh sách dài và không bị cắt dropdown.
- Filter được phản ánh vào URL khi flow hiện tại đã dùng search params; Back phải khôi phục trạng thái.

### 5.4 Card và KPI

- KPI gồm icon nhỏ, label, metric nổi bật, helper ngắn và trend chỉ khi có dữ liệu thật.
- Dùng tint 3–8%, border nhẹ; không gradient đậm, glow hoặc shadow nhiều lớp.
- Các card trong cùng row có baseline metric thẳng hàng.
- Zero thật hiển thị `0`; dữ liệu thiếu hiển thị `Chưa có` hoặc `—`, không đổi thành 0.
- Tối đa 4–6 KPI chính mỗi hàng desktop; phần phụ chuyển xuống section riêng.

### 5.5 Bảng dữ liệu

- Header dễ đọc, sticky khi bảng dài; sort button có `aria-sort`.
- Cột định danh và hành động phải rõ; hành động phụ vào `RowMenu`.
- Row có hover nhẹ, divider đủ tương phản và không zebra quá mạnh.
- Giá trị chính 14px; metadata 12px; tiền/counter căn phải và tabular.
- Missing value dùng `—` hoặc dot-empty đã chuẩn hóa, không tạo badge xám cho mọi ô.
- Footer luôn cho biết tổng dòng, số dòng/trang và trang hiện tại.
- Không để table làm tràn toàn page. Khi thiếu chỗ, dùng scroll bên trong `.tbl-wrap`, sticky
  cột định danh/action hoặc chuyển sang layout card ở màn hẹp.
- Filter/column picker không được làm thay đổi business query ngoài cơ chế hiện tại.

### 5.6 Status, badge và SourceIdentity

- Status có text rõ: Đang xử lý, Cần duyệt AI, Sẵn sàng listing, Lỗi, Đã hoàn thành…
- Không viết tắt tên platform. `SourceIdentity` phải hiển thị AliExpress, Amazon, Walmart,
  eBay, Etsy, Zoro, Staples hoặc Website đầy đủ.
- Brand color chỉ là accent; screen reader vẫn nhận được label nguồn.
- Warning/error có icon + text + recovery action khi có thể.

### 5.7 Drawer, dialog và toast

- Mở panel: focus vào heading/first meaningful control; đóng: trả focus về trigger.
- Escape đóng nếu không có thao tác chưa lưu. Có thay đổi chưa lưu thì hỏi xác nhận.
- Focus trap không được kẹt; sticky footer không che control đang focus.
- Nút danger cách primary/secondary đủ rõ.
- Toast dùng `aria-live="polite"`, không cướp focus, tự đóng sau khoảng 3–5 giây trừ lỗi cần xử lý.

### 5.8 Charts

- Trend theo thời gian: line/area; so sánh category: bar; không dùng donut cho nhiều hơn 5 nhóm.
- Legend nằm gần chart; tooltip hiển thị giá trị chính xác và truy cập được bằng keyboard khi chart tương tác.
- Không phân biệt series chỉ bằng màu; dùng label/line style/point shape.
- Có text summary hoặc bảng thay thế cho screen reader.
- Không render trục/chart rỗng khi chưa có dữ liệu; dùng empty/error/loading state thật.
- Format ngày, số và tiền theo locale; không hiển thị số thập phân vô nghĩa.

## 6. Checklist theo từng màn hình

### P0 — workflow quan trọng nhất

#### Dashboard POD/Dropship — `CatalogHubPage.tsx`

- KPI scan được trong 3–5 giây; label/metric/trend không cạnh tranh nhau.
- POD và Dropship tách bằng content/workspace, không đổi toàn bộ màu giao diện.
- Chart doanh thu/lợi nhuận/đơn có legend, tooltip, empty state và dữ liệu thật.
- Recent orders, pipeline và activity ưu tiên theo tần suất vận hành.
- Không để dashboard là một lưới card đều nhau với quá nhiều khoảng trắng.

#### Task — `MyWorkPage.tsx`, `frontend/src/features/tasks/*`

- Giữ hai chế độ Danh sách/Kanban; mặc định Kanban hiện tại được giữ nếu không có bằng chứng UX ngược lại.
- Board gồm các trạng thái thật, card có title, deadline, priority, department, assignee và nguồn liên kết.
- Kanban được phép scroll ngang trong vùng board; List là phương án không phụ thuộc kéo ngang.
- Hai workflow phải đọc rõ:
  - Support báo vấn đề đơn → Fulfillment kiểm tra xưởng → trả kết quả cho Support.
  - Support phát hiện tài khoản eBay lỗi → Tài Nguyên xử lý → trả nguyên nhân/cách xử lý.
- Composer và drawer phải gọn, không mất dữ liệu khi đóng nhầm, validation gần field.
- Overdue/Urgent không chỉ dùng màu đỏ; có text/icon và thứ tự ưu tiên hợp lý.

#### Crawler + Extension — `CrawlerPage.tsx`, `extension/popup.*`

- Giải thích rõ Extension chỉ crawl/import; Cloudflare + AI xử lý trên server.
- POD/Dropship và platform nhận diện rõ, tên đầy đủ, không viết tắt khó hiểu.
- Popup khoảng 400–430px phải có preview, kết nối, source, ảnh, giá, variants/item specifics,
  một CTA chính và error recovery.
- Không chọn shop trong Extension. Shop chỉ xuất hiện trong Kho sản phẩm sau khi ready/reviewed.
- Settings kỹ thuật dùng progressive disclosure; API key không lộ ngoài field cần thiết.

#### Kho nguồn → Kho sản phẩm → Listing

Files: `SourceProductsPage.tsx`, `SourceProductDetailPage.tsx`, `ProductsPage.tsx`,
`ProductDetailPage.tsx`, `ListingsPage.tsx`, `ListingDetailPage.tsx`, `BulkPushPanel.tsx`.

- Người dùng luôn biết đang ở Snapshot nguồn, Sản phẩm đang xử lý, Cần duyệt hay Ready.
- Product detail so sánh bản gốc/AI rõ; CTA “Duyệt & áp dụng” không lẫn với Save thủ công.
- Readiness guard giải thích vì sao chưa chọn được shop và cách xử lý tiếp.
- Bulk panel hiển thị `N sản phẩm × M shop = X listing nháp`, policy theo shop và lỗi theo cặp.
- Tạo Draft và Publish là hai hành động khác nhau về wording, vị trí và xác nhận.

#### Orders + Order Detail — `OrdersPage.tsx`, `OrderDetailPage.tsx`

- Hàng dữ liệu ưu tiên status, order/buyer/item, total, deadline/fulfillment và action.
- Filter nhiều điều kiện vẫn scan được; active filter có thể bỏ từng cái.
- Order detail nhóm Thông tin khách, Sản phẩm, Thanh toán, Vận chuyển, Timeline và Task liên quan.
- Trạng thái thiếu dữ liệu settlement/tracking phải trung thực, không hiển thị success giả.

#### Inbox — `InboxPage.tsx`

- Bố cục ba vùng list/conversation/context không làm vùng chat quá hẹp.
- Unread, selected, buyer/eBay/system và shop được phân biệt bằng text + icon/state.
- AI reply là draft; CTA gửi phải tách khỏi CTA tạo đề xuất.
- Ghi chú nội bộ không thể nhầm với tin gửi buyer.
- Panel order liên kết phải scan nhanh và không làm mất scroll/focus conversation.

### P1 — quản trị và tài chính

#### Finance — `FinancePage.tsx`

- Revenue, payout, COGS, fee, refund và profit dùng format/semantic nhất quán.
- Dữ liệu ước tính có amber banner + độ phủ + hướng khắc phục.
- Số âm dùng màu danger và dấu âm; không chỉ dựa vào màu.
- Bảng và chart cùng dùng một định nghĩa metric từ backend.

#### Stores/Account Health — `EbayAccountsPage.tsx`, `AccountHealthPage.tsx`

- Status kết nối/token/sync/health có label và hành động tiếp theo rõ.
- Balance/held/available phân cấp đúng; không biến mọi con số thành KPI card.
- Connect/Reconnect/Disconnect phải phân biệt primary/danger và có confirmation phù hợp.

#### Users/Teams/Settings/Audit/Notifications

Files: `UsersPage.tsx`, `TeamsPage.tsx`, `SettingsPage.tsx`, `AuditLogsPage.tsx`,
`NotificationsPage.tsx`, `AlertRuleEditor.tsx`.

- Role, team, shop assignment và permission scan được ở table/form.
- Secret mới tạo chỉ hiện một lần và có trạng thái copy rõ.
- Audit log ưu tiên actor/action/entity/time; metadata dài dùng drawer/expand.
- Notification/alert rule có trạng thái enabled/channel/event rõ và validation gần field.
- Không đưa Telegram/email/browser push vào UI như tính năng hoạt động khi chưa được triển khai.

### P2 — auth và màn phụ

#### Login — `LoginPage.tsx`

- Tập trung đăng nhập; không marketing quá mức.
- Label, autocomplete, password manager, show/hide password, paste và error state hoạt động.
- Không tiết lộ môi trường/credential nhạy cảm.

#### Templates/AI Studio — `TemplatesPage.tsx`, `AiJobsPage.tsx`

- Template table compact, tên/loại/channel/usage/status phân cấp rõ.
- Biến template dễ đọc bằng mono style hợp lý.
- AI luôn được gọi là đề xuất/bản nháp; không dùng wording khiến người dùng tưởng đã tự áp dụng.

## 7. Responsive và adaptive behavior

Test tối thiểu tại 390, 768, 1024 và 1440px; thêm 320px cho Login và Extension nếu hợp lý.

- 1440px: hiển thị mật độ đầy đủ, không kéo dài paragraph quá rộng.
- 1024px: sidebar có thể collapse/drawer; toolbar wrap có trật tự; bảng ưu tiên cột chính.
- 768px: page action không đè title; drawer/dialog vừa viewport; chart giảm tick/legend hợp lý.
- 390px: section xếp một cột; sticky/fixed element không che nội dung hoặc focus.
- Không có horizontal scroll ở cấp page. Table/Kanban chỉ được scroll trong container riêng có dấu hiệu rõ.
- Back navigation giữ filter, page và scroll khi cơ chế hiện tại cho phép.

## 8. Accessibility acceptance criteria

- WCAG 2.2 AA cho luồng chính.
- Normal text contrast tối thiểu 4.5:1; large text/UI graphic tối thiểu 3:1 theo vai trò.
- Tất cả action dùng được chỉ bằng keyboard; thứ tự Tab khớp thứ tự nhìn.
- `:focus-visible` hiện rõ và không bị sticky header/footer/toast che hoàn toàn.
- Icon-only control có accessible name; decorative icon có `aria-hidden`.
- Toggle/chip/tab công bố `aria-pressed`, `aria-selected` hoặc `aria-expanded` phù hợp.
- Table sort công bố `aria-sort`; dialog/drawer quản lý focus và Escape.
- Loading dùng `aria-busy` hoặc status phù hợp; error/toast được screen reader nhận biết.
- Color không là tín hiệu duy nhất.
- `prefers-reduced-motion` được tôn trọng.
- Chart có text summary hoặc dữ liệu thay thế.

## 9. Content và tone

- Tiếng Việt ngắn, chuyên nghiệp, trực tiếp và có hành động tiếp theo.
- Giữ các thuật ngữ quen thuộc: eBay, listing, SKU, POD, Dropship, Cloudflare, AI, item specifics.
- Dùng “cửa hàng” trong câu; “shop” chỉ dùng khi người dùng đã quen hoặc trong CTA ngắn đã thống nhất.
- Tên platform viết đầy đủ: AliExpress, Amazon, Walmart, eBay, Etsy, Zoro, Staples.
- Error tốt: `Không tải được đơn hàng. Kiểm tra kết nối rồi thử lại.`
- Error không đạt: `Có lỗi xảy ra.`
- Dữ liệu thiếu: `Chưa có dữ liệu`, `Chưa đồng bộ` hoặc `—` tùy ngữ cảnh; không dùng `0` giả.
- Không trộn tiếng Anh như `Total items`, `Not converted`, `Active` trong UI người dùng.

## 10. Anti-pattern bị cấm

- Purple/indigo cho mọi thứ hoặc gradient dày kiểu giao diện AI generic.
- Card bo tròn quá lớn, shadow nặng, glow hoặc glassmorphism khắp dashboard.
- Mỗi page tự hardcode màu/font/radius/control khác nhau.
- Chữ body/table quá nhỏ để nhét thêm dữ liệu.
- Badge/pill cho mọi giá trị khiến table thành “vườn thuốc”.
- Action chỉ xuất hiện khi hover hoặc chỉ có icon không label/tooltip.
- `div onClick` thay cho button/link semantic.
- Empty state là một khoảng trắng lớn không hướng dẫn.
- Spinner toàn trang cho mọi request nhỏ; chart trống khi loading.
- Tự tính finance ở frontend hoặc dựng trend/chỉ số không có từ API.
- Đổi layout lớn nhưng không chụp before/after và không test secondary screens.

## 11. Trình tự AI phải thực hiện

### Bước 1 — Audit có bằng chứng

1. Chạy app local với dữ liệu seed an toàn, không dùng production để thử UI.
2. Chụp baseline light/dark cho các flow P0.
3. Lập bảng inconsistency theo `Component / Trang / Mức độ / Token hoặc primitive cần dùng`.
4. Chia lỗi thành:
   - P0: workflow khó dùng, text khó đọc, focus/overflow, hành động dễ nhầm.
   - P1: component/token không thống nhất.
   - P2: polish nhỏ không ảnh hưởng thao tác.

### Bước 2 — Sửa foundation trước

1. Chỉnh `tokens.css` và `designSystemTheme.ts` nếu lỗi lặp toàn hệ thống.
2. Chỉnh primitive dùng chung.
3. Chỉ sau đó sửa page-specific CSS/markup.
4. Không đổi handler hoặc API để giải quyết lỗi thị giác.

### Bước 3 — Sửa theo workflow

Thực hiện theo thứ tự P0 → P1 → P2 ở mục 6. Sau mỗi nhóm, mở lại ít nhất năm màn phụ
để phát hiện regression do CSS dùng chung.

### Bước 4 — Edge states và responsive

Test dữ liệu rỗng, một dòng, nhiều dòng, title dài, lỗi API, loading, disabled, quyền hạn chế,
light/dark và bốn viewport chuẩn.

### Bước 5 — Verify và bàn giao

```bash
cd frontend
npm ci
npm run lint
npm test -- --run
npm run build

rg -n '<select' src -g '*.tsx'
rg -n '#[0-9A-Fa-f]{3,8}|rgb\(' src -g '*.tsx'
```

Hai lệnh `rg` phải không tìm thấy native select hoặc raw color trong TSX, trừ trường hợp
được giải thích rõ bằng dữ liệu động không thể chuyển thành token.

Nếu đụng backend/API dù ngoài dự kiến:

```bash
cd ..
dotnet test EbayManager.slnx --no-restore
```

Browser QA:

- Không có console error mới.
- Test keyboard đầy đủ trên Login, Task, Product review, Bulk listing, Orders, Inbox và Settings.
- Chụp before/after cùng viewport, cùng dữ liệu, light + dark cho màn P0 đã sửa.
- Không seed production; xóa dữ liệu seed local sau QA.

## 12. Báo cáo AI phải trả lại

1. Các inconsistency đã phát hiện, xếp P0/P1/P2.
2. Component/token đã chỉnh và trang được hưởng lợi.
3. Native/one-off component đã thay bằng primitive nào.
4. Kết quả lint/test/build với số test thực tế.
5. Viewport, light/dark và luồng keyboard đã test.
6. Screenshot before/after cho P0.
7. File đã sửa.
8. Việc cố ý không làm vì phụ thuộc business logic/API/credential.

Không báo “xong UI/UX” chỉ vì build xanh. Hoàn thành chỉ khi workflow P0 đã được kiểm tra
trực quan và tương tác bằng dữ liệu thực tế an toàn.

