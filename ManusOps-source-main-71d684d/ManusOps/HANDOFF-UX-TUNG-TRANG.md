# Việc giao diện theo từng trang (sổ theo dõi, bắt đầu 2026-09-25)

Cách dùng: Minsu gửi ảnh + góp ý → AI ghi thành **mục** dưới đúng trang (mã mục, vấn đề thấy được, cách sửa, Ai + model, trạng thái).
Việc nhỏ (≤ ~50 dòng, 1–2 file) AI gom theo đợt và sửa thẳng; việc lớn hơn gom thành đề bài Codex (`CODEX-TASKS-…`), mỗi đề một nhánh.
Mục "AI thấy khi review" là đề xuất — **chờ Minsu xác nhận** mới làm.

## Nguyên tắc "thông minh" (áp cho mọi trang)
1. **Mỗi thông tin xuất hiện một lần** trên một dòng/màn. Không lặp mã đơn, không lặp trạng thái ở nhiều cột.
2. **Hiện theo giai đoạn**: chỉ hiện điều cần cho bước hiện tại (đơn chưa gửi → hạn gửi + nút xử lý; đã gửi → vận đơn + ngày giao dự kiến).
3. **Ô không có gì thì bỏ**, không để "·", "Chưa có", khoảng trắng chiếm chỗ. Cột đa số trống thì ẩn khỏi bộ mặc định.
4. **Ghi chú dài** (giải thích nguồn số, điều kiện) đưa vào tooltip / tiêu đề cột, không in dưới từng số.
5. Bộ cột mặc định vừa màn 1440 không cuộn ngang; bật thêm cột là việc của người dùng.

## Bảng tổng
| Trang | Mục | Trạng thái | Ai + model |
|---|---|---|---|
| Đơn hàng | O2.1–O2.11 | O2.1–O2.11 ✅ đã deploy (O2.9 gói `20260929T042429Z`; O2.10–O2.11 gói `20260929T070306Z`); O2.6 chiều cao dòng chưa đạt 72px | AI · Opus 5.5 |
| Chi tiết đơn | OD.1–OD.9 | OD.1–OD.7 ✅ đã deploy (OD.4–5 gói `20260929T042429Z`; OD.6–7 gói `20260929T070306Z`); OD.8 Báo vấn đề + OD.9 Nhắn người mua tại chỗ ✅ đã deploy gói `20260929T073312Z` (OD.9 nhánh hội thoại mới chờ Minsu gửi thử một tin thật) | AI · Opus 5.5 |
| Tin nhắn | TN.1–TN.2 | TN.1–2 ✅ đã deploy gói `20260929T070306Z` (migration `AddConversationItemInfo` đã chạy) | AI · Opus 5.5 (đụng backend + Browse) |
| Crawl / Nguồn sản phẩm | — | Chờ Minsu gửi ảnh + góp ý | AI · Sonnet 5.5 (đụng parse/extension → Opus 5.5) |
| Sản phẩm trending (mới) | TR.1, TR.2, TR.3 | TR.1 (ZIK → Amazon) + TR.2 (quét keyword/seller liên tục, Nên bán ngay, AI agent, Terapeak, extension 0.10.0) ✅ **deploy 2026-10-11**; ZIK chỉ giữ 1 phiên → máy chủ tự nhường 3 giờ ✅ deploy. TR.3 (Product Explorer 22 danh mục, tự tìm hàng Amazon, Best Selling 48 giờ) ✅ ghép `main` | AI · Opus 5.5 |
| Toàn app, Listing, Tài chính, Cửa hàng, Tổng quan | X.1–X.6 | AI thấy khi review — chờ Minsu xác nhận | — |

