# ĐỀ BÀI CHO CODEX — Giao diện Aven cho toàn bộ ManusOps (2026-09-25)

Cách làm việc: **3 đợt**. Đợt 1 = **G1** (nền + khung app), một mình. Đợt 2 = **G2a + G2b (Codex) + G2c (Grok) chạy song song**
(chuyển từng trang) — **bắt đầu ngay khi G1a đã commit**, không đợi duyệt G1 (Minsu chốt 2026-09-25). Đợt 3 = **G3** (chế độ "Luồng"
cho Đơn hàng, làm sau khi Minsu duyệt G2).
Mỗi task **đúng vùng file** ghi trong task, kèm test, commit **không push**. AI review theo **Tiêu chí nghiệm thu**, ghép `main`,
deploy bằng `./scripts/deploy.sh`. Không làm task khác "tiện tay". Worktree G1 đã tạo sẵn: `../Ebay-Manager-Grok-g1`, nhánh
`codex/G1-aven-nen-khung`, đã `npm install` (dev: `cd frontend && npm run dev -- --port 5181`).

Bối cảnh bắt buộc đọc trước: `AGENTS.md`; **`docs/design/aven/README.md` → `AVEN-KIT.md` → `screens/*.png`** (hợp đồng thị giác);
`frontend/src/ui/*` (bộ component nền, mọi trang đã dùng); `frontend/src/tokens.css`; `frontend/src/components/AppLayout.tsx`;
`HANDOFF-UI-SHOPIFY-20260905.md` mục 2, 5b, 6 (cách tách CSS theo trang, cách dựng bản xem thử và chụp ảnh — **token Polaris ở mục 3
đã bị thay bằng đề bài này**).
Stack: React 19 + TypeScript + react-query + CSS tay (không Tailwind) · antd chỉ dùng `Select` qua `components/AppSelect.tsx` · icon
Phosphor qua `components/Icon.tsx` · biểu đồ SVG tự vẽ `components/TrendCharts.tsx`.

Lệnh kiểm tra chuẩn (phải xanh trước khi nộp):
```
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
dotnet test EbayManager.slnx --no-restore   # không được đỏ dù task chỉ sửa frontend
```

Quy ước: **chỉ đổi phần nhìn** — không đổi API, DTO, route, query key, quyền, luồng bấm, chữ nghiệp vụ; chữ trên giao diện tiếng Việt;
**không thêm thư viện** (`frontend/package.json` không đổi dependency, không Tailwind, không lucide — dùng Phosphor sẵn có); không
`Date.now()` trong render; không đụng `.env`/secret/eBay Production; test hiện có phải xanh — chỉ được sửa **bộ chọn** trong test khi
markup dời chỗ, không được xoá hay nới assert. Ghi chú trong code bằng tiếng Việt, nói **vì sao**.

## Vì sao có đợt này

> Minsu, 2026-09-25: *"Update UI UX theo dự án này, tôi thấy đẹp và hợp lý."* (kèm dự án mẫu Aven dựng bằng Grok)

Aven là "bàn vận hành yên tĩnh": nền giấy ấm `#f6f5f3` thay xám lạnh, **một** màu nhấn xanh sage `#7cd56e` dùng tiết kiệm, thẻ trắng
bo 20px **nổi bằng bóng xếp lớp, không viền**, sidebar cùng màu nền (không phải thanh tối), mục đang chọn là **viên sage lấp đầy hàng**,
chữ nhỏ 13px chỉ đậm 400/500, tiêu đề trang nằm ngay trên thanh trên cùng. Thay cho nền Polaris của đợt P0–P8 (xám `#f1f1f1`, viền 1px,
bo 12px, nút chính tối). Kiến trúc P0 giữ nguyên: đổi token + bộ `ui/` là mọi trang đổi theo, trang chỉ còn chỉnh bố cục riêng.

## Quyết định AI đã chốt (Codex không tự đổi)

1. **Không nạp `aven.css` vào app.** Chép **giá trị** vào `tokens.css`, `ui/ui.css`, CSS component. Lý do: trùng tên lớp `.workspace`,
   `.topbar`, `.drawer`, `.toast`, `.nav` với `ui/ui.css` hiện có, và 2.669 dòng gồm màn demo (board, order-card, chat AI) không dùng.
2. **Lệch duy nhất khỏi kit: chữ đậm hơn để đạt tương phản 4.5:1** (bảng token dưới). 7 màu chữ của kit dưới ngưỡng, nặng nhất badge
   cam 2.34:1 — badge trạng thái là thứ nhân viên đọc cả ngày. Nền, tông, cỡ, bo, bóng giữ nguyên kit. Viền focus `#40863a` đạt 3:1
   cho thành phần giao diện nên giữ.
3. **Chỉ đậm 400 và 500.** Tiêu đề 500. Không 600/700 ở đâu cả (kể cả số lớn).
4. **Nút:** chính = sage (một cho mỗi màn) · tối = charcoal `#424242` (hành động mạnh phụ, ví dụ Xuất CSV cạnh nút chính) · phụ = trắng
   viền mảnh · chữ = link xanh đậm · nguy hiểm = **trắng chữ đỏ viền đỏ nhạt, chỉ dùng trong hộp xác nhận** (kit cấm nút đỏ to).
5. **Cảnh báo môi trường giữ nguyên chức năng** (an toàn): bỏ dải đỏ ngang đầu trang, thay bằng **viên nhỏ luôn hiện** ở thanh trên:
   Production = badge đỏ có chấm "Production", Sandbox = badge cam "Sandbox"; tooltip giữ câu đầy đủ hiện tại.
