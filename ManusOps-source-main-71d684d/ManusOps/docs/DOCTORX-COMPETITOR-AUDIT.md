# Nghiên cứu đối thủ DoctorX cho Manus Hub

Ngày cập nhật: 29/08/2026  
Phạm vi: 12 ảnh giao diện DoctorX, mã nguồn frontend/backend hiện tại của Manus Hub, các luồng eBay đang có trong dự án.

## Kết luận điều hành

DoctorX mạnh ở cách gom toàn bộ vận hành thương mại điện tử vào một hệ thống dữ liệu dày: cửa hàng, sản phẩm, bài đăng, đơn hàng, chat, đối soát, lợi nhuận, nhân sự, crawler và cảnh báo. Giao diện không có kỹ thuật thị giác đặc biệt khó sao chép. Giá trị chính nằm ở cấu trúc thông tin, mối liên hệ giữa dữ liệu và các luồng xử lý.

Manus Hub không nên sao chép nguyên sản phẩm. Hướng đúng là:

1. Học cấu trúc nghiệp vụ, bảng dữ liệu, filter, cảnh báo và panel ngữ cảnh.
2. Giữ phạm vi eBay-only, hai workspace POD Studio và DS Ops, quyền người dùng hiện tại và cơ chế con người phê duyệt.
3. Loại bỏ subscription, quota shop, nâng cấp gói, flash deal, marketing đa kênh và auto-fulfillment.
4. Làm UI trực tiếp trong code hiện có để dùng API thật, RBAC thật, trạng thái loading/error thật và responsive thật.
5. Chỉ dùng Stitch như công cụ tạo thêm phương án hình ảnh khi cần, không dùng Stitch làm nguồn code chính.

## Design read

Đây là hệ thống B2B nội bộ cho người vận hành eBay, quản lý, kế toán và nhân viên hỗ trợ. Ngôn ngữ thiết kế phù hợp là enterprise data-dense, sáng, rõ, ít chuyển động, ưu tiên tốc độ quét dữ liệu.

- Design variance: 3/10.
- Motion intensity: 2/10.
- Visual density: 9/10 trên desktop, 6/10 trên mobile.
- Nền tảng thiết kế: custom semantic tokens theo Ant/enterprise patterns, React components hiện có, Phosphor Icons, bảng dữ liệu có phân trang phía server.
- Tông cảm xúc: tin cậy, bình tĩnh, thực dụng, không trang trí quá mức.

## 1. Hệ thống UI của đối thủ

### App shell

- Sidebar cố định khoảng 248-256px, chia nhóm nghiệp vụ và có menu lồng nhau.
- Topbar cao khoảng 56px gồm breadcrumb, thanh tìm kiếm toàn cục, organization, ngôn ngữ và thông báo.
- Canvas xám rất nhạt, surface trắng, đường viền 1px, shadow nhẹ.
- H1 28-32px, body 13-14px, header bảng 12-13px.
- Radius chủ yếu 8-12px. Trạng thái và filter chip dùng pill.
- Màu chính: navy đậm cho chữ, xanh lá cho thành công/hành động chính, xanh dương cho biểu đồ, amber cho cảnh báo, đỏ cho lỗi hoặc số âm.

### Cấu trúc trang phổ biến

```text
Breadcrumb/topbar
Tiêu đề + câu mô tả + nút thông tin
Tab hoặc filter theo ngữ cảnh
KPI hoặc cảnh báo dữ liệu
Toolbar tìm kiếm/filter/column/export/action
Bảng hoặc biểu đồ chính
Phân trang và tổng số bản ghi
```

### Bảng dữ liệu

- Dùng bảng là bề mặt làm việc chính, không chỉ để đọc.
- Cột đầu chứa nhận diện bản ghi, cột cuối chỉ có một menu ba chấm.
- Có sort, search, filter chip, column chooser, import/export và pagination.
- Dữ liệu phụ được đặt dưới tên chính để giảm số cột.
- Money và quantity căn phải; trạng thái dùng badge có chữ.
- Bảng được thiết kế cho hàng chục nghìn bản ghi, ví dụ trang Sản phẩm hiển thị tổng 60.020 dòng.

### KPI và biểu đồ