## Làm song song nhiều tab (quy tắc, chốt 2026-09-29)
Mỗi mảng lớn một tab riêng để phiên ngắn, đỡ tốn hạn mức, không lẫn việc. Tab mở đầu bằng: *"Đọc AGENTS.md và mục 'Làm song song' + mục của mảng trong HANDOFF-UX-TUNG-TRANG.md. Mảng của tab này: <tên mảng>."*
1. **Một tab = một mảng = một worktree = một nhánh** `ai/<mảng>-…`: `git worktree add .ai/worktrees/<mảng> -b ai/<mảng> main`, rồi `npm install` trong `frontend/` và `dotnet restore EbayManager.slnx`. **Không sửa trong thư mục chính.**
   Mọi thứ nằm trong **một thư mục** `~/Desktop/Ebay-Manager-Grok` (Minsu chốt 2026-10-10): worktree ở `.ai/worktrees/` (git, Docker và gói deploy đều bỏ qua), đồ cũ ở `_luu-tru/`. Ghép xong thì `git worktree remove .ai/worktrees/<mảng>`.
2. **Vùng file từng mảng** (không sửa file của mảng khác):
   - *Đơn hàng*: `pages/Orders*`, `OrderDetail*`, `OrderFlowBoard*`, `lib/orders.ts`, `Features/Orders/*`.
   - *Tin nhắn*: `pages/Inbox*`, `Features/Inbox*`, `Hubs/*` liên quan tin nhắn.
   - *Crawl / Nguồn*: `pages/Crawler*`, `SourceProducts*`, `SourceProductDetail*`, `Features/Crawl*`/`SourceProducts*`. `extension/`: F1 (crawl hàng loạt) mới có đề bài trong `CODEX-TASKS-20260914-AUTOMATION.md`, chưa ai code (nhánh `codex/F1-…` chỉ có commit đề bài) → tab này chỉ sửa giao diện web; muốn sửa extension thì báo Minsu.
   - *Nền dùng chung* (`ui/*`, `tokens.css`, `index.css`, `AppLayout`, `components/*`): tab mảng **không** sửa; cần gì ghi vào "Cần thêm ở nền" của `CODEX-TASKS-20260925-AVEN-UI.md`, tab điều phối làm.
3. **Migration:** mỗi lúc chỉ một tab được thêm migration (hai migration song song làm hỏng `AppDbContextModelSnapshot`). Tab cần thì báo Minsu trước.
4. **Ghép tuần tự:** xong việc → `git merge main` vào nhánh, chạy lint + `tsc -b` + test + build (+ `dotnet test` nếu đụng backend) → ở **thư mục chính**: `git switch main`, `git merge --no-ff ai/<mảng>`, push. Ghi mục của mảng trong sổ này + `LOI-CAN-SUA-20260904.md`; ảnh vào `releases/aven-shots/<mảng>/`.
5. **Deploy chỉ khi Minsu nói "deploy"**, chạy `./scripts/deploy.sh` (thêm `--sync` nếu có cột mới) **từ thư mục chính đang sạch và ở `main`, đã push**: script đóng gói cây làm việc nên file sửa dở ở thư mục chính sẽ bị đưa lên máy chủ.
6. **Chụp ảnh kiểm chứng:** bản dựng tạm (mẫu `releases/aven-shots/g1/qa-pages.*.fixture` + `capture-g1.mjs`), mỗi tab một cổng dev riêng, xóa bản dựng tạm trước khi commit. Trang ngoài khung (Đăng nhập…) phải chụp với cấu hình Production.
7. **Model:** sửa giao diện → Sonnet 5.5; đụng backend / migration / đọc dữ liệu eBay / extension → Opus 5.5; lỗi số liệu tiền hoặc sự cố production → Fable 5.1.

## Đơn hàng (Minsu báo 2026-09-25, ảnh đơn `21-15182-46780` trên manusops.com)
Minsu: *"hiển thị nhiều khoảng trống và thông tin không cần thiết, order ID hiển thị 2 lần không để làm gì, đã giao thì ngày dự kiến hiển thị ở
dưới chứ đâu cần ở 1 dòng… UI UX đang không thông minh"*.
- ✅ **O2.1 Khoảng trắng lớn ở cột Xử lý (lỗi thật).** `td.orders-internal { display: grid }` làm ô không còn là ô bảng → khi dòng đổi nền (rê chuột,
  chọn) phần dưới ô vẫn trắng. Sửa: lưới đặt ở `div` bên trong, `td` giữ là ô bảng; quét các trang khác có `td` đặt `display: grid|flex`.