6. **Chế độ tối giữ**, suy ra bảng màu tối ấm từ token (mục Token), không đánh bóng thêm; nút đổi giao diện giữ.
7. **Icon:** giữ Phosphor, đổi `weight` mặc định trong `Icon.tsx` từ `regular` sang `light` (nét mảnh gần Lucide 1.5 của kit).
8. **Bảng giữ độ dày hiện tại** (hàng 44px, 52px khi có ảnh) — gu bảng dày của Minsu. Chỉ đổi kiểu (chữ, đường kẻ, màu).
9. **Ngăn bên giữ rộng 480px** (kit 420px) vì Xem nhanh đơn hàng nhiều thông tin hơn.

## Token (sửa `frontend/src/tokens.css`; giữ tên biến hiện có, thêm biến mới khi cần)

| Vai trò | Biến | Sáng (mới) | Ghi chú |
|---|---|---|---|
| Nền trang, sidebar, thanh trên | `--bg`, `--nav-bg` | `#f6f5f3` | cùng một màu, không thanh tối |
| Thẻ | `--surface` | `#ffffff` | |
| Hộp thoại, ngăn bên, popover | `--paper` (mới) | `#fbfbfa` | |
| Khối phụ trong thẻ, hover dòng | `--surface-2`, `--surface-hover` | `#f7f6f4` | |
| Dòng đang chọn | `--surface-selected` | `#eef6ea` | sage rất nhạt |
| Nền tab gạt, cột luồng | `--fill-muted` (mới) | `#e9e8e6` | |
| Viên phạm vi (scope) | `--fill-scope` (mới) | `#e6e5e3` | |
| Nút biểu tượng | `--icon-btn-bg` (mới) | `#eeedeb` | |
| Toast, thanh hàng loạt | `--surface-inverse` | `#343832` | |
| Lớp phủ | `--overlay` | `rgba(23,26,23,.29)` + `backdrop-filter: blur(2px)` | |
| Đường mảnh | `--border` | `#e2e3e3` | |
| Kẻ dòng bảng | `--border-2` | `#ebebe8` | |
| Viền nút phụ, ô nhập | `--border-3` | `#dedfdb` | |
| Chữ chính (ink) | `--text` | `#171a17` | không dùng `#000` |
| Tiêu đề trang, nút tối | `--text-title` (mới) | `#424242` | |
| Chữ nav, chữ phụ | `--text-2` | `#5c5e63` | 5.96:1 trên giấy |
| Chữ mờ (header bảng, phụ đề, nhãn nhóm) | `--text-3` | **`#6c716c`** | kit `#8a8f89`/`#787979` chỉ 3.3–4.0:1 |
| Link chữ | `--link` | `#2f6b28` | 5.9:1 trên giấy |
| Nhấn sage | `--accent` (mới) | `#7cd56e` | nav đang chọn, nút chính, cột "xong" |
| Chữ trên sage | `--accent-ink` (mới) | `#173812` (nút) · `#121212` (nav) | 7.2:1 / 10.4:1 |
| Nền sage nhạt | `--accent-tint` | `#e8f6e3` | |
| Focus | `--focus` (mới) | `2px solid #40863a`, offset 3px (ô nhập: 2px) | |
| Nút chính | `--fill-brand` / `-hover` / `-active` / `-fg` | `#7cd56e` / `#6fc861` / `#62bb54` / `#173812` | |
| Nút tối | `--fill-dark` / `-fg` (mới) | `#424242` / `#ffffff` | |
| Badge xanh lá | `--success-bg` / `--success-text` | `#e8f6e3` / **`#1c7e37`** | kit `#239b44` 3.2:1 |
| Badge đỏ | `--critical-bg` / `--critical-text` | `#fceae6` / **`#d02713`** | kit `#ed4b38` 3.2:1 |
| Badge cam | `--warning-bg` / `--warning-text` | `#faf1dc` / **`#94640e`** | kit `#d89114` 2.3:1 |
| Badge xanh dương | `--info-bg` / `--info-text` | `#eaf0ff` / **`#175eff`** | kit `#427cff` 3.3:1 |
| Badge trung tính | `--neutral-bg` / `--neutral-text` (mới) | `#eff0ec` / **`#696e68`** | kit `#6e736d` 4.2:1 |
| Ghi chú xanh (s-note) | `--note-bg` / `--note-text` (mới) | `#eaf0ff` / `#2e60c8` | 5.1:1, giữ kit |
| Màu đầy (chấm, thanh, icon) | `--success-fill` / `--critical-fill` / `--warning-fill` / `--info-fill` | `#24a450` / `#ed4b38` / `#d89114` / `#427cff` | không dùng làm chữ |
| Chip biểu tượng thẻ số | `--chip-dark` / `--chip-green` / `--chip-sage` / `--chip-fg` (mới) | `#35343b` / `#24a450` / `#6d9663` / `#eaf4e6` | 36px, bo 12, `inset 0 0 6px 1px rgba(255,255,255,.45)` |
| Badge nhỏ của thẻ số | `--stat-badge-bg` / `-text` (mới) | `#e4f7c6` / `#4e7200` | bo 3px |
| Avatar chữ cái | `--av-1…12` (mới) | `#7a90a8 #c4785a #3d9a8c #e08b7a #6d7f55 #4a6280 #b57a5a #5c7d6a #a45d5d #c4a36a #3f6b55 #5c5e63` | chọn theo hash tên, chữ trắng 10px |
| Bo | `--r-1…4` giữ 4/8/12/16; thêm `--r-card: 20px`, `--r-card-sm: 14px`, `--r-dialog: 22px`, `--r-control: 10px` | | nút/ô nhập 10px, tìm kiếm 12px, nav 8px, viên 999px |
| Bóng thẻ | `--card-shadow` (mới) | `0 1px 1px rgba(0,0,0,.06), 0 3px 3px rgba(0,0,0,.06), 0 6px 6px rgba(0,0,0,.06), 0 12px 12px rgba(0,0,0,.04), 0 24px 24px rgba(0,0,0,.04)` | thay viền trên mọi thẻ trắng |
| Bóng dải số liệu | `--strip-shadow` (mới) | như trên nhưng spread âm: `0 1px 1px -.5px …, 0 3px 3px -1.5px …, 0 6px 6px -3px …, 0 12px 12px -6px …, 0 24px 24px -12px …` | |
| Bóng hộp thoại / ngăn / toast | `--shadow-dialog` / `--shadow-drawer` / `--shadow-toast` | `0 24px 80px rgba(0,0,0,.2)` / `… .16` / `0 8px 24px rgba(0,0,0,.133)` | |
| Chữ | `--font-sans` giữ Inter; gốc 13px; `--fw-regular: 400`, `--fw-medium/semibold/bold: 500` | thêm `--fs-9` (eyebrow), `--fs-12-5`, `--fs-15-5` (tiêu đề thẻ), `--fs-22` (số lớn) | tracking tiêu đề trang −0.72px, tiêu đề thẻ −0.25px, nav −0.14px |
| Kích thước | `--nav-w: 270px`, `--nav-w-collapsed: 72px` (mới), `--topbar-h: 64px`, `--dialog-w: 460px`; `--drawer-w` giữ 480px | | |
| Chuyển động | nhấn nút `transform: scale(.96)` 150ms; ngăn bên vào .22s; hộp thoại .2s; toast .18s | | tắt hết khi `prefers-reduced-motion: reduce` |

