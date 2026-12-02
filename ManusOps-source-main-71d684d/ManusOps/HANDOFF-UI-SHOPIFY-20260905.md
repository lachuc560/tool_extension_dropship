> **ĐÃ THAY (2026-09-25):** Minsu chọn giao diện **Aven** (dự án mẫu dựng bằng Grok) thay cho token Polaris của file này.
> Đề bài mới: `CODEX-TASKS-20260925-AVEN-UI.md` · hợp đồng thị giác: `docs/design/aven/`. Mục 2 (nguyên tắc), 5b (tách CSS theo trang),
> 6 (cách dựng bản xem thử, chụp ảnh) **vẫn dùng**; mục 3 (token Polaris) và 4 (bảng component) **hết hiệu lực**.

# HANDOFF — Làm mới toàn bộ giao diện ManusOps theo kiểu Shopify (bắt đầu 2026-09-05)

> Đọc file này trước khi làm bất kỳ phần nào. Bối cảnh dự án chung ở `AGENTS.md`, `HANDOFF-AI-NEXT-20260904.md`. Nhật ký lỗi ở
> `LOI-CAN-SUA-20260904.md`. Đây là handoff **riêng cho đợt giao diện**, mỗi phần một phiên, phiên sau chỉ cần file này + phần được giao.

## 1. Vì sao làm lại
Minsu (2026-09-05): giao diện hiện tại "không đẹp, không rõ ràng", muốn **sạch như Shopify**. Nguyên nhân AI tự nhận: hệ giao diện lớn
dần theo tính năng (L1–L20), CSS hơn 1.500 dòng với vài chục lớp gần giống nhau; dùng quá nhiều màu, viền, bóng, viên; mỗi trang một chút
khác. Cách chữa: **làm lại nền một lần** (token + ~12 component theo Polaris), rồi **chuyển từng trang**, không đổi luồng, không đổi số liệu.
Genspark chỉ còn dùng khi cần ý tưởng bố cục; không giao code trang cho Genspark nữa (`docs/GENSPARK-MOCKUP-BRIEF.md` giữ để tham khảo).

