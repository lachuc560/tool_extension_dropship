# HANDOFF — Đại tu UI/UX "Manus Hub" (chuẩn benchmark: DoctorX) — tạo 2026-08-26

> **Handoff RIÊNG cho việc làm lại UI/UX.** Kiến trúc/API/quy tắc chung ở `HANDOFF-AI.md` — ĐỌC TRƯỚC, đặc biệt mục 3 (Cấm), mục 5 (Design system) và mục 8 (Gotcha).
> Người thực hiện: Codex hoặc phiên AI sau. Chủ dự án **nocode** — báo cáo bằng tiếng Việt, mỗi tin một việc, lệnh trong khối ```bash.
> Benchmark: bộ ảnh chụp app **DoctorX** (chủ dự án cung cấp 2026-08-26) — sạch, thoáng, bảng thông minh, số liệu lớn rõ ràng.
> **2026-08-26 có thêm file HTML thật** `~/Downloads/DoctorX_ Đơn hàng.html` — đo trực tiếp: row 53px, cell font 14/lh 20, ảnh sản phẩm 32px, bảng Orders 22 cột (Tạm tính/Giảm giá/Phí VC/Phí quảng cáo/Thực nhận/Vận đơn/Trả hàng/Dấu hiệu đơn…) nhưng mặc định chỉ hiện ~8 — còn lại sau "Hiển thị"; trạng thái = cột pill giữa bảng; KHÔNG có nút hành động to, chỉ ⋮ cuối; chip filter đang bật hiện thành hàng riêng có ×. Đã áp phần lớn vào Orders (commit `e55d00e`); còn có thể học thêm: hàng chip-đang-lọc có ×, cột "Phí quảng cáo" (chờ fee breakdown), toggle "Chỉ đơn chưa xuất", nhập vận đơn CSV.

---

## 0. Kết luận audit (2026-08-26)

App **chạy đúng chức năng** (production manusops.com, dữ liệu eBay thật, 87/87 test pass) nhưng thua DoctorX ở 2 nhóm:

**A. Nhìn (polish):** mật độ chữ dày, khoảng trắng thiếu, phân cấp thị giác yếu (title/subtitle/nội dung gần cỡ nhau), bảng đặc và đơn điệu, thiếu breadcrumb, stat card không có gradient/nhấn, sidebar chưa gom nhóm rõ như DoctorX (Kinh doanh / Marketing & Hỗ trợ / Tài chính & Phân tích / Cài đặt).

**B. Thông minh (UX):** bảng KHÔNG có sort theo cột, KHÔNG phân trang (API `Take(200)` rồi đổ hết ra), không ẩn/hiện cột ("Hiển thị"), không menu ⋮ từng dòng, không footer "Tổng cộng X dòng · Số dòng/trang · Trang x/y"; filter là select thô thay vì chip "+ Kênh + Trạng thái"; dashboard không có % thay đổi so kỳ trước, không biểu đồ xu hướng; Chat thiếu "Đánh dấu đã đọc tất cả", thiếu filter theo cửa hàng.

## 1. Ràng buộc BẮT BUỘC (vi phạm là sai)

1. **Giữ nguyên stack**: React + Vite + TanStack Query + CSS variables + hệ class trong `frontend/src/index.css`. **KHÔNG Tailwind, KHÔNG shadcn, KHÔNG đổi build.**
2. **Không đổi class hàng loạt trong một commit** — 20+ màn hình dùng chung hệ class (`page` `page-head` `stats-row` `panel` `tbl2` `pill` `filter-bar`…). Nâng cấp class TẠI CHỖ (cùng tên, style mới) hoặc thêm class mới, mỗi phase verify tay xong mới sang phase sau.
3. **Không bịa số liệu để đẹp.** DoctorX cũng hiện cảnh báo amber "số ước tính" — giữ triết lý này: số thiếu hiện "chưa có" + độ phủ, amber = tạm tính.
4. **Tiếng Việt toàn bộ UI.** Môi trường đọc từ `GET /api/config` — **không bao giờ ghi cứng "Sandbox"/"Production"**.
5. Dark mode qua `<html data-theme="dark">` — mọi màu mới phải khai báo token ở `tokens.css` cho cả 2 theme, không hardcode hex trong component (trừ màu brand nguồn đã có).
6. Tiền: chữ đậm + `tabular-nums`, số âm đỏ, KHÔNG dùng gold. Fonts Inter toàn bộ.
7. Kiểm tra mỗi phase: `cd frontend && npx tsc -b && npx oxlint src && npm run build` + `dotnet test tests/EbayManager.Api.Tests` (nếu đụng API) — **không commit khi đỏ**.
8. Verify tay trên DB LOCAL với seed (INSERT qua `docker exec ebay-manager-postgres psql -U ebay -d ebay_manager`), chụp màn hình, **xóa sạch seed sau khi xong**. Không seed production.
9. Deploy: rsync + `./scripts/vps-up.sh` (xem HANDOFF-AI.md mục 10) — chỉ deploy khi phase hoàn chỉnh.

## 2. File map

- `frontend/src/tokens.css` (1206 dòng) — design tokens light/dark. Sửa spacing/radius/shadow/màu Ở ĐÂY trước tiên.
- `frontend/src/index.css` (511 dòng) — component classes dùng chung. Danh sách class chính: HANDOFF-AI.md mục 5.
- 23 trang trong `frontend/src/pages/` + component chung trong `frontend/src/components/` (`AppLayout` = sidebar/topbar, `Icon`, `Toast`, `CommandPalette`, `BulkPushPanel`).
- Helpers: `lib/format.ts` (money, timeAgo, initials…), `lib/orders.ts` (pipeline + SLA), `lib/catalog.ts` (nguồn theo channel), `lib/appConfig.ts` (môi trường).

## 3. Mẫu DoctorX cần học (mapping sang hệ mình)

| Pattern DoctorX | Áp vào app | Ghi chú |
|---|---|---|
| Breadcrumb "Dashboard / Cài đặt / Trang" + title to + ⓘ + subtitle | chuẩn hóa `page-head`: thêm `.breadcrumb`, title 24–28px/700, subtitle 13px muted | AppLayout đã derive được path |
| Stat card: label nhỏ → số 28–32px → chú thích + delta % (↗ +11.3%) | nâng `stats-row`/`kpi`: nền gradient rất nhạt (xanh lá nhạt cho số dương), delta so kỳ trước | delta cần API trả thêm kỳ trước — xem mục 5 |
| Bảng: header nhạt uppercase, dòng cao ~52px, hover, cột sort ⇅, kebab ⋮ mỗi dòng, footer "Tổng cộng N dòng · Số dòng mỗi trang [10▾] · Trang 1/x ⏮◀▶⏭" | nâng `tbl2` + component mới `TableShell` (sort client + phân trang client, dùng lại cho mọi trang) | dữ liệu ≤200 dòng nên sort/paginate client là đủ; API giữ nguyên |
| Filter chips: `＋ Kênh` `＋ Trạng thái` mở popover multi-chọn, nút "Hiển thị ⚙" ẩn/hiện cột | component `FilterChip` + `ColumnPicker` (lưu localStorage) | thay dần các `<select>` trong `filter-bar` |
| Cảnh báo amber giải thích số ước tính, kèm hướng khắc phục + link | đã có `banner` — chuẩn hóa icon + link hành động | giữ triết lý "không bịa số" |
| Sidebar gom nhóm label mờ (KINH DOANH / MARKETING…) + badge đếm (Chat 17) + card gói ở đáy | AppLayout đã có nhóm; thêm badge đếm chờ-xử-lý cạnh Orders/Chat (query nhẹ) | |
| Chat 3 cột: filter kênh/cửa hàng/trạng thái + "Đánh dấu đã đọc tất cả (N)" + panel phải "Chi tiết đơn hàng" | InboxPage đã 3 cột + tab Khách/eBay; thêm mark-all-read (cần API `POST /api/inbox/mark-all-read`), filter theo store | |
| Biểu đồ xu hướng doanh thu/lợi nhuận + cột "ngày bận nhất" | tự vẽ SVG nhẹ (line + bar) từ dữ liệu thật — **không thêm chart lib nặng**; nếu muốn lib thì chỉ 1 lib nhỏ và hỏi chủ dự án trước | dữ liệu: mở rộng `/api/dashboard/summary` trả series theo ngày |
| Xuất CSV mỗi bảng | đã có ở Orders (client-side `exportOrdersCsv`) — nhân rộng pattern này | |

## 4. Kế hoạch PHASE (mỗi phiên 1 phase, xong verify mới sang phase sau)

- **UI-1 Nền tảng — ✅ XONG 2026-08-26 (commit `b4d34d7`):** tokens radius 14–16px + shadow mềm + `--row-h-lg` 52px; nâng `tbl2` tại chỗ (dòng 52px, header `surface-2` sticky, cột sort ⇅); component `TableShell` (sort + phân trang client + footer đếm dòng — `frontend/src/components/TableShell.tsx`) và `RowMenu` (kebab ⋮ — popover phải **portal ra body** vì animation `.enter` giữ transform khiến `position:fixed` lệch chỗ, đã fix); chuẩn `page-head` (`.breadcrumb` + h1 26px/700 + ⓘ, subtitle 13px). Đã áp vào Orders (kèm bỏ chữ "SANDBOX" ghi cứng ở eyebrow), Source products (bảng Dropship), Stores (page-head; card→bảng để UI-6). Verify light+dark bằng seed local, đã xóa seed. Còn eyebrow hardcode "EBAY SANDBOX · MESSAGES" ở Chat — xử ở UI-4.
- **UI-2 Dashboard & Analytics — ✅ XONG 2026-08-26 (commit `d47c0bc`):** làm trên **CatalogHubPage** (dashboard thật ở `/pod` `/dropship`; `DashboardPage.tsx` là trang chết không được route — ứng viên xóa ở UI-7). Stat card delta % (API `Percent` giờ trả null khi kỳ trước trống — UI ẩn, không 0% giả; đã sửa bug lợi nhuận kỳ trước so nhầm với doanh thu), `orderTrend` trọn kỳ + profit/ngày, line + bar chart SVG tự vẽ (`components/TrendCharts.tsx`, màu bằng CSS variables), panel Đơn hàng gần đây, bộ chọn kỳ 7/30/90 (query key trùng AppLayout để chung cache). Test: `DashboardSummaryTests`.
- **UI-3 Orders + Order detail:** ~~áp TableShell, cột sort~~ (xong ở UI-1) · **2026-08-26 đã làm thêm theo yêu cầu chủ dự án (commit `8fc45ef`): hàng nhiều tầng kiểu eBay Seller Hub** — cột Trạng thái (pill + trạng thái sàn + nút "Xem chi tiết" + ⋮), cột Đơn hàng gộp (mã + buyer + title + SKU + store + "Vận chuyển:" từ shippingSummary), SL, Tổng + nhãn thanh toán/hold, Ngày đặt có giờ, dòng "Kết quả: N đơn · Tổng $X" theo bộ lọc. **UI-3 ✅ HOÀN TẤT 2026-08-26 (commit `61227ab`):** filter chips multi-chọn (`components/FilterChip.tsx` — dùng class `tsw` né catch-all button, popover portal ra body vì transform `.enter`), "Hiển thị ⚙" ẩn/hiện cột lưu localStorage `em.orders.columns` (cột Trạng thái + Đơn hàng luôn hiện vì chứa hành động), saved views lưu bộ lọc chip (tương thích view cũ), order detail có breadcrumb + ZIP + thumbnail/tracking từng line. **Nợ backend ĐÃ TRẢ 2026-08-26 (commit `78cd090`):** order sync giờ lưu ảnh line (Browse API get_item_by_legacy_id theo legacyItemId — lỗi thì ngắt tra ảnh, không gãy sync), tracking + carrier (shipping_fulfillment), ZIP giao hàng (chỉ ZIP, không lưu địa chỉ đầy đủ); list `/api/orders` trả thêm settlement/payout đã match (batch 2 query). UI Orders hiện thumbnail/Tracking/ZIP/Payout — thiếu dữ liệu thì ẩn, không placeholder giả. Lưu ý: đơn đã sync TRƯỚC commit này chỉ được làm giàu khi eBay modify lại đơn (sync theo lastmodifieddate); muốn backfill toàn bộ thì xóa SyncCheckpoint jobName='orders' của store đó.
- **UI-4 Chat — ✅ XONG 2026-08-26 (commit `bc8a71d`):** `POST /api/inbox/mark-all-read` (mặc định kind Member, không đụng thư eBay; nhận kind/ebayAccountId tùy chọn) + nút "✓ Đọc hết (N)"; chip "＋ Cửa hàng" (FilterChip dùng chung); panel phải "Chi tiết đơn gần nhất" (card thumbnail/tracking/ZIP từ order sync) + "Đơn khác của buyer"; breadcrumb chuẩn; sửa bug avatar-lg tàng hình light mode (hardcode #fff + thiếu class avatar).
- **UI-5 Finance — ✅ XONG 2026-08-26 (commit `e79e226`):** payout-strip nâng tại chỗ (số 22px + biến thể gradient `.c.good/.warn/.bad` bằng token, `.cols-5` sửa strip 5 ô bị wrap); 5 bảng áp TableShell; banner độ phủ P&L kiểu DoctorX ("Số dưới đây đang cao hơn thực tế" + link Đặt giá vốn, đủ 100% → banner info); breadcrumb 4 tab; bỏ "Sandbox" ghi cứng ở empty-state Kỳ payout. FinanceMath backend không đụng.
- **UI-6 Stores + Users — ✅ XONG 2026-08-26 (commit `8f69c92`):** Stores card→bảng TableShell với cột Số dư/Khả dụng/Đang giữ (join `/api/finance/balance` phía client; cột tiền chỉ render cho vai trò có quyền tài chính — Employee không gọi finance API), cảnh báo token <7 ngày, menu ⋮; Users + Hiệu suất áp TableShell. Settings/API keys chưa đụng — gộp vào UI-7 nếu cần.
- **UI-7 Catalog — ✅ XONG 2026-08-26 (commit `c79ee30`) — TOÀN BỘ LỘ TRÌNH UI-1→UI-7 HOÀN TẤT.** Listings + Templates áp TableShell, chip Cửa hàng cho Listings, breadcrumb chuẩn UI-1 phủ mọi trang còn lại (Products/Settings/Teams/Crawler/AI jobs/3 trang detail), quét sạch mọi chữ "Sandbox" ghi cứng toàn frontend (grep = 0, chỉ appConfig đọc từ /api/config), card Settings mô tả theo cfg.isProduction, xóa DashboardPage.tsx (trang chết). Hub đã polish từ UI-2, giữ funnel/source-strip.

## 5. API cần mở rộng (ít, làm trong phase tương ứng, có test)

1. ~~ĐÃ XONG (commit `d47c0bc`)~~ `GET /api/dashboard/summary`: thêm `previousPeriod` (đơn/doanh thu/lợi nhuận kỳ trước để tính delta %) + `dailySeries[{date, revenue, profit, orders}]`. **Delta từ dữ liệu thật — kỳ trước không có dữ liệu thì trả null, UI ẩn delta, không hiện 0% giả.**
2. ~~`POST /api/inbox/mark-all-read`~~ ✅ đã có (commit `bc8a71d`).
3. KHÔNG cần đổi các API list sang phân trang server — dữ liệu hiện ≤200 dòng/trang, sort/paginate client đủ. Ghi chú lại khi nào vượt 200 thì mới nâng server-side.

## 6. Những gì backend ĐÃ CÓ mà UI chưa khai thác (đừng viết lại)

- Số dư eBay per store: `EbayAccounts.TotalFunds/AvailableFunds/ProcessingFunds/OnHoldFunds` (+ trong `/api/finance/balance` stores[]).
- Settlement per order: `GET /api/orders/{id}` trả `settlement` (khách trả/phí/net/refund/payout id + date).
- Chat: `kind` (Member|Ebay), AI draft `POST /api/inbox/{id}/ai-reply` (chỉ nháp, người gửi).
- Pipeline nội bộ 8 trạng thái + SLA (lib/orders.ts) — màu CỐ ĐỊNH, không đổi mapping.

## 7. Gotcha UI đã trả giá (đọc trước khi code)

- `label` mặc định `display:grid` → checkbox PHẢI dùng `.check-row`.
- Catch-all `button:not(...)` trong index.css đè style nút mới → thêm class vào `:not()` hoặc dùng `.tsw`/`.tlink`.
- JSX template token: viết `{'{{title}}'}` không phải `{{title}}`.
- `WorkspaceContext` derive team từ path — đừng setState vòng lặp trong effect.
- Mọi màn tài chính phải dùng `FinanceMath` backend — UI không tự chế công thức.
- Toast/bulk bar nền `--toast-bg` chữ sáng; bubble chat mình = primary-100 chữ tối; ghi chú nội bộ amber dashed.

## 8. Definition of Done mỗi phase

1. `tsc -b` + `oxlint` + `npm run build` sạch; `dotnet test` xanh nếu đụng API.
2. Screenshot trước/sau từng màn (light + dark) trên DB local có seed — rồi XÓA seed.
3. Không màn nào NGOÀI phase bị vỡ layout (mở lướt 5 màn chính kiểm tra).
4. Commit message tiếng Việt mô tả rõ; báo cáo: file đã đụng, cái gì cố ý KHÔNG làm và tại sao.

---

## 9. ĐỢT 2 (2026-08-26) — học từ bộ HTML ĐẦY ĐỦ 11 trang DoctorX

> Nguồn: `~/Documents/Doctor X/` — 11 trang HTML + thư mục `_files` (CSS compiled). Đã phân tích toàn bộ bằng 5 agent, digest ghi dưới đây là SỐ ĐO THẬT tra từ CSS, không phỏng đoán.
> ⚠️ **3 file lưu SAI nội dung** (DoctorX là Next.js SPA — Save Page lưu DOM tại thời điểm bấm): `Sản phẩm.html` chứa DOM trang **Template**, `CrawlBot.html` chứa trang **Tài khoản** đang skeleton, `Báo cáo doanh thu.html` chứa trang **Thanh toán**. Nội dung 3 trang đó vẫn kiểm kê được qua i18n payload nhúng trong file (cột/label/hành động chính xác) nhưng KHÔNG có số đo px. Muốn đo thật: nhờ chủ dự án mở đúng trang, F5, đợi render xong rồi Save lại.
> Lý do làm đợt 2 (lời chủ dự án): *"của mình vẫn rối và hiển thị nội dung rất ít"* → trọng tâm là MẬT ĐỘ THÔNG TIN + độ gọn, không phải đổi màu.

### 9.1 Chuẩn đo DoctorX (digest dùng chung — stack họ: Next.js + Tailwind v4 + shadcn, Tabler icons; MÌNH GIỮ STACK MÌNH, chỉ áp số đo/pattern)

**Khung:**
- Sidebar 256px (collapse 48px), nền `#f5f7fa`; 6 nhóm menu label 12px/500 mờ 70%; item 32px text 14px icon 16px; sub-item 28px thụt bằng border-left; badge đếm cạnh Chat (h-20px, tabular-nums). Footer: card gói cước (progress h-6px, meta 11px) + user row 48px.
- Topbar sticky 56px, `bg/60 + backdrop-blur`; trái: toggle + breadcrumb 14px; phải: search ⌘K + org + ngôn ngữ + chuông badge đỏ "9+".
- **Content KHÔNG max-width** (full-bleed), padding desktop 24px ngang / 16px dọc; khối cách nhau 16–24px.
- Title trang 30px/700 + nút ⓘ mở **Infobar hướng dẫn 352px bên phải** (mặc định đóng, sticky, mỗi trang một bài hướng dẫn ngắn — thay docs). Subtitle 14px muted.
- Font Inter + JetBrains Mono cho mã; `letter-spacing -0.01em`; radius: card 20px, khung bảng 16px, nút/badge 14px.