- ✅ **O2.2 Mã đơn hiện 2 lần, Tổng cộng lặp.** Bỏ hẳn cột tùy chọn "Mã đơn" (mã đã ở ô Đơn hàng), "Tổng cộng" (đã ở dòng phụ Thực nhận), "Vận đơn"
  (đã ở ô Xử lý); đổi khóa lưu cột để bộ cột cũ của mọi người về mặc định mới.
- ✅ **O2.3 Ba cột cùng nói "đã gửi"** (Trạng thái "Đã gửi hàng", Xử lý "Đã gửi hàng", Hạn gửi "Đã gửi"). Gộp Trạng thái + Hạn gửi thành một cột
  **Tình trạng** theo giai đoạn: chưa gửi → hạn còn/quá (dòng phụ "Gửi trước …"); đã gửi → "Đã gửi", dòng phụ **"Giao dự kiến 30/09"**.
- ✅ **O2.4 Cột Xử lý theo giai đoạn:** đơn đã gửi/hoàn tất chỉ hiện mã vận đơn, không lặp pill trạng thái; đơn hủy/hoàn không hiện gì.
- ✅ **O2.5 Ghi chú thừa dưới số tiền** ("không gồm thuế eBay thu hộ") → đưa vào tooltip tiêu đề cột.
- **O2.6 Mục tiêu đo được:** *(đo 2026-09-25: 1440 không cuộn ngang ✅ 1106/1106px, mã đơn 1 lần/dòng ✅, 390 không tràn ✅; dòng đơn đã gửi ~91px — chưa đạt 72px vì ô Đơn hàng giữ 3 dòng mã · tên · SKU/người mua; trước O2 ~101px)* bộ mặc định = Ngày · Đơn hàng · Tình trạng · Tiền về · Xử lý · Thực nhận · menu; 1440 không cuộn ngang; dòng đơn đã
  gửi cao ≤ 72px.

- ✅ **O2.7 Tiền nhìn rõ** (Minsu 2026-09-25, ảnh khối Tiền đơn: *"text bị làm sao… tiền hơi bé và không nhìn rõ"*): số tiền 14px đậm vừa, tổng 15.5,
  Thực nhận 24 đậm (Xem nhanh + Chi tiết), 15.5 ở bảng; dòng phụ 12.5 màu chữ phụ đậm; phí màu đỏ ở cả Xem nhanh. Chưa có phí → báo **một lần**
  "Chờ eBay tính phí · thường trong 1 giờ", ẩn các dòng "Chưa có" (tiền hàng, ship, giảm giá 0, thuế 0, phí QC), lợi nhuận chưa tính được → một dòng.

- ✅ **O2.8 Người mua = tên + "ZIP Thành phố, Bang"** (Minsu 2026-09-29, ảnh cột Người mua: *"ko cần hiển thị cả username, cả tên"*): cột Người mua hiện tên
  (thiếu tên mới dùng username) và dòng dưới "92656-1219 Aliso Viejo, CA"; dòng phụ ô Đơn hàng, Xem nhanh ("Nơi nhận") và Chi tiết đơn cùng luật; username
  không còn ở bảng/Xem nhanh. **Cần dữ liệu mới:** app trước chỉ lưu ZIP → thêm `ShipToCity` + `ShipToState` (migration `AddOrderShipToCity`, 2 cột null;
  chỉ đọc city/stateOrProvince, không đọc số nhà/đường). Đơn cũ phải `deploy.sh --sync` để có thành phố.