- Dashboard dùng 6 KPI: đơn hàng, doanh thu, lợi nhuận, giá trị đơn trung bình, tỷ lệ xử lý và lượt đồng bộ listing.
- Analytics dùng 4 KPI và hai biểu đồ chính: xu hướng theo thời gian, ngày bận rộn nhất.
- Finance dùng KPI trước, sau đó mới tới cảnh báo coverage và bảng chi tiết.
- Điểm tốt: KPI có giải thích bên dưới, không chỉ có con số.
- Điểm chưa tốt: một số KPI quá hẹp, chữ dài dễ bị cắt; gradient xanh nhạt ở mọi card làm màu mất ý nghĩa.

## 2. Bản đồ tính năng từ 12 ảnh

| Module | Chức năng quan sát được | Giá trị nên áp dụng |
| --- | --- | --- |
| Tài khoản & Phân quyền | Tìm thành viên, lọc role/state, mời thành viên, trạng thái hoạt động, số shop được gán, hoạt động gần nhất, row actions | Member directory, invite flow, store scope, recent activity, bảo vệ System Admin cuối cùng |
| Tích hợp | Email, Telegram, browser push, enable/disable, test notification, alert rule, template cảnh báo, tab AI/Fulfillment/General | Notification channels, test connection, rule engine, cấu hình tách theo nhóm |
| CrawlBot | Tải extension, tạo/revoke token, token scope, last used, expiration, hướng dẫn cài đặt, danh sách nguồn được hỗ trợ | Extension access, API key lifecycle, hướng dẫn từng bước, hiển thị khả năng crawl theo nguồn |
| Phân tích | Overview, theo kênh, sản phẩm, cửa hàng, khu vực, nhân viên, doanh số sản phẩm; period/store/staff filters; CSV | Analytics theo tab, filter lưu trong URL, chart + ranked table, export theo ngữ cảnh |
| Báo cáo doanh thu | Doanh thu, lợi nhuận, margin, orders, coverage warnings, P&L theo seller và channel | Lợi nhuận phải kèm coverage; có Unassigned row; link trực tiếp tới nơi sửa COGS/matching |
| Template | Search, filter, preset/hidden/trash, import, create, variants, price range, COGS, usage count, creator, update | POD template library, visibility state, usage impact, import/export, row menu |
| Settlement | Gross/net/deduction/settled orders, pending balances per store, settlement list, masked payout account, pull/export/columns | Balance explanation, per-store money, payout batch, source label, masked sensitive data |
| Chat | Conversation filters, sync, unread, buyer/system messages, state, linked order, linked listing, money, buyer, address, image attachment, reply | 3-column inbox, order context, system/buyer separation, macros/AI draft, human send |
| Cửa hàng | Connection status, code, owner, creator, balances, product/order/listing counts, last sync, row actions | Store health, assignment, balance visibility by role, reconnect/refresh, consequence banner |
| Sản phẩm | 60k records, channel/template/source/store sync/status filters, quality/readiness score, price/COGS, CSV import/export, text replacement | Catalog at scale, readiness checklist, missing-data queue, bulk operations with preview |
| Dashboard | 6 KPI, order trend, recent orders, revenue/profit, channel share, order pipeline, listing activity, staff ranking | First viewport answers sold/blocked/late; drill-down from KPI and widget to filtered queue |

## 3. Luồng nghiệp vụ có thể suy ra

Các chuỗi dưới đây là suy luận từ nhiều màn hình, không phải yêu cầu sao chép nguyên trạng:

```text
Crawler token -> Chrome extension -> Source item -> Product -> Template -> Listing -> Store sync

eBay order -> Internal pipeline -> Assignee -> Buyer chat -> Tracking -> Settlement -> P&L

Store OAuth -> Sync health -> Product/listing/order counts -> Balance -> Payout batch

Operational event -> Alert rule -> Email/Telegram/Push -> User opens affected record
```

Mô hình dữ liệu quan trọng cần giữ liên kết:

- User/Team <-> Store assignment.
- Store <-> Product/Listing/Order/Conversation/Settlement.
- Source item -> Product -> Listing.
- Order <-> Conversation <-> Listing/Product.
- Product/Variant -> COGS -> Order finance -> P&L.
- Alert rule -> Event -> Channel -> Delivery result.