**Bảng (mọi trang thống nhất):**
- thead `bg-muted` **sticky top-0**, th cao **40px** px-8; **header cột = nút dropdown** (sort asc/desc + ẩn cột) chứ không phải click-toggle.
- td **padding 8px**, `whitespace-nowrap`, row hover `bg-muted/50` → row 1 tầng ≈37px, 2 tầng ≈44–53px (CHẶT hơn 52px hiện tại của mình).
- Cell chính 2–3 tầng: dòng chính 14px/500 + dòng phụ 12px muted + meta 10–11px; mọi tên dài `line-clamp-1` + tooltip.
- Cột hành động ⋮ **sticky right** (shadow inset làm ranh giới khi cuộn ngang); bảng bọc scroll-area riêng, cuộn trong bảng chứ không cuộn trang.
- Footer: "Tổng cộng N dòng." · "Số dòng mỗi trang [10▾]" · "Trang 1/x" · 4 nút ⏮◀▶⏭ 32px (mobile giấu page-size + first/last).
- **Ô trống = "·" (middle dot muted)** — không để trống, không "—", không "N/A".
- Số LUÔN `tabular-nums`; mã kỹ thuật = `<code>` mono 12px nền muted; tiền âm giữ dấu trừ + đỏ (kể cả -$0.00 cho nhất quán cột); tiền dương/net = xanh lá đậm.