**Tối (`:root[data-theme='dark']`)**: suy ra theo cùng vai trò, ấm: nền `#151614`, thẻ `#1f201e`, paper `#242522`, đường mảnh `#33342f`,
chữ `#ecebe8` / `#b9bab5` / mờ `#9a9c97`, sage giữ `#7cd56e` với chữ `#173812`, badge nền đậm + chữ sáng. **Mọi cặp chữ/nền ≥ 4.5:1** —
chạy lại script đo tương phản (mẫu ở mục Nghiệm thu) cho cả hai chế độ.
Xoá khối alias tên cũ nào còn trỏ sang token bị đổi nghĩa mà không trang nào dùng (quét như P8).

## ✅ G1 — Nền + khung app Aven (Codex, một task, **hai commit**: `G1a nền` rồi `G1b khung`) — AI đã review, ghép vào `aven/tich-hop`

**Vùng file.** `frontend/src/tokens.css` · `frontend/src/index.css` (chỉ phần chung: body, form, bảng gốc, focus; **không** thêm lớp
trang) · `frontend/src/ui/**` (component + `ui.css` + test) · `frontend/src/components/{AppLayout,Drawer,ConfirmDialog,Toast,
FilterChip,RowMenu,CommandPalette,InfoPanel,AppSelect,Icon,TrendCharts,designSystemTheme,SourceIdentity}.{tsx,css,ts}` và test của chúng ·
xoá `components/MetricCard.tsx` + `MetricCard.test.tsx` (không trang nào dùng) · tạo mới `frontend/scripts/contrast-check.mjs` (đo tương phản, chạy bằng `node frontend/scripts/contrast-check.mjs`). **Không** sửa `frontend/src/pages/**` trừ **bộ chọn**
trong test trang khi markup của component nền dời chỗ.

### G1a — Nền (component `ui/` và component dùng chung)