## 4. Điểm mạnh nên học

1. Mỗi trang đều nói rõ mục đích ngay dưới H1.
2. Filter nằm gần dữ liệu và dễ nhìn thấy trạng thái đã chọn.
3. Bảng dày nhưng nhận diện dòng khá tốt.
4. Finance giải thích held/available/settled trước khi hiển thị giao dịch.
5. Cảnh báo coverage làm rõ lợi nhuận có thể bị thổi phồng khi thiếu COGS, phí hoặc shipping.
6. Chat liên kết trực tiếp order và listing, giảm chuyển trang.
7. Store page kết hợp connection health, assignment, sync và money trong một view.
8. Empty state của Payment giải thích nguyên nhân và dẫn tới Statement thay vì chỉ ghi “không có dữ liệu”.
9. Crawler token có vòng đời, last used và expiration thay vì lộ secret vĩnh viễn.

## 5. Điểm Manus Hub phải làm tốt hơn

### Ngôn ngữ và nội dung

- Đối thủ trộn tiếng Việt và tiếng Anh trong nav, badge, mô tả và nội dung chat.
- Manus Hub phải dùng tiếng Việt nhất quán cho UI vận hành; nội dung buyer message giữ nguyên ngôn ngữ gốc.
- Không dùng label mơ hồ như `Xử lý`, `Đồng bộ`, `Mở` nếu không nói rõ đối tượng hoặc kết quả.

### Mật độ và khả năng đọc

- Không ép 15-17 cột cùng lúc nếu người dùng chỉ cần 8-10 cột cho tác vụ hiện tại.
- Dùng saved views và column presets theo vai trò: Vận hành, Catalog, Finance, Quản lý.
- Giữ sticky identifier và sticky action; chỉ table surface được scroll ngang.
- Tránh body text 11-12px cho nội dung cần đọc lâu.

### Màu sắc

- Không dùng xanh lá làm cả primary action, outgoing chat, chart và success vì làm mất ý nghĩa semantic.
- Manus Hub dùng blue cho primary action/navigation, green cho verified success, amber cho warnings/estimates, red cho failed/overdue/negative.
- Không phủ gradient xanh nhạt lên mọi KPI card.

### Chat

- Outgoing message không nên là một khối xanh lá lớn. Dùng surface primary-soft hoặc xanh dương nhạt, giới hạn max-width và tăng line-height.
- Tách buyer conversation, eBay system message và internal note.
- AI/macros chỉ điền composer; người dùng phải bấm gửi.

### Finance

- Không được lưu missing cost thành 0 rồi hiển thị như số thật.
- Mọi lợi nhuận cần nhãn Estimated/Settled/Matched/Missing và coverage.
- Payout batch total phải khác rõ net amount của một order.

### Phạm vi sản phẩm

- Không mang subscription pack, quota shop, gia hạn, nâng cấp gói, bảng giá hoặc hóa đơn vào Manus Hub.
- Không mang TikTok Shop, Amazon, Etsy thành connected sales channels. Manus Hub kết nối bán hàng với eBay.
- Không tự thêm nguồn crawler của DoctorX. Nguồn Dropship được hỗ trợ hiện tại: AliExpress, Amazon, Walmart, Zoro, Staples, eBay. Nguồn POD: Etsy, Amazon, eBay, Website (Shopify/WooCommerce).
- Không auto-publish, auto-send buyer reply hoặc auto-fulfill.

## 6. Đối chiếu với code hiện tại

### Đã có nền tảng tốt

- React 19 + Vite + TypeScript.
- Plus Jakarta Sans có subset tiếng Việt.
- Phosphor Icons.
- React Query cho server state.
- SignalR cho realtime.
- Semantic design tokens light/dark.
- App shell, workspace switcher, command palette, notifications drawer.
- 104 backend tests đang pass.
- Build frontend thành công.

### Module đã có route và API thực