**Stat card — 2 cỡ:**
- Cỡ chuẩn (trang tổng quan): grid 4–6 card/hàng, nền **gradient `from-primary/5 to-card`**, radius 20px; label 12–14px muted → số **18–24px/600 tabular-nums** (KHÔNG to 30px) → badge delta ±% outline nhỏ → footer 1–2 dòng 12–14px (dòng 1 medium + icon, dòng 2 muted). Container query: card rộng thì số phóng nhẹ, badge nhảy lên góc phải.
- Cỡ compact (trang phụ): py-16 px-16, label 12px, số 18–20px, KHÔNG gradient. → Bài học: **stat card nhỏ lại, nhường đất cho bảng**.

**Toolbar filter (1 hàng):** search 32px cao (160→224px) + chip faceted **border-dashed ⊕** ("Kênh", "Trạng thái"…) + switch toggle nhỏ cho view-mode ("Chỉ preset", "Thùng rác") ‖ phải: "Hiển thị ⚙" + nút phụ outline + nút chính primary. Mọi control **cao 32px** (mình đang to hơn).

**Màu DoctorX** (tham khảo — MÌNH GIỮ primary xanh dương của mình): primary #00a544, bg #f9fafc, muted-fg #58677d, border #e2e8f0, accent-fg #166534 (tiền dương), destructive #dc2626, warning #b75000/#f99c00, chart 1-5: #00a544 #2563eb #009589 #9333ea #f05100.