| Component | Làm theo công thức kit | Giá trị |
|---|---|---|
| `Card` | `.s-card` | nền `--surface`, **không viền**, bo 20, `--card-shadow`, `overflow: hidden`. `tone="subdued"` → nền `#f1f0ee`, không bóng, bo 14. |
| `CardHeader` | `.s-card-header` | cao tối thiểu 68, đệm 16, gap 8; tiêu đề 15.5/500 tracking −0.25; `count` = ô `#e2e3e3` bo 4, 11px, chữ `--text-2`; mô tả 12.5/16 `--text-3`; hành động bên phải. **Thêm prop tuỳ chọn** `icon?: IconName` + `iconTone?: 'dark' \| 'green' \| 'sage' \| 'light'` → chip 36px trước tiêu đề. |
| `CardSection` | đệm 16 | ngăn cách bằng đường `--border-2`. |
| `KpiStrip` | `.stats-strip` | **một** thẻ trắng bo 20 `--strip-shadow`, cao ≥ 96; mỗi ô `flex:1`, đệm 20, gap 12; vạch ngăn 1×48px `--border` giữa các ô (không viền thẻ con); nhãn 13px `--text-2`, số 22/400 tabular `--text`, dòng phụ 12px `--text-3`, `badge` = `--stat-badge-*`. **Thêm vào `KpiItem`** `icon?: IconName`, `iconTone?: 'dark' \| 'green' \| 'sage'` (mặc định `dark`). `tone` **không tô màu số** nữa (kit: màu trạng thái chỉ ở badge) — `warning/critical` hiện chấm 6px màu tương ứng trước nhãn; giữ `role="group"` + `aria-label` từng ô. `<900px` lưới 2 cột trong cùng thẻ, `<560px` 1 cột. |
| `DataTable` | `.s-table` | bảng nằm trong thẻ, lề trái/phải 16px, cuộn ngang **chỉ trong khung bảng**; header 12px/400 `--text-3`, không nền, cao 30; dòng kẻ trên `--border-2`; ô đệm `10px 8px`; giữ `rowHeight` 44/52; hover `--surface-hover`; `is-selected` `--surface-selected`; cột dính phải nền `--surface`; chân bảng 12px `--text-3`, nút trang 28px bo 8. |
| `Badge` | `.s-badge` | viên 999, 11px, đệm `2px 8px`, gap 4, chấm 6px tuỳ chọn; tone: `default`→trung tính, `success`, `warning` (+`attention` dùng chung cam), `critical`, `info` theo bảng token. |
| `Button` | `.primary-button` · `.s-action` · `.s-action-dark` | `primary` = sage; **thêm** `variant="dark"`; `secondary` = trắng, viền `--border-3`, chữ `--text-title`, bóng `0 2px 4px rgba(0,0,0,.024)`; `plain` = chữ `--link`; `critical` = trắng, chữ `--critical-text`, viền `#fec9c0`. Cỡ md 32 bo 10 13px · sm 28 bo 8 12px · thêm `lg` 38 bo 10 (nút chính trong hộp thoại/ngăn). Nhấn `scale(.96)`, tắt `.55`. |
| `Tabs` | `.s-chips` · `.s-tabs` · `.scope` | **Thêm prop `variant`**: `'chips'` (mặc định — lọc danh sách theo trạng thái: viên trắng viền `--border` bo 999, 13px, đệm `4px 8px 4px 10px`, số trong vòng 16px nền `#eeedeb`; đang chọn → nền `#424242` chữ trắng, vòng số `rgba(255,255,255,.18)`; tone `critical/warning` có số > 0 → vòng số nền badge tương ứng) · `'segmented'` (chuyển giữa các màn con: nền `--fill-muted` bo 10 cao 34 đệm 2, nút bo 8, đang chọn nền trắng + `0 1px 2px rgba(0,0,0,.08)`) · `'scope'` (phạm vi dữ liệu: nền `--fill-scope`, đệm `4px 10px`, bo 999, đang chọn `#424242` chữ trắng). Giữ `role="tablist"`/`tab`, `aria-selected`, prop `to`. |
| `Filters` | `.toolbar` | ô tìm 32px bo 12 nền trắng viền `--border`, icon kính lúp, rộng 238 (danh sách: tối đa 320); khe phải cho số kết quả 12px `--text-3`. |
| `FilterChip` | chip lọc | viên trắng **viền liền** (bỏ nét đứt Polaris) "+ Nhãn"; có lựa chọn → nền `#424242` chữ trắng + vòng số; popover nền `--paper` bo 14 `--card-shadow`, mục bo 8 hover `#f1f0ee`. |
| `Banner` | `.s-note` | bo 12, **không viền**; info = `--note-*`, success/warning/critical = cặp badge; tiêu đề 13/500. |
| `EmptyState` / `ErrorBanner` / `Skeleton` | | chip sáng 36px (`#f7f7f7`/`#424242`) + tiêu đề 15.5/500 + chữ 12.5 `--text-3`; lỗi = banner critical + "Thử lại"; khung chờ `#ecebe8` bo 6, nháy tới `#f3f2f0`. |
| `BulkBar` | toast charcoal | cố định đáy giữa, nền `--surface-inverse`, bo 12, `--shadow-toast`; nút trong thanh là chữ trắng nền trong suốt, hover `rgba(255,255,255,.1)`; nút chính trong thanh = sage. |
| `Money` | | âm `--critical-text`, dương `--success-text`. |
| `Drawer` | `.drawer` | lớp phủ `--overlay` + blur 2px; ngăn nền `--paper`, viền `--border`, bo `22px 0 0 22px`, đệm 28, `--shadow-drawer`; eyebrow 9px in hoa tracking 1.5px `--text-3`; tiêu đề 24/500 `--text-title`; nút đóng 32px tròn `--icon-btn-bg`; hàng hành động cuối ngăn: phụ + chính (sage, `lg`). |
| `ConfirmDialog` | `.modal` | rộng 460, nền `--paper`, bo 22, đệm 28, `--shadow-dialog`, eyebrow + tiêu đề như ngăn bên; nút xác nhận nguy hiểm = `critical`, thường = `primary`. |
| `Toast` | `.toast` | viên charcoal `--surface-inverse` bo 12, đáy giữa, chấm 6px sage (lỗi: chấm đỏ), chữ trắng 12px, nút × nhỏ. |
| `CommandPalette` | `.search-overlay .modal` | rộng 520, đệm 16, ô nhập 44px 16px không viền, kết quả bo 10 hover `--fill-scope`. |
| `RowMenu`, `InfoPanel` | popover | nền `--paper` bo 14 `--card-shadow`, mục bo 8. |
| `AppSelect` + `designSystemTheme.ts` | | token antd: `colorPrimary #40863a`, `colorText #171a17`, `colorTextSecondary #5c5e63`, `colorBorder #dedfdb`, `colorBorderSecondary #e2e3e3`, `borderRadius 10`, `controlHeight 32`, `fontSize 13`, `fontWeightStrong 500`, `optionSelectedBg #eef6ea`, `colorBgElevated #fbfbfa`; bản tối tương ứng. |
| `TrendCharts` | | doanh thu: đường `#424242` 2px; lợi nhuận: `--success-text` nét đứt 1.5px; cột: ngày bận nhất `--accent`, còn lại `#dfe9da`; lưới `--border-2`; chữ trục `--text-3`. |
| `SourceIdentity` | | giữ màu nhận diện nguồn (thương hiệu ngoài) nhưng chỉ ở **chấm 6px** cạnh tên nguồn, chữ `--text-2` (kit: màu không tràn thành khối). |
| `index.css` phần chung | | `html, body` nền `--bg`, chữ `--text`, 13px, `-webkit-font-smoothing: antialiased`, `overflow-x: clip`; `input/textarea/select` cao 32 (textarea tự do) bo 10 viền `--border-3` nền trắng, placeholder `--text-3`; `:focus-visible` = `--focus`; `button:active:not(:disabled) { transform: scale(.96) }`. |