| Module | Frontend | Backend | Nhận xét |
| --- | --- | --- | --- |
| Dashboard | Có | `/api/dashboard/summary` | Có thể nâng UI trực tiếp bằng dữ liệu thật |
| Orders | Có list/detail/quick view | Có order service, tasks, audit, finance | Ưu tiên P0 |
| Messages | Có inbox 3 cột | Sync/reply/AI/assignee/state/note | Gần với đối thủ, cần Việt hóa và tinh chỉnh composer/context |
| Source items | Có list/detail/convert | Import/list/detail/convert | Giữ review-first |
| Products | Có list/detail/variant/bulk | Product, variants, bulk, images, AI | Cần readiness model và preset cột |
| Templates | Có | CRUD template | Cần populated table/usage/filter states |
| Listings | Có list/detail/bulk | Publish/retry/revise/end | Giữ human publish và per-store result |
| Crawler | Có workflow page | API keys + extension import | Có thể bổ sung token lifecycle vào UI |
| Finance | Settlement/P&L/COGS/Payouts | Summary, payouts, transactions, match, ignore, sync, P&L, balance, coverage | Nền tảng mạnh, ưu tiên cải thiện coverage presentation |
| Stores | Có | OAuth/connect/reconnect/disconnect/refresh/assignments | Có thể đạt parity sớm |
| Members/Teams | Có | CRUD + RBAC | Cần Việt hóa và last-admin guard trong UX |

### Module còn placeholder hoặc chưa đầy đủ

| Module | Trạng thái hiện tại | Việc cần làm |
| --- | --- | --- |
| Analytics | Frontend ComingSoon; backend mới có staff performance | Xây overview/store/product/region/staff/product-sales từ dữ liệu nội bộ trước; không giả eBay Analytics API |
| Integrations | ComingSoon | Email/Telegram/Push config, test connection, secret-safe storage |
| Alert rules | Có entity nhưng chưa có engine/controller/UI đầy đủ | CRUD rules, event mapping, delivery log, retry |
| Fulfillment settings | ComingSoon | Mapping/routing hỗ trợ thủ công, không gửi supplier tự động |
| AI settings | ComingSoon | Provider/status/prompt policy, không hiển thị secret |
| General settings | ComingSoon | GMT+7, locale VI, USD format, workspace defaults |
| CrawlBot settings | ComingSoon riêng; API key UI đã có trong Settings | Hợp nhất token/extension guide, tránh hai nơi trùng chức năng |
| Inventory/Product groups/Calendar | ComingSoon | Để sau operational core, chỉ làm khi có backend use case rõ |

### Nợ kỹ thuật quan sát được

- Nhiều UI copy vẫn là tiếng Anh dù yêu cầu dự án là tiếng Việt.
- Một số page component dài 400-690 dòng, nên tách container/presentation và component theo domain.
- Bundle JS hiện khoảng 716 KB minified và Vite cảnh báo chunk lớn hơn 500 KB. Cần route-level lazy loading/code splitting.
- Analytics navigation chưa được đưa vào shell như một sản phẩm hoàn chỉnh.
- ComingSoonPage đang gom nhiều settings route không cùng bản chất.

## 7. Stitch so với triển khai trực tiếp

| Tiêu chí | Stitch | Codex làm trực tiếp trong repo |
| --- | --- | --- |
| Tạo nhiều concept nhanh | Tốt | Tốt nhưng chậm hơn một chút |
| Hiểu schema/API thật | Hạn chế | Tốt |
| Giữ RBAC và quyền theo role | Dễ bỏ sót | Có thể kiểm tra trực tiếp |
| Loading/empty/error/partial success | Thường chỉ mô phỏng | Có thể triển khai thật |
| Responsive với bảng 60k dòng | Chỉ là hình | Có thể test thực tế |
| Realtime, pagination, URL filters | Không gắn thật | Gắn trực tiếp |
| Accessibility/keyboard/focus | Khó bảo đảm | Có thể code và kiểm tra |
| Tốc độ từ thiết kế tới production | Phải chuyển giao lại | Không có bước chép lại |
| Giữ codebase nhất quán | Không | Có |

Kết luận: Stitch không tốt hơn cho mục tiêu hoàn thiện hệ thống. Stitch hữu ích để khám phá 2-3 hướng hình ảnh hoặc giúp chủ dự án chọn gu. Với Manus Hub, hướng chính nên là Codex thiết kế và code trực tiếp trên component/API hiện tại. Stitch chỉ là công cụ phụ, không phải nguồn sự thật.