- ✅ **O2.9 Phí quảng cáo "Không có" / "Chưa rõ"** (Minsu 2026-09-29: *"là không lấy được hay như thế nào? Nếu không lấy được thì bỏ đi"* → chọn **sửa để
  lấy đúng**): "Không có" = đơn không từ QC; "Chưa rõ" = app **không lấy được** phí QC (eBay thu thành giao dịch riêng, app không đọc mã đơn) — lỗi thật,
  chi tiết ở `LOI-CAN-SUA-20260904.md` mục O2.9. Nay ghép phí vào đơn; cột: có số → −$x, đơn QC chưa có phí → "Chờ eBay", đơn thường → trống.
  **Đã deploy** gói `20260929T042429Z` + `--sync`: 6/6 phí QC đã ghép vào đơn ($7.47), phí đã đối chiếu $338.74 → $346.21, chi phí cửa hàng
  −$22.32 → −$14.85 (tổng như cũ $361.06). AI · Opus 5.5.
- ✅ **O2.10 Ô Thực nhận đọc rõ** (Minsu 2026-09-29, ảnh cột Thực nhận sau O2.9: *"có cách nào tối ưu UI UX hiển thị cho rõ ràng hơn không?"*):
  số **đen**, chỉ âm mới đỏ, bằng 0 thì nhạt (bỏ màu xanh "đã về tài khoản" — nghĩa ngầm, đã có cột Tiền về); dòng phụ thành **phép trừ**
  "$32.98 − $5.88 phí − $1.81 QC" thay "tổng $32.98 · phí $5.88 · QC $1.81"; tạm tính → "≈ $27.19" + "tạm tính …" (bớt một dòng); đơn hoàn tiền
  → "đã hoàn $35.98" (trước in tổng · phí mà ra −$0.01, không cộng trừ được), phép tính đủ có khoản hoàn ở tooltip; bật cột Phí bán / Phí QC / Tạm tính
  thì dòng phụ bỏ phần đó (Tạm tính chỉ khi bằng tổng); ô Tạm tính / Phí bán trống thay "Chưa có". Ảnh `releases/aven-shots/don-hang/o2-10-*`.
- ✅ **O2.11 Xử lý bị lẫn tracking** (Minsu 2026-09-29, ảnh cột Xử lý): đơn chưa gửi cột này là việc nội bộ (Chưa kéo đơn + nút), đơn đã gửi lại là mã
  vận đơn (từ O2.4). Chuyển vận đơn sang cột **Tình trạng**, dưới "Đã gửi · Giao dự kiến …" (đúng luật "đã gửi → vận đơn + giao dự kiến"); không có mã thì
  "chưa có mã vận đơn"; ô Xử lý của đơn đã gửi để trống. Dòng không cao thêm (ô Đơn hàng vẫn 3 dòng). Ảnh `releases/aven-shots/don-hang/o2-11-1440.png`.

## Tin nhắn (Minsu báo 2026-09-29, ảnh hội thoại `anoldwitch` trên manusops.com)
Minsu: *"listing thì không hiển thị là listing nào, sản phẩm nào nên rất khó để tư vấn"* — khung trên đầu hội thoại chỉ hiện "Listing 800674885673 · Không tìm thấy đơn của người mua này".
- ✅ **TN.1 Biết khách đang hỏi sản phẩm nào.** Nguyên nhân: tên/ảnh chỉ lấy từ đơn của chính người mua; người hỏi trước khi mua không có đơn → không có tên. Đồng thời khi có ItemId
  mà người mua có đơn khác thì app lấy sản phẩm của đơn khác (gây hiểu nhầm). Nay tên + ảnh tra lần lượt theo **ItemId của hội thoại**: dòng đơn của chính người mua → listing
  đã đăng của app (Listing → Product) / dòng đơn khác cùng listing của team → **Browse API** (`GetItemSummaryByLegacyIdAsync`, chỉ ở màn chi tiết, cache trong bộ nhớ 24 giờ,
  không thấy/lỗi cache 1 giờ/5 phút; danh sách chỉ dùng cache, không gọi eBay). Không còn mượn sản phẩm của đơn khác khi hội thoại có ItemId.
  Khung sản phẩm: tên (tối đa 2 dòng) + dòng "Listing <mã> · Xem trên eBay ↗" luôn hiện khi có ItemId; chưa tra được tên → "Chưa lấy được tên sản phẩm"; đơn gắn kèm ghi rõ
  "Mã đơn" (đúng listing) / "Người mua chưa mua listing này · đơn gần nhất" (`orderMatchesItem`) / "Người mua chưa có đơn nào — hỏi trước khi mua". Hàng danh sách không có tên → "Listing <mã>"
  thay cho tên cửa hàng. **AI soạn nháp** nhận thêm tên sản phẩm (`AiReplyContext.ItemTitle`); mẫu trả lời có biến `{item_title}`.
  Ảnh: `releases/aven-shots/tin-nhan/`. Test: `InboxItemContextTests` (4) + 1 test FE; 467 BE / 221 FE xanh, tsc, lint, build.