## 2. Nguyên tắc bất di bất dịch (áp cho mọi phần)
1. **Một font**: Inter (bỏ Plus Jakarta Sans). Cỡ chữ chỉ dùng 12 / 13 / 14 / 16 / 20 / 24. Đậm chỉ 450 / 550 / 650.
2. **Một thang xám, một màu link, ba màu trạng thái** (thành công, cảnh báo, nguy hiểm) + thông tin. Không tint tùy hứng, không gradient.
3. **Thẻ trắng, viền 1px #e3e3e3, bo 12px, bóng gần như không** (`shadow-100`). Nền trang #f1f1f1. Không bóng đổ trên thẻ thường.
4. **Nút chính màu tối** (#303030, chữ trắng) như Shopify; nút phụ trắng viền; nút nguy hiểm đỏ chỉ trong hộp xác nhận. Mỗi trang **một** nút chính ở góc phải tiêu đề.
5. **Bảng**: không kẻ dọc, không sọc, hàng 44px (dày) / 52px khi có ảnh, chữ 13px, header 12px xám 550, số canh phải mono `tabular-nums`, trạng thái là **badge xám nhạt** trừ khi cần chú ý (thành công xanh lá, cảnh báo cam, lỗi đỏ). Vạch màu bên trái dòng chỉ dùng cho quá hạn.
6. **Khung trang thống nhất**: breadcrumb 12px → tiêu đề 20px (650) trái, nút chính phải → (tùy chọn) dải KPI → thẻ nội dung xếp dọc, cách nhau 16px. Lề trang 24px. Rộng nội dung tối đa 1200px ở 1440.
7. **Bộ lọc**: một hàng gồm ô tìm + chip lọc (viền đứt, "+ Tên lọc") + "Lưu bộ lọc"; tab trạng thái đặt **trong thẻ bảng** ở trên bảng, có số đếm dạng badge nhỏ.
8. **Trạng thái rỗng / lỗi / đang tải** bắt buộc mỗi vùng dữ liệu, cùng một component.
9. **Tiếng Việt** toàn bộ chữ; không `Date.now()` trong render; không thêm thư viện; mọi test hiện có phải xanh; không đổi API/DTO/luồng.
10. **Mỗi phần một commit**, kèm ảnh chụp 1440px và 1180px của bản dựng tạm (`frontend/qa-pages.html` + `src/qa-pages.tsx`, xóa trước khi commit) dán vào LOI. Minsu duyệt bằng ảnh rồi mới deploy.

## 3. Token nền (từ `@shopify/polaris-tokens`, theme sáng — dùng nguyên, không tự chế)
```
Nền trang            --bg: #f1f1f1          Thẻ/bảng: --surface: #ffffff      Phụ: --surface-2: #f7f7f7
Hover dòng           --surface-hover: #f7f7f7   Chọn: --surface-selected: #f1f1f1
Viền                 --border: #e3e3e3      Viền nhạt: --border-2: #ebebeb    Viền đậm: --border-3: #cccccc
Chữ                  --text: #303030        Phụ: --text-2: #616161            Mờ: --text-3: #b5b5b5
Link / focus         --link: #005bd3        Focus ring: 2px #005bd3
Nút chính            --fill-brand: #303030 (chữ #fff)   Nút chọn (selected fill): #cccccc
Thành công           fill #047b5d · nền #cdfed4 · chữ #014b40
Cảnh báo (warning)   fill #ffb800 · nền #fff1e3 · chữ #5e4200
Chú ý (caution)      nền #fff8db · chữ #4f4700
Nguy hiểm (critical) fill #c70a24 · nền #fee8eb · chữ #8e0b21 · viền #fec1c7
Thông tin            fill #91d0ff · nền #eaf4ff · chữ #003a5a
Bo góc               4 / 8 / 12 / 16px; pill 999px          Viền: 1px (0.0625rem), đậm 2px
Bóng                 shadow-100: 0 1px 0 rgba(26,26,26,.07) · shadow-200: 0 3px 1px -1px rgba(26,26,26,.07) · shadow-300 (popover): 0 4px 6px -2px rgba(26,26,26,.2)
Chữ                  Inter; 11/12/13/14/16/20/24px; line-height 12/16/20/24/28; weight 450/550/650/700; mono: ui-monospace, SF Mono, Menlo
Khoảng cách          2 / 4 / 6 / 8 / 12 / 16 / 20 / 24 / 32px (lưới 4px)
```
Giữ **tên biến cũ** trong `tokens.css` dưới dạng alias trỏ sang giá trị mới (ví dụ `--accent` → `--link`, `--surface-subtle` → `--surface-2`)
để trang chưa chuyển vẫn chạy, rồi xóa alias ở phần cuối.

## 4. Bộ component nền (thư mục `frontend/src/ui/`, mỗi file một component, có test nhỏ)
| Component | Thay cho lớp cũ | Ghi chú |
|---|---|---|
| `Page` + `PageHeader` | `.page`, `.page-head`, `.breadcrumb`, `.page-tools` | breadcrumb, tiêu đề, phụ đề ngắn, nút chính/phụ, nút (i) hướng dẫn |
| `Card` (+ `CardHeader`, `CardSection`) | `.panel`, `.panel-head`, `.stat` | thẻ trắng viền 1px bo 12px, padding 16, section cách 1px viền nhạt |
| `KpiStrip` | `.stats-row` | 4–6 ô trong một thẻ, số 20px 650, nhãn 12px xám, không màu nền |
| `DataTable` | `TableShell` (giữ props, đổi kiểu) | header xám, hàng 44/52px, tick chọn, sort, phân trang, sticky cột cuối, `is-selected` |
| `Badge` | `.pill` mọi biến thể | tone: default(xám) · success · warning · critical · info · attention; chữ 12px 550; có chấm nhỏ tùy chọn |
| `Button` | `.btn` mọi biến thể | variant: primary(tối) · secondary(trắng) · plain(chữ link) · critical; size md 32px / sm 28px |
| `Filters` | `.filter-bar`, `FilterChip` | ô tìm + chip lọc viền đứt + Lưu bộ lọc + khe phải |
| `Tabs` | `.panel-tabs`, `.tab`, `od-smartbar` | tab chữ + badge số, gạch dưới 2px tối khi chọn; tone màu chỉ ở badge |
| `EmptyState` / `ErrorBanner` / `Skeleton` | `.empty`, `.banner`, `Skeleton*` | một kiểu cho cả app |
| `Money` | `.neg`, `.pos`, `.money` rời | số tiền trong bảng: mono, nowrap, âm đỏ; `sub` cho dòng phụ (phí…) |
| `Banner` | `.banner`, `.notice` | tone info/success/warning/critical, có tiêu đề + nội dung + hành động |
| `BulkBar` | `.bulk-bar`, `.od-bulk` | nổi ở đáy, nền tối, giống Shopify khi tick |
| `Drawer` / `ConfirmDialog` | giữ, đổi kiểu | Drawer 480px viền trái, Dialog 480px bo 12px, nút chính tối |
| `AppShell` | `AppLayout` | sidebar 240px nền #ebebeb chữ 13px, mục chọn nền trắng bo 8px; header 56px trắng viền dưới |

## 5. Chia phần, ai code, model nào
| Phần | Nội dung | Ai code | Model | Duyệt |
|---|---|---|---|---|
| **P0 Nền** | `tokens.css` mới + alias; `ui/` 13 component ở mục 4 + test; `AppShell` (sidebar, header, dải Production); style gốc `index.css` phần chung (body, form, input, select, table base); bản dựng tạm chụp **Đơn hàng + Sản phẩm** để thấy nền mới trên trang chưa chuyển | AI | **Fable 5.1** (quyết định ảnh hưởng mọi trang) | Minsu xem ảnh, chốt màu nút chính tối hay xanh |
| **P1** | Đơn hàng + Chi tiết đơn (mockup Genspark chỉ tham khảo bố cục) | AI | **Fable** (tiền, hoàn tiền, SLA) | ảnh 1440 + 1180 |
| **P2** | Tin nhắn (3 cột) | AI | **Fable** (bố cục phức tạp, SLA) | ảnh |
| **P3** | Tổng quan (POD + Dropship), Phân tích, Tài chính 4 tab | AI | **Fable** (số liệu) | ảnh |
| **P4** | Sản phẩm, Chi tiết sản phẩm, Lịch sử crawl, Crawler, AI Studio | AI | **Sonnet 5** | ảnh |
| **P5** | Listing, Chi tiết listing, Mẫu listing | AI | **Sonnet 5** | ảnh |
| **P6** | Cửa hàng, Sức khỏe tài khoản, Công việc | AI | **Sonnet 5** | ảnh |
| **P7** | Cài đặt, Thành viên, Team, Cảnh báo, Nhật ký, Đăng nhập | AI | **Sonnet 5** | ảnh |
| **P8 Dọn** | Xóa lớp CSS cũ không còn dùng, bỏ alias token, kiểm dark mode (nếu giữ), kiểm 375px cho trang nhân viên hay mở trên điện thoại (Đơn hàng, Tin nhắn) | AI | **Sonnet 5** | lint + ảnh |
Thứ tự: **P0 trước, một mình.** Sau khi Minsu duyệt P0, **P1 + P2 + P3 chạy song song** (ba phiên Fable, mỗi phiên một worktree), rồi P4–P7 song song (Sonnet), P8 cuối.

### 5b. Chạy song song P1–P3 (và P4–P7) mà không giẫm nhau
- **P0 phải tách CSS theo trang trước**: `index.css` chỉ giữ phần chung (reset, form, bảng gốc, tiện ích); CSS riêng của mỗi trang chuyển sang
  `frontend/src/pages/<trang>.css` và `import './<trang>.css'` trong file trang đó. Nhờ vậy mỗi phần chỉ sửa file của mình, không đụng `index.css`.
- Các file **cấm sửa** trong P1–P7: `frontend/src/ui/*`, `tokens.css`, `index.css`, `AppLayout.tsx`, `types.ts`. Thiếu gì trong bộ nền thì ghi vào mục 8
  "Cần thêm ở nền", để một phiên riêng bổ sung; tuyệt đối không vá tạm bằng CSS trang.
- Mỗi phần một nhánh từ `main`: `ui/p1-orders`, `ui/p2-inbox`, `ui/p3-finance`… làm trong worktree riêng
  (`git worktree add ../Ebay-Manager-Grok-p1 -b ui/p1-orders`; frontend cần `npm install` riêng trong worktree). Mỗi phiên tự chạy lint/tsc/test/build
  và chụp ảnh bằng bản dựng tạm; cổng dev server khác nhau để mở cùng lúc (P1: 5173, P2: 5174, P3: 5175 — `npm run dev -- --port`).
- Ghép: Minsu duyệt ảnh từng phần → merge vào `main` theo thứ tự xong trước ghép trước (`git merge --no-ff`), chạy lại toàn bộ test trên `main`,
  deploy **một lần** sau khi ghép cả ba. Xung đột chỉ có thể ở `LOI-CAN-SUA-20260904.md` và mục 8 file này — giải quyết bằng cách giữ cả hai đoạn.
- Cách mở: trong app AI Code mở ba phiên (ba tab), mỗi tab chọn model Fable, gõ câu ở mục 6 kèm tên phần. Không dùng một phiên gọi ba agent con:
  chụp ảnh cần trình duyệt riêng của từng phiên.
- Thời gian ước tính: P0 một buổi; P1–P3 song song một buổi; P4–P7 song song nửa buổi; P8 nửa buổi. Tuần tự sẽ gấp đôi.

## 6. Cách làm một phần (checklist cho phiên mới)
1. Đọc mục 2–4 file này; mở trang sẽ chuyển và `frontend/src/ui/` để dùng đúng component, **không** tạo lớp CSS riêng cho trang trừ bố cục đặc thù (đặt tiền tố theo trang, ví dụ `.orders-…`).
2. Chuyển JSX sang component nền; xóa lớp cũ của trang khỏi `index.css` ngay trong cùng commit.
3. Chạy: `cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build`.
   Rồi soát bằng skill: `od-craft` (đủ 5 trạng thái? có dấu hiệu AI slop?) và `web-design-guidelines` (nhãn, focus, biểu mẫu, aria-live) trên các file vừa sửa.
4. Bản dựng tạm: tạo `frontend/qa-pages.html` + `src/qa-pages.tsx` (mẫu ở LOI L17/L20: MemoryRouter + AppLayout thật + `window.fetch` giả), chụp 1440 và 1180, dán mô tả vào LOI mục mới, **xóa hai file tạm** trước khi commit. `launch.json` tạm đặt ở thư mục làm việc rồi xóa.
5. Commit một phần một lần, tin nhắn tiếng Việt, nêu phần (P1…) và trang. Push. **Không deploy** cho tới khi Minsu duyệt ảnh; deploy bằng `./scripts/deploy.sh` (không `--sync` trừ khi có sửa đồng bộ).
6. Ghi cuối file này: phần nào xong, commit nào, Minsu đã duyệt chưa.

## 7. Nguồn tham chiếu
- Token: `@shopify/polaris-tokens` (`https://cdn.jsdelivr.net/npm/@shopify/polaris-tokens/dist/css/styles.css`), giá trị đã chép ở mục 3.
- Tài liệu Polaris đã chuyển về `https://shopify.dev/docs/api/polaris` (trang cũ polaris.shopify.com chuyển hướng).
- **Skill trên máy Minsu (dùng theo thứ tự này):**
  1. `od-craft` — **bắt buộc đọc trước khi báo xong mỗi phần**: `state-coverage.md` (5 trạng thái mọi vùng dữ liệu: đang tải, rỗng, lỗi, có dữ liệu, biên) và `anti-ai-slop.md` (dấu hiệu giao diện AI). Còn có typography, color, accessibility-baseline, form-validation, animation-discipline, laws-of-ux. Nguồn: OpenDesign `craft/` (Apache 2.0), tải 2026-09-05.
  2. `web-design-guidelines` — checklist Web Interface Guidelines của Vercel: nhãn cho nút chỉ có biểu tượng, vòng focus thấy được, lỗi biểu mẫu cạnh ô, `aria-live` cho cập nhật bất đồng bộ, `<button>` cho hành động. Chạy khi soát code một trang trước khi commit.
  3. `design-review` — soát bằng mắt kèm ảnh trước/sau, hợp với cách làm ở mục 6.
  4. `ui-ux-pro-max` — tra quy tắc UX rời; gợi ý "design system" của nó **không** dùng cho dự án này.
  5. `frontend-design` (Trợ lý AI) — thiên về giao diện "khác biệt", chỉ lấy phần typography/khoảng cách.
  Không cài thêm skill nào khác từ OpenDesign: phần còn lại thiên về landing page, poster, video, không hợp app quản trị.
- Gu của Minsu: bảng dày kiểu DoctorX + chi tiết kiểu eBay, phải có ảnh sản phẩm và trạng thái tiền về (`releases/doctorx-ref/`, `releases/genspark-ref/orders/`).

## 8. Tiến độ
- 2026-09-05: viết handoff, lấy token Polaris, cài skill `frontend-design`; Minsu chốt chạy song song P1–P3 sau P0 (mục 5b); cài thêm từ OpenDesign: `od-craft`, `web-design-guidelines`, `design-review`.
- 2026-09-05 tối (AI, Fable 5.1): **P0 xong, chờ Minsu duyệt ảnh** — chi tiết ở LOI mục P0. Commit: xem `git log` (tin nhắn bắt đầu "P0 nền Shopify").
  Gồm: `tokens.css` Polaris + alias; `ui/` 13 component + `ui.css` + 11 test; `AppShell` (+ `AppLayout.css`); `index.css` còn 353 dòng (chung + "Legacy dùng chung");
  CSS tách 23 trang + 10 component theo mục 5b; bỏ Plus Jakarta; `TableShell`/`Skeleton` cũ chỉ còn re-export từ `ui/`.
  Ảnh 1440/1180 Đơn hàng + Sản phẩm ở `releases/p0-shots/` (đã gửi Minsu). **Chưa deploy.** Minsu chốt màu nút chính (tối / xanh).
  Lưu ý cho P1–P7: (1) `index.css` phải import trước mọi component trong `main.tsx` — đừng đổi thứ tự; (2) trang mới import từ `../ui`
  (`Page, PageHeader, Card, KpiStrip, DataTable, Badge, Button, Filters, Tabs, EmptyState, ErrorBanner, SkeletonRows, Banner, BulkBar, Drawer, ConfirmDialog, FilterChip`);
  (3) `.od-head` của Đơn hàng đã đổi thành `.orders-head` (Chi tiết đơn giữ `.od-head`); (4) mọi lớp trong khối "Legacy dùng chung" của `index.css` là để xóa,
  không dùng cho trang mới; (5) `DataTable` có `rowHeight="lg"` cho hàng có ảnh và `fluid` cho bảng nhỏ trong cột hẹp.
- 2026-09-05 23:20: **Minsu đã duyệt P0** (commit `7c522ca`), chốt nút chính màu tối `#303030` (giữ nguyên `--fill-brand`). Bắt đầu P1 + P2 + P3 song song.
  Worktree đã tạo sẵn và đã `npm install` (phiên P1–P3 KHÔNG cần tạo lại):
  `../Ebay-Manager-Grok-p1` nhánh `ui/p1-orders` (dev port 5173) · `../Ebay-Manager-Grok-p2` nhánh `ui/p2-inbox` (5174) · `../Ebay-Manager-Grok-p3` nhánh `ui/p3-finance` (5175).
  Chụp ảnh: Chrome headless `--headless=new --hide-scrollbars --timeout=20000 --window-size=1440,1100 --screenshot=<png> <url>` (Playwright chưa cài; `preview_start` của app không nhận cwd ngoài AI-OS).
  Mẹo P3: bản dựng tạm đặt `document.title = 'qa:' + scrollHeight` mỗi 200ms, chạy `--dump-dom --virtual-time-budget=6000` để lấy chiều cao rồi chụp với `--window-size=W,H` đúng bằng trang, không dư nền.
- 2026-09-06 (AI, Fable 5.1): **P3 xong, chờ Minsu duyệt ảnh** — Tổng quan (POD + Dropship), Phân tích, Tài chính 4 tab trên nhánh `ui/p3-finance`; chi tiết ở LOI mục P3; ảnh `releases/p3-shots/` (12 ảnh 1440 + 1180). lint/tsc/42 test/build đạt. Chưa merge, chưa deploy. Minsu chốt 2026-09-06: Tài chính giữ một tiêu đề "Tài chính" + hàng tab.
- 2026-09-06 sáng (AI, Fable 5.1): **Minsu duyệt ảnh P3 → đã ghép `ui/p3-finance` vào `main` (merge `1c9900e`), push GitHub; main 44/44 test, lint/tsc/build đạt. CHƯA deploy** — đợi P1, P2 ghép xong rồi deploy một lần. Worktree `../Ebay-Manager-Grok-p3` có thể xóa (`git worktree remove`).

- 2026-09-06 sáng (AI, Fable 5.1): **P2 Tin nhắn xong, chờ Minsu duyệt ảnh** — nhánh `ui/p2-inbox`, commit "P2 Tin nhắn…" (xem `git log`), chi tiết ở LOI mục P2.
  Ảnh `releases/p2-shots/p2-inbox-1440.png` + `p2-inbox-1180.png` (kèm rỗng / thư eBay / 900px). Quyết định đáng nhớ: nút chính duy nhất của trang là **Gửi** trong ô soạn,
  Đồng bộ và Đọc tất cả là nút phụ ở tiêu đề. lint/tsc/42 test/build đạt.
- 2026-09-06 sáng (AI, Fable 5.1): **Minsu duyệt ảnh P2 → đã ghép `ui/p2-inbox` vào `main`** (merge `--no-ff`, xem `git log`), thêm cảnh báo rời tab khi còn nháp + lỗi tải mẫu trả lời.
  Main lint/tsc/test/build đạt. **Chưa deploy — còn chờ P1 ghép rồi deploy một lần.**

### Cần thêm ở nền (ghi từ P1–P7)
- (P2) `Filters`: ô tìm có `flex-basis 260px / min-width 200px` nên trong cột 360px sẽ xuống dòng khi có chip; cần prop `dense`/`narrow` (co được tới ~140px). P2 tạm dùng `input[type=search]` gốc + biểu tượng trong `.inbox-search`.
- (P2) `SkeletonRows`: cần biến thể `variant="list"` (ảnh 48 + 2 dòng, cho danh sách hẹp) và `variant="chat"` (bong bóng trái/phải). P2 tạm ghi đè cột lưới `.ui-skeleton-row` trong `InboxPage.css` (`.inbox-skeleton`, `.inbox-thread-skeleton`) — xóa khi nền có.
- (P2) `Icon`: thiếu `paperclip` (đính kèm) và `reply` (tin cuối do mình gửi). P2 vẽ SVG kẹp giấy tại chỗ trong `InboxPage.tsx`, còn ↩ là ký tự.
- (P2) `Avatar` chữ cái đầu (xám, cỡ 20/24/32) chưa có trong `ui/`; P2 tự vẽ `.inbox-avatar`. P1 (người phụ trách) và P6 (thành viên) chắc cũng cần — nên đưa vào nền một lần.
- (P2) Chip có nút xóa (tag removable) cho mẫu trả lời / bộ lọc đã lưu chưa có; P2 tự vẽ `.inbox-macro`.
- (P2) `EmptyState` không có cách căn giữa theo chiều cao vùng chứa (fill); P2 bọc `.inbox-thread__empty { display:grid; place-items:center }`.
- 2026-09-06 (AI, Fable 5.1): **P1 xong, Minsu ĐÃ DUYỆT trưa 2026-09-06, đã ghép vào `main`** — nhánh `ui/p1-orders` (worktree `../Ebay-Manager-Grok-p1`), chi tiết ở LOI mục P1.
  Đơn hàng + Chi tiết đơn chuyển hẳn sang `ui/` (Page, Tabs trong thẻ, Filters, DataTable, Badge, BulkBar, Banner, EmptyState, ErrorBanner, Skeleton);
  CSS trang chỉ còn lớp `orders-*` / `od-*`. `fundsState()` dùng chung ở `lib/orders.ts`; `timeAgo(iso, now)`. 48/48 test. Ảnh `releases/p1-shots/`.
  Minsu giao AI chốt 3 điểm mở: (1) bộ cột mặc định rút còn 7 cột, người mua vào ô Đơn hàng, tổng + phí dưới Thực nhận, vận đơn trong ô Xử lý → bảng vừa khít 1440 (1150/1150 px), trang dùng `Page width="full"`; (2) tab "Tất cả" đứng đầu; (3) bỏ dải tiến trình 4 bước + avatar màu. Deploy main sau khi ghép P1.

### Cần thêm ở nền (ghi từ P1–P7)
- (P1) **`DescriptionList`** (cặp nhãn – giá trị, biến thể hàng và lưới 3 cột): Đơn hàng (Xem nhanh) và Chi tiết đơn đang tự vẽ `orders-kv` / `od-kv` bằng token; Chi tiết listing/sản phẩm (P4–P5) cũng cần — nên đưa vào `ui/` rồi thay ở P8.
- (P1) **`Avatar`** chữ cái đầu 22px xám (cột Người phụ trách) — P6/P7 (Công việc, Thành viên) sẽ cần cùng kiểu.
- (P1) `Skeleton` chưa có mốc "tải lâu hơn bình thường" sau 15 giây (od-craft state-coverage); cân nhắc thêm ở nền một lần cho cả app.
- (P3) `KpiStrip`: mỗi ô cần `role="group"` + `aria-label` = nhãn (screen reader gọi tên từng ô; test Phân tích/Tài chính đang tìm `role=group` theo nhãn) và prop `badge` cạnh nhãn (badge "Phủ n%"). Trong lúc chờ, Phân tích và Tài chính dựng `StatStrip` cục bộ bằng đúng lớp `.ui-kpi-strip/.ui-kpi`; khi nền có thì đổi lại.
- (P3) Lớp tiện ích số tiền âm/dương và `white-space: nowrap` cho ô số canh phải trong `DataTable` (đang dùng `.neg/.pos` ở khối tiện ích `index.css` + rule `td.align-r { white-space: nowrap }` đặt trong CSS trang Tài chính/Phân tích). Nên chuyển vào `ui.css` hoặc thêm component `Money`.
- (P3) `CardHeader` có `description` dài + `actions` thì mô tả kéo header cao không đều giữa hai thẻ cạnh nhau (Tổng quan: Đơn gần đây / Quy trình đơn). Cân nhắc `min-height` cho header hoặc cho phép `description` nằm dưới hàng tiêu đề + actions.
- (P3) `Tabs` chưa hỗ trợ tab là liên kết (`to`) — Tài chính điều hướng bằng `useNavigate` trong `onChange`; nếu nhiều trang cần tab theo route thì thêm biến thể `Tabs` render `<Link role="tab">`.
- **P0.1 (2026-09-06, Opus 5, commit "P0.1 nền bổ sung"): đã làm 4 mục P3 ghi.** `KpiStrip` mỗi ô có `role="group"` + `aria-label`
  (lấy từ `label` khi là chuỗi, hoặc prop `ariaLabel`) và prop `badge` cạnh nhãn → Phân tích/Tài chính bỏ `StatStrip` cục bộ, dùng `KpiStrip`.
  `Tabs` nhận `to` cho tab điều hướng theo route (render `<Link role="tab">`, vẫn gọi `onChange`) → Tài chính đổi sang `to` giữ `?days&shopId`.
  `CardHeader` có `stackDescription` để mô tả nằm dưới hàng tiêu đề + hành động (hai thẻ cạnh nhau cao đều).
  Component `Money` (mono, nowrap, âm đỏ / dương xanh lá, dòng phụ `sub`) thay `.neg/.pos` rời; `.ui-table td.align-r` đã nowrap sẵn trong `ui.css`.
  Test nền: 44/44. **P3 khi merge nhớ đổi 3 chỗ `StatStrip` → `KpiStrip` và tab Tài chính sang `to`.**
- **P7 (2026-09-06, Sonnet 5): xong 6 trang, chờ Minsu duyệt ảnh, chưa merge/deploy.** Cài đặt, Thành viên, Team, Cảnh báo, Nhật ký hệ thống
  chuyển sang `Page/PageHeader/Card/CardHeader/DataTable/Badge/Button/LinkButton/Tabs/KpiStrip/EmptyState/ErrorBanner/Banner` từ `../ui`; bốn trang
  đầu dùng chung một sub-nav bằng `<Tabs to=…>` (Thành viên/Team/Cảnh báo/Cài đặt chung) thay `.sub-nav` cũ. Bỏ 4 màu tint riêng của 4 thẻ tính năng
  ở Cài đặt (vi phạm mục 2.2 "không tint tùy hứng") — icon xám trung tính đồng nhất. Bỏ avatar gradient ở Thành viên/Nhật ký (lớp `.gradient` + tone
  đã không còn CSS từ P0) — dùng `.avatar`/`.avatar-sm` phẳng có sẵn ở `AppLayout.css`. Đăng nhập: theo yêu cầu Minsu, bỏ bố cục 2 cột quảng cáo,
  còn **một cột giữa**, không bọc `AppShell` (route `/login` vốn đã ở ngoài `AppLayout`). Không sửa `ui/*`, `tokens.css`, `index.css`,
  `AppLayout.tsx` hay các component dùng chung (`AlertRuleEditor`, `ConfirmDialog`, `RowMenu`, `InfoPanel`, `AppSelect`, `TableShell`/`Skeleton` —
  hai cái sau đã là shim re-export từ `ui/` từ P0 nên không cần đổi). Soát bằng `od-craft` (đủ 5 trạng thái mỗi bảng: tải/rỗng/lỗi/có dữ liệu/biên —
  tên thành viên rất dài không vỡ bảng; không dấu hiệu AI slop) và `web-design-guidelines` (label, aria-label nút chỉ icon, focus, "…" thay "...").
  Kiểm tra: lint, tsc, **44/44**, build đều sạch. Bản dựng tạm: `qa-pages.tsx` mới (khác kiểu MemoryRouter cũ) — `HashRouter` thật +
  `AuthProvider`/`WorkspaceProvider`/`AppLayout` thật, giả `window.fetch` cho mọi endpoint cần, seed `localStorage` token trước khi mount (bỏ qua
  khi route là `/login` để trang Đăng nhập ở đúng trạng thái chưa đăng nhập); chạy `vite --port 5179`, chụp bằng Chrome headless
  (`--headless=new --window-size=1440x1200|1180x1200 --screenshot=`), ảnh ở `releases/p7-shots/` (đã gửi Minsu), đã xóa `qa-pages.html`/`qa-pages.tsx`
  trước commit. Bảng Thành viên tràn ngang ở 1180px (cột Thao tác) — đã kiểm bằng DOM (`scrollWidth` > `clientWidth`, cuộn gọn trong thẻ, không
  tràn khỏi trang) — hành vi giống các bảng khác đã duyệt, không phải lỗi mới.
- **P6 (2026-09-06, AI, Sonnet 5): xong, chờ Minsu duyệt ảnh.** Commit `d4e59fe` nhánh `ui/p6-stores` (chưa push).
  Cửa hàng (`EbayAccountsPage`), Sức khỏe tài khoản (`AccountHealthPage`), Công việc (`MyWorkPage`) chuyển sang `ui/`.
  Giữ nguyên luồng kết nối eBay + ô chọn mở link ở hồ sơ Chrome khác. `MyWorkPage` không có CSS riêng trước đó — phần khung
  trang (KPI, bộ lọc, dải luồng phối hợp) vốn nằm chung trong `features/tasks/tasks.css`; đã dọn các lớp chỉ trang này dùng
  (`task-summary-grid`, `task-toolbar`, `task-search`…) khỏi file đó (không đụng lớp `task-item*`/composer/drawer dùng chung
  với Đơn hàng, Tin nhắn) và tạo `pages/MyWorkPage.css` cho phần bố cục đặc thù còn lại (Kanban, luồng phối hợp).
  Bắt được và sửa luôn một lỗi có sẵn từ trước P6: ô "chưa đồng bộ" (số dư chưa có) nằm trong `<td className="money align-r">`
  nên bị áp font mono — font mono không có glyph dựng sẵn cho "ư/ồ/ộ", trình duyệt phải chắp chữ từ font khác nên chữ giãn ra
  bất thường; tách "money" ra khỏi `td`, chỉ bọc quanh số tiền thật. Soát bằng `od-craft` (đủ 5 trạng thái, không dấu hiệu AI
  slop) và `web-design-guidelines` (thêm `aria-label` cho ô chọn team còn thiếu). lint 0 cảnh báo, `tsc -b` đạt, 44/44 test, build đạt.
  Ảnh 1440/1180 gửi thẳng Minsu qua chat (không lưu trong repo). **Chưa merge, chưa deploy.**
- (P4, P5, P7 ghi tiếp vào đây)
- 2026-09-06 (AI, Sonnet 5): **P5 xong, chờ Minsu duyệt ảnh** — Listing, Chi tiết listing, Mẫu listing (POD + Dropship) trên nhánh `ui/p5-listings`; chi tiết ở LOI mục P5; ảnh `releases/p5-shots/` (9 ảnh 1440 + 1180, ngoài git). lint/tsc/44 test/build đạt. Không cần thêm gì ở nền (đủ `Page/PageHeader/Card/KpiStrip/DataTable/Badge/Button/Filters/Tabs/EmptyState/ErrorBanner/Skeleton/Banner/BulkBar/Money`). Bố cục riêng trang Chi tiết listing dùng tiền tố `ld-` (theo mẫu `od-` của P1), form tạo/sửa Listing và Mẫu listing dùng lớp riêng `.listings-form-grid`/`.templates-form-grid` thay `.form-grid/.stack-form` cũ (khối Legacy). Chưa merge, chưa deploy.
- (P4, P6, P7 ghi tiếp vào đây)
- **P4 (2026-09-06, ai/Sonnet 5, worktree `../Ebay-Manager-Grok-p4` nhánh `ui/p4-catalog`, dev port 5176): xong 5 trang — Sản phẩm, Chi tiết sản phẩm, Lịch sử crawl, Crawler, AI Studio.**
  Không sửa file cấm; chỉ đổi `pages/{Products,ProductDetail,SourceProducts,Crawler,AiJobs}Page.{tsx,css}`.
  Đổi sang `Page/PageHeader/Card/CardHeader/CardSection/KpiStrip/DataTable/Badge/Button/LinkButton/Filters/Tabs/EmptyState/ErrorBanner/SkeletonRows/Banner/BulkBar/Money` từ `../ui`; bỏ `TableShell`/`Skeleton` (components cũ) và mọi `.pill/.btn/.panel/.stats-row/.stat/.tab/.filter-bar/.tbl` của 5 trang này.
  Sản phẩm: tab trạng thái + `Filters` trong `Card flush`; thanh hàng loạt đổi từ inline sang `BulkBar` nổi đáy (4 nút bấm để mở panel giá/tìm-thay-thế/mẫu/chọn shop ngay trong thẻ bảng); thêm trạng thái rỗng khi lọc ra 0 dòng (thiếu ở bản cũ).
  Chi tiết sản phẩm: 2 khối `Card` (Nội dung bán · Ảnh và item specifics) + khối Duyệt AI riêng dùng `CardHeader`; thêm chặn `!product.data` (trước đây không có, dùng `?.` rải rác) để tránh crash khi id rỗng — sau chặn này, phần thân dùng thẳng `product.data.x` không cần `?.` nữa.
  Lịch sử crawl: bỏ card grid POD tự chế thành `.src-card/.src-grid` gọn hơn (giữ bố cục lưới ảnh, đổi badge/nút sang `Badge/Button`); bảng Dropship dùng `DataTable`.
  Crawler: thay hàng `MetricCard` (component chung, KHÔNG sửa vì Tổng quan/Phân tích ở P3 còn dùng) bằng `KpiStrip`; khối giới thiệu + 2 panel (Quy trình import/Nguồn hỗ trợ) chuyển sang `Card/CardHeader/CardSection`, giữ layout 2 cột và step-timeline riêng của trang (bố cục đặc thù, đổi tên lớp `crawler-intro__*`).
  AI Studio: thêm trạng thái đang tải và lỗi tải (bản cũ thiếu cả hai — chỉ có rỗng); bảng dùng `DataTable` (phân trang) thay `.slice(0, 30)` cứng.
  Kiểm tra: lint 0 cảnh báo · `tsc -b` đạt · **44/44** test (không có test riêng cho 5 trang này, không trang nào có test trước đó) · build đạt.
  Ảnh duyệt (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, HashRouter + `AppLayout` thật + `window.fetch` giả 5 sản phẩm/5 snapshot/1 template, đã xóa): `releases/p4-shots/p4-{products,product-detail,source-products,crawler,ai-studio}-{1440,1180}.png` (ngoài git). **Chưa deploy**, chờ Minsu duyệt ảnh.

### Worktree P4–P7 (tạo sẵn 2026-09-06, đã `npm install`, nhánh cắt từ `main` có P0.1 — phiên KHÔNG cần tạo lại)
| Phần | Worktree | Nhánh | Cổng dev | Trang phải chuyển (route) |
|---|---|---|---|---|
| P4 | `../Ebay-Manager-Grok-p4` | `ui/p4-catalog` | 5176 | Kho sản phẩm `/{pod,dropship}/products` · Chi tiết sản phẩm `…/products/:id` · Lịch sử crawl `…/source-products` + `:id` · Crawler `…/crawler` · AI Studio `…/ai` |
| P5 | `../Ebay-Manager-Grok-p5` | `ui/p5-listings` | 5177 | Listing `…/listings` · Chi tiết listing `…/listings/:id` · Mẫu listing `…/templates` |
| P6 | `../Ebay-Manager-Grok-p6` | `ui/p6-stores` | 5178 | Cửa hàng `/ebay-accounts` · Sức khỏe tài khoản `/account-health` · Công việc `/my-work` |
| P7 | `../Ebay-Manager-Grok-p7` | `ui/p7-settings` | 5179 | Cài đặt `/settings` · Thành viên `/users` · Team `/teams` · Cảnh báo `/notifications` · Nhật ký `/audit-logs` · Đăng nhập `/login` (không có AppShell) |
Mỗi trang có `.css` riêng cùng tên (P0 đã tách). Trang POD và Dropship dùng chung component nên sửa một lần, kiểm cả hai đường dẫn.
Chạy dev: `cd <worktree>/frontend && npm run dev -- --port <cổng>`.

- **2026-09-06 (Opus 5): đã ghép P4–P7 vào `main` và làm P8 dọn** — chi tiết ở `LOI-CAN-SUA-20260904.md` mục P8.
  Còn lại: **P1 (Đơn hàng, Chi tiết đơn) và P2 (Tin nhắn) chưa ghép**; khi ghép xong thì (a) xóa nốt 20 lớp legacy và 98 alias token còn lại,
  (b) sửa tràn ngang ở 375px (đợt riêng, Minsu đã chốt sửa sau), (c) chạy lại toàn bộ test rồi deploy **một lần** bằng `./scripts/deploy.sh`.

## 9. Chốt đợt (2026-09-06)
**Toàn bộ P0–P8 đã ghép vào `main`, đã push, đã deploy một lần** — gói `20260906T060536Z` = commit `0c4f313`.
Kiểm tra trước khi deploy: frontend lint sạch · `tsc -b` đạt · **50/50** test (22 file) · build đạt · backend **172/172**. Sau deploy: `/health` OK, log 10 phút không lỗi.

| Phần | Trang | Model | Ghi chú ở |
|---|---|---|---|
| P0 + P0.1 | Token Polaris, 14 component `ui/`, `AppShell`, tách CSS theo trang; bổ sung `KpiStrip` có aria + badge, `Tabs` dạng liên kết, `CardHeader stackDescription`, `Money` | Fable, Opus | mục 8 + LOI |
| P1 | Đơn hàng, Chi tiết đơn (bộ cột mặc định vừa 1440, người mua gộp vào ô Đơn hàng, tab Tất cả đứng đầu, bỏ dải tiến trình) | Fable | LOI mục P1 |
| P2 | Tin nhắn ba cột (hỏi trước khi rời tab khi còn nháp, mẫu trả lời có trạng thái lỗi + Thử lại) | Fable | LOI mục P2 |
| P3 | Tổng quan POD/Dropship, Phân tích, Tài chính 4 tab (một tiêu đề + hàng tab giữ `?days&shopId`) | Fable | LOI mục P3 |
| P4 | Sản phẩm, Chi tiết sản phẩm, Lịch sử crawl, Crawler, AI Studio | Sonnet 5 | mục 8 |
| P5 | Listing, Chi tiết listing, Mẫu listing | Sonnet 5 | LOI mục P5 |
| P6 | Cửa hàng, Sức khỏe tài khoản, Công việc | Sonnet 5 | mục 8 |
| P7 | Cài đặt, Thành viên, Team, Cảnh báo, Nhật ký, Đăng nhập (một cột giữa, không AppShell) | Sonnet 5 | mục 8 |
| P8 | Ghép P4–P7, xóa 33 rule CSS cũ + 33 alias token, kiểm 375px và chế độ tối, thêm nhánh dự phòng trạng thái xử lý sản phẩm | Opus 5 | LOI mục P8 |

**Còn nợ, làm ở đợt sau (Minsu đã chốt sửa sau):**
1. **375px tràn ngang cả trang** (không chỉ bảng): dải KPI, hàng lọc, dải cảnh báo Production bị cắt. Cần cho bảng cuộn trong khung của nó, KPI xuống 2 cột, dải cảnh báo xuống dòng. Ảnh ở `releases/p8-shots/`.
2. **Dọn nốt CSS/token cũ**: sau khi P1+P2 đã ghép, quét lại 20 lớp legacy và 98 alias token còn giữ cho hai trang đó.
3. **Xóa 7 worktree** `../Ebay-Manager-Grok-p1..p7` (khoảng 2 GB) khi không cần đối chiếu nữa: `git worktree remove <đường dẫn>` rồi `git branch -d ui/p*`.
4. Kiểm bằng mắt trên production với dữ liệu thật của Beach Auto Shop; lỗi ghi vào `LOI-CAN-SUA-20260904.md`.