## 8. Lộ trình triển khai đề xuất

### Giai đoạn 0: Khóa nền tảng UI

- Việt hóa app shell và toàn bộ primary navigation.
- Chốt token, typography, radius, table density, z-index và semantic colors.
- Chuẩn hóa PageHeader, MetricStrip, FilterToolbar, TableShell, StatusBadge, Drawer, Dialog, EmptyState, CoverageBanner, SyncControl.
- Lazy-load routes để giảm bundle ban đầu.

### Giai đoạn 1: Operational core

1. Dashboard.
2. Orders list/detail/quick view.
3. Messages inbox.
4. Stores.
5. Products/Templates/Listings.
6. Crawler + Source items.

Mỗi màn phải có populated, loading, empty, filtered-empty, partial error, fatal error và permission-restricted states.

### Giai đoạn 2: Finance

- Settlement và pending balances.
- P&L với coverage banner.
- COGS ledger và missing-cost queue.
- Balance & payouts.
- Export và transaction matching.

### Giai đoạn 3: Organization và integrations

- Members/Teams/RBAC.
- Notification channels.
- Alert rule CRUD và delivery status.
- General/AI/Fulfillment/CrawlBot settings.

### Giai đoạn 4: Analytics

- Overview từ dữ liệu nội bộ có thật.
- By store, Top products, Region, Staff performance, Product sales.
- Persistent URL filters, role-sensitive finance, CSV export.
- Chỉ thêm marketplace analytics khi API hỗ trợ và có dữ liệu thật.

## 9. Quality gates bắt buộc

- UI tiếng Việt, trừ brand/ID/source message.
- WCAG 2.2 AA, focus-visible, keyboard navigation.
- Responsive tại 320, 768, 1024, 1440px.
- Bảng chỉ scroll ngang trong chính table surface.
- Server pagination và filter trong URL.
- Không dùng màu là tín hiệu duy nhất.
- Không lộ token, OAuth secret, password hoặc integration key.
- eBay mặc định Sandbox; không tự bật Production.
- AI chỉ đề xuất; người dùng duyệt và bấm lưu/gửi/đăng.
- Fulfillment thủ công; không tự gửi supplier.
- Build, lint, backend tests và browser smoke test phải pass trước khi bàn giao từng giai đoạn.

## Quyết định đề xuất

Sử dụng `DESIGN.md` và tài liệu audit này làm chuẩn. Codex chịu trách nhiệm thiết kế component, triển khai UI, nối API, bổ sung backend còn thiếu, test và sửa tới khi chạy được. Stitch chỉ dùng khi chủ dự án muốn xem thêm phương án hình ảnh trước một thay đổi lớn; kết quả Stitch không được chép nguyên mà phải chuyển thành token/component của Manus Hub.

---

# Cập nhật 23/10/2026: xem trực tiếp DoctorX (chỉ đọc)

Xem bằng Chrome đã đăng nhập của Minsu (workspace của Minsu trên doctorx.vn). Không bấm lưu, gửi, đồng bộ hay xóa. Không ghi tên người mua, địa chỉ, email hay tên thành viên.

Trang đã xem: Tổng quan, Quản lý cửa hàng, Kho hàng, Sản phẩm (danh sách, chi tiết, tạo mới), Template, POD & Drops, Nhóm sản phẩm, Đơn hàng (danh sách, chi tiết), Tài khoản & Phân quyền, Giá vốn hàng bán, Phân tích (tab Nhân viên bán hàng), CrawlBot, Cấu hình kênh, Thông báo.

Quy mô workspace lúc xem: 15/20 shop eBay (gói "Pack 20"), khoảng 62 nghìn sản phẩm, 35 template, khoảng 2.800 đơn, 8 thành viên (Admin, Seller, Staff, Support).

## Khác biệt gốc: bán slot và vận hành team

DoctorX thu tiền theo số shop (slot), nên mọi thứ xoay quanh shop: quyền theo shop, người phụ trách là chủ shop, báo cáo nhân viên tính theo shop được gán. Hệ quả thấy rõ: tab "Nhân viên bán hàng" có 2.712 trên 2.713 đơn nằm ở dòng "Unassigned". Báo cáo nhân viên gần như vô dụng, dù listing nào cũng có "Người tạo" và thành viên nào cũng có "Tiền tố SKU".