- ✅ **TN.2 Lưu tên + ảnh listing vào hội thoại** (Minsu duyệt 2026-09-29). Migration `AddConversationItemInfo`: `Conversations.ItemTitle` (300) + `ItemImageUrl` (1000), 2 cột null.
  Mỗi lượt sync inbox điền dần tối đa 25 hội thoại khách chưa có tên (mới nhất trước): dữ liệu trong app (listing / dòng đơn cùng listing) trước, rồi Browse (cache 24h/1h/5p);
  mở chi tiết mà Browse mới tra được thì lưu luôn. Danh sách dùng giá trị lưu; đơn/listing hiện tại vẫn được ưu tiên nếu có. Hội thoại cũ tự đầy sau vài lượt sync (poll ~5 phút),
  **không cần `--sync`**. Listing đã kết thúc (Browse 404) thì không có tên, vẫn hiện mã + link, thử lại mỗi giờ. Test: +2 (`Sync_stores…`, `Sync_fills…`), 469 BE xanh.

## Chi tiết đơn
- ✅ **OD.1** Mã đơn lặp: đã ở tiêu đề + dòng "Mã đơn" trong khối Thông tin từ eBay → bỏ dòng trong khối.
- ✅ **OD.2** Hai thẻ trống to "Lịch sử xử lý" + "Task liên quan" khi chưa có gì → gộp thành một dòng gọn.
- ✅ **OD.3** "Chi phí sản xuất −$0.00" và chú thích "Số tạm tính…" hiện cả khi mọi số đã đối chiếu → chỉ hiện khi có số tạm tính; chưa nhập giá vốn
  ghi "Chưa nhập giá vốn" thay vì −$0.00.
- ✅ **OD.4 Bỏ trường thừa** (Minsu 2026-09-29, ảnh đơn `20-15208-25610`: *"hiển thị quá nhiều trường thừa"*; nhánh `ai/don-hang`):
  bỏ hẳn thẻ **Thông tin từ eBay** (Số phiếu bán hàng lặp tiêu đề; Nguồn đơn = badge Quảng cáo; mã lý do giữ tiền `New_Seller_Ext_graduation` bỏ cả ở
  tooltip; số tiền giữ = Thực nhận thì không in; ngày nhả lên badge Tài chính "eBay đang giữ · nhả 20/11"); tiêu đề ghi **"Sales record #155"** (chữ eBay,
  đứng cuối) thay "Số phiếu bán hàng"; Tài chính: tiền hàng/ship chỉ khi có ship hoặc giảm giá, "Người mua đã trả" chỉ khi khác tổng (kèm "gồm thuế …"),
  phí QC 0 ẩn, bỏ dòng Tiền về (trùng badge), Đợt thanh toán chỉ khi có, chưa có giá vốn → một dòng "Lợi nhuận: chưa nhập giá vốn."; Sản phẩm: bỏ
  mô tả hạn gửi, SL 1 không lặp giá; Xử lý nội bộ: "Fulfillment kéo đơn" chỉ hiện khi đã kéo.