### G1b — Khung app (`ui/AppShell.tsx`, `components/AppLayout.tsx`, `ui/Page.tsx`)

- **Sidebar 270px**, sticky 100dvh, **cùng nền `--bg`**, không viền, không bóng.
  - Hàng thương hiệu 80px (đệm `24px 24px 32px`): dấu logo hiện có + "Manus Hub" 22/500 tracking −0.44 + nút thu gọn (icon-button) bên phải.
  - Công tắc **POD / Dropship** ngay dưới: `Tabs variant="segmented"` rộng hết, lề ngang 12, cách nav 16. Giữ nguyên logic đổi kho.
  - Nhóm nav: gap 24, đệm `0 12px`; nhãn nhóm 13px `--text-3` đệm `0 12px`; mục 38px bo 8 đệm `9px 12px` gap 10, 14px `--text-2`
    tracking −0.14, icon 18px light màu `#787979`; hover `--icon-btn-bg`; **đang chọn: nền `--accent`, chữ `#121212` 500, icon `#121212`**
    (không vạch trái); số đếm = ô nhỏ `#e2e3e3` bo 4 11px đệm `0 5px` bên phải (trên mục đang chọn: `rgba(0,0,0,.08)`).
  - Chân sidebar dính đáy (đệm `20px 12px 16px`): mục "Cài đặt" (`/settings`). **Bỏ khối người dùng ở chân sidebar** (đã có ở thanh trên).
  - **Thu gọn 72px**: ẩn chữ và nhãn nhóm (thay bằng khoảng cách), số đếm thành chấm 6px góc icon, tooltip tên mục khi hover/focus;
    nhớ trạng thái ở `localStorage['em.nav.collapsed']` (bọc try/catch).
  - **Dưới 900px**: sidebar trượt ngoài màn (`left: -280px`), mở bằng nút ☰ ở thanh trên, có lớp phủ `--overlay`; bấm mục hoặc lớp phủ thì đóng.
- **Thanh trên 64px**, đệm `0 16px`, nền `--bg`, **không viền dưới**, dính trên cùng.
  - Trái: (☰ dưới 900px) + **tiêu đề trang** h1 24/500 `--text-title` tracking −0.72 cắt "…" + phụ đề 13px `--text-3` một dòng
    (ẩn dưới 700px) + nút (i) hướng dẫn của trang nếu có.
  - Phải (gap 12): **viên môi trường** (quyết định 5) · chọn cửa hàng (nút `secondary` có icon cửa hàng + tên + mũi tên, logic giữ) ·
    ô tìm 238×32 bo 12 nền trắng viền `--border`, chữ gợi ý 12px `--text-3`, ô phím `⌘K` — mở `CommandPalette` hiện có (dưới 1100px
    thu thành nút icon 32) · chuông (icon-button 32 bo 12 nền `--icon-btn-bg`, chấm đỏ khi có cảnh báo chưa đọc) · nút đổi giao diện ·
    **nút hồ sơ** tròn 32 chữ cái đầu, màu `--av-*` theo hash id người dùng → menu hiện có (tên, vai trò, Đăng xuất).
  - Bỏ: dải đỏ Production ngang trang, breadcrumb "Vận hành › Đơn hàng" trên thanh.
- **Tiêu đề trang lên thanh trên:** `PageHeader` giữ nguyên API. Thêm context ở `AppShell` (ví dụ `TopbarSlotContext`); `PageHeader`
  đăng ký `title`, `subtitle`, `info` bằng `useLayoutEffect` và **huỷ khi unmount**; `AppShell` vẽ vào thanh trên. **Khi không có context**
  (test trang render riêng, trang ngoài khung) `PageHeader` vẽ h1 tại chỗ như cũ → test tìm `heading` theo tên vẫn xanh.
  Trang không dùng `PageHeader` → thanh trên hiện tên mục nav đang chọn (AppLayout đã tính sẵn).
- **Hành động của trang** (`primaryAction`, `secondaryActions`) **không** lên thanh trên (chật ở 1180px): vẽ thành hàng đầu nội dung,
  canh phải, cao 32. `breadcrumbs`: trang danh sách bỏ; **trang chi tiết** (có ≥ 2 crumb) hiện một nút `plain` "← {crumb cha}" bên trái
  hàng này.
- Nội dung: `main` đệm `0 16px 16px`, các khối cách nhau 12px, **co giãn theo bề ngang** (bỏ giới hạn 1200px, tối đa 1600px).