Team mình cần ngược lại: ghi công theo người làm ra listing (người tìm sản phẩm, viết, đăng), không theo shop. Một shop có nhiều người cùng đăng; một người đăng lên nhiều shop.

## Bố cục đáng học

Minsu đánh giá bố cục hợp lý. Những điểm cụ thể:

1. **Khung trang thống nhất.** H1, một câu mục đích, nút (i) mở bảng hướng dẫn bên phải. Dưới đó: tab trạng thái có số đếm, hàng chip lọc, nút chọn cột, nút Nhập / Xuất, nút chính ở góc phải. Cuối cùng là bảng, chân bảng có tổng số dòng và số dòng mỗi trang.
2. **Tab đơn theo hạn giao.** Cạnh "Chờ giao hàng" (37) và "Trả hàng" (128) có "Quá hạn" (4) và "Đến hạn hôm nay" (1). Thông báo "sắp tới hạn giao" có nút mở thẳng danh sách đơn.
3. **Trang chi tiết hai cột.** Bên trái là nội dung: sản phẩm, thông tin từ sàn, tài chính. Bên phải là ngữ cảnh: người mua, địa chỉ, hạn giao, vận đơn (ở đơn); chất lượng listing, giá và lãi (ở sản phẩm). Tab có số đếm (Biến thể 8, Media 4) và icon cảnh báo trên tab đang thiếu dữ liệu.
4. **Tài chính một đơn dạng thác.** Tổng tiền hàng, phí ship, thuế, tổng được nhận, phí sàn, thực nhận, giá vốn, biên lãi; mỗi dòng một con số.
5. **Listing kế thừa template.** Category, item specifics và mô tả lấy từ template. Ô mô tả ghi rõ "Đang dùng mô tả của template". Sửa ở listing chỉ ghi đè cho listing đó. Item specifics bắt buộc còn trống thì lấy giá trị mà các listing khác vẫn dùng nhất quán (nhãn "Mặc định").
6. **Ba cách tạo sản phẩm.** Dùng template có sẵn (nhanh); thiết lập đầy đủ; tạo hàng loạt từ ảnh (mỗi ảnh một sản phẩm, tiêu đề lấy từ tên tệp). Trình tạo có 3 bước: Chọn template, Nội dung listing, Xem lại và tạo. Nhờ vậy một seller đăng hơn 100 listing mỗi ngày.
7. **SKU tự sinh.** 8 ký tự đầu của tiêu đề, ngày, số thứ tự trong ngày (dạng `ABCDEFGH-20261023-0114`), cộng tiền tố theo thành viên.
8. **Sổ giá vốn theo ngày hiệu lực.** Mỗi dòng giá vốn áp dụng từ ngày bắt đầu của nó, nên sửa giá hôm nay không làm đổi số các tháng đã chốt. Có hàng đợi "Cần nhập giá vốn" xếp doanh thu cao lên trước, và chỉ số "Độ phủ giá vốn".
9. **Lợi nhuận luôn kèm cảnh báo độ phủ.** Ví dụ: "Đang cao hơn thực tế: giá vốn 13%, phí 35%, vận chuyển 0%".
10. **Xử lý đơn tay một lần, lần sau tự đi.** Lần đầu xử lý tay, hệ thống lưu nhà cung cấp, thiết kế, vùng in và cách map biến thể vào listing; các đơn sau của listing đó tự gửi đi. Trang hướng dẫn nói rõ khi nào vẫn phải làm tay: thiếu thông tin, thiếu thiết kế, thiếu SKU nhà cung cấp, hoặc đơn trộn nhiều nhà cung cấp.
11. **Token extension có vòng đời.** Người tạo, phạm vi, dùng lần cuối, hết hạn, thu hồi.
12. **Trạng thái rỗng có lời giải thích và nút đi tiếp.** Ví dụ trang POD & Drops: "Kết nối và đồng bộ một nhà cung cấp".
13. **Trang thành viên.** Vai trò, tiền tố SKU, số shop, hoạt động gần nhất; Admin cuối cùng không xóa được.

## Điểm yếu

### Thuật ngữ và câu chữ