- ✅ **OD.5 Người mua = tên + địa chỉ đầy đủ; Giao hàng theo giai đoạn.** Địa chỉ đọc **trực tiếp từ eBay** mỗi lần mở trang
  (`GET /api/orders/{id}/ship-to` → getOrder), **không lưu DB, không migration, không log**; có nút sao chép tên + địa chỉ; eBay lỗi → còn tên + ZIP thành
  phố và "Thử lại". Username bỏ (đã có ở nút Nhắn người mua). Thẻ Vận đơn gộp vào Giao hàng: bước "Đã trả · Gửi trước · Giao trước" (đã gửi → "Đã gửi ·
  Giao dự kiến"), bỏ các dòng hạn lặp; **"Dịch vụ vận chuyển: eBay chưa trả" là lỗi thật** — app chưa bao giờ đọc `shippingServiceCode` → nay đọc (getOrder
  + đồng bộ đơn, cột `ShippingSummary` có sẵn), hiện "Dịch vụ người mua chọn: USPS Ground Advantage", không có thì ẩn. Ảnh: `releases/aven-shots/don-hang/`.

- ✅ **OD.6 Lịch sử thừa + Xử lý nội bộ chưa mượt** (Minsu 2026-09-29, ảnh đơn `07-15215-28360`: dòng lịch sử `{"from":"Unprocessed","to":"Shipped","by":"sync",…}`
  *"thừa mục này"*; *"UI UX chưa được mượt mà ở mục xử lý nội bộ"*, ảnh ô chọn "Hoàn tất" lệch chữ khi focus):
  - Lịch sử: bỏ dòng do đồng bộ eBay tự chuyển (trạng thái eBay đã ở đầu trang), không in JSON — viết "Chưa kéo đơn → Đã kéo đơn · ghi chú",
    "Giao cho Hà"; gộp vào cuối thẻ Xử lý nội bộ. Thẻ Lịch sử + thẻ Task trống to bỏ; thẻ Task chỉ hiện khi có task.
  - Xử lý nội bộ: ô chọn quy trình → **thanh bước bấm được** (Chưa kéo · Đã kéo · Sản xuất · Đã gửi · Hoàn tất, bước đang ở tô xanh); **ô ghi chú ngay
    cạnh nút sang bước kế** (trước ghi chú nằm dưới ô chọn, chọn là lưu luôn nên ghi chú hay bị bỏ); Người phụ trách thành một dòng; "Báo Fulfillment"
    thành nút phụ ở góc thẻ (trước là nút đen to); Thất bại/Đã hủy hiện nhãn đỏ thay thanh bước (+ "Mở lại đơn" khi Thất bại).
  - Đầu trang: bỏ nhãn quy trình (trùng "Đã gửi hàng" của eBay) và nút "Chuyển bước" (đã ở trong thẻ).
  - Ô chọn lệch chữ khi focus là lỗi `AppSelect` dùng chung → Minsu *"ok sửa đi"* → ✅ **OD.7** sửa ở `index.css` (áp mọi trang): input ẩn antd 6 bị luật
    `input` chung ép cao 32px nên chữ nhảy; antd làm mờ giá trị 25% khi mở → giữ rõ với ô không tìm kiếm; ô cao đúng 32/28px. Ảnh
    `appselect-open-truoc.png` / `appselect-open-sau.png`.
  Ảnh `releases/aven-shots/don-hang/od6-*`.