**Mẹo mật độ đắt giá nhất:**
1. Thang chữ 5 bậc 14→12→11→10→9px, càng phụ càng nhỏ + mờ — nhét được panel đơn hàng đầy đủ trong 320px.
2. Logo/icon thay chữ (legend chart = logo kênh 16px; chip kênh 13px đè góc avatar thay vì tốn cột riêng).
3. Tooltip gánh diễn giải: số có breakdown thì `underline dotted + cursor-help`, label khỏi dài.
4. Insight viết thẳng vào description của chart ("· ngày 25 bận rộn nhất", badge "72.3% biên" cạnh title).
5. Alert hành động được: nói rõ HẬU QUẢ + CHỖ SỬA ("14 shop chưa gán seller nên đơn không nằm trong báo cáo lợi nhuận của ai — gán từ menu trên dòng").
6. Empty-state không chết: giải thích tại sao trống + CTA sang trang có dữ liệu.
7. Progress bar siêu mảnh 4–6px thay bar chart cho phân bố trạng thái/xếp hạng.
8. Edit inline khi hover (tên tùy chỉnh shop = popover, icon bút opacity-0).
9. Xóa nguy hiểm phải gõ lại tên; guardrail "admin cuối cùng không tự khóa được".

### 9.2 Kiểm kê nội dung DoctorX theo trang → GAP của mình (hiện trạng mình đã kiểm kê 2026-08-26)