| DoctorX ghi | Vấn đề |
| --- | --- |
| "Listings", "Template", "POD & Drops", "Flash Deal", "Affiliate", "Settlement", "CrawlBot", "Bot token", "API Keys" | Trộn tiếng Anh trong menu tiếng Việt |
| Breadcrumb "Product Groups", tiêu đề "Nhóm sản phẩm" | Một trang hai tên |
| "Fulfill Info", "Auto Fulfill", "Unassigned", "Pack 20" | Tiếng Anh nằm giữa giao diện tiếng Việt |
| Thông báo "Order approaching ship deadline … Awaiting fulfillment …" | Thông báo toàn tiếng Anh |
| Lý do giữ tiền: `New_Seller_Ext_graduation` | Lộ mã hệ thống thô |
| "DrXSKU", "DoctorXTracking API", "Product Fulfill Info" | Tên nội bộ đưa ra màn hình |
| Ô giá vốn và lãi của listing tên "Kinh tế học" | Sai nghĩa (tên môn kinh tế học) |
| Cột "Hành động của dòng" | Dịch word-for-word từ "row actions" |
| Nút "Hiển thị thông tin" cạnh H1 | Không nói là mở hướng dẫn |
| "74% sẵn sàng" đi cùng "Không phát hiện vấn đề nào. Sẵn sàng để đồng bộ." | Hai câu mâu thuẫn; không nói thiếu gì |
| Tab "Biến thể", nhưng hướng dẫn ghi "tab Variants" | Không nhất quán |
| "Xử lý đơn hàng" vừa là cột, vừa là bộ lọc, vừa là nút chính | Một từ ba nghĩa |
| "Dấu hiệu đơn", "Bán trước", "Đã gộp", "Trên gian hàng" | Mơ hồ, phải đoán |
| Trang Giá vốn gọi người dùng là "anh", các trang khác là "bạn" | Xưng hô không đồng nhất |
| Ô template ghi "giá vốn gốc $0.00 · biên lợi nhuận 0%"; đơn chưa có giá vốn vẫn hiện "Biên lợi nhuận ước tính 84%" | Coi thiếu dữ liệu là 0, ra số sai |

### Mặc định sai ngữ cảnh

- Workspace chỉ bán eBay, nhưng trang Giá vốn mở sẵn TikTok Shop, trang Cấu hình kênh mở sẵn Etsy, bảng nhân viên có cột "Điều chỉnh theo quyết toán TikTok".
- Nhiều trang có nút hướng dẫn nhưng bảng hướng dẫn ghi "Trang này chưa có hướng dẫn".

## Đối chiếu với ManusOps (code ngày 23/10/2026)

| Năng lực | ManusOps | Ghi chú |
| --- | --- | --- |
| Ghi công đơn cho người làm listing | Một phần | `Listing.CreatedByUserId` có nhưng chỉ để đếm listing. Báo cáo nhân viên (`StaffPerformanceController`) cộng doanh thu theo cửa hàng được gán; P&L "Nhân viên" theo người phụ trách đơn (gán tay). Chưa có đường đơn → listing → người tạo. Cùng lỗi gốc với DoctorX. |
| SKU theo người / ngày | Một phần | SKU sinh theo nguồn: `{SRC}-{12 ký tự mã nguồn}`. Chưa có tiền tố theo thành viên. |
| Tab đơn theo hạn giao | Có | "Quá hạn", "Đến hạn hôm nay" tính theo `ShipByDate`. |
| Cảnh báo sắp tới hạn giao | Thiếu | Cảnh báo `order.overdue` tính theo tuổi đơn và trạng thái chưa xử lý, không theo `ShipByDate`. |
| Đơn dropship nhớ nguồn mua | Thiếu | Dòng đơn chỉ có SKU và ItemId. Trang đơn không hiện link nguồn, giá nguồn, biến thể nguồn. Mã đơn nhà cung cấp ghi tay vào ghi chú. |
| Sổ giá vốn theo ngày hiệu lực | Có | `CogsEntry.EffectiveFrom`; thiếu giá vốn hiện là độ phủ, không coi là 0; trang đơn có bảng tài chính dạng thác. Tốt hơn DoctorX. |
| Điểm sẵn sàng sản phẩm | Một phần | Sản phẩm có 4 trạng thái, không nói thiếu gì. Listing có cột "Kiểm tra" ghi "Thiếu: …". |
| Listing kế thừa mẫu | Một phần | Áp mẫu chép một lần vào sản phẩm; không kế thừa sống, không có nhãn "đang dùng giá trị của mẫu". |
| Bảng hướng dẫn từng trang | Có (14 trang) | Chưa có ở Công việc, trang chi tiết đơn / sản phẩm / listing, Phân tích, Crawler, AI Studio, Cài đặt, Team. |
| Chọn cột, lưu bộ lọc | Một phần | Chỉ trang Đơn hàng có. Sản phẩm và Listing cột cố định. |
| Thành viên | Có (thiếu) | Có vai trò, số cửa hàng, "Hoạt động gần nhất" (thực ra là lần đăng nhập cuối). Gán cửa hàng nằm ở trang Cửa hàng. Chặn xóa Admin cuối chỉ áp cho SystemAdmin. |
| Token extension | Một phần | Có người tạo, dùng lần cuối, thu hồi; chưa có hạn dùng. |
| Sức khỏe cửa hàng | Có (một lỗi) | Trang Cửa hàng cảnh báo "sắp hết hạn — hãy kết nối lại" theo access token (sống khoảng 2 giờ), nên gần như luôn báo. Phải theo refresh token. |
| Công việc của tôi | Một phần | Chỉ có việc (WorkTask), chưa gom đơn được giao, tin nhắn được giao, sản phẩm chờ duyệt. |