- ✅ **OD.8 Báo vấn đề cho Fulfillment nhanh** (Minsu 2026-09-29, ảnh hộp "Tạo công việc mới" mở từ Báo Fulfillment: *"vẫn lỗi… không chọn được vấn đề,
  UI UX còn phức tạp, tốn thời gian"*): hộp chung khóa một loại việc, bắt gõ nội dung mới bấm được (trông như hỏng), 6 ô phải điền. Thay bằng hộp riêng
  `pages/OrderDetailIssue.tsx` (nút đổi tên **"Báo vấn đề"**): **chọn 1 trong 7 vấn đề** (Giao chậm / khách hỏi hàng · Khách đổi địa chỉ · Khách muốn hủy ·
  Hết hàng / NCC hủy · Hàng lỗi / sai hàng · Trả hàng / hoàn tiền · Vấn đề khác) → ghi chú tùy chọn (chỉ "Vấn đề khác" bắt buộc) → **Gửi Fulfillment**.
  Tự điền: tiêu đề "<vấn đề> · đơn #…", bối cảnh đơn (sản phẩm, tình trạng eBay, hạn gửi / vận đơn), bộ phận Fulfillment, ưu tiên + hạn theo vấn đề
  (đổi địa chỉ / hủy / hết hàng: Khẩn cấp, 4 giờ; còn lại Cao, 24 giờ; không muộn hơn hạn gửi), người xử lý = hàng chờ; một dòng "Gửi … · ưu tiên … · hạn … — đổi"
  mở ra 3 ô khi cần. Hộp chung `TaskComposer` giữ nguyên cho Tin nhắn / Công việc. Ảnh `od8-*`.

- ✅ **OD.9 Nhắn người mua ngay trên đơn** (Minsu 2026-09-29: *"ấn nhắn người mua thì không hiện popup lên nhắn luôn, mà lại chuyển lại khung chat"*):
  nút "Nhắn người mua" mở bảng trượt `pages/OrderDetailMessage.tsx`: 6 tin gần nhất (khách trái, cửa hàng phải), mẫu trả lời dạng nút (điền sẵn
  {buyer_name} = tên, {order_id}, {item_title}, {tracking}), ô soạn + **Gửi** (⌘/Ctrl+Enter), link "Mở đầy đủ trong Tin nhắn". Có hội thoại (ưu tiên cùng
  listing của đơn) → trả lời qua `/api/inbox/{id}/reply` (cùng đường với trang Tin nhắn); **chưa từng nhắn** → `POST /api/orders/{id}/message` mở hội
  thoại mới bằng eBay `send_message` (otherPartyUsername + reference LISTING của đơn), rồi đồng bộ hộp thư ngay. **Chưa thử gửi thật** nhánh hội thoại mới
  trên eBay Production (cần Minsu thử một tin). Ảnh `od9-*`.

## Sản phẩm trending (Minsu giao 2026-10-10: "crawl sản phẩm hot từ ZIK… làm Amazon trước")
Spec `docs/superpowers/specs/2026-10-10-zik-trending-design.md`, kế hoạch `docs/superpowers/plans/2026-10-10-zik-trending.md`. Minsu chọn: kéo ZIK bằng tài khoản
trả phí (rủi ro điều khoản ZIK Minsu chịu), **máy chủ tự kéo**, **tự quét theo lịch**. PicClick / WatchCount chặn bot → chỉ gắn link tra tay.
- ✅ **TR.1 phần 1** (nhánh `ai/trending-zik`): máy chủ đăng nhập API JSON của ZIK (`api.zikanalytics.com`, không captcha), phiên mã hóa trong DB;
  6 giờ/lần kéo Trending Amazon (không tốn lượt) + kết quả mọi lượt Autopilot; mỗi ngày 09:30 VN tự quét Autopilot nếu tới hạn (mặc định 3 ngày) và còn
  dư lượt (chừa 3). Trang `/dropship/trending` (menu Kinh doanh, chỉ Dropship, ẩn với Kế toán): thanh số liệu (mới · đã chọn · lượt còn · đồng bộ · tự quét
  kế tiếp), chips Mới / Đã chọn / Đã nhập / Bỏ qua, lọc giá / bán / lãi / nguồn, bảng giá nguồn → eBay · lãi + ROI · bán / sell-through, "Mở Amazon"
  (extension nhập như cũ, ASIN trùng → dòng tự sang Đã nhập), menu tra eBay đã bán / Terapeak / PicClick / WatchCount, chọn nhiều, "Quét mới" có xác nhận,
  ngăn kéo cài đặt tự quét (SystemAdmin). Dòng 81px, 1440 không cuộn ngang; 390 cột thao tác không dính. Ảnh `releases/aven-shots/trending/`.
  **Thực nghiệm với ZIK thật:** token sống 5 giờ, `auth/refresh` không gia hạn → đăng nhập lại khi hết hạn, giãn ≥ 1 giờ; bộ lọc gốc "High revenue Amazon.com"
  chỉ ra 2 sản phẩm/lượt → mặc định dùng bộ nới (bán ≥ 10/30 ngày, giá $15–200, cạnh tranh ≥ 3). Đã dùng 1/10 lượt Autopilot để chụp đúng lệnh quét.
- ✅ **TR.2 phần 2** (nhánh `ai/trending-research`, spec `docs/superpowers/specs/2026-10-11-trending-research-agent-design.md`): máy chủ quét
  **liên tục** kho keyword + seller bằng ZIK Category / Competitor Research (không tính lượt; nhịp 20 giây, trần 3.000 lệnh/ngày, tạm dừng 30 phút khi
  lỗi). Kho tự nạp: ngách / sự kiện / bán chạy tuần / seller nóng của ZIK (6 giờ/lần), cụm từ trong tên sản phẩm kho (đêm), tự mở rộng từ tên listing
  bán chạy, thêm tay, AI agent đề xuất. Điểm "nên bán" 0–100 (Terapeak 90 ngày khi có, không thì ZIK), nhiệt Nóng / Ấm / Nguội quyết định lịch quét lại.
  Lịch sử lượt quét giữ vĩnh viễn. Trang có 5 tab: **Nên bán ngay** (top keyword, top sản phẩm, đang lên, mùa vụ, seller đáng học, biểu đồ 30 ngày) ·
  Sản phẩm (cột Điểm, lọc keyword / seller / đang lên, "Agent đề xuất" chờ duyệt, Tìm Amazon / nhờ agent tìm nguồn) · Keyword · Seller · AI agent (Admin).
  API `/api/agent` cho Muse / Grokbot (khóa agent riêng, hiện một lần): đề xuất keyword / seller / sản phẩm, nhận việc **Terapeak** + **tìm ASIN**; sản phẩm
  agent đề xuất chỉ Admin hoặc nhân viên được bật "Cho duyệt AI" (trang Thành viên) duyệt. Extension 0.10.0 có công tắc tự tra Terapeak trong tab eBay đã
  đăng nhập. Ảnh `releases/aven-shots/trending-research/`. **Việc sau deploy:** tạo khóa "Muse"/"Grokbot", Minsu tự dán khóa vào agent và đăng nhập eBay
  research trong trình duyệt của agent, AI (được phép) nhắn Muse theo mẫu ở spec §11.

## AI thấy khi review (chờ Minsu xác nhận)
- **X.1 Toàn app:** chọn cửa hàng ở **hai chỗ** — thanh trên ("Tất cả cửa hàng") và bộ lọc "Cửa hàng" trong trang Đơn hàng / Tài chính. Đề xuất giữ
  một chỗ (thanh trên), trang chỉ đọc theo đó.
- **X.2 Listing:** cột "Kiểm tra", "eBay ID" phần lớn là "·" → ẩn khỏi mặc định; link "Chi tiết" thừa vì tiêu đề đã bấm được.
- **X.3 Tài chính:** hai bộ chọn cửa hàng (thanh trên + trong trang) — cùng gốc X.1.
- **X.4 Cửa hàng:** ô số liệu "Môi trường: Production" lặp viên cảnh báo ở thanh trên; đoạn giải thích ô "Mở liên kết ở hồ sơ Chrome khác" dài
  3 dòng → rút một dòng + tooltip.
- **X.5 Tổng quan:** phụ đề dài bị cắt "…" trên thanh trên → rút gọn còn một vế.
- **X.6 Chi tiết đơn / Xem nhanh:** cân nhắc cùng luật O2.3–O2.4 cho khối Giao hàng. *(Chi tiết đơn đã làm ở OD.5; còn Xem nhanh.)*