**Tiêu chí nghiệm thu G1.** Lệnh kiểm tra chuẩn xanh; `package.json` không đổi dependency; mọi test hiện có xanh (chỉ đổi bộ chọn khi cần).
**Ảnh trước/sau** (trước = `main` hiện tại, sau = nhánh G1, cùng dữ liệu giả, bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx` như
`HANDOFF-UI-SHOPIFY` mục 6, **xoá trước khi commit**) lưu ở
`~/Desktop/Ebay-Manager-Grok/releases/aven-shots/g1/{truoc,sau}-{orders,hub,products,inbox}-{1440,390}.png`, thêm
`sau-drawer-1440.png` (Xem nhanh đơn), `sau-confirm-1440.png` (hộp xác nhận đăng Production), `sau-toast-1440.png`,
`sau-nav-collapsed-1440.png`, `sau-nav-open-390.png`, `sau-orders-dark-1440.png`. Chụp bằng Chrome headless:
`"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new --hide-scrollbars --timeout=25000 --window-size=1440,1000 --screenshot=<png> <url>`.
Ở 390px **không trang nào tràn ngang** (chỉ bảng cuộn trong khung của nó) — đo bằng `document.documentElement.scrollWidth <= 390`
trong bản dựng tạm, ghi kết quả. **Bảng tương phản**: in tỷ số mọi cặp chữ/nền trong `tokens.css` cho cả sáng và tối bằng `node frontend/scripts/contrast-check.mjs`
(đọc giá trị từ `tokens.css`, in bảng cặp chữ/nền và tỷ số, thoát mã ≠ 0 khi có cặp dưới ngưỡng), tất cả ≥ 4.5 (chữ) và ≥ 3 (viền
focus, icon). Soát bằng skill `od-craft` (5 trạng thái, dấu hiệu AI) và `web-design-guidelines` trên các file đã sửa. So với
`docs/design/aven/screens/qa-dashboard.png`, `qa-inventory.png`, `qa-drawer.png`: nền, bóng, bo, cỡ chữ, nav đang chọn phải khớp bằng mắt.

## ✅ G2a / G2b / G2c — Chuyển từng trang (song song, bắt đầu từ G1a) — AI đã review, ghép vào `aven/tich-hop`

Worktree đã tạo sẵn từ `main`, đã merge nhánh G1 (G1a `1db6f07` + G1b `b842aef`), đã `npm install` + `dotnet restore`:

| Phần | Ai + model | Worktree | Nhánh | Dev |
|---|---|---|---|---|
| G2a | Codex · GPT-6 Sol | `../Ebay-Manager-Grok-g2a` | `codex/G2a-aven-van-hanh` | `npm run dev -- --port 5182` |
| G2b | Codex · GPT-6 Sol | `../Ebay-Manager-Grok-g2b` | `codex/G2b-aven-kinh-doanh` | `npm run dev -- --port 5183` |
| G2c | Grok 4.7 (Grok Build) | `../Ebay-Manager-Grok-g2c` | `grok/G2c-aven-quan-tri` | `npm run dev -- --port 5184` |

**Vùng file:** chỉ `frontend/src/pages/<Trang>.{tsx,css}` của nhóm mình + test trang đó. **Cấm sửa** `ui/*`, `tokens.css`,
`index.css`, `AppLayout.tsx`, `components/*` và trang của nhóm khác — thiếu gì ở nền thì ghi vào cuối file này mục "Cần thêm ở nền
(G2)", mỗi dòng mở đầu `[G2a]`/`[G2b]`/`[G2c]`; AI bổ sung ở nhánh G1 rồi các nhánh merge lại.
**Nối với G1.** G1 đã code xong, đang chờ AI review + Minsu duyệt ảnh; sửa sau review sẽ commit **trên nhánh**
`codex/G1-aven-nen-khung`. **Trước khi chụp ảnh cuối và trước khi ghi LOI:** `git merge --no-edit codex/G1-aven-nen-khung`.
Xung đột chỉ được phép ở file `.md` (giữ cả hai phía); xung đột ở code → dừng, báo Minsu.
**Commit mỗi trang một lần** (vd `G2a Đơn hàng: KPI có icon, chips trạng thái, bảng trong thẻ`) để AI nhận hoặc trả từng trang.
Không push.
**G2c (Grok) thêm:** chỉ đổi JSX bố cục, `className` và CSS trang — không đổi state, hook, query, handler, prop; không tạo component
dùng chung mới; trang nào cần đổi quá ~150 dòng thì dừng ở trang đó và ghi lý do.

Công thức cho mọi trang (theo kit mục Page recipes, **không trộn hai công thức cùng loại trên một trang**):
- Số liệu đầu trang → `KpiStrip` có `icon` cho **mọi ô**: tiền → `iconTone="green"`, số đếm → `dark`, thời gian/SLA/hoạt động → `sage`.
- Lọc danh sách theo trạng thái → `Tabs variant="chips"` có số; phạm vi dữ liệu (cửa hàng, kênh, "của tôi") → `variant="scope"`;
  chuyển màn con (tab Tài chính, tab Phân tích, POD/Dropship) → `variant="segmented"`.
- Danh sách → `Card` + `CardHeader` **có `icon`** + `count` + mô tả + hành động (`secondary`/`dark`) + `DataTable`.
- Chi tiết → bố cục hai cột `1.7fr / 1fr` (dưới 1300px xếp một cột); khối sự kiện dạng `dl` hai cột nhãn `--text-3` / giá trị.
- Xác nhận → `ConfirmDialog`; xem nhanh → `Drawer`.
- Mỗi màn **một** nút chính sage. Xoá CSS trang nào vẽ viền thẻ, tô nền màu, bo khác 20/14/10, đậm 600/700.
- 390px: không tràn ngang, vùng bấm ≥ 32px. **Đóng nợ P8 "375px tràn ngang"** cho các trang của nhóm mình.

| Nhóm | Trang | Ghi chú riêng |
|---|---|---|
| **G2a** Vận hành + Tài chính | Tổng quan POD/Dropship (`CatalogHubPage`) | KPI 4 ô có icon; "Luồng công việc hôm nay" là thẻ có icon `activity`; biểu đồ trong thẻ có icon. |
| | Đơn hàng (`OrdersPage`) | Giữ đúng bộ cột P1 đã chốt; hàng 1: scope cửa hàng (chỉ khi > 1 cửa hàng) + hành động; hàng 2: `chips` trạng thái (Quá hạn tone critical, Đến hạn hôm nay tone warning) + ô tìm + chip lọc; bảng trong thẻ có icon `orders`; thanh hàng loạt charcoal. |
| | Chi tiết đơn (`OrderDetailPage`) | Hai cột; khối Tiền: **Thực nhận** là số lớn 22/400, ba dòng hoàn tiền giữ; ghi chú người mua = `Banner warning`; cột phải: trạng thái nội bộ + nút chuyển bước (chính = sage), người phụ trách, ghi chú nội bộ. |
| | Tin nhắn (`InboxPage`) | Công thức "inbox": cột danh sách 380px + thẻ hội thoại; mục danh sách: avatar `--av-*`, tên 13/500, dòng tiêu đề, xem trước 12px `--text-3`, giờ bên phải, viên SLA đỏ khi quá hạn; bong bóng khách nền `#f1f0ee` bo 14, cửa hàng nền `--accent-tint`; ghi chú nội bộ vẫn khác hẳn (nền `--warning-bg`). Nút "Mở đơn" `secondary`, "Hoàn tất" sage. |
| | Phân tích (`AnalyticsPage`) | 3 tab → `segmented`; KPI có icon; bảng trong thẻ. |
| | Tài chính 4 tab (`FinancePage`) | 4 tab → `segmented` (giữ `to` giữ query); banner độ phủ = `Banner warning`; dòng "Tất cả" cuối bảng giữ. |
| | Sức khỏe tài khoản (`AccountHealthPage`) | Thẻ có icon; mức rủi ro là badge. |
| **G2b** Kinh doanh (kho → listing) | Sản phẩm, Chi tiết sản phẩm | Chi tiết: bố cục "product" = nội dung co giãn + cột phải 340px (ảnh, giá, trạng thái xử lý, nút tạo nháp). |
| | Nguồn sản phẩm / Lịch sử crawl + chi tiết, Crawler, AI Studio | `SourceProductDetailPage` chưa dùng `PageHeader` → chuyển sang. |
| | Listing, Chi tiết listing, Mẫu listing | Giữ nguyên luồng duyệt/đăng hàng loạt (L17), gợi ý danh mục (L19), item specifics (E1–E4), biến thể theo shop (F3). |
| **G2c** Quản trị (Grok) | Công việc (`MyWorkPage`) | |
| | Cửa hàng (`EbayAccountsPage`), Thành viên (`UsersPage`), Team (`TeamsPage`), Cảnh báo (`NotificationsPage`), Nhật ký hệ thống (`AuditLogsPage`), Cài đặt (`SettingsPage`) | Cửa hàng: giữ nguyên luồng kết nối/OAuth, nhãn môi trường, nút đồng bộ; Team: giữ bảng giá markup (test `TeamPricing.test.tsx`). |
| | Đăng nhập (`LoginPage`), Chọn không gian (`LandingPage`) | Ngoài khung: nền giấy, một thẻ trắng bo 20 bóng xếp lớp ở giữa, rộng 400; nút chính sage `lg`. |

**Tiêu chí nghiệm thu G2a/G2b/G2c.** Lệnh kiểm tra chuẩn xanh; ảnh **trước** (chụp trước khi sửa) và **sau** (chụp sau khi merge
G1b) của mọi trang trong nhóm ở 1440 và 390 (trang chi tiết thêm 1180) tại `~/Desktop/Ebay-Manager-Grok/releases/aven-shots/{g2a,g2b,g2c}/`;
đo `scrollWidth <= 390` từng trang; soát `od-craft` + `web-design-guidelines`; ghi mục `G2a`/`G2b`/`G2c` vào `LOI-CAN-SUA-20260904.md`
(trang, cách làm, ảnh, còn thiếu gì ở nền). Chụp như G1: bản dựng tạm `qa-pages` (mẫu `releases/aven-shots/g1/qa-pages.*.fixture`,
script `capture-g1.mjs`, giờ cố định, dữ liệu giả) — thêm dữ liệu giả cho trang nhóm mình; xoá `qa-pages*` trước khi commit.

## ✅ G3 — Chế độ "Luồng" cho Đơn hàng (Codex · GPT-6 Sol, sau khi Minsu duyệt G2) — AI đã review, ghép `main`

**Vì sao.** Màn đẹp nhất của Aven là bảng luồng (`docs/design/aven/screens/qa-home.png`); quy trình nội bộ của mình có đúng các bước
nối tiếp. **Bảng vẫn là mặc định** (gu bảng dày của Minsu); luồng là chế độ xem thứ hai.
**Vùng file.** `frontend/src/pages/OrdersPage.{tsx,css}`, `frontend/src/pages/OrderFlowBoard.tsx` + `.css` (mới), test mới
`OrderFlowBoard.test.tsx`. Không đổi API — dùng đúng danh sách đơn trang Đơn hàng đang tải.
**Logic.**
1. Nút gạt `Bảng | Luồng` (`Tabs variant="segmented"`) ở hàng hành động; lưu vào URL `?view=board` (giữ các bộ lọc khác).
2. Cột = các bước quy trình nội bộ theo thứ tự hiện có (Chưa kéo đơn → Đã kéo đơn → Đang sản xuất → Đã gửi hàng → Đã xong); đơn hủy/hoàn
   **không** hiện ở luồng (ghi số ở chân: "3 đơn hủy/hoàn — xem ở Bảng"). Cột nền `--fill-muted` bo 12; cột cuối nền `#d7e6d3`.
   Đầu cột: tên + số + gợi ý hạn (ví dụ "hạn 24h").
3. Thẻ đơn nền trắng bo 14 `--card-shadow`: avatar người mua + tên, tiêu đề sản phẩm rút gọn 1 dòng, chân: SKU/cửa hàng + viên thời gian
   (còn hạn: cam; quá hạn: đỏ; đã gửi: trung tính). Bấm thẻ → **Xem nhanh** (ngăn bên hiện có). Không kéo thả (không thêm thư viện);
   chuyển bước bằng nút trong Xem nhanh như hiện tại.
4. Bộ lọc `chips` đang chọn → thẻ không khớp mờ `opacity .5` tới khi hover; góc phải ghi "Đang làm nổi 4/16".
5. Mỗi cột tối đa 50 thẻ + "Xem thêm ở Bảng". Cuộn ngang **chỉ trong khung luồng** (`overflow-x: auto`), trang không tràn ở 390px.
**Nghiệm thu.** Test: cột đúng thứ tự và đúng số, đơn hủy không vào cột, bấm thẻ mở Xem nhanh, `?view=board` giữ khi tải lại, lọc làm mờ
đúng thẻ. Ảnh 1440 + 390 ở `releases/aven-shots/g3/`.

## ✅ Sau cùng — dọn + deploy (AI, làm trực tiếp) — ĐÃ DEPLOY 2026-09-25 (gói 20260925T100254Z + 20260925T101128Z)
Quét và xoá lớp CSS cũ + alias token không còn ai dùng (nợ P8), chạy lại toàn bộ kiểm tra, deploy **một lần** sau khi Minsu duyệt ảnh.
Thêm từ review G1 (2026-09-25): (1) mã đơn, tracking, số tiền đang dùng `--font-mono` (`.money`, `.id-cell`, `.mono` ở `index.css`;
`.orders-copy`, `.orders-track`, `.orders-money`, `.crawler-step-number`) — Aven không dùng chữ đơn cách → chuyển chữ thường +
`tabular-nums`, giữ đơn cách cho code/JSON/URL; (2) viền focus của tab có thể bị cắt trên/dưới vì `.ui-tabs` cuộn ngang
(`overflow-x: auto`) — kiểm bằng bàn phím, chừa khoảng trống nếu bị cắt.

## Cách AI review
1. Chạy đủ lệnh kiểm tra; so diff với vùng file của task (sai vùng → trả lại).
2. Mở ảnh cạnh `docs/design/aven/screens/*` — nền, bóng, bo, cỡ chữ, nav đang chọn, badge phải khớp; không còn viền thẻ, không đậm 600/700.
3. Đọc bảng tương phản; tự đo lại 3 cặp ngẫu nhiên.
4. Không chấp nhận: thêm thư viện; nạp `aven.css`; đổi API/DTO/route/chữ nghiệp vụ; nới assert trong test; `Date.now()` trong render;
   mất cảnh báo môi trường Production.
5. G2: review từng commit trang; trang sai vùng hoặc đổi logic → bỏ commit đó, giao lại (G2c soát chặt nhất).
6. Ghi kết quả vào `LOI-CAN-SUA-20260904.md` mục mới; đánh dấu ✅ ở đây.

## Cần thêm ở nền (G2)
- [G2a] `Topbar` ở 390px cắt cả tiêu đề ngắn (`Tổng quan`, `Đơn hàng`, `Tin nhắn`, `Tài chính`) thành dấu `…` vì cụm Production/tìm kiếm/giao diện/avatar chiếm chiều ngang. Cần bố trí lại riêng thanh tiêu đề mobile ở nền G1; ảnh `releases/aven-shots/g2a/sau-{hub,orders,inbox,finance}-390.png`. → ✅ AI đã sửa ở nền (`aven/tich-hop`).
- [G2a] `ui.css` đang đặt `Tabs` thường cao tối thiểu 28px, segmented 30px và nút phân trang 28px, thấp hơn chuẩn vùng bấm 32px của G2 ở 390px. Cần nâng kích thước trong component dùng chung ở G1 để mọi trang G2 cùng đạt chuẩn. → ✅ AI đã sửa ở nền (`aven/tich-hop`).
- [G2c] `Tabs` variant `segmented` cao 30px, variant `chips` cao 28px — dưới vùng bấm 32px. Trang Cài đặt tự nới `.settings-subnav` lên 32px; các trang khác sẽ đụng cùng chỗ nếu không sửa trong `ui/ui.css`. → ✅ AI đã sửa ở nền (`aven/tich-hop`).
- [Đơn hàng, 2026-09-29] `components/AppSelect` (antd Select) khi được focus/đang mở: chữ giá trị dạt lên trên, ô cao hơn ô cùng loại chưa focus (ảnh Minsu ô "Quy trình nội bộ = Hoàn tất" ở Chi tiết đơn). Chi tiết đơn đã bỏ ô chọn quy trình (OD.6, thanh bước), nhưng "Người phụ trách" và các trang khác vẫn dùng `AppSelect` → ✅ Minsu cho sửa ("ok sửa đi"), tab Đơn hàng sửa ở `index.css`: input ẩn của antd 6 ăn luật `input` chung (min-height 32px) → reset; bỏ làm mờ 25% giá trị khi mở ô không tìm kiếm; ô cao đúng `--ant-select-height` (32/28px, trước 31/27). Các luật `.ant-select-selector` cũ là của antd 5, không còn tác dụng — chưa dọn.