### Thuật ngữ của chính ManusOps cần sửa

- **Tiếng Anh trong giao diện:**
  - "Crawler", "AI Studio", "Team", "Template", "COGS", "Payout", "SLA phản hồi";
  - "Refresh token", "Token hết hạn", "Seller", "AI agent", "Agent";
  - "Lịch sử crawl", "Giá đã crawl".
- **Cùng một thứ, hai tên:** nav ghi "Cửa hàng", nhưng chỗ khác ghi "Shop" (ví dụ "Shop không hoạt động").
- **Lộ tên trường hoặc giá trị kỹ thuật:**
  - "LastError" trong lời hướng dẫn ở trang Sức khỏe tài khoản;
  - tên nhân viên "Unknown" trong bảng xếp hạng.
- **Nhãn sai nghĩa:** "Hoạt động gần nhất" thực ra là lần đăng nhập cuối.

## Đề xuất ưu tiên (chờ Minsu chọn)

Việc cho team, xếp theo giá trị:

1. **Ghi công theo người làm listing.**
   - Đơn → dòng đơn (ItemId) → listing → người tạo.
   - Báo cáo nhân viên và P&L theo người: doanh thu, lãi, số đơn của listing do họ làm.
   - Dòng "Chưa rõ người làm" cho listing đăng ngoài app, kèm số đơn để biết độ phủ.
2. **Đơn dropship hiện nguồn mua.**
   - Trang đơn và bảng luồng đơn hiện: link nguồn, giá nguồn gần nhất, biến thể nguồn, nút "Mở trang nguồn".
   - Ô nhập mã đơn và giá mua thật; giá mua thành giá vốn của đơn.
   - Mua vẫn bấm tay.
3. **Sửa nhanh hai lỗi đã thấy.**
   - Cảnh báo token ở trang Cửa hàng chuyển sang refresh token.
   - Cảnh báo "sắp tới hạn giao" theo `ShipByDate`.
4. **"Công việc của tôi" gom mọi thứ giao cho mình:** việc, đơn, tin nhắn, sản phẩm chờ duyệt.

Giao diện và câu chữ:

5. **Bảng thuật ngữ chung và sửa các nhãn ở mục trên;** thông báo và nhãn trạng thái đều tiếng Việt.
6. **Chọn cột và lưu bộ lọc** cho Sản phẩm và Listing, giống trang Đơn hàng.
7. **Bảng hướng dẫn** cho các trang còn thiếu.
8. **Tiền tố SKU theo thành viên** (ghi công cả khi listing không đi qua app).

Không làm: bán slot, gói, giới hạn shop, tự gửi đơn cho nhà cung cấp, kênh ngoài eBay.