| Trang DoctorX | Họ hiện gì (tóm tắt) | GAP lớn nhất của mình |
|---|---|---|
| **Dashboard** | Hàng 6 stat compact (Tổng đơn/Doanh thu/Lợi nhuận+cảnh báo độ phủ/AOV/Tỷ lệ xử lý/Đồng bộ listing, delta %, footer 2 dòng) · grid 7 (4+3): bar chart đơn theo ngày theo kênh + list 8 đơn gần đây (avatar+logo kênh+badge trạng thái+giá) · area chart doanh thu&lãi (fill chấm bi) + donut theo kênh · hàng 3 card: **Quy trình xử lý đơn** (6 hàng progress mảnh) / Hoạt động đồng bộ listing / **Nhân viên xuất sắc** (ranking + progress + %) — nút CTA outline full-width cuối mỗi card | Mình 4 KPI + funnel + 2 chart + 3 panel; THIẾU: card quy trình pipeline dạng progress, ranking nhân viên, stat "tỷ lệ xử lý đúng hạn"; đơn gần đây của mình nghèo thông tin hơn (không avatar/badge/logo) |
| **Phân tích** | Title 30px, 7 tab (Tổng quan/Theo kênh/SP nổi bật/Cửa hàng nổi bật/Khu vực/NV bán hàng/Doanh số SP) + 4 filter cùng hàng; 4 stat 24px + badge cảnh báo "Xác nhận 0%"; line chart CÓ trục Y + "Ngày bận rộn nhất" 31 cột; **filter lưu vào URL để share**; Xuất CSV per-tab | Mình `/analytics` chỉ có bảng hiệu suất staff trong Users; chưa có trang Phân tích riêng |
| **Quản lý cửa hàng** | Alert "shop chưa gán seller" + 6 stat (Slot 14/20, Đã kết nối, Số dư giữ, SP đồng bộ, Đơn 30d, Tổng số dư) + **bảng 18 cột**: Cửa hàng (3 tầng: tên+ENV+badge kết nối) / Tên tùy chỉnh (sửa inline hover) / Mã seller mono / Kênh logo / Thị trường / Người phụ trách / Người tạo / Tổng số dư (tooltip dotted) / Đang giữ / Đang xử lý / Khả dụng / Ứng dụng / Sản phẩm / Đơn 30d / Listing còn lại / Đồng bộ gần nhất / Chat (deep-link ?shop=) / ⋮ (menu 10 mục, xóa phải gõ tên, dialog gán seller tách "tính doanh số cho ai" vs "ai được mở shop") | Mình 9 cột; THIẾU: sản phẩm/đơn 30d/người tạo/thị trường/chat deep-link/sửa tên inline/alert chưa gán seller |
| **Tài khoản & Phân quyền** | Không stat; toolbar search + chip Vai trò/Trạng thái + badge "7 trên 20 chỗ" (tooltip seat model) + nút Mời; bảng 6 cột: Thành viên (avatar+tên+email) / Vai trò badge / Trạng thái chấm / **Shop (số shop được gán)** / Hoạt động gần nhất / ⋮ (đổi vai trò, gửi lại lời mời, vô hiệu hóa) | Mình thiếu cột Shop được gán + Hoạt động gần nhất; form mời còn thô |
| **Chat** | 3 cột **320 / flex / 320px**; item list 3 dòng ~74px (avatar 36 + **chip kênh đè góc avatar**, tên⟷giờ, mã shop, preview⟷badge unread); select Kênh/Trạng thái/Cửa hàng + nút **"Đồng bộ" per shop**; trạng thái hội thoại = ticket (Đang mở/Đang chờ/Đã xử lý) đổi ngay ở header; bubble max-w 78%, radius 16px đuôi 12px, **tên agent in trong bubble** 10px; tin PRODUCT_CARD/ORDER_CARD; email hệ thống khóa composer + notice; panel phải: đơn liên kết (ảnh 40, tài chính từng dòng, tracking+sự kiện mới nhất, returns, POD supplier) + nút "Đổi" re-link + dialog search đơn scope theo shop; click hội thoại = tự mark-read + pull tin mới | Mình khá gần; THIẾU: chip kênh đè avatar, tên agent trong bubble, nút Đồng bộ, card sản phẩm/đơn trong thread; item list của mình cao & thưa hơn |
| **Settlement** | 4 stat (Gộp/Thực nhận/Khấu trừ/Đơn quyết toán) + **bảng phụ "Số dư chờ thanh toán"** đặt TRƯỚC bảng chính (giải thích vì sao tiền chưa về, số âm hiện trần) + bảng chính 10 cột: Settlement (UUID mono + tài khoản nhận ****) / Kênh / Cửa hàng / Kỳ (2 tầng từ–đến) / Đã quyết toán / Gộp / **Khấu trừ đỏ** / **Thực nhận xanh đậm** / Trạng thái / ⋮ sticky-right; khấu trừ phân loại (Phí nền tảng/Phí thanh toán/Thuế/Hoàn tiền/Trợ giá ship/Điều chỉnh — KHÔNG tách FVF/Ad); nút "Kéo ngay" + "Xuất CSV" + badge UTC | Mình: bảng chưa đối chiếu + kỳ payout, chưa có màu semantic nhất quán/cell 2 tầng/xuất CSV/bảng giải thích số dư chờ |
| **Thanh toán** | 4 balance card compact = phương trình **Tổng = Giữ + Đang xử lý + Khả dụng**; bảng payout 10 cột (Thanh toán/Kênh/Cửa hàng/Trạng thái/Số tiền/Settlement/Dự trữ/Tỷ giá/Tài khoản bank che số/Ngày); empty-state giải thích đặc thù eBay + nút "Mở Sao kê" | Mình strip 5+4 ô đã ổn; THIẾU cột Settlement/Dự trữ/bank; empty-state chưa dẫn hướng |
| **Báo cáo doanh thu** (từ i18n) | 4 stat (Tổng DT + dòng "bị hoàn trả" riêng / Lợi nhuận ròng / **Biên TB** / Tổng đơn) + 2 cảnh báo amber ĐỊNH LƯỢNG ("chỉ x% có giá vốn, y% có phí sàn…", "COGS ước tính z% giá bán") + **P&L theo NGƯỜI BÁN** (10 cột: Người bán/Đơn/DT/Thuế/Giá vốn/Ship/Phí kênh/Phí ship sàn/Lãi ròng/Biên) + P&L theo kênh + bar "tỷ trọng lợi nhuận"; xuất CSV "để tính lương/hoa hồng" | Mình PnL có group-by nhưng thiếu strip tổng đầu trang + cột Thuế/Phí ship sàn tách riêng + xuất CSV |
| **Sản phẩm** (từ i18n) | 2 tab (Tất cả / **Đã kéo từ sàn**); cột: SP / Kênh / Template / Nguồn / Người tạo / DrXSKU / **Giá (3 tầng: giá + giá vốn + n biến thể)** / **Chất lượng (Tốt-Khá-Kém + % sẵn sàng)** / Đồng bộ cửa hàng (n cửa hàng, đang đăng, hẹn giờ, bị từ chối) / Chương trình / Trạng thái / Cập nhật / ⋮; bulk: đồng bộ, xóa nền AI, tiêu đề SEO AI, đổi template; **Nhập CSV tối đa 5000 dòng** + hẹn giờ + giãn cách đăng | **GAP LỚN NHẤT TOÀN APP: mình đang là card grid, mỗi SP chỉ lộ SKU/giá/thời gian.** Cần chuyển bảng + cột chất lượng (điểm sẵn sàng listing đã nằm trong spec Phase 8) |
| **Template** | Toolbar: search + 3 chip dashed + 3 switch (Chỉ preset/Hiện đã ẩn/**Thùng rác** = switch chứ không phải route) + Nhập + Tạo (→ trang editor riêng); **bảng 12 cột**: ☑/Template (tên+danh mục)/Kênh logo/Danh mục badge/**Biến thể "9 SKU"**/**Giá range**/Giá vốn/Người tạo "Dùng chung"/**Sản phẩm (đếm SP sinh từ template)**/**Mã code (cho import CSV)**/Cập nhật/⋮ | Mình: form trần trên đầu trang + bảng 5 cột; THIẾU đếm SP dùng template, khoảng giá, switch ẩn/thùng rác |
| **CrawlBot** (từ i18n) | Là trang CÀI ĐẶT extension: nút "Tải bot" zip; **Bot token manager** (bảng Token/Người tạo/Trạng thái/Dùng lần cuối/Hết hạn/⋮ thu hồi-xóa 2 dialog riêng; token `drxcb_…` hiện 1 lần); dialog hướng dẫn cài 5 bước có ảnh; card "Nguồn hỗ trợ" phân "Crawl đầy đủ" vs "Tiêu đề + ảnh" | Mình Crawler page là hướng dẫn + đếm; pattern token-per-device hay (mình đã có API key per user, có thể thêm nhãn thiết bị + dùng-lần-cuối) |

### 9.3 Kế hoạch ĐỢT 2 — phase UI-8 → UI-14 (mỗi phiên 1 phase, giữ nguyên ràng buộc mục 1 + DoD mục 8)

- **UI-8 Nền tảng mật độ — ✅ XONG 2026-08-26 (commit `632294e`):** `tbl2` có `tabular-nums` toàn bảng; class mới `.cell-sub` (12px) / `.cell-meta` (11px) cho cell nhiều tầng; quy ước ô trống `<span className="dot-empty">·</span>`; cột dính phải `.sticky-r` (TableShell nhận `sticky:'right'` cho th — td do renderRow tự thêm class); `.stat` nén (label 12px, số 20px, dòng chú thích `.f`, gradient `color-mix(--accent 3%)` theme-safe); filter control 32px. **Cố ý KHÔNG làm:** header cột dạng dropdown sort/ẩn kiểu DoctorX — click-đảo-chiều hiện tại nhanh hơn, dropdown chỉ đáng khi kèm ẩn cột (làm per-trang theo pattern Orders); row height giữ 52px (số đo DoctorX Orders thật cũng ~53px).
- **UI-9 Products card→BẢNG — ✅ XONG 2026-08-26 (commit `442d65a`):** bảng TableShell cột: ☑ / Sản phẩm (ảnh 40 + title + sub SKU·từ crawl) / Loại POD + Template (chỉ POD) / Giá 2 tầng (bán + "Vốn ·" khi thiếu) / SL / Trạng thái (pill + sub đã-chưa chỉnh) / Cập nhật / ⋮ sticky-r (Sửa · Tạo listing); chọn-tất-cả vào header bảng; FilterChip Loại POD multi thay select thô; bulk bar giữ nguyên. Verify light+dark seed local (đã xóa). **Cố ý KHÔNG làm:** tab "Đã kéo từ sàn" (đã có stat "Từ crawl", tab thêm sau nếu chủ dự án cần), cột ẩn/hiện per-cột (bảng mới 8 cột chưa cần), cột "Chất lượng %" (chờ engine Phase 8, không bịa điểm).
- **UI-10 Stores mở rộng — ✅ XONG 2026-08-26 (commit `c1d4be2`):** backend `EbayAccount.DisplayName` (migration tay `20260826180000`) + `PUT /api/ebay-accounts/{id}/display-name` (trim/rỗng=xóa/max 120/chỉ admin — test `EbayAccountStoreTableTests`, 99/99) + list trả `listingCount`/`orderCount30d` (2 query gộp); Stores: banner "chưa gán nhân viên" + stat Đơn 30 ngày + cột Listing/Đơn 30d/Chat (deep-link `/inbox?store=`) + ✎ sửa tên inline hover (tên gốc eBay xuống dòng phụ) + ⋮ sticky-r; Inbox nhận `?store=`; Users: cell 2 tầng tên+email, cột Shop được gán + Hoạt động gần nhất (`lastLoginAt` mới thêm vào UserDto). **Cố ý KHÔNG làm:** cột Thị trường (entity không lưu marketplace — đừng bịa), cột Người tạo (ConnectedByUserId có nhưng ít giá trị, chờ chủ dự án cần), dialog xóa gõ-lại-tên kiểu DoctorX (disconnect hiện dùng confirm — nâng sau nếu cần).
- **UI-11 Dashboard hàng 3 card — ✅ XONG 2026-08-26 (commit `ed4e078`):** backend `pipeline` đổi sang đếm PIPELINE NỘI BỘ 8 trạng thái (key = tên enum → frontend dùng `pipelineLabel` chung) + `staffRanking` tính đơn/doanh thu THẬT theo `AssigneeUserId` (trước trả 0 cứng — đừng quay lại), test trong `DashboardSummaryTests` (100/100). Frontend: hàng `.col-3` sau panel Đơn gần đây — card Quy trình xử lý đơn (progress 6px, CTA → `/orders?tab=unprocessed` — OrdersPage đọc `?tab=` sẵn) / Hoạt động listing (`listingActivity` đã có sẵn từ trước mà chưa render) / Nhân viên nổi bật (**ẩn với role Employee** — không lộ doanh thu đồng nghiệp). CSS mới `.act-list .act-row .mini-bar .rank-row .card-cta`. List Đơn gần đây đã có avatar+pill+giá từ UI-2, không đụng. **Cố ý KHÔNG làm:** stat "Tỷ lệ xử lý đúng hạn" riêng (card pipeline đã cho thấy phân bố; thêm stat sau nếu chủ dự án cần), donut theo kênh (mới 1 kênh eBay — vô nghĩa).
- **UI-12 Chat polish — ✅ XONG 2026-08-26 (commit `447dfe4`):** backend `POST /api/inbox/sync` (ebayAccountId tùy chọn, scope theo vai trò, Kế toán 403 — test trong OrderAndInboxTests, 101/101); nút "⟳ Đồng bộ" cạnh Đọc hết (lọc 1 store → chỉ kéo store đó); item 3 dòng ~74px (avatar 36, dòng 2 = store · → phụ trách — BỎ chữ trạng thái vì tab lọc + thread head đã có); bubble max 78% / radius 16 đuôi dưới 12 / chữ 14px / **tên nhân viên 10px trong bubble mình** / timestamp căn phải / `pre-wrap`; panel phải label 12px. **Cố ý KHÔNG làm:** chip kênh đè avatar (mới 1 kênh eBay — vô nghĩa, làm khi đa kênh); badge SỐ tin chưa đọc per hội thoại (backend chỉ có cờ Unread, đếm số cần đổi schema — chưa đáng); preview đang có thể hiện cả ghi chú nội bộ (hành vi cũ từ `ef24925`, nội bộ xem nên không lộ gì — muốn đổi thì lọc Note khỏi lastMessagePreview backend).
- **UI-13 Finance — ✅ XONG 2026-08-26 (commit `0d06abe`):** backend `PnlReportDto.Totals` (cộng từ rows + `FinanceMath.Margin`, có test); Settlement thêm bảng "Số dư chờ thanh toán" per shop TRƯỚC Kỳ payout (từ `/api/finance/balance` stores, khả dụng âm đỏ trần); màu tiền semantic `.money.pos/.money.neg` (phí −đỏ, payout SUCCEEDED xanh, cột trừ PnL đỏ); PnL strip 4 ô tổng (lợi nhuận có nhãn "tạm tính" khi độ phủ <100%); Xuất CSV 5 bảng qua `lib/csv.ts` dùng chung; quét "—" → "·". **Cố ý KHÔNG làm:** dòng "bị hoàn trả" trong PnL (REFUND chưa vào công thức — nợ tính năng mục 2 HANDOFF-AI, chờ chủ dự án chốt); cell 2 tầng mã + tài khoản nhận trong Kỳ payout (schema Payout không lưu tài khoản bank — đừng bịa); cột "Ads/tách loại phí" (chờ chip mở rộng finance sync đọc marketplaceFees[]).
- **UI-14 Hướng dẫn ⓘ + Templates — ✅ XONG 2026-08-26 (commit `7c78f2e`) — TOÀN BỘ ĐỢT 2 UI-8→UI-14 HOÀN TẤT.** Component `InfoPanel` (nút ⓘ + drawer 352px trượt phải, Escape/» đóng, portal ra body) thay tooltip h-info trên 12 trang, nội dung hướng dẫn bám hành vi thật; trang mới có bảng thì thêm InfoPanel tương tự. Templates: cột "Sản phẩm dùng" (đếm client từ products.listingTemplateId), form thu gọn mặc định. Control 32px đã xong từ UI-8 (filter-bar). **Cố ý KHÔNG làm:** nội dung hướng dẫn cho trang detail/Settings/Crawler (trang phụ, tooltip đủ); switch "Thùng rác/đã ẩn" kiểu DoctorX cho Templates (đã có nút Tắt/Bật lại + includeInactive).

**Cố ý KHÔNG làm (chốt với chủ dự án rồi mới đổi):** không đổi primary sang xanh lá DoctorX (giữ Manus Hub xanh dương); không Flash Deal/Khuyến mãi (mục 3 Cấm); không content full-bleed ngay (giữ max-width 1440, nới lên full khi chủ dự án duyệt); không cột "Chất lượng %" khi chưa có engine chấm điểm thật; không bảng "Khu vực/Doanh số SP" của Phân tích (chưa đủ dữ liệu tổng hợp — chờ Phase 7/8).
