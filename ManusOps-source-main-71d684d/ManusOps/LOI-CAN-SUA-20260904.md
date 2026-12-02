# LỖI CẦN SỬA — ghi trong lúc test thật trên manusops.com (từ 2026-09-04)

> **Trạng thái 2026-09-04 16:10:** thêm **L12** (mượt: cập nhật lạc quan + bộ token theo tham chiếu DoctorX) đã sửa, chờ deploy.
> **Trạng thái 2026-09-04 15:40:** L1–L10 **đã deploy** (gói `20260904T080254Z`). **L11** đã sửa, chờ deploy: ảnh tự lấp không cần script, nút Đồng bộ ngay kéo lại đủ 90 ngày, ngày đặt lên đầu dòng, mã đơn trên tên sản phẩm. Script `backfill-orders-90d.sql` vẫn dùng được nhưng không còn bắt buộc.

Ghi theo mẫu mục 5 của `HUONG-DAN-KE-TIEP-20260904.md`: màn hình · thao tác · hiện tượng · giờ · mã đơn nếu liên quan số liệu.
Phiên sau sửa một lượt, ưu tiên: số liệu sai > luồng vỡ > hiển thị. Không dán token/API key vào file này.

## L1 — Bấm "Kết nối eBay" khi chưa chọn team: không có phản hồi nào (luồng vỡ)

- **Màn hình:** Cửa hàng (`/ebay-accounts`), thẻ "Kết nối cửa hàng Production".
- **Thao tác:** để ô team ở "Chọn team" rồi bấm nút **Kết nối eBay**.
- **Hiện tượng:** không có gì xảy ra. Không toast, không bong bóng cảnh báo của trình duyệt, không có request nào gửi đi.
- **Giờ:** 2026-09-04 khoảng 11:00 (+07), Minsu báo.
- **Nguyên nhân (đã xác minh):** `AppSelect` khi có prop `required` render kèm một `<input required>` ẩn bằng class `.sr-only`
  (`frontend/src/components/AppSelect.tsx`). Trình duyệt chặn submit vì input rỗng, rồi handler `onInvalid` gọi
  `event.preventDefault()` nên bong bóng cảnh báo cũng bị nuốt. `onSubmit` của form không bao giờ chạy, nên toast
  "Hãy tạo hoặc chọn team trước khi kết nối eBay" trong `EbayAccountsPage.onConnect` không có cơ hội hiện.
  Đã dựng lại đúng cơ chế này trong trình duyệt: click nhận được → `invalid` chạy `preventDefault` → `submit` không chạy.
- **Phạm vi:** 7 chỗ dùng `AppSelect required`, không riêng trang Cửa hàng:
  `EbayAccountsPage.tsx:291` (team), `ListingsPage.tsx:220,226,251,259,267` (toàn bộ form tạo listing nháp:
  sản phẩm, cửa hàng, 3 chính sách), `TemplatesPage.tsx:161` (team).
- **Hướng sửa gợi ý:** bỏ `preventDefault()` trong `onInvalid` để trình duyệt tự báo, hoặc bỏ hẳn input proxy ẩn và
  để `onSubmit` tự kiểm tra rồi hiện toast. Cách hai hợp với phần còn lại của app hơn vì mọi lỗi khác đều đi qua toast.
  Có test `AppSelect.test.tsx` đang khẳng định hành vi "giữ native required validation" nên phải sửa test kèm theo.
- **Cách đi tiếp ngay bây giờ:** chọn team "Cửa hàng chính" trong ô rồi mới bấm Kết nối eBay.

## L2 — Chữ trên thẻ kết nối sai với hành vi thật (gây mất công)

- **Màn hình:** Cửa hàng, thẻ "Kết nối cửa hàng Production" và khối "Liên kết xác thực đã sẵn sàng".
- **Hiện tượng:** chữ ghi "Tạo liên kết OAuth eBay để mở tại đây hoặc **sao chép sang trình duyệt khác**", và có nút
  sao chép kèm câu "Hãy dán vào trình duyệt đã đăng nhập cửa hàng eBay". Nhưng phần callback lại kiểm cookie nonce
  gắn với đúng trình duyệt đã bấm nút (`EbayAccountService.CompleteCallbackAsync`, cookie `Path=/api/integrations/ebay`,
  `SameSite=Lax`). Mở liên kết ở trình duyệt khác hoặc máy khác sẽ hỏng ở bước cuối với lỗi
  "Callback không đến từ trình duyệt đã bấm Kết nối eBay".
- **Hướng sửa:** đổi chữ thành "phải mở trong chính trình duyệt này", hoặc giữ tính năng sao chép nhưng nói rõ chỉ dùng
  được khi dán vào cùng trình duyệt (ví dụ sang cửa sổ ẩn danh thì vẫn hỏng vì không có cookie).

## L3 — Bố cục thẻ kết nối lệch (hiển thị)

- **Màn hình:** Cửa hàng, thẻ "Kết nối cửa hàng Production".
- **Hiện tượng:** `.invite-fields` là grid một cột nên ô chọn team nằm một hàng riêng và rất hẹp, chữ
  "Cửa hàng chính" bị cắt thành "Cửa hàng chí…", còn nút Kết nối eBay ở hàng dưới lại kéo dài hết chiều ngang trang.
  Hai phần tử của cùng một thao tác nhìn không cân.
- **Hướng sửa:** cho hai phần tử về cùng một hàng, ô select đủ rộng để không cắt tên team, nút co lại theo nội dung.

## L4 — Chỉ có một team mà vẫn bắt chọn (trải nghiệm)

- **Màn hình:** Cửa hàng.
- **Hiện tượng:** hệ thống hiện chỉ có một team ("Cửa hàng chính") nhưng ô vẫn mặc định là "Chọn team" rỗng, và như L1
  thì bấm nhầm sẽ không báo gì.
- **Hướng sửa:** khi danh sách team chỉ có một phần tử thì chọn sẵn phần tử đó.

## Chưa kiểm được

Chưa có cửa hàng eBay nào kết nối nên toàn bộ mục 4 của hướng dẫn (đơn hàng, tài chính, tin nhắn với dữ liệu thật)
vẫn chưa chạy qua. Các màn Đơn hàng, Tài chính, Tin nhắn, Tổng quan chưa được xem với dữ liệu thật.

## L5 — Kết nối eBay hỏng ở bước quay về mà không ai biết vì sao (luồng vỡ)

- **Màn hình:** Cửa hàng → Kết nối eBay → đăng nhập eBay → quay về.
- **Thao tác:** Minsu bấm Kết nối eBay, hoàn tất phía eBay, quay lại web rồi F5.
- **Hiện tượng:** web hiện màn đăng nhập trống, không thông báo gì. Minsu tưởng đã kết nối xong.
- **Giờ:** callback về máy chủ lúc 2026-09-04T04:29:59Z (11:29:59 giờ Việt Nam).
- **Sự thật kiểm được trên production:** `EbayAccounts` vẫn **0 dòng**, `SyncCheckpoints` 0 dòng → **kết nối chưa thành công**.
  Log API có đúng một dòng `Received eBay OAuth callback. HasCode=True HasState=True HasError=False`, tức eBay có gọi về
  kèm mã hợp lệ, nhưng bước sau đó hỏng. API khởi động lại lúc 03:17:10Z, tức 72 phút trước callback, nên không phải mất
  state do restart; state lưu ở Redis chứ không phải bộ nhớ, và Redis không còn khóa `ebay:oauth-state:*` nào.
- **Vì sao không biết lý do:** mọi nhánh lỗi trong `CompleteCallbackAsync` chỉ chuyển hướng kèm `?error=`, **không ghi log**.
  Hai khả năng còn lại không phân biệt được: (a) liên kết mở ở trình duyệt/hồ sơ Chrome khác nơi đã bấm nút nên cookie nonce
  không khớp; (b) quá 10 phút kể từ lúc bấm nút nên state hết hạn.
- **Vì sao người dùng không thấy thông báo:** callback chuyển về `/ebay-accounts?error=…`, nhưng trình duyệt đó không có
  phiên đăng nhập nên `RequireAuth` đẩy thẳng sang `/login` và **vứt mất tham số `error`**.

## L6 — Không mở được liên kết ở hồ sơ Chrome khác (chặn đúng cách làm việc thật)

- **Bối cảnh Minsu nêu:** mỗi tài khoản eBay đăng nhập sẵn ở một hồ sơ Chrome riêng, nên cách làm luôn là
  **sao chép liên kết rồi mở ở hồ sơ khác**. Đây là yêu cầu thường trực, không phải thao tác nhầm.
- **Hiện tượng:** cách làm đó luôn hỏng ở bước quay về, vì `CompleteCallbackAsync` bắt buộc cookie nonce phải
  đến từ đúng trình duyệt đã bấm Kết nối eBay. Đây nhiều khả năng chính là nguyên nhân của L5.
- **Vì sao trước đây có ràng buộc:** chống việc ai đó tạo liên kết trong phiên của họ rồi dụ người khác mở và chấp
  thuận bằng tài khoản eBay của mình — cửa hàng cùng token sẽ rơi vào team của kẻ gửi liên kết.
- **Cách sửa:** thêm lựa chọn **có chủ đích** thay vì bỏ ràng buộc mặc định.
  - Mặc định vẫn chặt như cũ: liên kết chỉ hoàn tất được trong đúng cửa sổ đã bấm nút.
  - Tích "Mở liên kết ở hồ sơ Chrome khác" thì máy chủ không đặt cookie nonce và bỏ kiểm tra đó.
    Lựa chọn được nhớ lại trên máy nên Minsu không phải tích mỗi lần.
  - Khi bật, `state` vẫn là bí mật 32 byte, dùng một lần, hết hạn 30 phút — nhưng **ai cầm được liên kết trong hạn
    đều gắn được cửa hàng của họ vào team này**. Giao diện nói thẳng điều đó ở cả ô chọn lẫn khối liên kết.
  - Mỗi lần tạo liên kết kiểu này ghi một dòng nhật ký `ebay.connect-link.cross-browser` kèm người tạo và team,
    và một dòng log trên máy chủ.
- **Đánh đổi còn lại:** nếu sau này có nhân viên dùng chung hệ thống, một người có tài khoản vẫn có thể tạo liên kết
  kiểu này rồi nhờ người khác mở để kéo cửa hàng về team mình. Nhật ký cho biết ai đã tạo. Chấp nhận vì đây là yêu cầu
  vận hành của chủ hệ thống.

## S1 — "Thực nhận" thấp hơn thật đúng bằng phí sàn trên mọi đơn (số liệu sai)

- **Màn hình:** Đơn hàng cột Thực nhận; chi tiết đơn; ngăn Xem nhanh.
- **Hiện tượng:** đơn `15-15083-00296` tổng $79.98, phí $12.52, app hiện thực nhận **$54.94**; đúng phải là **$67.46**.
- **Bằng chứng (production, 25/25 đơn):** với giao dịch `SALE`, eBay Finances trả `amount` = số **đã trừ phí** và `totalFeeAmount` = phí;
  `amount + totalFeeAmount = tổng đơn` ở cả 25 dòng. `OrderService.BuildSettlement` lại tính `SaleNet = Amount − FeeAmount` → trừ phí hai lần.
  Test `FinanceSettlementTests` cũ mô tả sai ngữ nghĩa này (amount 100, fee 15, mong net 85).
- **Sửa:** `SaleNet = Amount`, `SaleAmount = Amount + Fee` (người mua thanh toán); test đổi theo ngữ nghĩa thật.
  Báo cáo Lãi lỗ dùng `FinanceMath.NetReceived` (TotalReceived − MarketplaceFee) nên vốn đúng, không đổi.
- **Kèm theo (hoàn tiền):** `REFUND` có `amount` âm = người bán bị trừ sau khi eBay hoàn phí, `totalFeeAmount` = phí được hoàn.
  Chi tiết đơn từng hiện "Đã hoàn cho người mua" = |amount + phí| (sai, ra $48.22); đúng là |amount| + phí = $72.54 (= tổng đơn).
  Đã tách 3 dòng: người mua nhận lại · phí eBay hoàn · người bán chịu. Pill "Hoàn tiền" ở bảng giữ số người bán chịu, tooltip nêu đủ ba số.

## S2 — Hộp thư: mọi khách bị gộp vào một hội thoại, tin mình gửi thành tin khách, thư eBay nhân đôi mỗi 5 phút (số liệu sai + luồng vỡ)

- **Hiện tượng:** "Người mua 1" nhưng có 198 tin của nhiều khách khác nhau; avatar "?" và tiêu đề là tên cửa hàng mình;
  mọi tin đều Inbound kể cả "Your FedEx tracking number is…" do mình gửi; "Từ eBay" 132 → 264 → 396 sau mỗi lượt đồng bộ
  (594 dòng tin nhưng chỉ 330 tin khác nhau); danh sách ghi "249 ngày trước" cho hội thoại vừa có tin hôm nay.
- **Nguyên nhân (đối chiếu OpenAPI thật của eBay Commerce Message v1, lấy từ bản sao mã nguồn mở vì trang docs chặn bot):**
  - `GET /conversation/{id}` trả `messages[]` nhưng **không có `conversationId`** → app gán rỗng → hội thoại khách gộp theo (buyer rỗng, item null)
    thành một; thư eBay tạo mới mỗi lần vì không có id để tìm lại.
  - Tên trường sai: eBay dùng `senderUsername`/`recipientUsername`/`messageBody`/`createdDate`/`referenceId`(LISTING); app đọc
    `senderUserName`, `otherPartyUsername`, `lastModifiedDate`, `itemId` → sender rỗng, item rỗng, mốc đổi = giờ hiện tại nên
    bước "bỏ qua hội thoại không đổi" chưa từng chạy.
  - `Direction` ghi cứng "Inbound".
  - `LastMessageAt` gán thẳng theo thứ tự eBay trả (mới → cũ) nên còn lại tin cũ nhất.
- **Sửa:** `EbaySellClient.MapConversation` theo sơ đồ thật; `GetConversationMessagesAsync` gắn id từ tham số; `RemoteMessage` có
  `SenderUsername`/`RecipientUsername`/`Subject`; `InboxService` suy ra chiều tin bằng `NamesMatch(account, sender)`: tin cửa hàng
  gửi trên eBay = Outbound, cập nhật `LastOutboundAt`, không đánh chưa đọc, chuyển `WaitingBuyer` khi mình trả lời sau cùng;
  tin khách chỉ mở lại hội thoại khi mới hơn tin mình trả lời. `LastMessageAt` luôn giữ mốc mới nhất.
  Test mới `InboxSenderMappingTests` (2), backend **142/142**.
- **Cần làm tay một lần sau deploy:** dữ liệu cũ đã gộp/trùng không tự sửa. Chạy `scripts/reset-inbox-after-mapping-fix.sql`
  (xóa toàn bộ hội thoại + checkpoint inbox, có SELECT kiểm tra trước — hiện 0 ghi chú nội bộ, 0 task gắn hội thoại nên an toàn),
  rồi bấm **Đồng bộ** trên trang Tin nhắn hoặc chờ 5 phút.

## S3 — SLA "Còn 10 giờ" trên hội thoại "249 ngày trước" (hiển thị sai vì S2)

- Không phải lỗi SLA: `LastInboundAt` đúng là tin hôm nay (02:56Z). Con số "249 ngày" đến từ `LastMessageAt` lấy tin cũ nhất (S2).
  Sau S2 hết.

## L7 — Trang Đơn hàng: góp ý hiển thị và từ ngữ (ĐÃ LÀM, chờ deploy)

Minsu: "UI/UX chưa thông minh, chưa tối ưu hiển thị, nhiều thông tin, từ tiếng Việt chưa hợp lý." Đọc từ ảnh 2026-09-04:

| # | Chỗ | Vấn đề | Đề xuất |
|---|---|---|---|
| 1 | Phụ đề trang | "Trạng thái sàn đồng bộ mỗi 5 phút; quy trình nội bộ do đội ngũ vận hành thủ công." — ngang, khó hiểu | "Đồng bộ với eBay mỗi 5 phút. Trạng thái nội bộ do bạn cập nhật." |
| 2 | KPI "Doanh thu đang xem" | nghĩa mơ hồ | "Tổng tiền (đang lọc)" |
| 3 | 5 cột tiền: Tổng tiền · Tạm tính · Giảm giá · Phí eBay · Thực nhận | Tạm tính = Tổng tiền ở mọi dòng; Giảm giá toàn "·"; người đọc không cộng ra được | Mặc định chỉ hiện **Tổng tiền · Phí eBay · Thực nhận**; Tạm tính/Giảm giá/Phí quảng cáo ẩn trong "Cột dữ liệu"; Phí eBay tooltip ghi "gồm phí quảng cáo $x" |
| 4 | Pill "eBay đang giữ tiền" dưới Tổng tiền | nằm lẫn trong cột tiền, lặp ở mọi đơn mới | chuyển thành icon khóa nhỏ cạnh Thực nhận, tooltip "eBay giữ đến ngày …" (có `Estimated release` trong memo) |
| 5 | Cột Trạng thái hai dòng: "Chờ gửi hàng / Nội bộ: Chưa xử lý" | dòng "Nội bộ:" lặp ở mọi dòng, tốn chỗ | dòng 2 chỉ hiện khi khác trạng thái sàn; "Nội bộ: Chưa xử lý" → "Chưa nhận việc" |
| 6 | Đơn "Đã hủy" nhưng "Nội bộ: Chưa xử lý" | mâu thuẫn | đơn hủy tự đóng nội bộ hoặc ẩn dòng 2 |
| 7 | Ô đơn hàng: "#15-15083-00296 · người mua · tiêu đề · 10084453530615 · Beach Auto Shop · ZIP …" | 4 dòng, ZIP bị cắt, mã listing dài ít dùng | bỏ mã listing khỏi bảng (vẫn ở chi tiết); ZIP đủ 5 số; tên cửa hàng chỉ hiện khi có > 1 cửa hàng |
| 8 | Dòng #14 buyer rơi xuống dòng riêng, khác các dòng khác | bố cục không nhất quán | cố định bố cục 3 dòng |
| 9 | Cột Người phụ trách toàn "·" | chưa giao ai, cột trống | ẩn mặc định khi chưa có ai được giao; hoặc hiện nút "Giao" |
| 10 | 8 tab trạng thái | "Hoàn tất 0" và "Đã đóng 0" khó phân biệt | gộp thành "Đã xong"; tab nào 0 làm mờ |
| 11 | Nút "Lưu chế độ xem" | lạ tai | "Lưu bộ lọc" |
| 12 | "Hạn gửi: Còn 4 ngày 22 giờ" | ổn; "·" khi đã gửi | "Đã gửi" thay dấu chấm |
| 13 | Bảng tràn ngang ở 2000px | cột menu dính che số | sau khi giảm cột ở #3/#9 sẽ hết |

## L8 — Trang Tin nhắn: góp ý bố cục (ĐÃ LÀM, chờ deploy)

Minsu: "cơ bản ok, chưa highlight phần quan trọng, bố cục chưa tách bạch các trường thông tin và tin nhắn."

| # | Chỗ | Vấn đề | Đề xuất |
|---|---|---|---|
| 1 | Sidebar 3 hàng tab (Người mua/Từ eBay · Chờ phản hồi/Của tôi/Tất cả · Chưa đọc/Đang chờ/Hoàn tất) | rối, ở màn hẹp "Hộp thư", "Đọc tất cả (132)", "Đồng bộ" vỡ dòng | 1 hàng tab chính (Người mua · Từ eBay) + 1 dropdown "Lọc"; nút Đồng bộ và icon làm mới đang trùng → giữ một |
| 2 | Tiêu đề mục trong danh sách là tên cửa hàng mình / "eBay" | không phân biệt được các mục | tiêu đề = tên khách (sau S2 sẽ có); với thư eBay dùng `subject`/`conversationTitle` làm tiêu đề, tên cửa hàng xuống dòng phụ |
| 3 | Khung tin nhắn: thẻ nổi giữa vùng trống lớn | không tách bạch tin và thông tin | tin xếp dạng bong bóng: khách trái, mình phải (sau S2 có chiều tin), mốc giờ giữa các ngày; ô trả lời dính đáy |
| 4 | Cột phải "HỘI THOẠI / ĐƠN GẦN NHẤT" | cho thư eBay cũng hiện "Không tìm thấy đơn của người mua này" | thư eBay: ẩn khối đơn, hiện Loại thư · Ngày · Cửa hàng; hội thoại khách: highlight **SLA còn/quá hạn**, đơn gần nhất kèm trạng thái, nút "Giao cho tôi" |
| 5 | Nút "Báo Tài Nguyên" | chữ viết hoa từng từ, không rõ nghĩa | "Báo Fulfillment" / "Tạo việc" theo đúng chức năng |
| 6 | "Chưa đọc 132" cho thư hệ thống | thư hệ thống không cần "đọc" | thư eBay không tính vào Chưa đọc/Chờ phản hồi |
| 7 | Nội dung thư eBay là HTML rút gọn "Xem đầy đủ" | subject đã có trong API | hiện `subject` đậm làm tiêu đề, body dưới |

## L9 — Làm giống eBay cho Đơn hàng, Chi tiết đơn và Tin nhắn (ĐÃ LÀM, chờ deploy)

Minsu (14:xx): "Tại sao không build giao diện Order đơn giản như eBay cho đồng bộ", "Giao diện chat cũng dễ hiểu dễ nhìn như eBay",
"Order detail cũng rất dễ nhìn" — kèm 3 ảnh Seller Hub Orders, eBay Messages, eBay Order details. Chốt: thay hẳn, không làm hai kiểu.

| Màn | Theo eBay | Của mình giữ lại, đặt đúng chỗ |
|---|---|---|
| Đơn hàng | Trạng thái to bên trái + nút hành động + menu; cột Đơn: mã đơn, **tên + username** người mua, ảnh 96px, tiêu đề, mã sản phẩm, tracking (hoặc "+ Thêm tracking"), ZIP; Số lượng · Tạm tính (kèm ship) · **Tổng nhận** chấm xanh/xám (giữ tiền)/đỏ (hoàn) kèm phí; Ngày bán · **Ngày thanh toán**; dải vàng **Ghi chú người mua** dưới đơn | dưới trạng thái: đếm ngược hạn gửi, "Chưa nhận việc"/quy trình nội bộ, người phụ trách; tab, bộ lọc, chọn nhiều, xuất CSV, Cột dữ liệu (Phí eBay/quảng cáo/giảm giá/ship/người phụ trách bật thêm) |
| Chi tiết đơn | Ảnh + tiêu đề đầu trang; thẻ **Gửi hàng trước …** + ngày giao dự kiến + tiến trình 3 mốc (Người mua đã trả → Gửi trước → Giao hàng); thẻ Giao hàng (người nhận, dịch vụ, tracking); thẻ Sản phẩm (ảnh, mã, SL, đơn giá, thành tiền); phải: **Đơn hàng** (mã, cửa hàng, ngày bán, người mua đã trả, tên + username, nút Nhắn người mua) và **Thanh toán** (banner giữ tiền kèm ghi chú eBay, trạng thái tiền, "Người mua đã trả" tạm tính/ship/thuế/tổng, "Bạn nhận được" tổng − phí = thực nhận, hoàn tiền tách 3 dòng, đợt thanh toán) | quy trình nội bộ + người phụ trách + ghi chú đặt ngay trong thẻ Gửi hàng; Lịch sử xử lý; Task liên quan; Báo Fulfillment |
| Tin nhắn | Cột trái **hộp thư** (Từ người mua · Chưa đọc · Chờ phản hồi · Của tôi · Đã trả lời · Đang chờ khách · Hoàn tất · Từ eBay · Chưa đọc từ eBay · Tất cả) có số/badge; giữa: chấm chưa đọc, **ảnh sản phẩm + avatar** người mua, username, tên sản phẩm, tin cuối có **↩** khi mình trả lời sau cùng, thời gian ngắn; phải: đầu thread + **thẻ sản phẩm có mã đơn** (link), tin xếp bong bóng theo ngày, mình bên phải xám, khách bên trái xanh nhạt, giờ dưới mỗi tin, ô "Gửi tin nhắn…" | SLA, Giao cho tôi, trạng thái, người phụ trách ở đầu thread; ghi chú nội bộ, AI soạn nháp, mẫu trả lời; thư eBay: chỉ đọc + Tạo việc từ thư |

Backend cần thêm cho L9: `EbayOrder.BuyerName` (shipTo.fullName — chỉ tên, vẫn **không lưu địa chỉ đầy đủ**), `PaidAt` (paymentSummary.payments[].paymentDate),
`BuyerCheckoutNote` (buyerCheckoutNotes) → migration **`20260904072750_AddOrderBuyerDetails`** (3 cột nullable, API tự áp khi khởi động);
`ConversationDto` thêm `itemTitle/itemImageUrl/orderId/ebayOrderId` (khớp dòng đơn cùng listing + người mua, không có thì đơn gần nhất
của người mua, một truy vấn gộp) và `lastMessageDirection`. Không có cột trong giao diện nào tự bịa: thiếu dữ liệu thì ghi "Chưa có…".

Kiểm tra: backend 142/142 · frontend lint sạch, tsc, 13/13, build · soát mắt 1440px trên bản dựng tạm API giả lập (4 đơn, 3 hội thoại
khách, 2 thư eBay) cả ba màn — đã xóa bản dựng. Dữ liệu cũ: tên/ngày thanh toán/ghi chú sẽ có sau lượt đồng bộ đơn kế tiếp (5 phút).

## L10 — Bảng Đơn hàng gọn kiểu đối thủ; ảnh sản phẩm không về; chưa thấy tiền đã về chưa (ĐÃ LÀM, chờ deploy)

Minsu (15:xx, sau khi lên gói L9, kèm ảnh production và ảnh app đối thủ): "vẫn chưa gọn, đẹp; chưa có ảnh sản phẩm; chưa hiển thị
tiền đã fund về chưa; bỏ Miễn phí ship; thực nhận quan trọng nên hiển thị; highlight đơn thành công/hủy; hiển thị rõ hạn cần xử lý".

- **Ảnh sản phẩm (dữ liệu):** production 25/25 dòng đơn không có ảnh dù đủ ItemId. Nguyên nhân: (1) ảnh chỉ được tra trong lượt
  đồng bộ đơn *mới sửa* — 23 đơn cũ không bao giờ được tra lại; (2) listing nhiều biến thể (phụ tùng theo đời xe) làm Browse
  `get_item_by_legacy_id` trả 400 "item group", app bắt lỗi rồi **tắt tra ảnh cho cả lượt** nên đơn sau cũng mất ảnh.
  Sửa: 400 → gọi `get_items_by_item_group?item_group_id=v1|<id>|0` lấy ảnh biến thể đầu; đọc thêm `thumbnailImages`/`additionalImages`;
  200 mà không có ảnh thì log tên trường; lỗi từng listing bỏ qua, chỉ tắt sau 3 lỗi liên tiếp. Đơn cũ: chạy
  `scripts/backfill-orders-90d.sql` (xoá checkpoint `orders`) để lượt kế tiếp kéo lại 90 ngày — upsert theo mã đơn, không trùng,
  giữ quy trình nội bộ; cũng lấp luôn tên người nhận, ngày thanh toán, ghi chú (hiện 1/25 đơn có).
- **Bảng đơn (giao diện):** một dòng/đơn như đối thủ. Cột mặc định: Sản phẩm (ảnh 42px, "1x tên", SKU/#item) · Trạng thái (pill sàn) ·
  **Tiền về** (pill: Đã về tài khoản / eBay đang giữ / Chờ đợt thanh toán / Đã hoàn tiền / Đã thanh toán) · Xử lý (pill nội bộ,
  "Chưa nhận việc" cam) · **Hạn gửi** (pill xanh/cam/đỏ: Còn 4 ngày 22 giờ / Còn 5 giờ / Quá hạn 1 ngày; Đã gửi; —) · Vận đơn ·
  Tổng cộng (kèm "phí $x") · **Thực nhận** (đậm, xanh khi tiền đã về, đỏ khi hoàn) · Người mua (tên đậm, username, ZIP) · Mã đơn · Ngày đặt.
  Bỏ "Miễn phí ship". Dòng tô: xanh lá viền trái = đã giao hoặc tiền đã về; xám = hủy/hoàn; đỏ nền = quá hạn gửi; cam nền = đến hạn hôm nay.
  Ghi chú người mua vẫn là dải vàng dưới đơn. Cột phụ (Tạm tính, Phí, Giảm giá, Ship, Người phụ trách, Ngày thanh toán) bật qua Cột dữ liệu.
- Chi tiết đơn và Tin nhắn giữ bố cục eBay của L9.

Kiểm tra: backend 142/142 · frontend lint sạch, tsc, 13/13, build · soát mắt 1600px với 5 đơn mẫu đủ 5 tình huống (giữ tiền, đã về,
hoàn/hủy, đến hạn hôm nay, quá hạn) — đã xóa bản dựng.

## L11 — Ảnh vẫn trống sau L10; mã đơn và ngày đặt cần lên đầu (ĐÃ LÀM, chờ deploy)

- **Vì sao ảnh vẫn trống:** production chưa chạy `backfill-orders-90d.sql` (checkpoint `orders` vẫn ở 01:46Z, 1/25 đơn có tên) nên
  23 đơn cũ chưa được sync lại; lượt 08:20Z chỉ tra 2 listing của đơn mới sửa và không có log kết quả (404 trước đây im lặng).
- **Sửa để không phụ thuộc thao tác tay:** (1) sau mỗi lượt sync đơn, tự tra thêm tối đa 25 dòng đơn 90 ngày còn thiếu ảnh của
  cửa hàng đó (listing không có ảnh thì nhớ 6 giờ, không gọi lại); (2) nút **Đồng bộ ngay** (và lượt đầu sau OAuth) kéo lại đủ 90 ngày
  bỏ qua checkpoint — upsert theo mã đơn nên không trùng, lấp luôn tên người nhận / ngày thanh toán / ghi chú; (3) log rõ từng
  trường hợp: 404, 200 không có ảnh (kèm tên trường), nhóm biến thể, và tổng kết "tra X / có Y / lỗi Z" mỗi lượt.
- **Giao diện:** cột **Ngày đặt** lên đầu dòng (dd-mm, giờ, "x ngày trước"); ô Đơn hàng: **mã đơn** (bấm để sao chép) nằm trên
  tên sản phẩm, dưới là SKU/#listing; bỏ cột Mã đơn riêng (key cột v7).
- Sau deploy: vào Cửa hàng bấm **Đồng bộ ngay** một lần → 90 ngày đơn được kéo lại kèm ảnh. Nếu vẫn trống, log máy chủ nói rõ eBay trả gì.

## L12 — Làm giao diện "mượt" hơn: phản hồi tức thì + bộ token theo tham chiếu (ĐÃ LÀM, chờ deploy)

Minsu hỏi có cần cài skill/UI kit gì không. Trả lời: **không cần cài gì** — skill `ui-ux-pro-max` đã có sẵn ở
`~/.ai/skills/ui-ux-pro-max` (đã chạy `--design-system --density 8 --motion 3`, khuyến nghị: phẳng, không gradient,
chuyển tiếp 150–200ms, tôn trọng reduced-motion). Minsu gửi **7 ảnh app đối thủ DoctorX** + bản lưu HTML đầy đủ
(`~/Downloads/DoctorX_ Đơn hàng.html`); bản sao tham chiếu để trong `releases/doctorx-ref/` (thư mục này gitignore).

Token thật rút từ CSS của họ (Tailwind v4 + shadcn, Clerk, Inter): `--background #f9fafc`, `--card #fff`,
`--border #e2e8f0`, `--muted #f1f5f9`, `--muted-foreground #58677d`, `--foreground #0f172a`, `--primary #00a544` (xanh lá),
`--radius 1rem`, shadow nhiều lớp màu `#0f1729` độ mờ 5–12%, font Inter + JetBrains Mono, text-sm 14px là cỡ thân bảng.

**Minsu chốt:** giữ **xanh dương** Manus Hub (không đổi sang xanh lá), **đổi font sang Inter**.

Đã làm:
- `lib/optimistic.ts` — **cập nhật lạc quan**: đổi trạng thái, giao việc, đọc tất cả đổi ngay trên cache (cả danh sách lẫn
  chi tiết), máy chủ từ chối thì hoàn lại + toast; `onSettled` mới invalidate. Áp cho Đơn hàng, Chi tiết đơn, Tin nhắn.
  Đây là nguồn chính của cảm giác "mượt" — trước đây mỗi thao tác phải chờ round-trip rồi tải lại cả danh sách.
- Font: **Inter Variable** cho thân (`@fontsource-variable/inter`), Plus Jakarta giữ cho tiêu đề/thương hiệu.
- Neutral ngả slate khớp DoctorX: canvas `#f9fafc`, border `#e2e8f0`, text `#0f172a`/`#334155`/`#58677d`/`#94a3b8`.
- **Bóng mềm nhiều lớp** thay viền cứng (`--shadow-1/2/3/menu` mới, màu `#0f1729`), panel/stat nâng bóng khi hover.
- Mật độ: `--font-base` 16→15, h2 20→18, h1 24→26, line-height chặt hơn; `--card-radius` 12→14.
- Chuyển động thống nhất: `--ease` + `--dur-fast 120ms` / `--dur 180ms` cho btn/tab/pill/nav/hàng bảng; có nhánh
  `prefers-reduced-motion`.
- **Pill có chấm tròn** dẫn màu như DoctorX (ok/warn/err/info/att), bỏ viền pill.

Chưa làm (chờ khi số đơn lớn): ảo hóa bảng bằng TanStack Virtual — chỉ cần khi cuộn hàng nghìn dòng như đối thủ (2.820 đơn).

## L13 — Khung trang và thẻ số liệu theo 8 trang tham chiếu (ĐÃ LÀM, chờ deploy)

Minsu lưu **8 trang DoctorX** vào `releases/doctorx-ref/` (Đơn hàng, Chat, Quản lý cửa hàng, Settlement, Báo cáo doanh thu,
Phân tích, Tài khoản & Phân quyền, CrawlBot) và chốt: làm giống họ về bố cục và UI/UX, tối ưu thêm sau.

**Khung chung của cả 8 trang họ** (đã đối chiếu bằng cách bóc text từ HTML): breadcrumb `Dashboard / Nhóm / Trang` →
H1 + nút thông tin → câu mô tả → dải cảnh báo (nếu có) → hàng thẻ số liệu → thanh lọc → bảng có sắp xếp + menu dòng →
chân trang "Tổng cộng N dòng · Số dòng mỗi trang · Trang x/y". **Khung này mình đã có sẵn và khớp** — kể cả chân bảng.

Khác biệt thật nằm ở **thẻ số liệu**: của họ là thẻ rời có viền + bóng mềm, số 26px, kèm **một câu giải thích**;
của mình là một dải liền, số 18px, hiếm khi có giải thích. Đã sửa:
- `.stats-row` / `.payout-strip` thành lưới thẻ rời (gap 12, radius 14, `--shadow-1`); `.stat` / `.c` cao 96px, nhãn 12px
  đậm, số 26px, thêm `.f` cho dòng giải thích và `.chip` cho cảnh báo trong thẻ (kiểu "Xác nhận 0%" của họ).
- **Đơn hàng**: 5 thẻ đều có dòng giải thích.
- **Cửa hàng**: thêm 2 thẻ tiền theo họ — **Tổng số dư** và **Số dư đang giữ** (từ `/api/finance/balance`), gộp
  "đang hoạt động / cần kết nối lại" vào dòng giải thích của thẻ đầu; 6 thẻ khi có quyền tài chính, 4 khi không.
- **Tài chính** (Settlement, Lãi lỗ, Giá vốn, Số dư): mọi thẻ có dòng giải thích; **Lợi nhuận ròng** có chip "Phủ N%"
  kèm tooltip nói rõ phần thiếu tính bằng 0 nên lợi nhuận đang cao hơn thực tế — đúng cách DoctorX cảnh báo số chưa đáng tin.
- Trang **Thành viên** đối chiếu xong: bảng của mình (avatar + tên + email, pill vai trò, số cửa hàng, trạng thái,
  hoạt động gần nhất, menu dòng) **đã khớp họ**, không cần sửa.

Kiểm tra: frontend lint sạch, tsc, 13/13, build; soát mắt 1600px trang Đơn hàng và Cửa hàng.
Chưa làm: trang Phân tích dạng tab (Tổng quan / Theo kênh / Sản phẩm nổi bật…) và CrawlBot dạng bảng token + hướng dẫn cài —
hai trang này mình chưa có màn tương đương, để đợt sau nếu Minsu cần.

## L14 — Bỏ đối chiếu tay cho khoản không thuộc đơn; nút Xuất CSV (ĐÃ LÀM, chờ deploy)

Minsu: "không cần đồng bộ tới từng đơn và đối chiếu từng đơn… làm mọi thứ tự động theo từng đơn đi, không thể đối chiếu
tay được. Nút Xuất CSV cũng xấu."

**Kiểm chứng trên production:** 25/25 SALE và 5/5 REFUND **đã tự khớp đúng** vào đơn — không có gì phải làm tay.
Ba dòng kẹt ở "Chưa đối chiếu" đều là `NON_SALE_CHARGE` −$4.95 (phí thuê cửa hàng hàng tháng, kỳ 30/06→29/09) và
**eBay không gắn mã đơn nào** cho chúng (`ExternalOrderId is null`). Bắt kế toán chọn đơn để ghép là vô nghĩa vì không
tồn tại đơn tương ứng.

Đã sửa:
- Thêm trạng thái `TransactionMatchStatus.StoreCharge` (=4). Khi sàn **không ghi mã đơn** và loại giao dịch **không phải**
  SALE/REFUND/DISPUTE → tự xếp là **chi phí cửa hàng**, ra khỏi hàng chờ đối chiếu tay. SALE/REFUND/DISPUTE mà thiếu mã đơn
  vẫn giữ `Unmatched` vì đó là bất thường thật, cần người xem.
- `SettlementSummaryDto` thêm `StoreChargeTotal` / `StoreChargeCount`.
- Trang Tài chính: khối "ĐỐI CHIẾU THỦ CÔNG · Chưa đối chiếu" thay bằng **"TỰ PHÂN LOẠI · KHÔNG CẦN THAO TÁC · Chi phí
  cửa hàng"** — bảng chỉ đọc (Giao dịch · Loại · Số tiền · Kỳ), có câu giải thích, không còn ô chọn đơn / nút Đối chiếu / Bỏ qua.
  Khối "Cần người kiểm tra" chỉ hiện khi thật sự có dòng bất thường (hiện tại: 0).
- Thẻ KPI thứ tư: khi không còn dòng cần tay thì hiện **Chi phí cửa hàng** (tổng tiền + số khoản); có dòng bất thường thì
  đổi thành **Cần kiểm tra** màu cam.
- **Nút Xuất CSV**: từ chữ link mảnh (`tsw tlink`) đổi thành nút chuẩn `btn sm` kèm icon, đồng bộ ở cả 6 chỗ trong trang Tài chính.
- Dữ liệu cũ **tự chữa**: Minsu lên gói L14 nhưng 3 dòng vẫn hiện ô "Chọn đơn để đối chiếu" vì đồng bộ tài chính chỉ kéo
  giao dịch sau mốc, dòng tháng 7–9 không được xếp lại. Bổ sung: cuối mỗi lượt `FinanceSyncService.SyncAccountAsync` xếp lại
  mọi dòng `Unmatched` không mã đơn và không phải SALE/REFUND/DISPUTE của cửa hàng đó → `StoreCharge`
  (`FinanceSyncResult.Reclassified`), không đụng dòng đã match tay / bỏ qua. Bấm **Đồng bộ ngay** hoặc chờ job hàng giờ là hết.
  `scripts/reclassify-store-charges.sql` giữ lại làm đường tắt, không còn bắt buộc. Test `FinanceStoreChargeSelfHealTests`:
  phí cũ → StoreCharge, SALE thiếu mã đơn vẫn Unmatched, dòng đã bỏ qua giữ nguyên. Backend **143/143**.

Kiểm tra: backend **142/142** (sửa 2 test vốn mô tả hành vi cũ — trong đó test SALE-thiếu-mã-đơn đã chỉ ra luật đầu tiên
của tôi quá rộng, nên mới thu hẹp theo loại giao dịch); frontend lint sạch, tsc, 13/13, build.

## L15 — Không rõ đơn nào Fulfillment đã xử lý; đơn mới cứ về (ĐÃ LÀM, chờ deploy)

Minsu: "Phần order ok rồi, nhưng chưa rõ đơn nào đã được Fulfillment xử lý và đơn nào chưa. Đơn mới cứ tiếp tục kéo về."

**Nguyên nhân trong code:** quy trình nội bộ chỉ được gán lúc đơn *mới* về (FULFILLED → Shipped), sau đó `UpsertAsync` cố ý
không đụng ("re-sync không ghi đè pipeline"). Đội Fulfillment gửi hàng ngay trên Seller Hub thì eBay báo FULFILLED ở lượt sau,
nhưng app giữ "Chưa nhận việc" mãi → cột Xử lý và thẻ "Chưa xử lý" đếm sai, không phân biệt được đơn đã làm với đơn chưa.

Đã sửa:
- **Sàn là nguồn sự thật cho hai mốc kết thúc**: mỗi lượt đồng bộ, đơn còn "đang làm" (Chưa xử lý / Đã xếp hàng / Đã gửi NCC /
  Đang sản xuất) mà eBay báo `FULFILLED` → tự chuyển **Đã gửi hàng**; eBay `CANCELED` → **Đã hủy**. Không hạ cấp, không đụng đơn
  đã Hoàn tất/Thất bại. Ghi lịch sử với actor = hệ thống, metadata `by: sync` + lý do. Test `OrderPipelineAutoAdvanceTests` (2).
- **Giao diện suy trạng thái xử lý một chỗ** (`fulfillState`: chưa xử lý / đang xử lý / đã gửi / đã đóng) từ cả sàn lẫn nội bộ,
  dùng chung cho tab, thẻ số liệu và cột Xử lý — "Chưa xử lý" không bao giờ trùng với đơn eBay đã gửi nữa.
- **Cột Xử lý có nút một bấm** cho Fulfillment: "Nhận việc" (→ Đã xếp hàng) khi chưa xử lý; "Đã gửi" khi đang làm — cập nhật
  tức thì nhờ optimistic update; khi gửi trên Seller Hub thì không cần bấm, hệ thống tự chuyển.
- **Nhãn "Mới"** cạnh mã đơn + viền cam nhạt cho đơn về trong 24 giờ chưa ai đụng — trả lời "đơn mới cứ về", nhìn là thấy cái mới.
- Thẻ "Chưa xử lý" ghi rõ "Fulfillment chưa nhận, eBay chưa ghi nhận gửi"; hướng dẫn trong nút ⓘ nói rõ khi nào tự chuyển.

Kiểm tra: backend **145/145**, frontend lint sạch, tsc, 13/13, build; soát mắt 1600px với 5 tình huống
(mới chưa xử lý · cũ chưa xử lý · đang sản xuất · eBay đã gửi nhưng nội bộ chưa cập nhật · đã hủy).

## L16 — "Nhận việc / Đã xếp hàng" không hợp cách làm; cần nút Đã kéo đơn + ghi chú + ngày xử lý; giao diện vẫn xấu (ĐÃ LÀM, chờ deploy)

Minsu (sau khi lên L15): (1) giao diện vẫn quá xấu; (2) thêm nút "đã kéo đơn" nhanh + ghi chú bên Fulfillment, ghi nhận ngày xử lý;
(3) "Nhận việc", "Đã xếp hàng" không hợp lý.

Đã làm:
- **Chữ theo cách đội làm việc**: Chưa kéo đơn → **Đã kéo đơn** (SentToSupplier) → Đang sản xuất → Đã gửi hàng → Hoàn tất;
  Queued đổi thành "Đã nhận, chờ kéo" và không còn nút nào dẫn tới nó. Tab/thẻ "Chưa xử lý" → "Chưa kéo đơn".
- **Nút "Đã kéo đơn" một bấm** trong cột Xử lý: mở ô ghi chú ngay trong dòng (mã đơn NCC, lưu ý đóng gói… không bắt buộc),
  Lưu / Hủy / Esc; cập nhật tức thì. Đơn đang làm có nút "Đã gửi".
- **Ghi nhận ngày kéo, người kéo, ghi chú**: `EbayOrder.PulledAt / PulledByUserId / FulfillmentNote` (migration
  `AddOrderPullTracking`, khai báo FK tường minh — lần tạo đầu EF sinh thêm khóa bóng `PulledById`, đã gỡ và tạo lại).
  `UpdatePipelineAsync`: lần đầu rời "Chưa kéo đơn" thì ghi ngày + người; ghi chú (≤500 ký tự) ghi đè khi có gửi; chuyển bước sau
  giữ mốc kéo đầu tiên. DTO trả `pulledAt / pulledByName / fulfillmentNote`; dòng đơn hiện "Kéo dd/mm/yyyy · Người · ✎" và ghi chú
  nghiêng; Chi tiết đơn có "Fulfillment kéo đơn" và "Ghi chú Fulfillment". Test `OrderPullTrackingTests`. Backend **146/146**.
- **Dọn phần nhìn theo ảnh Minsu chê**: thanh chọn nhiều từ dải đen nặng → nền xanh nhạt; nút nhanh từ chữ gạch chân → nút
  ghost nhỏ, bỏ khung focus sót sau khi bấm; dải ghi chú người mua → một dòng gọn, thụt vào, viền trái cam; cột Ngày đặt
  từ 3 dòng → 2 dòng (ngày / giờ · x ngày trước).

Kiểm tra: backend 146/146 · frontend lint sạch, tsc, 13/13, build · soát mắt 1600px (chưa kéo → mở ô ghi chú; đã kéo có ngày/người/
ghi chú + nút Đã gửi; đã gửi; đã hủy; thanh chọn nhiều).

## T1 — Trả lời từ app hiện hai bong bóng sau lượt đồng bộ (Codex code, AI review — ĐÃ GHÉP, chờ deploy)

Lỗi phát hiện khi rà lại sau S2: tin gửi từ app lưu `ExternalMessageId = local-…`; lượt đồng bộ sau eBay trả chính tin đó với id
thật, khử trùng theo id không nhận ra → tạo thêm một tin Outbound. Codex sửa trong `InboxService.IngestAsync`: tin Outbound đến mà
hội thoại có tin `local-` cùng nội dung (chuẩn hóa khoảng trắng, không phân biệt hoa thường) trong ±10 phút → gán id thật + mốc eBay
cho tin local, không tạo mới; `LastOutboundAt`/`State` giữ nguyên; `LastMessageAt` = max. Test `InboxReplyReconciliationTests`
(khớp · khác nội dung · quá 10 phút). Review: đặt sau bước khử trùng theo id nên không vi phạm chỉ mục duy nhất; không đụng Inbound/Note;
không đổi DTO/API/migration. Backend **149/149**, frontend lint/tsc/13/13/build. Đề bài T1 đóng.

## T2 — Cờ Chưa đọc theo eBay (Codex code, AI review — ĐÃ GHÉP, chờ deploy)

Trước: mọi tin Inbound kéo về đều đặt Chưa đọc, kể cả thư đã đọc từ lâu trên Seller Hub → lần kéo đầu 132 thư eBay và mọi hội thoại
cũ đều "chưa đọc". Codex: đọc `readStatus` (tin) và `unreadCount` (hội thoại) từ eBay Message API (null an toàn); tin Inbound chỉ
đánh chưa đọc khi `readStatus != true`; hội thoại eBay báo `unreadCount == 0` thì xóa cờ kể cả khi không có tin mới (vẫn dùng
đường bỏ qua fetch chi tiết, không gọi thêm API), phát realtime sau khi lưu. Review: nhánh "bỏ qua hội thoại không đổi" được tách
thành cờ `skipMessageFetch` để khối unreadCount vẫn chạy — đúng ý; hội thoại mới khởi tạo `Unread = false` tường minh vì thực thể
mặc định `true`. Test `InboxReadStateTests` (mapping JSON thật · null/thiếu trường · theory readStatus · unreadCount=0 không fetch
thêm + 1 sự kiện realtime). Backend **154/154**, frontend sạch. Đề bài T2 đóng.

## T3 — Ảnh/tệp khách gửi kèm tin (Codex code, AI review + soát mắt — ĐÃ GHÉP, chờ deploy)

eBay trả `messageMedia[] { mediaType, mediaUrl, mediaName }` nhưng app bỏ qua → khách chụp hàng lỗi mà nhân viên không thấy.
Codex: đọc vào `RemoteMessage.MediaUrls`; lưu cuối `Body` dạng `[media:TYPE] URL<TAB>Tên` (không thêm cột, không tải/rehost);
`ParseMediaBody` bóc marker khỏi Body, preview và tiêu đề thư, trả `InboxMessageDto.Media[]` + `ConversationDto.LastMessageHasMedia`.
Bốn ràng buộc thêm khi duyệt thiết kế đều có: chỉ nhận http/https ở cả ghi lẫn đọc (URL `javascript:` bị loại và không thành link),
tên cắt 120 ký tự, `NormalizeReplyBody` của T1 bỏ dòng marker (tin trả lời có ảnh từ Seller Hub vẫn hòa giải, bản local nhận thêm
ảnh), tin chỉ có ảnh → Body rỗng hợp lệ. Giao diện: ảnh 96px mở tab mới (`rel=noreferrer`), tệp khác là thẻ tên + loại, 📎 ở
danh sách. Test `InboxMediaTests` + 1 trường hợp mới trong `InboxReplyReconciliationTests`. Backend **158/158**, frontend sạch;
soát mắt 1440px: 2 ảnh trong bong bóng khách, PDF trong bong bóng cửa hàng, tin chỉ ảnh, kẹp giấy ở danh sách. Đề bài T3 đóng.

## T4 — Chi phí cửa hàng trừ vào Lãi lỗ (Codex code, AI review — ĐÃ GHÉP, chờ deploy)

Sau L14 khoản `StoreCharge` (phí thuê shop, điều chỉnh) đã tách khỏi đối chiếu nhưng chưa được trừ trong Lãi lỗ. Codex (theo
thiết kế đã duyệt): theo **cửa hàng** cộng đúng vào từng shop (cửa hàng có phí mà không có đơn trong kỳ vẫn thêm dòng); theo
**kênh** thêm dòng riêng "Chi phí cửa hàng" vì phí không thuộc POD hay Dropship (chỉ có cột phí + lợi nhuận, không biên, xám nghiêng,
tooltip); theo **nhân viên** không trừ, có tooltip ở cột và thẻ. `PnlRowDto/PnlTotalsDto.StoreCharges`; `TableShell` thêm `footer`
cho dòng "Tất cả" cố định; CSV có cột mới; tiền tệ của phí gộp vào cảnh báo nhiều tiền tệ. Test `FinancePnlStoreChargeTests`
(SALE net 85 + phí −2 → shop/kênh 83, nhân viên 85, dòng kênh riêng đúng dạng, `Tất cả` cửa hàng = `Tất cả` kênh) và
`FinancePage.test.tsx` (thẻ = dòng tổng, dòng phí xám nghiêng, 2 tooltip). Backend **159/159**, frontend 14/14, lint/tsc/build.
Đối chiếu production (chỉ đọc): cửa sổ 30 ngày có 1 khoản −4,95; 90 ngày có 3 khoản −14,85 → lợi nhuận ròng giảm đúng bấy nhiêu.
Đề bài T4 đóng.

## T5 — Trang Phân tích dạng tab (Codex code, AI review + soát mắt — ĐÃ GHÉP, chờ deploy)

Codex theo thiết kế đã duyệt: `Features/Analytics` (controller + service + bảng ZIP tĩnh 3 số đầu), quy tắc đơn hợp lệ tách ra
`FinanceOrderRules.IncludedInReports` (không hủy, không hoàn toàn bộ) và resolver COGS dùng chung với Lãi lỗ; phí cửa hàng cộng
vào lợi nhuận theo ngày giao dịch; đơn nhiều dòng phân bổ theo Price×Quantity, tổng 0 thì chia đều; `days` khác 7/30/90 → 30;
`shopId` ngoài quyền → 403. Trang `/analytics` 3 tab (Tổng quan · Sản phẩm nổi bật · Khu vực), dùng lại `TrendCharts`,
`MetricCard`, `TableShell`, `AppSelect`; route, mục menu dưới Tài chính, breadcrumb. Không thư viện mới, không migration.

AI sửa thêm khi review:
| Vấn đề | Sửa | File |
|---|---|---|
| Bảng ZIP thiếu Washington, D.C. (200, 202–205, 569) → đơn về thủ đô hiện "Không xác định" dù ZIP hợp lệ | Thêm D.C. vào bảng tra | `UsZipStateLookup.cs` |
| Ảnh/SKU nhóm sản phẩm lấy theo đơn mới nhất; đơn mới chưa có ảnh (Browse API lấp dần) làm cả nhóm trống | Thiếu thì mượn từ đơn cũ hơn (`Absorb`) | `AnalyticsService.cs` |
| Độ phủ COGS vẫn chỉ loại đơn hủy nên số đơn lệch với Lãi lỗ (đã loại thêm đơn hoàn toàn bộ) | Dùng chung `IncludedInReports` | `FinanceReportService.cs` |
| Chip "Phủ %" hiện cả khi 100%, tooltip khác Lãi lỗ; chữ thẻ "Đã trừ COGS…"; kicker "THEO ITEM EBAY" | Chip chỉ hiện khi thiếu, cùng câu tooltip và chữ thẻ với Lãi lỗ; kicker tiếng Việt | `AnalyticsPage.tsx` |
| Thẻ Doanh thu không nói rõ gồm thuế | "Tổng tiền đơn hợp lệ, gồm thuế sàn thu hộ" — Doanh thu Phân tích = `EbayOrder.Total` (theo đề bài), Doanh thu Lãi lỗ = tiền người bán nhận không gồm thuế → hai số lệch đúng bằng thuế, không phải lỗi | `AnalyticsPage.tsx` |

Lưu ý hành vi (theo thiết kế đã duyệt): từ T5, **Lãi lỗ và độ phủ COGS loại thêm đơn `FULLY_REFUNDED`** (trước chỉ loại đơn hủy) —
số trên production sẽ giảm nếu kỳ có đơn hoàn toàn bộ. Giữ nguyên (giống Dashboard): kỳ tính từ `now − N ngày` nhưng biểu đồ chỉ
có N ngày lịch, nên đơn rơi vào phần đầu ngày lẻ được tính vào thẻ mà không lên biểu đồ.

Test: `AnalyticsTests` (chuẩn hóa days + loại hủy/hoàn + khớp dòng Tất cả Lãi lỗ + phí cửa hàng đúng ngày; phân bổ theo dòng,
tổng 0 chia đều, ảnh mượn từ đơn cũ; ZIP+4 → MN, ZIP lạ → Không xác định, 20500 → D.C.; 403 ba endpoint) và
`AnalyticsPage.test.tsx` (3 tab, 4 thẻ kể cả Thực nhận, chip Phủ 50%, 2 biểu đồ, bảng tải theo tab). Backend **163/163**,
frontend lint sạch, `tsc -b`, 16/16, build. Soát mắt 1440px trên bản dựng tạm (AppLayout thật + API giả lập, đã xóa): ba tab
không tràn ngang, thẻ/biểu đồ/bảng đúng token. Đề bài T5 đóng.

## T6 đợt 1 — Extension 0.9.0: Amazon + cảnh báo tiền tệ + phát hành (Codex code, AI review + chạy trang thật — ĐÃ GHÉP, chưa phát hành cho nhân viên)

Codex theo đề bài: `popupNotice.ts` thuần (`currencyNotice` → null khi USD, chữ + gợi ý theo nguồn Amazon/Etsy/AliExpress/khác), popup hiện
notice vàng `.notice.warn` dưới ảnh xem trước, ẩn khi đọc lại/lỗi, không chặn nhập; 3 fixture Amazon (layout 2025 VND + ảnh rác + inline twister,
co.uk giá gạch thua giá corePrice, layout cũ `#priceblock_ourprice`); test backend `Import_amazon_extractor_090_preserves_vnd_price_and_variant_array`
(server giữ nguyên VND, giá, mảng biến thể, kênh); `manifest.json`/`package.json` 0.9.0, README mục giá theo vùng viết lại. Không cần sửa extractor.

AI sửa thêm sau khi chạy bundle 0.9.0 trên 2 trang Amazon thật (STANLEY tumbler B0DR9Q1Q6L có 2 chiều biến thể; sách 0735211299 không biến thể):
| Vấn đề | Sửa | File |
|---|---|---|
| Thumbnail video kiểu mới `…_PKdp-play-icon-overlay__.jpg` lọt vào ảnh sản phẩm (bộ lọc chỉ bắt `PKplay-button`) — thấy trên trang sách | Bộ lọc `PK[a-z-]*play\|play-icon-overlay\|.SS\d+_PK`, thêm vào fixture | `extract.ts`, `extract.test.ts` |
| Detail bullets Amazon đẩy "Customer Reviews" (4.8 sao…) và "Best Sellers Rank" vào thuộc tính | Thêm vào `NON_SPECIFIC_NAME`, fixture kiểm | `extract.ts`, `extract.test.ts` |

Kết quả trang thật (bundle sau sửa): STANLEY → VND 1.172.610, 7 ảnh sạch, 23 thuộc tính, biến thể Color 57 + Size 8, mô tả 5 bullet; sách →
VND 483.897, 8 ảnh, 10 thuộc tính (không còn Customer Reviews), `variants` undefined. Còn lại chưa sửa (ngoài mục tiêu Dropship): trang sách lẫn
2 ảnh widget Kindle/Audible từ `#imageBlock`.
Popup soát bằng trang tạm giả lập `chrome.*` (đã xóa): VND hiện notice vàng đúng chữ và gợi ý Amazon, USD không notice, lỗi đọc trang hiện đỏ.
Kiểm tra: extension **15/15**, `tsc`, build (dist 0.9.0) · backend **164/164** · frontend lint/tsc/16/16/build không đổi.
Chưa làm: Load unpacked trong Chrome thật (Minsu kiểm khi phát hành), chưa chạy `scripts/package-extension-release.sh`. Đợt 1 đóng; kế tiếp T6b eBay.

## T6b — Extension: eBay (Codex code, AI review + chạy listing thật — ĐÃ GHÉP)

Codex theo đề bài: 3 fixture eBay; fixture lộ 2 lỗi và Codex sửa tối thiểu trong nhánh eBay: nhận ảnh `/thumbs/images/g/`, khoảng giá "X to Y"
lấy số thấp nhất. 18/18, tsc, build.

AI (Fable) chạy bundle trên 2 listing thật: `236987313908` (đơn giản, đúng như bảng handoff: GBP 1.45, 12 ảnh, Brand/MPN) và
`158206788369` (adidas Purechill, có biến thể + Item specifics). Listing thứ hai lộ **2 lỗi thật mà fixture của đề bài không bắt được** vì
đề bài mô tả markup cũ:
| Vấn đề | Sửa | File |
|---|---|---|
| **Biến thể mất hẳn**: eBay 2025 dùng `.x-sku` với listbox `[role=option][data-sku-value-name]`; `select` native bên trong không có name/label, option rỗng → bộ thu select chung trả `undefined` | Thêm `ebayVariants()` đọc `.btn__label` + `data-sku-value-name`, ưu tiên trước bộ thu chung | `extract.ts` |
| **Item specifics không vào, thay bằng giá rác**: khối Item specifics giờ là `dl.ux-layout-section-evo__item` với `dt/dd`, không còn `.ux-labels-values` bọc; eBay lại bỏ hẳn `<dl>` nên 0 dòng → fallback toàn trang kéo "List price / Item price / Estimated total" | Đọc `dt.ux-labels-values__labels` + `dd` trong khối features (giá trị lấy span chữ đầu để bỏ "Read more about the condition"); thêm `list price\|item price\|estimated total\|you save` vào tên bị loại | `extract.ts` |
Fixture thứ 4 dựng đúng theo DOM listing adidas. Kết quả sau sửa trên listing thật: USD 28, 12 ảnh, biến thể US Shoe Size 10 · Color 2 · Size 10
(eBay có cả hai chiều size, giữ nguyên), 6 thuộc tính (Brand, Closure, Condition, Country of Origin, Department, Upper Material), không còn dòng giá.
Kiểm tra: extension **19/19**, `tsc`, build. Bài học cho T6c trở đi: **fixture phải dựng từ DOM thật vừa soi**, không viết theo trí nhớ markup cũ.

## T6c–T6h — Extension: Walmart · AliExpress · Etsy · Zoro · Staples · Shopify (AI tự làm, Fable, 2026-09-05 — ĐÃ GHÉP)

Cách làm mỗi nguồn: mở trang thật trong trình duyệt của app → chạy bundle 0.9.0 → soi DOM/JSON-LD → sửa → fixture dựng đúng DOM vừa soi → commit riêng.
Kết quả 25/25 test, `tsc`, build (dist 0.9.0). Lỗi thật tìm thấy và đã sửa:
| Nguồn (trang) | Lỗi thật | Sửa | Commit |
|---|---|---|---|
| Walmart (`/ip/18256507800`) | Mô tả lấy `og:description` = "Buy X at Walmart." thay vì mô tả thật trong `idml` | Walmart/Amazon ưu tiên mô tả từ dữ liệu trang; fixture `__NEXT_DATA__` | T6c |
| AliExpress (`item/1005013091034052`) | Không còn lỗi (dl footer "Help" đã bị bỏ, 12 ảnh, 7 thuộc tính, biến thể Capacity/Color, VND) | Chỉ thêm fixture theo class thật `sku-item--*`, `specification--prop--*` | T6d |
| Etsy (`listing/4388993275`) | Giá trị biến thể dính giá: "White (454,270₫ - 711,846₫)", "M (605,785₫)" | Bỏ phần giá trong ngoặc ở `etsyVariants`; fixture `priceSpecification` VND + `ImageObject.contentURL` | T6e |
| Zoro (`/i/G8579697/`) | **Bảng thông số bị bỏ sót hoàn toàn**: dt/dd bọc trong `<div class="attribute-group">` nên `dl > dt` không khớp (MFR #, Zoro #, Chuck Size…) | Quét `dl dt` mọi độ sâu (vẫn bỏ dl trong footer/nav) | T6f |
| Staples (`product_2730291`) | 12 ảnh gallery đúng; phòng logo/banner trong khối `product-image`; "Next Day Delivery: Yes" là dịch vụ, không phải thuộc tính | Lọc `logo\|banner\|/dfw/`; thêm tên bị loại | T6g |
| Shopify (Allbirds `mens-tree-runner-nz`) | **Biến thể = 83 object chỉ có `url`** (ProductGroup.hasVariant) đẩy nguyên lên server; ảnh: CDN trên domain shop (`/cdn/shop/files/`) không được nhận, còn fallback kéo ảnh sản phẩm khác từ ô "You may also like" và poster video | Gom `hasVariant` thành nhóm Size/Color (đọc `size/color` và query `?size=`); nhận `/cdn/shop/files\|products/`; mọi bộ thu ảnh bỏ ảnh nằm trong `<a>` trỏ sang trang sản phẩm khác và poster `…thumbnail.0000000000.jpg` | T6h |

Chưa kiểm: mỗi nguồn mới chạy **một** trang thật (checklist gốc yêu cầu 2). Popup/Load unpacked trong Chrome thật và đóng gói gửi nhân viên vẫn chờ Minsu.
T6 đóng toàn bộ (T6 đợt 1 → T6h).

## L17 — Duyệt và đăng listing hàng loạt, mẫu listing cho Dropship, payload eBay đủ định danh (AI, Fable, 2026-09-05 — ĐÃ LÀM, chờ deploy)

Minsu muốn: listing được duyệt trước, chọn một hoặc tất cả, chọn cửa hàng rồi đăng; cần mẫu cho từng dạng listing; hỏi Dropship làm sao;
kiểm kỹ eBay API cần gì. Tài liệu `developer.ebay.com` chặn máy này (403 cả WebFetch, curl, trình duyệt trong app) nên bảng yêu cầu ở
`docs/EBAY-LISTING-CHECKLIST.md` viết từ hiểu biết Inventory API, **chưa đối chiếu nguyên văn** — ghi rõ trong file.

| Việc | Làm gì | File |
|---|---|---|
| Kiểm tra nhiều listing một lượt | `POST /api/listings/check` trả từng lỗi theo listing thay vì ném ở lỗi đầu; `ValidateForPublishAsync` tách thành `CollectPublishErrorsAsync` | `ListingService.cs`, `ListingsController.cs`, `ListingDtos.cs` |
| Đăng hàng loạt | `POST /api/listings/bulk-publish` (≤ 200): sẵn sàng → hàng đợi, thiếu → lỗi riêng, Đã đăng/Đang đăng → bỏ qua; audit `listing.bulk_publish`; vẫn phải người bấm xác nhận | như trên |
| Kiểm trước khi đăng chặt hơn theo Inventory API | SKU ≤ 50, mô tả bắt buộc, số lượng ≥ 1, ≤ 24 ảnh https; thiếu danh mục/cửa hàng thì không hỏi eBay tiếp (tránh lỗi nối tiếp) | `ListingService.cs` |
| Payload inventory item | gửi thêm `product.brand/mpn/upc/ean` từ thuộc tính crawl (mã số chỉ khi đúng 12–14 chữ số) | `EbaySellModels.cs`, `EbaySellClient.cs`, `ListingService.ToInventory` |
| Mẫu listing cho Dropship | Bỏ chặn "chỉ POD" ở `ListingTemplateService.Apply` và `ProductService.ApplyTemplateAsync` (Dropship loại None, không kiểm 2D/3D); route `dropship/templates`, menu "Mẫu listing" cả hai kho, trang mẫu đổi chữ theo kênh, Kho sản phẩm có "Áp dụng mẫu" cho Dropship | `ListingTemplateService.cs`, `ProductService.cs`, `App.tsx`, `AppLayout.tsx`, `TemplatesPage.tsx`, `ProductsPage.tsx` |
| Màn Listing | ô tick từng dòng (chỉ Nháp/Lỗi), tick tất cả dòng đang lọc (lọc cửa hàng = chọn store), thanh "Kiểm tra N / Đăng N / Bỏ chọn", cột Kiểm tra (Sẵn sàng / Thiếu: …), hộp xác nhận nêu số listing + cửa hàng + cảnh báo Production | `ListingsPage.tsx`, `index.css`, `types.ts` |

Test: `ListingBulkPublishTests` (4: check báo đúng thiếu gì, bulk-publish chia Queued/Error/Skipped rồi job đăng được, chọn rỗng → 400,
mẫu Dropship áp category + aspects và nháp lấy category từ mẫu); `ListingsPage.test.tsx` (2: chỉ tick được Nháp/Lỗi + Kiểm tra hiện
Thiếu, Đăng chỉ chạy sau xác nhận). Backend **168/168**, frontend lint/tsc, **18/18**, build. Soát mắt 1440px bản dựng tạm (đã xóa):
thanh chọn, cột Kiểm tra, hộp xác nhận, trang Mẫu listing Dropship.

Chưa làm, ghi ở cuối `docs/EBAY-LISTING-CHECKLIST.md`: ô chọn condition + cân nặng/kích thước (calculated shipping), kiểm danh mục lá +
gợi ý danh mục, đăng hàng nhiều biến thể, quy đổi giá VND → USD. **Lưu ý chính sách eBay**: cấm mua từ Amazon/Walmart gửi thẳng cho
khách; vị trí hàng phải đúng nơi xuất đi.

## L18 — Hộp thư trống sau deploy: mỗi lượt đồng bộ ném 23505 trên chỉ mục (cửa hàng, người mua, item) (AI, Fable, 2026-09-05 — ĐÃ SỬA, đã deploy)

**Phát hiện lúc kiểm log sau deploy** (gói `20260905T020844Z`, commit `377fa9b`): từ 02:21 cứ 5 phút một dòng
`inbox sync failed for account 96518dd5…` (Beach Auto Shop) với `23505: duplicate key value violates unique constraint
"IX_Conversations_EbayAccountId_BuyerUsername_ItemId"`. Vì `SaveChanges` ném ở cuối lượt nên **cả lượt không ghi được gì**; bảng
`Conversations` của cửa hàng lúc kiểm = **0 dòng** (hôm trước có 132+ thư). Ai xóa hộp thư trước đó chưa rõ (script
`reset-inbox-after-mapping-fix.sql` xóa `Conversations`; `kick-full-sync.sql` chỉ xóa checkpoint) — cần Minsu xác nhận có chạy script reset không.

**Nguyên nhân.** Sau S2, hội thoại được nhận diện theo `conversationId` của eBay (đúng), nhưng DB vẫn giữ ràng buộc **duy nhất** theo
(cửa hàng, người mua, item) từ thời chưa có conversationId. eBay hoàn toàn có thể trả hai thread cùng người mua + item (thư hệ thống
"Item sold"/"Buyer paid" cùng item, hoặc khách mở thread mới) → thread thứ hai chèn vào là trùng chỉ mục. Khi kéo lại từ đầu, hai thread
nằm cùng một lượt nên lượt nào cũng hỏng.

**Sửa.** Migration `RelaxConversationBuyerItemIndex`: chỉ mục (cửa hàng, người mua, item) thành chỉ mục thường; duy nhất chỉ còn
(cửa hàng, `ExternalConversationId`) như đã có. `InboxService.IngestAsync`: tin có `conversationId` mà cùng người mua + item còn hội
thoại cũ **chưa có** conversationId thì nhận lại hội thoại đó thay vì tạo trùng. Test `InboxDuplicateThreadTests` (2 thread cùng
người mua + item trong một lượt → 2 hội thoại; hội thoại cũ không có conversationId được nhận lại). Backend **170/170**.
Deploy lại bằng `deploy.sh --sync` để job kéo lại toàn bộ hộp thư 90 ngày.

## L19 — Gợi ý danh mục eBay và chặn danh mục cha trước khi đăng (AI, Fable, 2026-09-05 — ĐÃ LÀM)

Vì sao: eBay chỉ nhận **danh mục lá** khi publish (lỗi 25709), còn app để nhân viên gõ tay ID và không kiểm — đây là chỗ dễ hỏng nhất
ở lần đăng thật đầu tiên. Làm: eBay client thêm hai lệnh Taxonomy `get_category_suggestions` (gợi ý danh mục lá từ từ khóa, kèm
đường dẫn đầy đủ) và `get_category_subtree` (tra danh mục, biết là lá hay cha); endpoint
`GET /api/ebay-accounts/{id}/category-suggestions?q=` (≥ 3 ký tự, dùng token cửa hàng); kiểm trước khi đăng báo ngay "không có trên
eBay" hoặc "là danh mục cha" và không hỏi aspects tiếp; thành phần `CategorySuggest` (ô từ khóa + nút Gợi ý + danh sách bấm chọn) đặt ở
form tạo nháp (từ khóa mặc định = tiêu đề sản phẩm), form mẫu listing (cửa hàng đang hoạt động đầu tiên) và panel "Chọn shop & tạo listing".
Test: `ListingBulkPublishTests` +2 (danh mục cha/không tồn tại bị chặn; gợi ý cần ≥ 3 ký tự), `CategorySuggest.test.tsx` 2. Backend
**172/172**, frontend **20/20**, lint/tsc/build. Chưa soát mắt riêng (thành phần nhỏ, có test hành vi); Minsu xem khi thử trên production.

## L20 — Ghép mockup Genspark cho trang Đơn hàng (AI, Fable, 2026-09-05 — ĐÃ LÀM)

Minsu giao `design_handoff_ebay_orders_management.zip` (Genspark, React + Babel prototype, lưu ở `releases/genspark-ref/orders/`, ngoài git).
Chỉ lấy **phần nhìn**, giữ nguyên dữ liệu, cột tùy chọn, quyền, thao tác và bộ lọc:
| Mockup | Ghép vào `OrdersPage.tsx` / `index.css` (lớp `od-*`, token của app) |
|---|---|
| Tiêu đề gọn kèm số liệu nội tuyến + chấm đồng bộ | `N đơn · $tổng · ● Tải lúc HH:mm` (giờ tải từ react-query, không `Date.now()` trong render); bỏ phụ đề, hướng dẫn vẫn ở nút (i) |
| Dải tab thông minh có số đếm theo tông màu | Thay 5 thẻ KPI + hàng tab cũ: Quá hạn (đỏ, biểu tượng), Đến hạn hôm nay (hổ phách, đồng hồ), Chưa kéo, Đang xử lý (xanh), Đã gửi (xanh lá), Đã xong, Tất cả (bên phải) |
| Hàng lọc: tìm + chip + "N kết quả · $" bên phải | Giữ FilterChip của app; số kết quả chuyển lên hàng lọc, bỏ dòng kết quả riêng |
| Hàng 56px, vạch 3px cảnh báo bên trái, không tô nền | Vạch đỏ quá hạn (nền hồng rất nhạt), hổ phách đến hạn, xanh lá tiền đã về, xanh dương đơn mới; bỏ tô nền vàng/viền cũ |
| Ô ngày hai dòng `DD-MM` + "n giờ trước" | Bỏ dòng giờ, giữ tooltip ngày giờ đủ |
| Mã đơn mono màu chủ đạo + biểu tượng ghi chú người mua | Ghi chú người mua chuyển từ hàng phụ (chiếm cả dòng) thành biểu tượng vàng có tooltip; vẫn xem đủ ở Xem nhanh |
| Dải tiến trình 4 bước + pill trạng thái | Chưa kéo → Đang xử lý → Đã gửi → Hoàn tất; hủy/hoàn = gạch đỏ; giữ nút Đã kéo đơn / Đã gửi |
| Chip hạn gửi có biểu tượng | Quá hạn + cảnh báo, đến hạn + đồng hồ, còn lại xanh lá |
| Tracking có biểu tượng xe | Vẫn là link mở trang hãng |
| Avatar chữ cái đầu + tên người phụ trách | Màu theo tên (6 màu token), "Chưa giao" với avatar rỗng |
| Thanh hàng loạt nổi màu tối ở đáy | Giữ đúng 3 thao tác đang có (Giao việc, Chuyển trạng thái, Xuất CSV) + Bỏ chọn |
| Trạng thái rỗng có biểu tượng | "Không có đơn nào khớp bộ lọc" |
**Không thêm** các cột mockup vẽ mà dữ liệu chưa có: Loại SP, Seller/Tài khoản, Nguồn dropship, FFM, Ghi chú nội bộ dạng cột, In nhãn, Đổi nguồn — cần đề bài riêng nếu Minsu muốn.
Kiểm tra: lint, tsc, **20/20**, build; soát mắt 1440px bản dựng tạm (đã xóa): tab, hàng, chip, thanh hàng loạt đúng như ảnh mockup. Trang Đơn hàng
không có test riêng từ trước; hành vi (lọc, tick, giao việc) không đổi.

## P0 — Nền giao diện Shopify: token Polaris, bộ component `ui/`, AppShell, tách CSS theo trang (AI, Fable 5.1, 2026-09-05 — ĐÃ LÀM, chờ Minsu duyệt ảnh)

Theo `HANDOFF-UI-SHOPIFY-20260905.md` mục 2–5b. Không đổi API/DTO/luồng; trang chưa chuyển (P1–P7) chạy trên nền mới nhờ alias token và lớp cũ được vẽ lại theo kiểu Polaris.
| Việc | Cách làm | File |
|---|---|---|
| Token | `tokens.css` viết lại theo `@shopify/polaris-tokens` theme sáng (nền #f1f1f1, thẻ trắng viền #e3e3e3, chữ #303030/#616161/#b5b5b5, link #005bd3, nút chính #303030, 3 màu trạng thái + thông tin, Inter, cỡ 11–24, đậm 450/550/650). Tên biến cũ giữ dạng alias (`--accent`→`--link`, `--surface-subtle`→`--surface-2`, `--rose`→màu chữ critical…). Giao diện tối chỉ giữ bộ tối thiểu để nút bật ở header không hỏng. | `frontend/src/tokens.css` |
| Bộ nền | 13 component + `ui.css`: `Page/PageHeader`, `Card/CardHeader/CardSection`, `KpiStrip`, `DataTable` (= TableShell cũ, giữ props), `Badge`, `Button/LinkButton/AnchorButton`, `Filters`, `Tabs`, `EmptyState`, `ErrorBanner`, `Skeleton*`, `Banner`, `BulkBar`, `AppShell`; `Drawer/ConfirmDialog/FilterChip` giữ component, đổi kiểu (drawer 480px viền trái, dialog 480px bo 12). Mỗi component một file, 11 file test (26 test). Barrel `ui/index.ts`. | `frontend/src/ui/*` |
| Khung app | `AppLayout` chỉ còn nội dung sidebar/header, khung `.app/.nav/.topbar` do `AppShell`; sidebar 240px nền #ebebeb chữ 13px, mục chọn nền trắng bo 8px; header 56px trắng viền dưới; dải Sandbox vàng nhạt / Production đỏ nhạt. | `components/AppLayout.tsx`, `components/AppLayout.css`, `ui/AppShell.tsx` |
| index.css | Chỉ còn: reset, chữ, form/input/select (32px, viền #ccc, focus ring 2px link), nút cũ `.btn` (phụ trắng viền; `.accent`/`.primary` = nút chính tối), Ant Select theo token, bảng gốc `.tbl/.tbl2` (header xám 12px/550, hàng 44/52, không kẻ dọc), và khối **"Legacy dùng chung"** (`.page`, `.panel`, `.pill`, `.tab`, `.filter-bar`, `.stat`…) vẽ lại theo Polaris — xóa dần P1–P8. 1.510 → 353 dòng. | `frontend/src/index.css` |
| Tách CSS theo trang (mục 5b) | Script tách theo dòng gốc rồi soát tay: 23 file `pages/<Trang>.css` + 10 file `components/<Tên>.css`, mỗi file được `import './X.css'` ngay trong file `.tsx` của nó. Đổi tên `.od-head` của trang Đơn hàng thành `.orders-head` vì trùng với `.od-head` của Chi tiết đơn (hai file CSS riêng thì thứ tự nạp không chắc). | `frontend/src/pages/*.css`, `frontend/src/components/*.css` |
| Font | Bỏ Plus Jakarta Sans (import + dependency); Ant theme (chỉ AppSelect) đổi sang Inter 13px, control 32px, màu chính #005bd3. | `main.tsx`, `package.json`, `designSystemTheme.ts` |
| Thứ tự nạp CSS | `index.css` phải import **trước** mọi component trong `main.tsx`: CSS riêng của AppLayout/trang cùng specificity với rule nền, nạp sau mới đè được (phát hiện khi header 1180px bị chèn). | `main.tsx` |
| Vá nhỏ cho ảnh duyệt | Đơn hàng: ô Xử lý là `td` display:grid nên `height` cố định làm chữ tràn sang dòng dưới → cho tự giãn; mã đơn không xuống dòng. Sản phẩm: bỏ gradient đỏ ở thẻ "Cần xử lý lỗi" (vi phạm mục 2.2), số đỏ thay thế. | `pages/OrdersPage.css`, `pages/ProductsPage.css` |

Kiểm tra: lint 0 cảnh báo · `tsc -b` đạt · **42/42** test (20 file; 16 cũ + 26 mới) · build đạt.
Ảnh duyệt (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, đã xóa; dữ liệu giả 8 đơn / 7 sản phẩm / 2 cửa hàng, môi trường Production):
`releases/p0-shots/p0-orders-1440.png`, `p0-orders-1180.png`, `p0-products-1440.png`, `p0-products-1180.png` (ngoài git, đã gửi Minsu).
Thấy trên ảnh: sidebar xám nhạt mục chọn trắng; header trắng; nền trang #f1f1f1; thẻ trắng viền 1px không bóng; nút chính tối; badge xám/xanh/cam/đỏ; bảng header xám, hàng 52px có ảnh, cột menu dính phải; chân bảng gọn.
**Chưa đẹp (đúng kế hoạch, P1/P4 làm):** dải tab thông minh của Đơn hàng vẫn tô nền theo tông (P1 thay bằng `Tabs` trong thẻ); thẻ số liệu Sản phẩm vẫn 5 thẻ rời (P4 thay `KpiStrip`); bảng Sản phẩm ở 1180 tiêu đề xuống 3–4 dòng vì 9 cột (P4 chốt cột); ảnh sản phẩm trong ảnh chụp là ô xám vì ảnh mẫu tải chậm trong Chrome headless.
**Minsu cần chốt:** nút chính màu tối (#303030) như hiện tại hay xanh (#005bd3) — đổi một dòng `--fill-brand` trong `tokens.css`.

## P2 — Tin nhắn ba cột theo nền Shopify (AI, Fable 5.1, 2026-09-06 — Minsu ĐÃ DUYỆT, đã ghép main, chờ deploy cùng P1)

Theo `HANDOFF-UI-SHOPIFY-20260905.md` mục 2–6, nhánh `ui/p2-inbox` (worktree `../Ebay-Manager-Grok-p2`). Chỉ sửa `pages/InboxPage.tsx` + `pages/InboxPage.css`;
không đụng `ui/*`, `tokens.css`, `index.css`, `AppLayout.tsx`, `types.ts`. API, luồng, số liệu, deep-link `?conversation=` / `?box=` / `?q=` / `?store=` giữ nguyên.
| Chỗ | Trước | Sau |
|---|---|---|
| Khung trang | `.page.chat-page` + `.page-head` cũ, 3 thẻ số mini bên phải | `Page width="full"` + `PageHeader`: breadcrumb → "Tin nhắn" (i) + số liệu nội tuyến "N chờ phản hồi · N chưa đọc · N của tôi"; nút phụ **Đọc tất cả (n)** + **Đồng bộ** góc phải. Trang cao đúng màn hình, từng cột tự cuộn |
| Nút chính | "Gửi" xanh + "Đồng bộ" đều nổi | Chỉ **một** nút chính (tối #303030) là **Gửi** trong ô soạn; Đồng bộ/Đọc tất cả là nút trắng viền (quy tắc 2.4) |
| Ba cột | `.mail-layout` với sidebar xám, badge đỏ, bóng | Một `Card flush` chia 200 · 360 · còn lại; cột hộp thư trắng, mục chọn nền #f1f1f1 bo 8; badge `Badge` xám/xanh/cam — **Chờ phản hồi đỏ khi có hội thoại quá SLA** |
| Danh sách | ảnh 56 + avatar màu theo tên, chọn = tint xanh + vạch trái | ảnh 48 + avatar xám chữ cái đầu, chấm xanh chưa đọc, dòng 1 tên + avatar người phụ trách + giờ (`<time>` có tooltip đầy đủ), dòng 2 sản phẩm, dòng 3 tin cuối + badge SLA; chọn = nền #f1f1f1; chữ dài cắt ellipsis (lưới ép `minmax(0,1fr)`) |
| Ô tìm + lọc cửa hàng | `.search` cũ | ô `input[type=search]` gốc có biểu tượng + `FilterChip` cửa hàng (không dùng `Filters` vì ô tìm của nó không co dưới 200px — mục 8 handoff) |
| Khung chat | đầu thread pill/btn cũ, thẻ sản phẩm nổi | đầu thread: avatar 32 + tên 14/650 + cửa hàng · người phụ trách; SLA `Badge` có chấm, Giao cho tôi, 2 `AppSelect` 32px; dải sản phẩm nền #f7f7f7 có mã đơn link; ngày kẻ giữa 12px; bong bóng khách #eaf4ff trái, mình #f1f1f1 phải, ghi chú nội bộ vàng nhạt giữa; thư eBay = thẻ trắng viền, "Xem đầy đủ" nút plain |
| Ô soạn | `.composer` cũ, chip mẫu `.view-chip`/`.tpl` | hộp viền #ccc, focus ring link; chế độ ghi chú nền vàng nhạt; hàng nút: ô tick Ghi chú nội bộ · AI soạn nháp (phụ) · **Gửi** (chính); mẫu trả lời = chip có nút × riêng (`.inbox-macro`), "Lưu thành mẫu" nút plain |
| 5 trạng thái | thiếu lỗi/rỗng ở vài chỗ | danh sách: skeleton / `ErrorBanner` có Thử lại (kèm lý do máy chủ) / `EmptyState` "Chưa đồng bộ" có nút Đồng bộ ngay / "Hộp này chưa có hội thoại" gợi ý bỏ lọc / có dữ liệu; thread: skeleton bong bóng / lỗi có Thử lại / "Chưa có tin nào" / rỗng chưa chọn; đơn người mua: đang tìm / không tra được / không có |
| Giờ | `Date.now()` trong render | mốc = `dataUpdatedAt` của react-query (danh sách và thread riêng); thư ngắn "12 ph / 4 g / 3 ng / 24/08" giữ nguyên |
| Màn hẹp | 1180: ẩn thread khi chưa chọn | ≤1280: cột 176 · 300 · còn lại (1180 vẫn đủ 3 cột, hàng điều khiển đầu thread xuống 2 dòng); ≤1024: 2 cột, chọn thread thì thread chiếm hết + nút quay lại; ≤767: hộp thư thành dải chip cuộn ngang (P8 kiểm 375) |
Soát `od-craft`: đủ 5 trạng thái mọi vùng; không gradient/bóng/màu tự chế; thay emoji 📎 bằng SVG kẹp giấy tại chỗ (bộ Icon chưa có). `web-design-guidelines`: nút chỉ biểu tượng có `aria-label`,
ô tìm/soạn có nhãn + `name`, ảnh có `width/height`, giờ dùng `<time dateTime>`, focus ring ở mọi nút tự vẽ, placeholder kết thúc "…". Chưa làm (không thuộc P2): cảnh báo rời trang khi còn nháp chưa gửi; mẫu trả lời không có trạng thái lỗi riêng (tải hỏng thì ẩn hàng chip).
Kiểm tra: lint 0 · `tsc -b` đạt · **42/42** test · build đạt. Ảnh (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, đã xóa; 8 hội thoại giả gồm 2 thư eBay, 1 quá SLA, 1 sắp trễ, 1 có ảnh đính kèm):
`releases/p2-shots/p2-inbox-1440.png`, `p2-inbox-1180.png` (Minsu duyệt), thêm `p2-inbox-1440-empty.png` (chưa chọn), `p2-inbox-1440-ebay.png` (thư eBay chỉ đọc), `p2-inbox-900-thread.png` (màn hẹp có nút quay lại) — ngoài git, đã gửi Minsu.
Minsu duyệt ảnh sáng 2026-09-06 ("ok rồi chốt triển khai, cái nào hợp lý thì update") → làm thêm hai việc ghi "chưa làm": trình duyệt hỏi trước khi đóng/tải lại tab khi còn nháp
chưa gửi (`beforeunload`); mẫu trả lời có trạng thái lỗi + Thử lại. Ghép `origin/main` (đã có P0.1 + P3) vào nhánh, xung đột chỉ ở LOI và mục 8 handoff — giữ cả hai đoạn; rồi
`git merge --no-ff ui/p2-inbox` vào `main`. **Chưa deploy** — deploy một lần sau khi P1 ghép.
## P5 — Listing, Chi tiết listing, Mẫu listing theo nền Shopify (AI, Sonnet 5, 2026-09-06 — ĐÃ LÀM, chờ Minsu duyệt ảnh)

Theo `HANDOFF-UI-SHOPIFY-20260905.md` mục 2–6, nhánh `ui/p5-listings` (worktree `../Ebay-Manager-Grok-p5`, cắt từ `main` có P0.1). Chỉ đổi cách hiển thị: query key, quyền, luồng kiểm tra/đăng hàng loạt, luồng gợi ý danh mục giữ nguyên; không đụng `ui/*`, `tokens.css`, `index.css`, `AppLayout.tsx`, `types.ts`.
| Trang | Cách làm | File |
|---|---|---|
| Listing | `Page/PageHeader` (breadcrumb Tổng quan → {POD/Dropship} → Listing, (i) hướng dẫn, nút chính duy nhất "Tạo bản nháp", phụ "Thử lại N listing lỗi" + "Chọn sản phẩm" ở phải); `KpiStrip` 5 ô (Tổng số/Đã đăng/Bản nháp/Bị lỗi/Đã kết thúc, ô Bị lỗi đỏ khi >0); `Tabs` trạng thái trong `Card flush` + `Filters` (ô tìm + `FilterChip` Cửa hàng); form "Tạo bản nháp listing" giữ nguyên các ô + `CategorySuggest` (L19) nhưng bỏ `.stack-form/.form-grid` cũ, dùng `CardSection` + lớp riêng `.listings-form-grid`; bảng `DataTable rowHeight="lg"` (ảnh 40px, `Badge` trạng thái qua `badgeToneFromLegacy`, `Money` cho giá, `Badge` cho kết quả Kiểm tra); thanh hàng loạt nổi `BulkBar` (Kiểm tra, Đăng N lên eBay) đặt ngoài `Card` (L17 giữ nguyên: tick dòng/tất cả, Kiểm tra trước, `ConfirmDialog` khi Đăng). Thêm `ErrorBanner` có Thử lại khi tải listing lỗi (trước đây chỉ có chữ). | `pages/ListingsPage.tsx`, `.css` |
| Chi tiết listing | `PageHeader` (breadcrumb có link về Listing, `Badge` trạng thái ở `meta`); bố cục hai cột `.ld-layout` (tiền tố `ld-`, thay `.snapshot-layout` cũ): cột trái ảnh + `Button` theo trạng thái (Đăng/Thử đăng lại/Kết thúc, xác nhận nội tuyến giữ nguyên, không đổi luồng); cột phải `dl.ld-kv` (thay `.detail-list` cũ) liệt kê đủ trường; form "Cập nhật giá/số lượng" trong `Card`; "Nhật ký hoạt động" thành `ol.ld-timeline` (thay `.card-list` cũ) + `EmptyState` compact khi chưa có log. | `pages/ListingDetailPage.tsx`, `.css` |
| Mẫu listing (POD + Dropship) | `PageHeader` (breadcrumb có nhãn kênh, nút chính "Tạo mẫu mới"/"Đóng biểu mẫu"); form tạo/sửa trong `Card` (bỏ `.stack-form/.form-grid`, dùng `.templates-form-grid`), banner "Đang sửa mẫu…" qua `Banner` có nút Hủy; danh sách mẫu `Card flush` + `CardHeader` (đếm số mẫu) + `DataTable`; Loại POD và Trạng thái đổi từ `.pill` màu tím riêng của trang sang `Badge` (mặc định xám / `success` khi hoạt động) — bỏ hẳn tint tím `.template-panel`/`.pod-type` (rule 2.2: một thang xám, không tint tùy hứng). Thêm `ErrorBanner` có Thử lại và CTA "Tạo mẫu mới" trong `EmptyState` (chưa có ở bản cũ, od-craft yêu cầu ô rỗng có hành động). | `pages/TemplatesPage.tsx`, `.css` |
Kiểm tra: lint 0 cảnh báo · `tsc -b` đạt · **44/44** test (20 file, không đổi test cũ) · build đạt. Soát `od-craft`: mỗi vùng dữ liệu có đủ đang tải/rỗng/lỗi/có dữ liệu/biên (SKU không ảnh, tiêu đề rất dài, số lượng 0, giá lớn); bỏ tint tím riêng trang Mẫu listing. Soát `web-design-guidelines`: nút chỉ có chữ (không icon-only thiếu nhãn), ô tìm/checkbox có `aria-label`, `Banner critical` có role alert, focus ring dùng chung `:focus-visible` của nền, không `outline:none`.
Ảnh duyệt (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, đã xóa; dữ liệu giả 2 cửa hàng Sandbox, 6 listing đủ 5 trạng thái, 5 mẫu Dropship+POD):
`releases/p5-shots/listings-{1440,1180}.png`, `listing-detail-{1440,1180}.png`, `templates-dropship-{1440,1180}.png`, `templates-pod-{1440,1180}.png`, `listings-create-form-1440.png` (9 ảnh, ngoài git, đã gửi Minsu).
Thấy trên ảnh: cùng khung breadcrumb → tiêu đề 20px → nút chính phải; KPI một thẻ chia ô; badge xám/xanh/cam/đỏ; bảng header xám, số mono canh phải; form tạo bản nháp có đủ ô + nút "Gợi ý danh mục" (L19); Mẫu listing POD và Dropship cùng khung, Loại POD giờ là badge xám thay vì tím.
**Chưa merge, chưa deploy.**
## P1 — Đơn hàng + Chi tiết đơn trên bộ nền Shopify (AI, Fable 5.1, 2026-09-06 — ĐÃ LÀM, Minsu ĐÃ DUYỆT, đã ghép `main`)

Theo `HANDOFF-UI-SHOPIFY-20260905.md` mục 2–4 và 6. Chỉ đổi cách hiển thị; dữ liệu, cột tùy chọn, quyền, bộ lọc, thao tác hàng loạt, Xem nhanh, API và luồng giữ nguyên.
| Trang | Đã làm | File |
|---|---|---|
| Đơn hàng | Khung `Page/PageHeader` (breadcrumb → tiêu đề + số liệu nội tuyến "N đơn · $ · Tải lúc HH:mm" → Xuất CSV / Tải lại bên phải). Tab trạng thái đặt **trong thẻ bảng** bằng `Tabs` (Tất cả đứng đầu như Shopify; số đếm badge nhỏ, tông màu chỉ ở badge). Hàng lọc `Filters` (ô tìm + 4 chip + Lưu bộ lọc; số kết quả + Cột dữ liệu bên phải). Bảng `DataTable` hàng 52px có ảnh, ô 8px ngang cho dày; mọi pill → `Badge` xám nhạt, chỉ tô màu khi cần (tiền về, hạn gửi, quá hạn). **Vạch đỏ bên trái chỉ cho đơn quá hạn**; bỏ tô nền hồng/cam/xanh, bỏ dải tiến trình 4 bước và avatar 6 màu (avatar xám). Thanh hàng loạt `BulkBar`; trạng thái tải/rỗng/lỗi/không khớp bộ lọc dùng `SkeletonRows`/`EmptyState`/`ErrorBanner` (có nút Thử lại, nút Xóa bộ lọc). Xem nhanh giữ Drawer, thêm dòng Tiền về, nút chính "Mở chi tiết". Mốc "bây giờ" lấy từ `dataUpdatedAt` của react-query, không `Date.now()` trong render. | `pages/OrdersPage.tsx`, `pages/OrdersPage.css` (139 → 79 dòng, chỉ lớp `orders-*`) |
| Chi tiết đơn | Bố cục Shopify "Order details": tiêu đề `#mã đơn` + badge trạng thái sàn + badge tiền về, phụ đề ngày đặt · cửa hàng · người mua; nút chính **Báo Fulfillment** (tối), nút phụ Nhắn người mua. Ghi chú người mua = `Banner` cảnh báo. Cột trái: thẻ Gửi hàng (tiêu đề hạn gửi + badge SLA, tiến trình 3 bước, danh sách sản phẩm ảnh 56px kèm `giá × SL` và thành tiền, Giao hàng 3 ô); thẻ Thanh toán (Người mua đã trả / Bạn nhận được, dòng tổng đậm, số âm đỏ, banner eBay giữ tiền, Đợt thanh toán); Lịch sử xử lý; Task liên quan. Cột phải 360px: Xử lý nội bộ (select quy trình, người phụ trách, ghi chú; kéo đơn lúc nào), Người mua, Đơn hàng. Đủ tải/rỗng/lỗi cho từng vùng (đơn, lịch sử, task). | `pages/OrderDetailPage.tsx`, `pages/OrderDetailPage.css` (chỉ lớp `od-*`) |
| Dùng chung | `fundsState()` (Tiền về: hoàn/đã về/đang giữ/chờ đợt/đã thanh toán) chuyển vào `lib/orders.ts` để hai trang dùng chung; `timeAgo(iso, now)` nhận mốc thời gian. | `lib/orders.ts`, `lib/format.ts` |
| Test | Thêm `OrdersPage.test.tsx` (tab + số đếm, vạch quá hạn, badge, trạng thái không khớp bộ lọc + Xóa bộ lọc, lỗi API, thanh hàng loạt) và `OrderDetailPage.test.tsx` (tiêu đề/badge/ghi chú/thực nhận/lịch sử/task rỗng, lỗi API). | `pages/*.test.tsx` |

Kiểm tra: lint 0 cảnh báo · `tsc -b` đạt · **48/48** test (22 file; 42 cũ + 6 mới) · build đạt. Soát `od-craft` (5 trạng thái mọi vùng: có; anti-slop: không indigo/gradient/avatar màu) và `web-design-guidelines` (nút biểu tượng có aria-label, ô nhập có label, ảnh có width/height, số tabular-nums, "…" đúng ký tự).
Ảnh duyệt (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, đã xóa; dữ liệu giả 8 đơn / 2 cửa hàng, Production): `releases/p1-shots/p1-orders-1440.png`, `p1-orders-1180.png`, `p1-order-detail-1440.png`, `p1-order-detail-1180.png` (ngoài git, đã gửi Minsu).
**Minsu duyệt ảnh P1 trưa 2026-09-06 ("ok rồi chốt triển khai, cái nào hợp lý thì update") → AI chốt:** (1) bảng **vừa khít 1440 không cuộn** (đo 1150/1150 px): trang Đơn hàng dùng `Page width="full"`; bộ cột mặc định còn Ngày đặt · Đơn hàng · Trạng thái · Tiền về · Xử lý · Hạn gửi · Thực nhận; người mua chuyển vào dòng phụ ô Đơn hàng (SKU · tên · username, kiểu eBay), tổng cộng + phí thành hai dòng nhỏ dưới Thực nhận, mã vận đơn nằm trong ô Xử lý của đơn đã gửi; cột Tổng cộng / Người mua / Vận đơn vẫn bật được ở "Cột dữ liệu" (khi bật thì cuộn ngang, menu dính phải); key lưu cột đổi sang `v8` để reset lựa chọn cũ. Ở 1180 vẫn cuộn (cửa sổ hẹp hơn bảng vận hành). (2) Tab "Tất cả" giữ ở đầu theo Shopify. (3) Bỏ hẳn dải tiến trình 4 bước và avatar 6 màu. Ghép `origin/main` (P0.1 + P3) vào nhánh: 50/50 test. **Đã ghép vào `main`; deploy từ worktree p1 sau khi fast-forward** (worktree main lúc đó có file sửa dở của phiên khác nên không đóng gói từ đó).
## P3 — Tổng quan (POD + Dropship), Phân tích, Tài chính 4 tab theo nền Shopify (AI, Fable 5.1, 2026-09-06 — ĐÃ LÀM, chờ Minsu duyệt ảnh)

Theo `HANDOFF-UI-SHOPIFY-20260905.md` mục 2–6, nhánh `ui/p3-finance` (worktree `../Ebay-Manager-Grok-p3`). Chỉ đổi cách hiển thị: query key, công thức, luồng bấm, quyền giữ nguyên; không đụng `ui/*`, `tokens.css`, `index.css`, `AppLayout.tsx`, `types.ts`.
| Trang | Cách làm | File |
|---|---|---|
| Tổng quan | `Page/PageHeader` (breadcrumb Kho POD/Dropship → Tổng quan, (i) hướng dẫn, phụ đề số chờ xử lý, ô chọn kỳ + nút chính "Kho nguồn"/"Tạo template"); `KpiStrip` 4 ô có link (delta "↑ 8.3% so kỳ trước · Kỳ trước $…" nằm ở dòng phụ, chỉ đổi màu số khi lợi nhuận là ước tính/thiếu COGS); "Luồng công việc hôm nay" thành `Card` 4 bước nối mũi tên, số cần chú ý đổi màu chữ cam/đỏ, không vạch, không tô nền; hai biểu đồ trong `Card` (chú giải ở góc phải header); Đơn gần đây / Quy trình đơn / Hoạt động listing / Nguồn sản phẩm / Nhân viên nổi bật thành `Card` với link phụ ở header ("Xem tất cả", "Mở hàng chờ"…), avatar chữ cái một tông xám, thanh tỷ lệ 4px màu tối (xanh lá = hoàn tất, đỏ = hủy/lỗi), `Badge` trạng thái, `EmptyState` compact. Bỏ `MetricCard`, `.delta`, `.enter`, avatar gradient. | `pages/CatalogHubPage.tsx`, `.css` (lớp `.hub-*`, 66 dòng) |
| Phân tích | `PageHeader` + hai ô chọn (kỳ, cửa hàng) bên phải; `Tabs` nền ngay dưới tiêu đề (3 tab như T5); dải KPI 4 ô, badge "Phủ n%" cạnh nhãn Lợi nhuận ròng; hai biểu đồ trong `Card`; bảng Sản phẩm nổi bật (`DataTable rowHeight="lg"`, ảnh 40px) và Khu vực (mã bang là `Badge`) trong `Card flush` có số đếm; cảnh báo nhiều tiền tệ là `Banner warning`; lỗi là `ErrorBanner` có Thử lại; rỗng là `EmptyState`. | `pages/AnalyticsPage.tsx`, `.css` (13 dòng) |
| Tài chính 4 tab | Một khung `FinanceShell`: breadcrumb Tổng quan → Tài chính, tiêu đề "Tài chính" + (i) theo tab, phụ đề theo tab, bộ lọc (cửa hàng, kỳ, nhóm theo) bên phải, nút chính "Đồng bộ settlement" (Settlement, Số dư); hàng `Tabs` Settlement · Báo cáo lãi/lỗ · Giá vốn · Số dư & Payout **giữ `?days&shopId` khi đổi tab** (trước đây NavLink làm mất bộ lọc). Mỗi bảng là `Card flush` + `CardHeader` (tiêu đề, số đếm, mô tả thay cho kicker in hoa, nút Xuất CSV nhỏ bên phải) + `DataTable`; KPI là dải 4–5 ô; trạng thái payout, loại giao dịch, nhóm chưa gán là `Badge`; banner độ phủ/nhiều tiền tệ/cấm nhân viên là `Banner`; đang tải là `SkeletonRows`/`SkeletonValue` (P&L trước hiện chữ "Đang tính…"); lỗi có Thử lại; rỗng `EmptyState` (Số dư có nút "Kết nối cửa hàng"). Nút Đối chiếu/Bỏ qua/Ghi giá vốn dùng `Button` có `loading`. Dòng "Chi phí cửa hàng" khi nhóm theo kênh giữ lớp `pnl-store-charge-row` (test). | `pages/FinancePage.tsx`, `.css` (lớp `.finance-*`, 12 dòng) |
| Test | `FinancePage.test.tsx`: một dòng chọn thẻ KPI đổi từ `.closest('.c')` sang `.closest('[role="group"]')` vì thẻ cũ `.payout-strip .c` không còn; assert giữ nguyên. `AnalyticsPage.test.tsx` không đổi. | `pages/FinancePage.test.tsx` |

Dải KPI ở Phân tích và Tài chính **chưa dùng `KpiStrip`** mà dựng bằng đúng lớp `.ui-kpi-strip/.ui-kpi` của nền, vì test (và screen reader) cần `role="group" + aria-label` cho từng ô — `KpiStrip` chưa có prop này (ghi ở handoff mục 8 "Cần thêm ở nền"; khi nền bổ sung thì đổi lại ba chỗ `StatStrip`).
Kiểm tra: lint 0 cảnh báo · `tsc -b` đạt · **42/42** test (20 file) · build đạt. Soát `od-craft`: mỗi vùng dữ liệu có đủ đang tải / rỗng / lỗi / có dữ liệu; số âm đỏ, số cần chú ý cam, thành công xanh lá, còn lại xám. Soát `web-design-guidelines`: ô chọn có `aria-label`, "Nhóm theo" có nhãn nhìn thấy, nút chỉ biểu tượng không dùng, `Banner critical` có role alert, skeleton có `aria-busy`.
Ảnh duyệt (bản dựng tạm `qa-pages.html` + `src/qa-pages.tsx`, đã xóa; dữ liệu giả 2 cửa hàng Production, 91 đơn, 5 payout, 2 giao dịch chưa đối chiếu, 3 SKU thiếu giá vốn):
`releases/p3-shots/p3-{hub,analytics,finance,pnl,cogs,payouts}-{1440,1180}.png` (12 ảnh, ngoài git, đã gửi Minsu).
Thấy trên ảnh: cả ba trang cùng khung breadcrumb → tiêu đề 20px → nút phải; KPI một thẻ chia ô; thẻ trắng viền 1px không bóng; bảng header xám, số mono canh phải; badge xám/xanh/cam/đỏ; 1180 vẫn đủ 4 ô KPI, lưới 3 thẻ ở Tổng quan tự dồn 2+1.
**Chưa chụp:** tab Sản phẩm nổi bật và Khu vực của Phân tích (tab là state, không có URL riêng; đã có test xanh); trạng thái rỗng/lỗi (không có dữ liệu giả riêng). **Chưa merge, chưa deploy.**
Minsu duyệt ảnh P3 sáng 2026-09-06 → ghép vào `main`. Khi ghép, main đã có P0.1 (KpiStrip có role/aria-label + badge, Tabs nhận `to`, Money, CardHeader stackDescription) nên P3 đổi luôn: ba `StatStrip` cục bộ → `KpiStrip` nền; tab Tài chính thành liên kết `to` kèm `?days&shopId` (bỏ `useNavigate`); bỏ rule `td.align-r nowrap` ở CSS trang vì `ui.css` đã có. Chưa dùng `Money` cho ô tiền (vẫn `.neg/.pos` tiện ích) — P8 dọn. 44/44 test, lint/tsc/build đạt.
**P3.1 biểu đồ (2026-09-06, sau khi Minsu xem dữ liệu thật "bảng biểu còn xấu quá"):** viết lại `components/TrendCharts.tsx` + `.css` (dùng ở Tổng quan và Phân tích). Trục số tròn theo bước 1/2/2.5/5×10ⁿ (hết "$-5 / $46 / $96 / $147"), trục đơn là số nguyên (hết "0, 1, 1, 2"), lợi nhuận âm rất nhỏ chỉ nới trục một chút thay vì thêm cả băng −$50; đường doanh thu 2px không chấm, chỉ đánh dấu điểm cuối kỳ; lợi nhuận nét đứt xanh lá 1.5px; rê chuột theo cột ngày để xem tooltip; cột đơn màu info-fill, ngày bận nhất màu link, có vạch 0; nhãn ngày kiểu Việt "8/8 · 22/8 · 6/9"; chú giải thêm vào thẻ ở Phân tích. Kiểm tra bằng bản dựng tạm với dữ liệu thưa (8 đơn/30 ngày) và dày; 50/50 test, lint/tsc/build đạt. Đã commit lên `main`, chưa deploy.
Minsu đã chốt 2026-09-06: Tài chính dùng chung một tiêu đề "Tài chính" + hàng tab (không mỗi tab một tiêu đề như cũ). Còn chờ: nhãn nguồn hàng (`SourceIdentity`) vẫn nhiều màu thương hiệu ở thẻ Nguồn sản phẩm — là component dùng chung, P4 (Sản phẩm/Crawler) quyết định giữ hay đổi xám.

## P8 — Dọn nền sau khi ghép P3–P7 (AI, Opus 5, 2026-09-06 — ĐÃ LÀM, chưa deploy)

Ghép `ui/p4-catalog`, `ui/p5-listings`, `ui/p6-stores`, `ui/p7-settings` vào `main` (xung đột chỉ ở hai file tài liệu, giải bằng cách giữ cả hai đoạn).
Sau đó dọn theo mục P8 của `HANDOFF-UI-SHOPIFY-20260905.md`:
| Việc | Kết quả |
|---|---|
| Xóa lớp CSS cũ | Quét `className` trong mọi `.tsx` và selector trong mọi `.css` của `main` **và cả hai worktree P1/P2 đang làm dở** → 58 lớp không còn ai dùng; xóa 33 rule trong khối "Legacy dùng chung". `index.css` 353 → 320 dòng. Giữ nguyên lớp Đơn hàng/Chi tiết đơn/Tin nhắn còn dùng (20 lớp) — xóa nốt khi ghép P1+P2. |
| Bỏ alias token | 33 alias không ai gọi (`--ink`, `--teal*`, `--gold*`, `--pod-*`, `--ds-*`, `--toast-*`, `--shadow-3`, `--fs-28`…) đã xóa; `tokens.css` 291 → 257 dòng. 98 alias còn lại vẫn có trang dùng, giữ tới khi ghép P1+P2. |
| Chế độ tối | Chạy được: nền tối, chữ và badge đủ tương phản, nút chính đảo sang sáng đúng như Polaris. Ảnh `releases/p8-shots/listings-375-dark.png`. |
| 375px | **Còn lỗi, chưa sửa** (Minsu chốt sửa sau): ở 375px cả trang tràn ngang chứ không chỉ bảng — dải KPI, hàng lọc, dải cảnh báo Production đều bị cắt. Nguyên nhân nghi là bề rộng tối thiểu của khung trang/bảng đẩy cả layout rộng hơn khung nhìn. Cần một đợt riêng: cho bảng cuộn ngang trong khung của nó, KPI xuống 2 cột, dải cảnh báo xuống dòng. Ảnh `p8shots/{products,listings}-375*.png`. |
| Lỗi thật phát hiện khi dọn | Trang **Sản phẩm** và **Chi tiết sản phẩm** trắng màn khi `enrichmentStatus` không thuộc 4 giá trị đã biết (`enrichmentMeta[...]` không có nhánh dự phòng). Đã thêm giá trị dự phòng "Chưa rõ" ở cả hai trang và ở hàm sắp xếp cột. Server hiện chỉ trả 4 giá trị nên chưa xảy ra trên production, nhưng thêm một trạng thái mới là vỡ ngay. |

Kiểm tra sau dọn: lint 0 cảnh báo · `tsc -b` đạt · **50/50** test (22 file) · build đạt. **Chưa deploy** — chờ ghép P1 (Đơn hàng, Chi tiết đơn) và P2 (Tin nhắn) rồi deploy một lần.

## Đã sửa (2026-09-04, chờ deploy)

| Mục | Cách sửa | File |
|---|---|---|
| L1 | Bỏ hẳn `<input required>` ẩn trong `AppSelect`; prop `required` giờ chỉ còn nghĩa `aria-required`. Hai form vốn dựa vào native validation nay tự kiểm và báo bằng toast: form tạo listing nháp liệt kê đúng các ô còn thiếu, form mẫu POD báo thiếu nhóm. Trang Cửa hàng đã có sẵn toast nên chạy được ngay. | `components/AppSelect.tsx`, `pages/ListingsPage.tsx`, `pages/TemplatesPage.tsx` |
| L2 | Đổi chữ ở thẻ kết nối và khối liên kết: nói rõ phải mở trong chính trình duyệt này, trình duyệt khác/máy khác/cửa sổ ẩn danh đều hỏng ở bước quay về; toast sau khi sao chép cũng nói vậy. | `pages/EbayAccountsPage.tsx` |
| L3 | `.invite-fields` thành flex một hàng, ô chọn rộng tối thiểu 260px nên không cắt tên team; dưới 640px xếp dọc và nút kéo hết chiều ngang. | `index.css` |
| L4 | Chỉ có đúng một team thì coi như đã chọn sẵn, tính khi render (không dùng effect nên không sinh cảnh báo lint). | `pages/EbayAccountsPage.tsx` |

Kiểm tra: backend 139/139 · frontend lint 0 cảnh báo, `tsc -b` đạt, test 13/13, build đạt · extension 9/9, build đạt.
Kiểm bằng trình duyệt trên trang QA tạm dựng bằng chính `AppSelect` và CSS thật (đã xoá sau khi kiểm):
ở 1280px ô chọn và nút nằm cùng một hàng và cùng tâm dọc; bấm nút khi chưa chọn team thì `submit` **có chạy**
và form báo ra thông điệp, không còn im lặng; khi chỉ có một team thì ô hiện sẵn "Cửa hàng chính" và gửi đúng id.
Test hồi quy `AppSelect.test.tsx` khẳng định không còn phần tử `input[required]` nào và submit vẫn chạy.

### L5 (đợt sau, chờ deploy)

| Việc | Cách sửa | File |
|---|---|---|
| Ghi log lý do hỏng | Mỗi nhánh lỗi của `CompleteCallbackAsync` ghi `LogWarning`/`LogError` nói rõ hỏng ở đâu (từ chối quyền, thiếu state, state hết hạn, cookie nonce không khớp, thiếu code, đổi token lỗi); thành công ghi `LogInformation` kèm id cửa hàng. Không ghi token, code hay secret. | `Features/EbayAccounts/EbayAccountService.cs` |
| Không nuốt thông báo lỗi | `RequireAuth` mang `?error=` sang `/login`, màn đăng nhập hiện banner đỏ kèm gợi ý đăng nhập lại rồi bấm Kết nối eBay. | `App.tsx`, `pages/LoginPage.tsx` |
| Nới hạn liên kết | `OAuthStateTtl` từ 10 lên **30 phút** — đăng nhập eBay kèm xác thực hai lớp thường lâu hơn 10 phút. Chữ trên giao diện đổi theo. | `EbayAccountService.cs`, `pages/EbayAccountsPage.tsx` |
| Thông báo rõ hơn | Lỗi state hết hạn nói rõ hạn bao nhiêu phút; lỗi cookie nonce nói rõ là mở nhầm trình duyệt/hồ sơ Chrome. | `EbayAccountService.cs` |

Kiểm tra: backend 139/139 · frontend lint sạch, `tsc -b` đạt, 13/13, build đạt · extension 9/9, build đạt.

### L6 (đợt sau, chờ deploy)

`ConnectEbayAccountRequest.AllowOtherBrowser` (mặc định false) và query `allowOtherBrowser` cho reconnect;
`StartConnectAsync` nhận thêm tham số, chỉ đặt cookie nonce ở nhánh mặc định; phản hồi trả thêm `allowOtherBrowser`
và `expiresInMinutes` để giao diện không ghi cứng số phút. Trang Cửa hàng có ô chọn nhớ trong `localStorage`,
chữ ở khối liên kết đổi theo chế độ. Test `EbayConnectCrossBrowserTests` (lớp riêng vì dùng DB riêng): liên kết
kiểu này hoàn tất được từ client không có cookie, không có `Set-Cookie` nonce, và có dòng nhật ký.
Backend **140/140**. Kiểm bằng trình duyệt ở 1180px: cả hai chế độ hiện đúng chữ, ô chọn xuống dòng gọn.

### S1–S3 (đợt sau, chờ deploy + chạy script)

`OrderService.BuildSettlement` (SaleNet/SaleAmount), `FinanceSettlementTests` (fixture theo ngữ nghĩa eBay), `OrderDetailPage`
(3 dòng hoàn tiền), `OrdersPage` (tooltip hoàn tiền, nhãn ngăn xem nhanh); `EbaySellModels` (Sender/Recipient/Subject),
`EbaySellClient.MapConversation` + `GetConversationMessagesAsync`, `InboxService` (chiều tin, LastOutboundAt, LastMessageAt max,
State), `InboxSenderMappingTests` (2 test mới), `scripts/reset-inbox-after-mapping-fix.sql`.
Kiểm tra: backend 142/142 · frontend lint sạch, tsc, 13/13, build.

### L7 + L8 (đợt sau, chờ deploy)

Đơn hàng (`OrdersPage.tsx`, `lib/orders.ts`, `index.css`): phụ đề và nhãn KPI đổi chữ; tab Hoàn tất + Đã đóng gộp thành
"Đã xong" (URL cũ `completed`/`closed` tự về `done`), tab 0 làm mờ; cột mặc định reset (`em.orders.columns.v4`) còn
SL · Tổng tiền · Phí eBay · Thực nhận · Trạng thái · Hạn gửi · Ngày đặt — Tạm tính/Giảm giá/Phí quảng cáo/Người phụ trách
bật thêm qua Cột dữ liệu; Phí eBay tooltip ghi phí quảng cáo; pill "eBay đang giữ tiền" thành cờ cảnh báo cạnh Thực nhận,
tooltip kèm ghi chú eBay (`settlement.saleMemo`, DTO mới) và mã lý do; dòng phụ trạng thái chỉ hiện khi nói thêm được gì
(hủy/hoàn hoặc đã gửi cả hai bên thì bỏ; chưa ai nhận thì "Chưa nhận việc" màu cam); ô đơn bỏ mã listing, chỉ ghi SKU khi có,
tên cửa hàng chỉ khi quản > 1 cửa hàng, ZIP đủ; hàng mã đơn + người mua không xuống dòng (cắt bằng dấu …);
Hạn gửi ghi rõ "Đã gửi / Đã hủy / Đã hoàn tiền / Không có hạn" thay dấu chấm; "Lưu chế độ xem" → "Lưu bộ lọc".

Tin nhắn (`InboxPage.tsx`, `InboxService.cs`, `index.css`): sidebar còn một hàng tab (Người mua · Từ eBay) + một ô lọc
(Tất cả / Chờ phản hồi / Chưa đọc / Của tôi / Đang chờ khách / Hoàn tất, có số), bỏ nút làm mới trùng với Đồng bộ,
đầu sidebar không vỡ dòng; số đầu trang (Chờ phản hồi / Chưa đọc / Của tôi) chỉ tính hội thoại khách; tiêu đề mục = tên
khách, thư eBay = dòng tiêu đề thư (`ConversationDto.Subject`, DTO mới) và "eBay · cửa hàng" ở dòng phụ; tin xếp bong bóng
khách trái / cửa hàng phải kèm tên người gửi và giờ, mốc ngày (Hôm nay / Hôm qua / dd/mm/yyyy) giữa các ngày; cột phải
hội thoại khách nổi SLA + Người phụ trách + nút "Giao cho tôi", rồi HỘI THOẠI và ĐƠN GẦN NHẤT; thư eBay có cột phải riêng
(THƯ NÀY: loại, cửa hàng nhận, nhận lúc, số thư; XỬ LÝ), không tra đơn; "Báo Tài Nguyên" → "Tạo việc từ thư".

Kiểm tra: backend 142/142 · frontend lint sạch, tsc, 13/13, build. Soát bằng mắt ở 1440px trên bản dựng tạm dùng đúng
component và CSS thật với API giả lập giống production (4 đơn: giữ tiền / đã gửi / đã hủy hoàn tiền / đang xử lý; 1 hội thoại
khách 4 tin qua 3 ngày; 2 thư eBay) — đã xóa bản dựng sau khi kiểm.

## G2a — Chuyển 7 trang vận hành và tài chính sang Aven (Codex · GPT-6 Sol, 2026-09-25 — chờ AI review và Minsu duyệt ảnh)

Worktree `../Ebay-Manager-Grok-g2a`, nhánh `codex/G2a-aven-van-hanh`. Mỗi trang có một commit riêng; đã chạy `git merge --no-edit codex/G1-aven-nen-khung` trước khi chụp ảnh sau và ghi mục này (merge hiện tại `7d825de`). Không push, không deploy. Phần G2a tự sửa chỉ ở `frontend/src/pages/<Trang>.{tsx,css}` và test của bảy trang. Thay đổi `ui.css`/`BulkPushPanel.css`/`MetricCard.css` trong lịch sử nhánh đến từ merge G1, không phải commit G2a.

| Trang | Đã làm | Ảnh trước/sau (1440 + 390) |
|---|---|---|
| Tổng quan POD/Dropship (`CatalogHubPage`) | 4 KPI có icon theo ngữ nghĩa; thẻ luồng hôm nay và biểu đồ có icon; giữ hai kênh POD/Dropship. | `truoc-hub-*` / `sau-hub-*`; thêm `sau-hubDropship-*` |
| Đơn hàng (`OrdersPage`) | Phạm vi cửa hàng và hành động ở hàng trên, chip trạng thái/tìm kiếm/lọc ở hàng dưới; bảng trong thẻ có icon, số và mô tả; giữ bộ cột P1 và CSV. | `truoc-orders-*` / `sau-orders-*` |
| Chi tiết đơn (`OrderDetailPage`) | Bố cục 1.7:1, dưới 1300px xếp dọc; Thực nhận 22/400; giữ ghi chú người mua và ba dòng hoàn tiền; nút chuyển bước dùng mutation quy trình hiện có. | `truoc-orderDetail-*` / `sau-orderDetail-*` (cả 1180) |
| Tin nhắn (`InboxPage`) | Danh sách 380px + thẻ hội thoại, avatar một hệ màu; bong bóng khách/cửa hàng và ghi chú tách rõ; Mở đơn là nút phụ, Hoàn tất là sage; giữ đồng bộ, mẫu trả lời và các thao tác hội thoại. | `truoc-inbox-*` / `sau-inbox-*` |
| Phân tích (`AnalyticsPage`) | 3 tab segmented, KPI và tiêu đề thẻ có icon; biểu đồ 1.7:1 trên màn rộng, xếp dọc và chú giải xuống hàng ở 390px. | `truoc-analytics-*` / `sau-analytics-*` |
| Tài chính (`FinancePage`) | 4 tab segmented vẫn là liên kết `to` giữ query; KPI/thẻ có icon ở cả Settlement, Lãi/lỗ, Giá vốn, Số dư & Payout; giữ banner độ phủ và dòng Tất cả. | `truoc-finance-*` / `sau-finance-*`; thêm `sau-finance{Pnl,Cogs,Payouts}-*` |
| Sức khỏe tài khoản (`AccountHealthPage`) | KPI/thẻ có icon; rủi ro chỉ hiện qua badge, không nhuộm cả hàng; nút làm mới sage. | `truoc-accountHealth-*` / `sau-accountHealth-*` |

Ảnh nằm ngoài git ở `/Users/loveminsu/Desktop/Ebay-Manager-Grok/releases/aven-shots/g2a/`. Bản dựng tạm `frontend/qa-pages.html` và `frontend/src/qa-pages.tsx` dùng dữ liệu giả, giờ cố định; đã xóa sau khi chụp. `truoc-evidence.json`: 15 ảnh trước, một 404 console ở ảnh đầu (nghi từ favicon của fixture), không có lỗi JavaScript. `sau-evidence.json`: 23 ảnh sau, không có lỗi console/HTTP/JavaScript, ảnh hỏng hoặc tràn ngang; tất cả ảnh 390px đo `scrollWidth = 390`.

Kiểm tra sau khi xóa fixture: `npm run lint` đạt (0 cảnh báo); `npx tsc -b` đạt; `npm test -- --run` đạt 183/183 (36 file); `npm run build` đạt; `dotnet test EbayManager.slnx --no-restore` đạt 454/454 (hai cảnh báo sẵn có trong test backend). Soát `od-craft` và `web-design-guidelines`: màu trạng thái theo ngữ nghĩa, phân cấp chữ 400/500, ảnh và số liệu không gây tràn trang mobile, giữ nhãn/nút theo luồng hiện tại. Chưa kiểm với dữ liệu eBay thật; ảnh chỉ chứng minh bản dựng fixture.

**Cần thêm ở nền (G2):** hai mục `[G2a]` ở cuối `CODEX-TASKS-20260925-AVEN-UI.md`: thanh tiêu đề mobile cắt cả tên trang ngắn, và chiều cao tab/nút phân trang dùng chung 28–30px chưa đạt vùng bấm 32px. Không sửa component G1 trong worktree G2a.
## G2b — Giao diện Aven cho 9 trang Kinh doanh (Codex · GPT-6 Sol, 2026-09-25)
Nhánh `codex/G2b-aven-kinh-doanh`; mỗi trang một commit, không push. Đã merge `codex/G1-aven-nen-khung` bằng `git merge --no-edit` trước ảnh cuối (merge commit `eb3dd29`). Chỉ đổi JSX trình bày và CSS của 9 trang; thêm một test Chi tiết listing để giữ cổng xác nhận trước khi đăng. API, DTO, route, query key, quyền và các bước người duyệt không đổi.
| Trang | Cách làm | Commit |
| Products | KPI có icon; thẻ danh sách có tiêu đề, số đếm và mô tả; giữ bộ lọc, thao tác hàng loạt, gợi ý danh mục và ghép thuộc tính. | `babb318` |
| ProductDetail | Nội dung bán và item specifics ở cột chính; cột 340px có ảnh, giá, trạng thái, nút chọn shop/tạo nháp và phân loại. Bước duyệt AI về nền trung tính; giữ form, nút lưu và VariantsMatrix. | `a50eec8` |
| SourceProducts | KPI có icon; snapshot trong thẻ bảng có tiêu đề và số đếm; bỏ CSS lưới thẻ cũ không còn dùng. | `817f377` |
| SourceProductDetail | Dùng PageHeader; ảnh/nội dung/thuộc tính/biến thể ở cột chính, thông tin nguồn ở cột phụ; dữ liệu crawl và nút chuyển vào kho giữ nguyên. | `3b8c4cd` |
| Crawler | KPI, thẻ quy trình và thẻ nguồn dùng icon chip Aven; bước và nguồn dùng nền trung tính; báo lỗi riêng khi không tải được trạng thái sản phẩm. | `0e2844d` |
| AiJobs | KPI có icon; thẻ danh sách có icon và mô tả; báo lỗi riêng nếu không tải được mẫu listing POD. AI vẫn chỉ đề xuất để người duyệt áp dụng. | `bc668bb` |
| Listings | KPI và thẻ bảng Aven; giữ tạo bản nháp, kiểm tra trước đăng, đăng hàng loạt, gợi ý danh mục và luồng chọn shop. | `863707a` |
| ListingDetail | Bố cục 1.7fr/1fr; chi tiết dạng dl; đăng và kết thúc listing qua ConfirmDialog. Nội dung riêng, ảnh, giá và biến thể theo shop giữ nguyên; test xác nhận chưa gọi publish trước khi người dùng duyệt. | `bf9b8ee` |
| Templates | Thẻ danh sách và form có icon; trường dài co trên màn hẹp; giữ danh mục, thuộc tính mặc định và thao tác bật/tắt mẫu. | `18d88f9` |
Ảnh duyệt (ngoài git): `/Users/loveminsu/Desktop/Ebay-Manager-Grok/releases/aven-shots/g2b/`. Mỗi trang có `truoc-<ten>-1440.png`, `truoc-<ten>-390.png`, `sau-<ten>-1440.png`, `sau-<ten>-390.png`; ProductDetail, SourceProductDetail và ListingDetail còn có bản `-1180.png`. Tên ảnh: `products`, `productdetail`, `sourceproducts`, `sourceproductdetail`, `crawler`, `aijobs`, `listings`, `listingdetail`, `templates`. Tổng 21 ảnh trước và 21 ảnh sau, cùng dữ liệu giả và giờ cố định. `truoc-evidence.json` và `sau-evidence.json` ghi số đo: 9/9 trang tại 390px có `scrollWidth <= 390`, không có lỗi console, request fixture thiếu hay ảnh hỏng. Fixture `qa-pages*` đã xóa trước khi nộp.
Kiểm tra sau merge G1: `npm run lint` đạt; `npx tsc -b` đạt; `npm test -- --run` đạt **180/180** (34 file); `npm run build` đạt. `dotnet test EbayManager.slnx --no-restore` đạt **454/454**. Đã soát `od-craft` và `web-design-guidelines` trên file trang: trạng thái tải/rỗng/lỗi giữ hoặc bổ sung, nút và biểu mẫu có nhãn, không còn font-weight 600/700 trong CSS của nhóm, không có viền trên thẻ trắng; ảnh 390px không tràn trang. Đây là kiểm chứng local với dữ liệu giả, chưa phải canary eBay thật.
Cần thêm ở nền (G2): không phát hiện yêu cầu mới từ G2b. Chưa push, chưa deploy.
## G2c — 9 trang quản trị theo Aven (Grok, 2026-09-25 — chờ AI review, chưa push)
Nhánh `grok/G2c-aven-quan-tri`, worktree `~/Desktop/Ebay-Manager-Grok-g2c`, HEAD `28e3aaa`. Đã merge `codex/G1-aven-nen-khung` (`431bd6e`). Chỉ sửa `frontend/src/pages/<Trang>.{tsx,css}` của 9 trang. Không đổi chữ, hook, query, handler. Mỗi trang một commit; sau mỗi commit `npm run lint`, `npx tsc -b`, `npm test -- --run` đều xanh (34 file, 179 test). Không chạy `npm run build` và `dotnet test`.
Ảnh trước/sau 1440 và 390: `releases/aven-shots/g2c/truoc-<trang>-{1440,390}.png` và `sau-<trang>-{1440,390}.png`. Trang trong tên file: my-work, stores, users, teams, notifications, audit, settings, login, landing. Mọi ảnh có `scrollWidth` bằng đúng khung nhìn. Bảng và bảng Kanban tràn bên trong khung của chúng.
Còn thiếu ở nền, đã ghi trong đề bài: tab segmented cao 30px, chips cao 28px. Các trang này tự nới vùng bấm lên 32px trong CSS trang. Avatar chữ cái trong bảng vẫn dùng `.avatar` một màu, chưa có màu `--av-*` theo tên.

## Review G1 + G2a/G2b/G2c Aven (AI, Opus 5.5, 2026-09-25 — Minsu duyệt "ok Aven", đã vào `main`, CHƯA deploy)
- **Phạm vi:** G1 sửa 40 file nền/khung, không đụng trang. G2a/G2b/G2c chỉ sửa `pages/*` + tài liệu; không đụng `ui/*`, `components/*`,
  `tokens.css`, `package.json`. Không xoá/nới assert nào (G2a thêm 12, G2b thêm 3). G2c (Grok) chỉ đổi cỡ/kiểu nút, không đổi handler.
  Hộp xác nhận đăng listing vẫn ghi PRODUCTION + nút đỏ.
- **Ghép:** `aven/tich-hop` = `main` + G1 + G2a + G2b + G2c; chỉ xung đột ở LOI/đề bài (giữ cả hai phía).
  Kiểm tra trên nhánh ghép: lint, tsc, build đạt; frontend 184/184; backend 454/454; tương phản 198/198.
- **AI sửa ở nền:** (1) G1 `359ef0a`: tab chips dính góc thẻ flush ở 4 trang → lề 16px; xoá `MetricCard.css` thừa; bỏ đậm 600/700 ở
  `BulkPushPanel`. (2) Trên `aven/tich-hop`: màn ≤899px hoặc cảm ứng → tab, nút nhỏ, phân trang tối thiểu 32px; ≤559px tiêu đề thanh trên
  20px và nút đổi giao diện chuyển vào menu tài khoản → "Đơn hàng" không còn thành "Đơn h…", cảnh báo Production vẫn hiện.
- **Để bước dọn cuối:** mã/tiền/SKU còn chữ đơn cách (Listing: SKU gãy 3 dòng); bảng Cửa hàng ở 1440 bị cột menu cố định che nút
  "Đồng bộ ngay"; `.settings-subnav` tự nới 32px nay thừa; viền focus tab có thể bị cắt.
- **Tiếp theo:** O1 (tiền/quảng cáo/bấm mã đơn) trên nhánh G2a → G3 sau O1 (cùng sửa `OrdersPage`) → dọn cuối → deploy một lần
  (`--sync` vì O1).

## O1 — Đơn hàng rõ tiền, rõ quảng cáo, mở chi tiết bằng mã đơn (Codex · GPT-6 Sol, 2026-09-25 — chờ AI review)
Worktree `../Ebay-Manager-Grok-g2a`, nhánh `codex/O1-don-hang`. Đã `git merge --no-edit main` sau G2a rồi tạo nhánh; hai commit tuần tự `O1a dữ liệu` và `O1b giao diện`. Không push, không deploy, không đồng bộ dữ liệu eBay thật.
| Phần | Đã làm |
|---|---|
| O1a dữ liệu | Đọc cờ quảng cáo từng dòng, biến thể, số phiếu bán hàng, nhiều khoản giữ tiền, phí sàn eBay tạm tính; migration sáu cột nullable. Phí `Estimated` không ghi đè `Settled`. `OrderMoneyDto` do `FinanceMath.ForOrderDisplay` tính số cho màn đơn, giữ nguyên ba hàm số liệu báo cáo. Test parse JSON, ưu tiên phí, hai ví dụ tiền và nguồn quảng cáo. |
| O1b giao diện | Mã đơn ở bảng, cột tùy chọn và Xem nhanh mở `/orders/:id`; nút icon sao chép riêng. Badge Quảng cáo chỉ khi `AdState = Yes`; nguồn đơn luôn hiện ở chi tiết. Bảng và Xem nhanh dùng `OrderMoneyDto` cho Thực nhận, nhãn tạm tính và câu chờ phí; Xem nhanh có biến thể và ngày dự kiến nhả tiền. Chi tiết theo hai cột Sản phẩm · Thông tin từ eBay · Tài chính · Lịch sử và Xử lý nội bộ · Người mua · Giao hàng · Vận đơn; có phí bán/phí QC/hoàn tiền/lợi nhuận/biên. Employee không thấy số tiền. |
Kiểm tra sau khi xóa fixture QA: `npm run lint` đạt; `npx tsc -b` đạt; `npm test -- --run` **187/187** (36 file); `npm run build` đạt; `dotnet test EbayManager.slnx --no-restore` **458/458** (hai cảnh báo sẵn có ở test backend); `dotnet-ef migrations list --no-connect` có `AddOrderMoneyAndAdDetails`; `dotnet-ef migrations has-pending-model-changes` báo không có thay đổi model; `git diff --check` đạt.
Ảnh nghiệm thu ở `/Users/loveminsu/Desktop/Ebay-Manager-Grok/releases/aven-shots/o1/`: `orders-{1440,390}.png`, `orders-money-390.png`, `drawer-{settled-ad-hold,estimated,no-fee}-{1440,390}.png`, `detail-{settled-ad-hold,estimated,no-fee}-{1440,390}.png` (15 ảnh). `evidence.json`: dữ liệu giả, giờ cố định, Sandbox; không có lỗi JavaScript/HTTP, ảnh hỏng hoặc tràn trang ở 390px. Fixture QA tạm đã xóa khỏi worktree. Ảnh và test cục bộ chưa xác nhận dữ liệu đơn eBay thật hay migration đã chạy trên database.

## Review O1 + dọn nhỏ (AI, Opus 5.5, 2026-09-25 — đã vào `main`, CHƯA deploy)
- **O1 đạt.** Đọc đúng `soldViaAdCampaign`, `variationAspects`, `salesRecordReference`, hold (cộng tiền, lấy ngày muộn nhất),
  `totalMarketplaceFee` → phí Estimated **chỉ khi chưa có Settled**. `FinanceMath.ForOrderDisplay` mới, không sửa
  `NetReceived/NetProfit/Margin`; không báo cáo nào đọc `MarketplaceFee` bỏ qua nguồn → số Tài chính/Phân tích không đổi. Hoàn tiền:
  `|RefundAmount|` đã là phần người bán chịu (sau khi eBay trả phí) → đơn hoàn toàn phần thực nhận 0. Migration chỉ thêm 6 cột null;
  `has-pending-model-changes` = không đổi. Ảnh đúng hai ví dụ (thực nhận 19.99, biên 77.2%). Không lưu thêm dữ liệu cá nhân người mua.
- **Ghép:** O1 tạo từ G2a + `main` (prompt cũ) → ghép vào `aven/tich-hop` sạch, chỉ LOI xung đột. Kiểm tra: frontend 188/188,
  backend 458/458, lint/tsc/build đạt, tương phản 198/198.
- **AI sửa thêm:** badge Quảng cáo ra cuối hàng mã đơn (trước đó đẩy "· Cửa hàng" xuống đầu dòng); `.mono`/`.id-cell`/`.money` sang
  chữ thường + `tabular-nums` (SKU Listing hết gãy 3 dòng; code/JSON/URL/API key vẫn đơn cách); số bước Crawler chữ thường; viền focus
  tab bị cắt cạnh dưới (đo: hộp tab cao đúng bằng viên) → chừa 6px + margin âm, vị trí tab không đổi, segmented vẽ viền vào trong; bỏ
  luật tự nới 32px ở Cài đặt/Công việc (nền đã lo ở màn hẹp/cảm ứng).
- **Còn lại, làm sau:** bảng Cửa hàng ở 1440 cuộn ngang, nút "Đồng bộ ngay" nằm dưới cột menu cố định (cần chọn lại cột); dọn lớp CSS cũ
  + alias token (nợ P8).

## G3 — Chế độ Luồng cho Đơn hàng (Codex · GPT-6 Sol, 2026-09-25)

Nhánh `codex/G3-luong-don-hang` tạo từ `aven/tich-hop`. `OrdersPage` có gạt `Bảng | Luồng`; Bảng vẫn mặc định, `?view=board` giữ các bộ lọc khi đổi chế độ. Luồng dùng đúng danh sách `/api/orders` đã tải, vẽ cột theo thứ tự `PIPELINE_STATUSES`, tối đa 50 thẻ/cột; đơn hủy hoặc hoàn toàn bộ chỉ đếm ở chân và xem qua Bảng. Thẻ không khớp bộ lọc mờ 0,5; bấm thẻ mở Xem nhanh, bấm mã đơn mở chi tiết. Badge Quảng cáo chỉ hiện khi `adState = Yes`. Phần tiền, link mã đơn và Drawer của O1 vẫn giữ nguyên.

Kiểm tra: `npm run lint`, `npx tsc -b`, `npm test -- --run` (**192/192**, 37 file), `npm run build`, `dotnet test EbayManager.slnx --no-restore` (**458/458**) và `git diff --check` đều đạt. Backend có hai cảnh báo test sẵn có. Lần chạy backend đầu trong sandbox bị chặn NamedPipe; chạy lại đúng lệnh với quyền hệ thống đã đạt.

Ảnh dùng dữ liệu giả Sandbox, giờ cố định tại `releases/aven-shots/g3/luong-don-hang-{1440,390}.png`; `evidence.json` ghi danh sách cột, badge và số đo. 390px: `documentElement.scrollWidth = 390`, khung luồng tự cuộn ngang (`scrollWidth = 1884`, `clientWidth = 358`). Không có lỗi JavaScript, fixture thiếu hoặc ảnh hỏng. Fixture QA tạm đã xóa. Chưa kiểm với đơn eBay thật; chưa push, chưa deploy.

## Review G3 — chế độ Luồng cho Đơn hàng (AI, Opus 5.5, 2026-09-25 — đã vào `main`, CHƯA deploy)
- **Đạt đề bài:** bảng vẫn mặc định, `?view=board` giữ bộ lọc; đơn hủy/hoàn không vào luồng (đếm ở chân + nút Mở Bảng); bấm thẻ mở Xem nhanh,
  mã đơn trên thẻ mở chi tiết, badge Quảng cáo; lọc làm mờ thẻ không khớp; tối đa 50 thẻ/cột; cuộn ngang chỉ trong khung, 390px không tràn.
  Chỉ sửa `OrdersPage.tsx` + 3 file `OrderFlowBoard.*`, không thêm thư viện, không `Date.now()` trong render.
- **AI sửa (`e46a7dd`):** cột xếp theo mảng `PIPELINE_STATUSES` nên "Đã nhận, chờ kéo" đứng sau "Đang sản xuất" và có cột "Đã hủy"
  luôn trống — lỗi do prompt G3 của AI. Nay theo nút Chuyển bước: Chưa kéo đơn → Đã nhận, chờ kéo → Đã kéo đơn → Đang sản xuất →
  Đã gửi hàng → Hoàn tất → Thất bại. Màu avatar cố định theo người mua thay vì theo vị trí thẻ. Test cập nhật thứ tự mới.
- G3 chạy nhầm trong thư mục chính (nhánh `codex/G3-luong-don-hang`); đã commit, gộp `main`, thư mục chính về lại `main`.

## Dọn cuối trước deploy Aven (AI, Opus 5.5, 2026-09-25)
- Bảng Cửa hàng: gộp Tổng số dư/Khả dụng/Đang giữ thành một cột **Số dư** (dòng phụ "khả dụng · giữ") → nút "Đồng bộ ngay" hết bị cột menu che ở 1440 (đo: nút kết thúc ở 1317px, cột menu bắt đầu 1360px).
- Nợ P8: xoá **83 rule CSS** (`index.css` 48, `features/tasks/tasks.css` 26, `OrderDetailPage.css` 7, `TrendCharts.css` 2) và **44 token** không còn ai dùng.
  Quét tính cả class ghép động (`priority-${…}`, `task-kind-${…}`…), bỏ qua `:not/:is/:where/:has`, giữ `ant-*`; token script đo tương phản cần
  (`--link-active`, `--caution-text`) được giữ. Kiểm chứng: 16 ảnh bản dựng tạm (5 trang × 1440/390 + ngăn bên, hộp xác nhận, toast, nav thu gọn,
  nav mobile, tối) **giống hệt từng điểm ảnh** trước/sau; 192 test, build, tương phản 198/198.

## ĐÃ DEPLOY Aven (AI, Opus 5.5, 2026-09-25)
- Gói `20260925T100254Z` (commit `864170d`, `--sync`): G1 + G2a/b/c + O1 + G3 + dọn cuối. `/health` OK, bundle khớp local, container healthy.
  Migration `AddOrderMoneyAndAdDetails` đã chạy. Sau đồng bộ lại: 31/31 đơn 90 ngày có số phiếu bán hàng + tiền giữ, 31/31 dòng có cờ quảng cáo
  (**4 dòng bán từ quảng cáo**), phí 31/31 đã đối chiếu, 0 lỗi `sync failed|unhandled|exception` trong 30 phút.
- **Lỗi thật tìm sau deploy:** trang Đăng nhập hiện chữ trần "Môi trường Production…" ở góc trái (G1b bỏ CSS `.sandbox-ribbon` nhưng Login vẫn vẽ
  phần tử; ảnh review dùng dữ liệu giả không lộ ra) → vẽ lại thành viên cảnh báo Aven, deploy gói `20260925T101128Z` (commit `831d7b9`), đã chụp
  lại trên manusops.com.
- Dọn máy: xoá 12 worktree đã gộp (p1–p7, g1, g2a, g2b, g2c, aven, ~4GB); giữ `Ebay-Manager-Grok-f1` (F1 của Codex, chưa gộp). Nhánh cục bộ đã gộp
  vẫn giữ.

## O2 — Đơn hàng gọn + Chi tiết đơn (AI, Opus 5.5, 2026-09-25 — Minsu chốt AI code trực tiếp; nhánh `ai/O2-don-hang-gon`)
- **Nguyên nhân Minsu thấy trên production:** khoảng trắng lớn = `td.orders-internal { display: grid }` (td mất tính ô bảng, dòng đổi nền để lại mảng
  trắng); mã đơn 2 lần = cột tùy chọn "Mã đơn" đang bật; "đã gửi" 3 lần = cột Trạng thái + Xử lý + Hạn gửi.
- **Đã làm:** lưới chuyển vào `div`; bỏ cột Mã đơn / Tổng cộng / Vận đơn / Hạn gửi, khóa cột `v9`; cột **Tình trạng** mới (`orderStatusSummary`):
  chưa gửi → còn/quá hạn + "Gửi trước …", đã gửi → "Đã gửi" + **"Giao dự kiến …"**, quá ngày dự kiến → "Đã giao" (tooltip: eBay không xác nhận),
  hủy/hoàn → nhãn sàn, khách xin hủy → cam, xếp đầu; ô Xử lý đơn đã gửi chỉ còn vận đơn; ghi chú tiền vào tooltip tiêu đề cột; Xem nhanh dùng cùng
  Tình trạng; "Chờ eBay tính phí" không còn in cỡ 22. Chi tiết đơn: bỏ dòng Mã đơn lặp, lịch sử + task trống → một dòng, giá vốn chưa nhập ghi rõ,
  0 thì không dấu trừ, chú thích tạm tính chỉ khi có số tạm tính.
- **Kiểm:** 203/203 test (thêm 11: `lib/orders.test.ts`, `OrdersPageO2.test.tsx`, 2 test Chi tiết đơn), lint, tsc, build. Bản dựng tạm: 1440 bảng
  1106/1106px không cuộn, 6 cột, mã đơn 1 lần/dòng, rê chuột dòng đã gửi hết mảng trắng, 390 không tràn. Chưa đạt: dòng đơn đã gửi ~91px (mục tiêu 72).
- **ĐÃ DEPLOY O2 + tiền rõ hơn** (Minsu "ok deploy đi"): gói `20260925T110259Z`, commit `b32d193`. `/health` OK, bundle khớp, chunk
  `OrdersPage-*.js` trên manusops.com có khóa `em.orders.columns.v9`; container healthy, 0 lỗi 15 phút.



## O2.8 — Người mua chỉ tên + ZIP thành phố (AI, Sonnet 5.5, 2026-09-29 — ĐÃ DEPLOY)
- Minsu: cột Người mua hiện cả tên lẫn username, chỉ cần tên + ZIP + thành phố. App chỉ lưu ZIP nên thêm `ShipToCity`/`ShipToState` (đọc `shipTo.contactAddress.city`
  / `stateOrProvince`, cắt khoảng trắng; không đọc addressLine) — migration `20260925111114_AddOrderShipToCity` (2 cột null, `has-pending-model-changes` sạch).
- Giao diện: `buyerDisplayName` (tên, thiếu thì username) + `buyerPlace` ("ZIP Thành phố, Bang", thiếu phần nào bỏ phần đó) dùng ở cột Người mua, dòng phụ ô Đơn hàng,
  Xem nhanh, Chi tiết đơn ("ZIP nhận hàng" → "Nơi nhận"). Test: parse eBay có city/state, sync lưu + API trả, 4 test hàm, 2 test trang (username không lộ). 211 FE + 458 BE xanh.
- **Deploy cần `--sync`** (đơn cũ chưa có thành phố). Trước khi sync xong cột chỉ hiện ZIP.
- **ĐÃ DEPLOY** (Minsu "ok deploy đi"): gói `20260929T012614Z`, commit `6ca1bd8`, `--sync`. Migration `AddOrderShipToCity` đã chạy; sau vài phút đồng bộ lại: 35/35 đơn 90 ngày
  có thành phố + bang (21 bang, bang đều 2 ký tự, không tên thành phố rỗng/thừa khoảng trắng), 0 lỗi log 20 phút, container healthy.


## OD.4–OD.5 — Chi tiết đơn bỏ trường thừa + địa chỉ đầy đủ (AI, Opus 5.5, 2026-09-29 — ĐÃ DEPLOY gói `20260929T042429Z`)
- Minsu (ảnh đơn `20-15208-25610`): thừa "Lý do giữ tiền New_Seller_Ext_graduation", "Số phiếu bán hàng 155" (tưởng Order ID), Người mua cần tên + địa chỉ để đối chiếu,
  "Dịch vụ vận chuyển: eBay chưa trả".
- **Lỗi thật:** `MapOrder` chưa bao giờ gán `ShippingSummary` → dòng Dịch vụ vận chuyển luôn "eBay chưa trả". Nay đọc `shippingStep.shippingServiceCode` (đồng bộ đơn + getOrder).
- Địa chỉ đầy đủ: endpoint mới `GET /api/orders/{id}/ship-to` gọi eBay getOrder mỗi lần mở Chi tiết đơn (quyền theo `Visible(actor)`), **không lưu DB, không log địa chỉ**,
  không migration. eBay lỗi → 502 "Không đọc được địa chỉ từ eBay", trang còn tên + ZIP thành phố và nút Thử lại.
- Giao diện xem HANDOFF-UX-TUNG-TRANG.md mục OD.4–OD.5. Test: `OrderShipToTests` (3: parse getOrder, parse getOrders có dịch vụ, endpoint đọc trực tiếp + 404 + chi tiết
  không mang số nhà), 3 test trang mới + 5 test sửa theo bố cục mới, 2 test hàm. 216 FE + 461 BE xanh, lint, tsc, build. Ảnh `releases/aven-shots/don-hang/` (1440 giữ tiền / đã gửi /
  lỗi địa chỉ, 390, tối; không cuộn ngang).
- **Deploy:** không cần `--sync` để có địa chỉ (đọc trực tiếp). Dịch vụ vận chuyển có ngay ở Chi tiết đơn nhờ getOrder; cột `ShippingSummary` của đơn cũ tự điền dần khi eBay sửa đơn.

## O2.9 — Phí quảng cáo luôn "Chưa rõ" (AI, Opus 5.5, 2026-09-29 — ĐÃ DEPLOY)
- Minsu (ảnh bảng Đơn hàng): *"Phí quảng cáo không có => là không lấy được hay như thế nào?"* → **không lấy được, lỗi của app.** Truy vấn đếm trên máy chủ:
  6 dòng NON_SALE_CHARGE "Promoted Listings - General fee" (−$7.47) đều `StoreCharge`, không có mã đơn; 35/35 dòng SALE có breakdown nhưng AD_FEE = 0.
  eBay thu Promoted Listings General thành **giao dịch riêng**, mã đơn nằm trong `references[ORDER_ID]`; app chỉ đọc `orderId` gốc + AD_FEE trong phí dòng SALE.
  Hệ quả: đơn QC mãi "Chưa rõ", Thực nhận/Lợi nhuận từng đơn QC cao hơn thật (~$1.25); tổng Lãi lỗ vẫn đúng vì khoản này nằm ở chi phí cửa hàng.
- Sửa (không migration): đọc `references[ORDER_ID]` + `AdFeeAmount = −amount` **chỉ cho** NON_SALE_CHARGE phí quảng cáo (feeType AD_FEE… hoặc memo
  "Promoted Listings"; hoàn phí CREDIT thành số âm). Ghép vào đơn → `OrderFinance.MarketplaceFee` (Settled) = phí SALE + phí QC riêng, nên Thực nhận,
  Lãi lỗ, Phân tích tự trừ đúng mà không đổi `FinanceMath`; màn đơn tách lại Phí bán = phí sàn − phí QC. Phí QC của đơn app chưa có → vẫn
  `StoreCharge` (không rơi vào hàng chờ tay, báo cáo vẫn tính). "Phí đã đối chiếu" ở Tài chính cộng thêm phí QC đã ghép (dòng riêng không có totalFeeAmount).
  Khoản riêng khác (không phải QC) giữ nguyên cách cũ.
- Cột Phí quảng cáo: có số → −$x; đơn QC chưa có phí → "Chờ eBay" (tooltip); đơn thường → trống. Bỏ "Không có"/"Chưa rõ".
- Test `OrderAdFeeTests` (parse Finances có references/CREDIT/khoản khác; đồng bộ → đơn adFee 1.25, phí bán 5.88, thực nhận 25.85, Lãi lỗ tổng không đổi,
  phí đã đối chiếu 7.13, 0 dòng chờ tay) + 1 test cột. 217 FE + 463 BE xanh, lint, tsc, build.
- **Deploy phải `--sync`** (xoá checkpoint tài chính → kéo lại 90 ngày → 6 dòng cũ có mã đơn và ghép vào đơn). Kiểm sau deploy: đếm NON_SALE_CHARGE
  "Promoted Listings" theo MatchStatus (kỳ vọng Matched), tổng Lãi lỗ cửa hàng trước/sau như nhau.
- **ĐÃ DEPLOY** (Minsu "ok deploy đi"): gói `20260929T042429Z`, commit `35a4f0d`, `--sync`. `/health` OK, 5 container healthy, bundle trên manusops.com có
  `ship-to` + "Chờ eBay" (cảnh báo lệch mã bundle là do `frontend/dist` cục bộ cũ 08:24). Sau khi job tài chính kéo lại (~33 phút): NON_SALE_CHARGE 6 Matched
  (−$7.47, AdFee 7.47) + 3 StoreCharge (−$14.85, phí shop tháng); phí Settled 338.74 → 346.21, chi phí cửa hàng −22.32 → −14.85, tổng 361.06 không đổi;
  35/35 đơn có dịch vụ vận chuyển; 0 lỗi log API 90 phút.

## O2.10 — Ô Thực nhận đọc như phép trừ (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY)
- Chỉ giao diện (`lib/orders.ts` `netBreakdown`, `OrdersPage.tsx`). Chi tiết ở HANDOFF-UX-TUNG-TRANG.md mục O2.10. Test: 2 test hàm + 1 test trang;
  220 FE xanh, lint, tsc, build. Không đụng backend, deploy không cần `--sync`.

## O2.11 — Vận đơn sang cột Tình trạng (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY)
- Minsu: *"Xử lý bị lẫn tracking?"* — cột Xử lý trộn việc nội bộ (đơn chưa gửi) với mã vận đơn (đơn đã gửi). Chỉ `OrdersPage.tsx`: vận đơn dưới
  "Giao dự kiến" ở Tình trạng, ô Xử lý đơn đã gửi trống. Test cập nhật (vận đơn cùng ô "Đã gửi", ô Xử lý rỗng). 220 FE xanh, lint, tsc, build.

## OD.6 — Chi tiết đơn: lịch sử đọc được + Xử lý nội bộ dạng thanh bước (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY)
- Minsu: lịch sử in JSON thô của dòng đồng bộ ("thừa"), Xử lý nội bộ "chưa mượt". Chỉ `OrderDetailPage.tsx/.css` (chi tiết ở HANDOFF-UX-TUNG-TRANG.md OD.6).
  Test: 1 test mới (thanh bước, không còn ô chọn/nút đầu trang), 4 test sửa (lịch sử đọc được, bỏ dòng sync, không thẻ trống, ghi chú + nút bước kế).
  221 FE xanh, lint, tsc, build. Lỗi `AppSelect` lệch chữ khi focus ghi ở "Cần thêm ở nền" (không sửa — ngoài vùng tab).

## OD.7 — AppSelect lệch chữ / mờ khi mở (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY; sửa nền dùng chung theo lệnh Minsu)
- Đo bằng trang thử: antd 6 đổi DOM (`.ant-select-content` + `<input class="ant-select-input">`), input ẩn ăn luật `input { min-height: 32px }` của
  `index.css` → cao hơn khung 31px, vị trí chữ đổi khi focus; khi mở antd đặt `opacity: .25` cho giá trị. Sửa 3 dòng `index.css`: reset min-height input ẩn,
  giữ opacity 1 khi mở ô không tìm kiếm (ô có tìm kiếm giữ mờ vì đang gõ), `min-height: var(--ant-select-height)` (32/28px). Sau sửa: đóng/mở cùng vị trí chữ,
  opacity 1. Áp **mọi trang** dùng AppSelect (cao thêm 1px). 221 FE xanh, lint, tsc, build.

## Deploy gói `20260929T070306Z` (commit `224e1da`, 2026-09-29) — O2.10, O2.11, OD.6, OD.7 (+ TN.1–TN.2 của tab Tin nhắn)
- Minsu "deploy đi" ở tab Đơn hàng; lúc kiểm thì máy chủ **đã đang chạy** deploy gói này (tab Tin nhắn khởi động) từ đúng commit `224e1da` = `main` hiện tại
  → không chạy deploy thứ hai, chờ xong rồi kiểm: `/health` Healthy, 5 container healthy, migration `AddConversationItemInfo` đã có, 0 lỗi log API 15 phút;
  bundle manusops.com có thanh bước `od-flow` (OD.6), vận đơn trong Tình trạng (O2.11), `netBreakdown` "đã hoàn …" ở chunk `orders-*.js` (O2.10),
  `--ant-select-height` trong CSS (OD.7).

## OD.8 — Báo vấn đề đơn cho Fulfillment (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY)
- Minsu: hộp "Tạo công việc mới" từ Chi tiết đơn "vẫn lỗi, không chọn được vấn đề, phức tạp". Nguyên nhân: `TaskComposer` với `lockWorkflow` khóa loại việc,
  không có danh sách vấn đề; `description` bắt buộc cho OrderIssue nên nút Tạo xám tới khi gõ; 6 ô. Hộp riêng `OrderDetailIssue.tsx` (chi tiết ở sổ việc OD.8),
  gọi cùng `POST /api/tasks` (backend không đổi — mô tả luôn có vì tự ghi bối cảnh đơn). Test mới: chưa chọn → không gửi; "Vấn đề khác" cần mô tả;
  "Khách đổi địa chỉ" gửi đúng type/department/priority Urgent/tiêu đề/ghi chú + bối cảnh/hạn. 223 FE xanh, lint, tsc, build.

## OD.9 — Nhắn người mua tại Chi tiết đơn (AI, Opus 5.5, 2026-09-29 — CHƯA DEPLOY)
- Backend (vùng Orders + thêm 1 hàm `IEbaySellClient.StartConversationAsync`): `GET /api/orders/{id}/conversation` (hội thoại Member cùng cửa hàng + người mua,
  ưu tiên cùng listing, rồi mới nhất), `POST /api/orders/{id}/message` (có hội thoại → `InboxService.ReplyAsync`; chưa có → eBay `send_message` với
  `otherPartyUsername` + `reference {referenceId: legacyItemId, referenceType: LISTING}`, ghi audit `order.message`, đồng bộ hộp thư). Không sửa file Inbox.
- Rủi ro: nhánh mở hội thoại mới chưa gửi thật lên eBay (không tự gửi tin cho người mua thật). eBay trả lỗi → toast hiện thông báo eBay.
- Test: `OrderMessageTests` (ưu tiên cùng listing + trả lời đúng hội thoại; chưa có → mở mới theo listing, nội dung trống 400), 2 test trang. 225 FE + 471 BE xanh.

## Deploy gói `20260929T073312Z` (commit `4a55209`, 2026-09-29) — OD.8 + OD.9
- Minsu "deploy đi". Không migration, không `--sync`. `/health` Healthy, 5 container healthy, 0 lỗi log API 15 phút; chunk `OrderDetailPage-*.js` có
  "Gửi Fulfillment" (OD.8) và `/conversation` (OD.9); `GET /api/orders/{id}/conversation` + `POST /api/orders/{id}/message` trả 401 khi chưa đăng nhập (đã đăng ký).
  Còn chờ: Minsu gửi thử một tin cho người mua **chưa có hội thoại** để xác nhận eBay nhận `send_message` kiểu mở mới (otherPartyUsername + LISTING).

## Dọn máy, gom về một thư mục (AI, Opus 5.5, 2026-10-10)
- Sáng 10/10 bốn worktree `-don-hang`, `-f1`, `-tin-nhan`, `-tin-nhan2` bị chuyển vào **trong** thư mục chính (git coi là hỏng) và
  `package-server-release.sh` không loại chúng → lần deploy sau sẽ đẩy 4 bản sao code lên VPS. Cả 4 nhánh đã ghép `main`, không có sửa dở →
  `git worktree repair` + `remove` (~1,4GB). Khóa dev `keys/token-encryption.key` của `-tin-nhan2` (khác khóa chính) giữ ở
  `keys/token-encryption.tin-nhan2-20260929.key`.
- Đồ cũ gom vào `_luu-tru/` (bàn giao Codex 31/08, `Ebay-Manager-Grok-handoff/DESIGN.md`, đề bài / prompt Codex `.txt` và gói review cũ từ Desktop).
  `Tool-Grok 2` → `Tool-Grok` (lối tắt `Desktop/Tool-Grok` chạy lại). `.gitignore`, `.dockerignore`, hai script đóng gói loại `_luu-tru/`,
  `Ebay-Manager-Grok-*/`, `Tool-Grok/`, `.agents/`, `skills-lock.json`. Đóng gói thử: 2,1MB, giống gói 29/09, 0 file lạ.
- Quy tắc mới: worktree đặt ở `.ai/worktrees/<mảng>` (xem `HANDOFF-UX-TUNG-TRANG.md` mục "Làm song song").

## TR.1 — Sản phẩm trending từ ZIK, phần 1: Amazon (AI, Opus 5.5, 2026-10-10 — ĐÃ GHÉP `main`, CHƯA DEPLOY)
- **Yêu cầu (Minsu):** nguồn sản phẩm trending, Amazon trước; dùng ZIK (tài khoản trả phí, rủi ro khóa tài khoản Minsu chịu); máy chủ tự kéo; tự quét theo lịch.
- **Nghiên cứu:** ZIK không có API công khai; repo GitHub `aqilix/zikanalytics` (PHP 2020) đọc HTML cũ, không còn chạy. ZIK hiện là SPA gọi API JSON
  `api.zikanalytics.com` (Bearer JWT 5 giờ + cookie). Hợp đồng đã kiểm trên tài khoản Minsu: `auth/login` (không captcha), `user/limits?tool=AutoPilot`,
  `DashboardInsight/TrendingProducts`, `AutoPilot/LoadScans`, `AutoPilot/loadScan`, `AutoPilot/StartScan` (body chụp đúng lệnh trang gửi; tốn 1 lượt, đã dùng 1/10).
  `auth/refresh` trả lại đúng token đang có (cùng `exp`) → không gia hạn. PicClick / WatchCount: `robots.txt` chặn bot → chỉ link tra tay.
  PA-API 5 đã ngừng (2026); Walmart Trending API ngừng 31/03/2025; eBay Merchandising (most watched) ngừng 2024, Finding API ngừng 02/2025.
- **Backend:** `Integrations/Zik/` (`ZikClient` typed HttpClient, cookie tự quản `UseCookies=false`, nhịp ≥ 2 giây/lệnh, 401 → đăng nhập lại một lần,
  giãn đăng nhập ≥ 1 giờ, sai mật khẩu → khóa tới khi bấm "Thử kết nối lại", đọc JSON chịu lỗi; không log token/cookie/mật khẩu). `Features/Trending/`
  (`ZikService` đồng bộ + tự quét + quét tay + kết nối lại; `TrendingQueryService` lọc / sắp / đếm / đổi trạng thái / cài đặt; `TrendingImportLinker` nối
  với luồng nhập extension; `DbZikSessionStore` mã hóa phiên bằng `ITokenProtector`). Migration `AddZikTrending` (3 bảng mới, không đụng bảng cũ).
  Hangfire `trending-zik-sync` `15 */6 * * *`, `trending-zik-autoscan` `30 2 * * *` (UTC). Cấu hình `ZIK_EMAIL` / `ZIK_PASSWORD` (đã thêm vào mẫu .env).
- **Quyền:** Kế toán 403; Nhân viên xem + đổi trạng thái; TeamAdmin/SystemAdmin thêm Đồng bộ ngay / Quét mới; SystemAdmin thêm cài đặt + kết nối lại.
- **Review (agent độc lập) → đã sửa:** lượt Autopilot đã tốn mà đọc lại danh sách lỗi thì trước không ghi `LastAutoScanAt`/audit (hôm sau quét lại) → nay
  ghi ngay khi ZIK nhận lệnh; `auth/refresh` trả HTML/204 làm kẹt phiên → nay quay sang đăng nhập, "Thử kết nối lại" xóa cả cookie; `ZikConnections` có thể
  sinh 2 dòng khi gọi đồng thời → Id cố định; phân trang thiếu khóa phụ (cả lượt cùng `LastSeenAt`) → `ThenBy(Id)`; URL từ ZIK lưu nguyên → link eBay tự dựng
  từ mã, link nguồn chỉ https thuộc amazon/walmart/aliexpress, ảnh chỉ https, ASIN sai dạng bỏ; lỗi DB khi đồng bộ không hiện lên trang → ghi `db_error`;
  tự quét bật sẵn sẽ tốn lượt trước khi kiểm phiên trình duyệt → **chờ 24 giờ sau lần đăng nhập ZIK đầu tiên** (`ConnectedSince`); lượt "ManusOps · …" luôn
  đánh dấu do app; lỗi phiên hiện nút "Thử kết nối lại"; FE không tải bảng 2 lần, giữ dữ liệu khi lọc, tìm sau 300ms, "x phút trước" tự nhích, đổi trang bỏ chọn.
- **Test:** +35 BE (`ZikClientTests` 14, `TrendingSyncTests` 6, `TrendingAutoScanTests` 8, `TrendingImportLinkTests` 2, `TrendingApiTests` 5) → 506 BE xanh;
  +10 FE (`TrendingPage.test.tsx` 7, `lib/trending.test.ts` 3) → 235 FE xanh; lint, `tsc -b`, build. Migration `20261010161625_AddZikTrending` (SQL đã sinh thử: 3 bảng mới).
- **Deploy (chờ Minsu nói "deploy"):** (1) Minsu chạy `./scripts/set-zik-login.sh` trên Mac (hỏi email + mật khẩu ẩn, ghi `ZIK_EMAIL`/`ZIK_PASSWORD` vào `/opt/ebay-manager/.env` qua SSH, kiểm bằng mã băm, sai thì trả .env cũ); (2) `./scripts/deploy.sh`
  (không cần `--sync`); (3) mở trang → "Đồng bộ ngay" → so với ZIK (Trending ~22 dòng, lượt 194845 ra 2 dòng); (4) **kiểm phiên ZIK trên trình duyệt của
  Minsu còn dùng được sau khi máy chủ đăng nhập** — nếu ZIK chỉ cho một phiên thì tắt tự đồng bộ và chọn cách khác.

## TR.2 — Sản phẩm trending phần 2: quét liên tục keyword / seller, Nên bán ngay, AI agent, Terapeak (AI, Opus 5.5, 2026-10-11 — ĐÃ DEPLOY 2026-10-11)
- **Minsu chốt (2026-10-11):** Grokbot / Muse chạy VPS Mỹ (AI tìm cách nối); quét **càng nhiều càng tốt**, liên tục; đề xuất agent do Admin hoặc seller
  được chỉ định duyệt; **đọc Terapeak được** bằng tài khoản eBay đã suspend "Sabo"; Marketplace Insights để sau. Duyệt thiết kế: "code 1 mạch… làm bảng
  thống kê, rank, dữ liệu tồn tại lâu dài, seller nhìn thấy là biết nên bán sản phẩm gì, keyword nào ngay".
- **Kiểm thực tế (chỉ đọc):** ZIK `categoryResearch/getCategoryResearch` + `CompetitiorResearch/ebay/store-search` **không tính lượt** (`user/limits` chỉ đếm
  AutoPilot / TurboScanner / EbayPe), cần **cookie phiên + Bearer** (thiếu cookie → 401). Ngách (77), seller nóng (16), sự kiện (23), bán chạy tuần (10).
  Terapeak: `POST ebay.com/sh/research/graphql` (UnifiedSearch) gọi lại được chỉ bằng cookie đăng nhập; **CSP eBay chặn trang gửi sang domain khác** → tra
  trong tab eBay, gửi kết quả bằng kênh khác (agent / service worker extension). Muse: máy ảo + cron + Python + trình duyệt IP Mỹ. Mẫu thật lưu ở
  `tests/EbayManager.Api.Tests/Fixtures/Zik/*` và `Fixtures/Terapeak/unified-search.json`.
- **Backend:** bảng `ResearchKeywords`, `ResearchSellers`, `ResearchRuns` (lịch sử, cột `Day` cho thống kê ngày, giữ vĩnh viễn), `AgentTasks` (khóa lạc quan
  `Version`), `ResearchDailyStats` (ảnh chụp số keyword nóng); cột mới ở `TrendingItems` (Score, PreviousSales, Sales7d, keyword gốc, đề xuất agent, người
  duyệt…), `ZikConnections` (cài đặt nhịp quét), `UserApiKeys.Kind` (Extension / Agent), `Users.CanReviewAgentProposals`. `ResearchRunner` (job
  `trending-research-tick` mỗi phút, cửa sổ 50 giây), `ResearchSources` (nạp từ ZIK sau mỗi lượt đồng bộ; job `trending-research-nightly` 19:00 UTC nạp cụm
  từ trong kho + bốc 50 keyword nguội quét lại), `ResearchScoring` (điểm 0–100), `TrendingItemStore` (ghi chung mọi nguồn: không trùng, nâng dòng chưa rõ nhà
  cung cấp), `AgentTaskService` (việc Terapeak tự tạo cho keyword nóng/ấm, việc tìm ASIN cho sản phẩm điểm ≥70 chưa có nguồn; giữ chỗ 20 phút, 3 lần lỗi thì
  dừng), `/api/agent/*` + hướng dẫn markdown `/api/agent/guide`, `/api/trending/research/*`, `/api/trending/agents`, `/api/trending/review`,
  `/api/trending/{id}/find-supplier`. Migration `20261011080216_AddTrendingResearch` (mặc định dòng cũ: khóa = Extension, nhịp 20 giây, trần 3.000; chỉ mục
  `lower("EbaySeller")`).
- **Quyền:** Kế toán 403; nhân viên xem, thêm keyword/seller, quét ngay keyword đang chạy, nhờ agent tìm nguồn; **duyệt đề xuất agent / tạm dừng / bỏ /
  bật lại** chỉ Admin hoặc nhân viên được bật "Cho duyệt AI"; khóa agent chỉ dùng `/api/agent` (không nhập / đăng gì); khóa extension chỉ nhận việc terapeak.
- **Giao diện:** 5 tab (Nên bán ngay · Sản phẩm · Keyword · Seller · AI agent), ngăn kéo chi tiết keyword (lịch sử lượt quét, sản phẩm tốt nhất), cài đặt
  nhịp quét (SystemAdmin), trang Thành viên có nút "Cho duyệt AI". Ảnh 15 trạng thái ở `releases/aven-shots/trending-research/` (1440 / 390 / tối / trống /
  nhân viên): không cuộn ngang trang, không nhãn bị cắt.
- **Extension 0.10.0:** công tắc "Tự tra Terapeak" (mỗi phút ≤3 việc, cách 10 giây, chạy GraphQL trong tab eBay, đăng xuất thì tự tắt). Phải nạp lại tay.
  **eBay chỉ nhận nguyên văn truy vấn UnifiedSearch của trang** (bản rút gọn → 502, đã thử) — extension và hướng dẫn agent dùng nguyên văn, chỉ đổi biến;
  lệnh extension đã chạy thật trên tài khoản "Sabo" (sherpa throw blanket: 2.239 bán / 921 seller / 90 ngày).
- **Review backend (agent độc lập) → đã sửa:** hai agent nhận trùng việc (thêm khóa `Version`), lượt quét vượt cửa sổ khi ZIK chậm, lỗi DB làm dừng cả máy
  quét (nay dời việc đó 1 giờ, 2 lần mới dừng), đếm thống kê ngày cộng dồn bị lệch khi chạy song song (nay đếm từ lịch sử), keyword nóng bị keyword agent chen
  lượt (ưu tiên 3), đề xuất sản phẩm khớp nhầm dòng / URL sai nhà cung cấp / mã dài 500, `since` lệch múi giờ 500, khóa extension mặc định bị 403, việc hết lượt
  thiếu thời điểm, nhân viên bật lại keyword/seller tạm dừng qua "Quét ngay", chưa ghi người duyệt khi đổi trạng thái / nhập từ đề xuất, thiếu chỉ mục.
- **Review lần 2 (giao diện + extension, agent độc lập) → đã sửa:** extension mở thêm tab ghim mỗi phút khi eBay đẩy sang trang đăng nhập (nay dùng lại
  đúng tab đã mở, tab ngoài `www.ebay.com` = đăng xuất → tự tắt); bị eBay giới hạn tốc độ / tab lỗi thì nghỉ 15 / 5 phút và **trả việc về hàng không tính
  lần thử** (`POST /api/agent/tasks/{id}/release` mới); trả kết quả đúng lúc việc hết hạn → 409 thay vì 500; "Xóa bộ lọc" / bỏ chip keyword để sót tham số
  trên URL; nút Back không đổi tab; đổi trạng thái một dòng vẫn còn trong lựa chọn; tab Seller đổi cỡ trang rơi vào trang trống; "Quét ngay" hiện ở keyword
  bị bỏ / chờ duyệt / tạm dừng (nhân viên).
- **Test:** BE 532 xanh (+26: `ZikResearchClientTests` 3, `ResearchScoringTests` 11, `ResearchRunnerTests` 6, `ResearchApiTests` 3, `AgentApiTests` 3);
  FE 242 xanh (`TrendingPage.test.tsx` 14 thay 7 cũ), lint, `tsc -b`, build; extension 43 xanh (+10). `has-pending-model-changes`: không.
- **Deploy (chờ Minsu nói "deploy"):** như TR.1 (cùng lượt: hai migration). Sau deploy: (1) Đồng bộ ZIK → kho tự nạp ngách / sự kiện / seller, máy quét chạy
  ngay (xem tab Nên bán ngay sau ~10 phút); (2) **kiểm lượt Category Research đầu tiên trên máy chủ ra số giống trình duyệt** (insulated tumbler ~1.500 bán /
  73 listing); (3) tạo khóa agent "Muse" (tab AI agent) → Minsu tự dán vào Muse + đăng nhập eBay research trong trình duyệt của Muse; (4) AI nhắn Muse
  theo mẫu spec §11 khi Minsu cho phép; (5) tùy chọn: cài extension 0.10.0 ở Chrome đăng nhập tài khoản "Sabo", bật "Tự tra Terapeak".

## TR.2b — ZIK chỉ giữ một phiên: máy chủ tự nhường phiên (AI, Opus 5.5, 2026-10-11 — ĐÃ DEPLOY)
- **Phát hiện khi deploy TR.1/TR.2:** máy chủ đăng nhập ZIK (17:27 VN) thì phiên ZIK trên trình duyệt bị đẩy ra; Minsu đăng nhập lại thì máy chủ bị đẩy ra.
  ZIK chỉ giữ **một phiên mỗi tài khoản**; token sống 5 giờ, `auth/refresh` không gia hạn.
- **Sửa:** token còn hạn mà bị 401 = có người đăng nhập nơi khác → máy chủ **nhường 3 giờ** (`ZikConnection.SessionYieldUntil`), mọi job bỏ qua ZIK,
  đồng bộ / quét tay trả 409 `zik_yielded`; SystemAdmin bấm "Lấy lại phiên ngay" (= Thử kết nối lại) để giành sớm. Banner xanh trên trang trending.
  Migration `20261011103447_AddZikSessionYield`. Đã thử thật: Minsu đăng nhập ZIK lúc 17:46 → máy chủ nhường tới 20:46; bấm lấy lại → quét tiếp.
- Minsu chốt (2026-10-11): **không dùng ZIK ở ngoài — máy chủ dùng trọn tài khoản**.

## TR.3 — Kéo thêm từ ZIK: Product Explorer, tìm hàng Amazon, Best Selling 48 giờ (AI, Opus 5.5, 2026-10-11 — ĐÃ DEPLOY)
- **Dò ZIK (đăng nhập thật, 2026-10-11):** hạn mức gói: Product Explorer (`EbayPe`) 100 lượt/kỳ, Autopilot 10, Turbo Scanner 10. **Gọi thẳng API không trừ lượt**:
  `POST productExplorer/ebay/search` (lật trang cũng không trừ; chỉ nút Search trên trang trừ 1), mỗi bộ lọc tối đa ~11 trang × 100, có bán 7/14/21/30 ngày,
  doanh thu, seller, cờ đang dropship Amazon US; `POST ThirdParty/FindItemOnAmazon?ebayId=&originalPrice=&isUK=false&isUS=true` → ASIN, giá, Prime, hết hàng,
  sao, lãi; `GET ZikPro/GetBestSellingItems?location=EBAY-US` → 500 listing bán chạy 48 giờ. `Dashboard/GetEbayTrends` chỉ là tổng thị trường 7 ngày — bỏ.
  Danh mục Explorer nhận **tên** (vd. "Home & Garden"); mã số không chạy. Keyword Explorer chạy khi không bật lọc Amazon.
- **Backend:** `CatalogRunner` + job `trending-catalog-tick` (mỗi phút, nhịp 12 giây, trần 3.000 lệnh/ngày riêng): xen kẽ (a) vòng **22 danh mục** mỗi ~20 giờ
  (lọc: đang dropship Amazon US, giá $min–max + bán ≥ min theo Cài đặt quét, loại VeRO/rủi ro) → `TrendingItems` nguồn `ZikExplorer`, ghi `ResearchRun`
  nguồn `ZikExplorer`; (b) **tìm hàng Amazon** cho sản phẩm chưa có mã nguồn (ưu tiên dòng ZIK đã biết dropship Amazon, rồi điểm): thấy → ASIN/giá/Prime/
  còn hàng (`SupplierFoundBy = ZIK`), đóng việc agent đang chờ; không thấy → 14 ngày tìm lại, sản phẩm điểm ≥70 mới giao agent. Đầu/cuối vòng kiểm lượt
  `EbayPe`: bị trừ thì **tự tắt Explorer**. Best Selling 48 giờ (theo lượt đồng bộ 6 giờ): keyword + sản phẩm giá hợp dropship, bỏ shop "…official".
  Hết hàng Amazon trừ 15 điểm; "Sản phẩm nên bán ngay" đưa dòng có nguồn còn hàng lên trước. Agent và ZIK ghi nguồn qua cùng `SupplierMatch`.
  **Khóa đăng nhập chung** (`LoginGate`) + `LoadFreshAsync`: job này đăng nhập thì job kia dùng lại token, không đá nhau (401 vì job khác vừa đăng nhập
  → dùng token mới, không nhường nhầm). Migration `20261011111904_AddZikExplorerCatalog` (ExplorerEnabled mặc định bật, chỉ mục `IX_TrendingItems_AmazonQueue`).
- **Giao diện:** thẻ "Máy chủ đang làm" (Nên bán ngay): keyword/seller, Explorer đang quét danh mục nào, tìm thấy hàng Amazon bao nhiêu hôm nay / còn chờ;
  tab Sản phẩm: nhãn **Prime** / **Amazon hết hàng**, "ZIK chưa thấy hàng Amazon", nguồn "Product Explorer" / "Bán chạy 48h" (đếm "/ 48 giờ"); Cài đặt quét
  có công tắc "Kéo Product Explorer mỗi ngày + tự tìm hàng Amazon".
- **Review (agent độc lập) → đã sửa:** hàng chờ tìm hàng Amazon xếp dòng Explorer lên trước nên sản phẩm keyword không bao giờ tới lượt (nay xếp theo
  điểm, cứ 2 lần tìm thì 1 lần dành cho dòng không đến từ Explorer; sản phẩm nóng vẫn giao agent ngay, ZIK thấy trước thì đóng việc agent); một trang lỗi
  làm kẹt vòng và dừng cả quét keyword (nay kho nghỉ riêng `CatalogPausedUntil`, trang lỗi 2 lần thì bỏ qua danh mục, lỗi từng sản phẩm thì thử lại sau
  1 ngày, 3 lỗi liền mới nghỉ 30 phút); kiểm lượt EbayPe muộn và có thể đổ nhầm khi Minsu tự bấm Search lúc máy chủ nhường (nay kiểm sau trang đầu + mỗi
  danh mục, lấy lại mốc sau khi nhường phiên, đọc lượt trước khi bắt đầu vòng); lưu cookie ghi cả token cũ đè token mới của job khác (nay chỉ ghi cookie,
  gia hạn không đè token hạn muộn hơn); Explorer thấy lại dòng keyword làm mất phần điểm keyword; NULL xếp đầu hàng chờ trên Postgres; "Quét hôm nay"
  đếm cả trang Explorer; nhãn "đang chờ tìm" sai.
- **Test:** BE 545 xanh (+`ZikCatalogClientTests` 3, `CatalogRunnerTests` 7, ZikClient 1); FE 244 xanh; `tsc -b`, lint. Migration `20261011111904_AddZikExplorerCatalog`.
- **Deploy 2026-10-11 19:31 VN:** vòng Explorer đầu chạy ngay (Home & Garden trang 1–2: 200 listing, 190 sản phẩm mới), lượt tìm hàng Amazon đầu thấy ASIN;
  kiểm lượt EbayPe sau trang đầu: không bị trừ (95 → 95). Lưu ý: lượt EbayPe đã giảm 98 → 95 trong lúc AI dò ZIK bằng trình duyệt (trước khi có Explorer
  của máy chủ) — nếu bộ kiểm thấy giảm trong vòng quét thì Explorer tự tắt.

## TR.3b — Giá Amazon có thời điểm + cập nhật mỗi ngày (AI, Opus 5.5, 2026-10-11)
- Minsu hỏi: tự tìm ASIN / link rồi thêm vào luôn, có giá cụ thể lúc lấy, cập nhật 1 ngày 1 lần. Tìm ASIN + link + giá đã có từ TR.3; thêm:
  `TrendingItem.SupplierPriceAt` (giá lấy lúc nào) + `SupplierPreviousPrice` (giá trước khi đổi), ghi ở mọi nguồn (đồng bộ ZIK, tìm hàng, agent, cập nhật).
- `CatalogRunner`: cứ 3 lần cho hàng Amazon thì 1 lần **cập nhật giá** hàng đã có ASIN (mỗi ~20 giờ; "Đã chọn" trước rồi điểm cao): ZIK trả đúng ASIN →
  giá / Prime / còn hàng mới, lãi + ROI tính lại theo giá mới; ZIK ghép hàng khác → giữ giá cũ kèm mốc cũ. Hết hàng tìm nguồn thì làm cập nhật giá.
- Giao diện: ô giá "↑ $1.50 · giá lúc 11/10 18:30"; thẻ Máy chủ đang làm thêm dòng "Giá Amazon". Migration `AddSupplierPriceHistory` (dòng cũ: mốc giá = lần thấy cuối).
- Test: BE 546, FE 244 xanh.
- **Điểm theo khả năng dropship (sau khi xem production):** bảng Sản phẩm đầy dòng 100 điểm chưa có nguồn (hàng tự làm thương hiệu, hàng ZIK tìm không có
  trên Amazon) vì công thức bỏ phần ROI khi chưa biết lãi. Nay ROI luôn tính: chưa rõ nguồn = 50%, ZIK tìm không có hàng Amazon = 0 và trừ thêm 10 (không còn
  "nóng"); có nguồn lãi tốt đứng đầu. Tính lại điểm toàn bộ khi API khởi động (`ResearchRescoreJob`) và mỗi đêm; lượt tìm không thấy cũng tính lại ngay.
- **Lưu ý vận hành:** deploy giết tiến trình đang giữ khóa job quét keyword → quét keyword nghỉ tối đa 10 phút (Hangfire tự bỏ khóa cũ), rồi chạy tiếp.

## TR.4 — Tự nhập "Đã chọn" vào Kho nguồn + nguồn Walmart (AI, Opus 5.5, 2026-10-11)
- Minsu: "ok làm tiếp đi, em làm của Walmart chưa?" → làm cả hai.
- **Tự nhập kho:** bấm **Chọn** sản phẩm đã có link Amazon US / Walmart → việc `import` (AgentTaskType.Import) gắn người bấm; **chỉ khóa extension của
  chính người đó** nhận (agent Muse/Grokbot 403) → extension 0.11.0 mở trang trong tab nền (≤2/phút, cách 20 giây), đọc như nút Import, nhập kho Dropship
  (`/api/source-products/import`), báo `complete {import:{productId}}` → máy chủ kiểm sản phẩm nguồn thuộc team của khóa rồi chuyển dòng sang **Đã nhập**
  (kể cả khi mã trên trang khác mã ZIK, vd. biến thể). Bỏ chọn → hủy việc còn chờ. Sản phẩm đã Chọn mà sau đó máy chủ mới tìm ra nguồn → tự xếp việc.
  Gặp trang kiểm tra người thật → extension dừng, trả việc (không tính lần thử), nghỉ 30 phút, báo trong popup; **không vượt qua**.
- **Walmart:** `thirdParty/FindItemOnWalmart?ebayId=` (dạng `result.item.asin / amazonTitle / amazonFormattedPrice / outOfStock` — suy từ bundle web ZIK,
  chưa chụp thật: lạ dạng thì coi như không thấy + log tên trường). Tìm nguồn: Amazon trước, không có thì Walmart; dòng Explorer dropship Walmart hỏi Walmart
  luôn. Explorer mỗi vòng 44 bước (22 danh mục × lọc dropship Amazon US / Walmart). Giá Walmart cập nhật mỗi ngày như Amazon.
- Giao diện: nhãn **Chờ nhập kho**, nút **Mở Walmart**, KPI "Chờ extension nhập kho" (tab AI agent), chữ "Amazon / Walmart". Extension 0.11.0 —
  `releases/manusops-importer-extension-v0.11.0-*.zip` (Minsu cài lại: chrome://extensions → Load unpacked / thay thư mục cũ).
- **Review (agent độc lập) → đã sửa:** (nghiêm trọng) extension báo xong bằng `productId` (id sản phẩm kho) trong khi máy chủ tìm sản phẩm nguồn → 404,
  việc chạy lại sau 20 phút và **nhập trùng 3 lần** — nay gửi `sourceProductId` (máy chủ nhận cả hai), báo xong lỗi thì đánh dấu thất bại không thử lại
  (sản phẩm đã vào kho), 409 = máy chủ đã tự gắn; việc vẫn chạy / vẫn gắn "Đã nhập" sau khi bỏ chọn hoặc đã nhập tay (nay lúc nhận việc kiểm dòng còn "Chọn"
  và chưa nhập, báo xong chỉ gắn khi còn "Chọn", nhập tay / tự gắn đóng mọi việc nhập kho đang mở, bỏ chọn hủy cả việc đang giữ chỗ); việc không có người
  chọn ai cũng nhận được (nay bắt buộc có người chọn); lệnh Walmart lỗi làm mất kết quả Amazon + làm kho nghỉ (nay coi như không thấy); một trang lỗi chặn
  hàng việc mãi (nay tính một lần thử); tab sót khi service worker bị dừng (đóng ở lượt sau); link nguồn dựng lại từ ASIN / mã Walmart (link ZIK có thể
  không có www); agent tìm được ASIN cho sản phẩm đã Chọn cũng xếp việc nhập; nhãn "Nhập kho (extension)" trong tab AI agent; dấu "!" tự xóa khi hết lỗi.
- Test: BE 552, FE 245, extension 50 xanh.

## TR.5 — Kéo thêm sản phẩm thắng: shop dropship từ Explorer + listing bán chạy 90 ngày của Terapeak (AI, Opus 5.5, 2026-10-11)
- Minsu: "làm tròn trách nhiệm crawl nhiều data sản phẩm winning về, cả ở ZIK và eBay, dropship từ Amazon, Walmart bán chạy".
- **Shop dropship (ZIK):** mỗi trang Explorer → tối đa 10 shop bán ≥20/30 ngày (đều đang dropship Amazon / Walmart theo bộ lọc) vào kho seller
  (nguồn `Explorer`, ưu tiên 3, ≤300 shop/ngày) → Competitor Research kéo listing bán chạy 7/14/30 ngày của từng shop (không tốn lượt).
- **eBay (Terapeak):** truy vấn nguyên văn, chỉ đổi biến `terapeakListingInput.limit` 10 → 50; extension 0.11.1 / agent gửi kèm `listings` (id, tên, ảnh, đã bán,
  giá) → máy chủ lưu ≤30 listing / keyword (bán ≥ min, giá trong khoảng) thành sản phẩm nguồn `Terapeak` (bán 90 ngày, gắn keyword) → tự tìm hàng
  Amazon / Walmart. Cần bật "Tự tra Terapeak" ở Chrome đăng nhập tài khoản research "Sabo" (hoặc Muse).
- Trần bộ kéo kho 3.000 → 5.000 lệnh/ngày; quét keyword nhịp 20 → 15 giây, trần 3.000 → 5.000 (đổi trong Cài đặt quét).
- Test: BE 552 (+ Terapeak listings, shop Explorer), FE 245, extension 51.


## TR.6 — Kéo kho đa luồng + Explorer chia khoảng giá + Walmart nhập bằng dữ liệu ZIK (AI, Opus 5.5, 2026-10-11)
- Minsu: "dữ liệu có cách nào làm đa luồng để nhanh và nhiều hơn" → "Ok làm trước đi, mai tài khoản khóa hay lỗi thì bảo anh"; "walmart.com bị chặn,
  tạm thời lấy dữ liệu trên ZIK"; "Amazon nhập zipcode US là đủ giá để đối chiếu".
- Đo trước khi làm (prod 14:30 UTC): lệnh ZIK 0,3–5 giây, máy chủ chỉ ~9 lệnh/phút (chờ nhịp tự đặt), 1 lần 429 / 3 giờ. Tìm nguồn là cổ chai
  (7.085 sản phẩm, mới tra 426); 59 dòng Walmart chưa tra lần nào vì đứng cuối hàng chờ — thử 3 dòng: 2 ra mã + giá Walmart (lệnh đúng).
- **Bộ điều tốc ZIK chung (`ZikPacer`)** cho mọi lệnh của tiến trình: bắt đầu 20 lệnh/phút, mỗi giờ êm +2 tới trần (mặc định 40, Cài đặt 10–60);
  ZIK trả 429 → giảm một nửa, mọi lệnh nghỉ 10 phút ("rate_limited" — luồng dừng sạch, không tính lỗi, không nghỉ 30 phút). Tốc độ ghi DB mỗi phút.
- **Kéo kho đa luồng:** mỗi phút các luồng Explorer · Amazon ×2 (một luồng ưu tiên sản phẩm keyword / shop / Terapeak, một luồng theo điểm) · Walmart
  (hàng chờ riêng) · Giá chạy song song, mỗi luồng một DbContext; không tìm trùng sản phẩm (claim); trần ngày chung 30.000 (Cài đặt 1.000–100.000),
  chỉ lượt ghi bộ đếm. Lỗi dồn 3 lần ở một luồng → kho nghỉ 30 phút như cũ.
- **Explorer chia 5 khoảng giá** ($10–20, 20–35, 35–60, 60–100, 100–150 trong khoảng cài đặt): ZIK trả ~1.100 listing / bộ lọc → mỗi danh mục lấy được
  tới ~5 lần; vòng 220 bước. Migration `AddParallelCatalog` bắt đầu vòng mới.
- **Walmart:** không giao extension (walmart.com chặn VN). Dòng Walmart "Đã chọn" có mã → `WalmartZikImporter` (mỗi phút, trước lượt kéo kho) nhập vào
  Kho nguồn của người chọn bằng dữ liệu ZIK (tên, giá, ảnh Walmart; team = team người dùng / khóa extension / team duy nhất); ghi việc import Xong /
  Thất bại (lý do, thử lại sau 1 ngày) ở tab AI agent.
- **Extension 0.11.2:** tự nhập Amazon đọc "Deliver to"; không phải zipcode Mỹ (vd "Vietnam") → dừng, trả việc, nghỉ 30 phút, nhắc đặt zipcode US (vd 10001).
  Đối chiếu tay 5 ASIN với zip 10001 (2026-10-11): giá ZIK khớp 1, lệch nhẹ 1 ($5,52 / $5,28), lệch 13% 1 ($33,38 / $28,99); 2 hàng ZIK báo hết thì
  Amazon cũng không có nút mua → giá chốt vẫn là giá extension đọc lúc nhập kho.
- Màn hình "Máy chủ đang làm": dòng Tốc độ ZIK (x/y lệnh/phút, kéo kho n/30.000, báo khi ZIK bắt nghỉ), Tìm nguồn tách Amazon / Walmart + hàng chờ Walmart.
- Sửa sau review: một luồng lỗi 3 lần liền chỉ dừng luồng đó (từ 2 luồng mới cho kho nghỉ 30 phút); bộ nhập Walmart chạy scope riêng + bỏ thay đổi dở
  khi lỗi (trùng SKU không làm hỏng lượt kéo kho), tự gắn dòng nếu linker lỗi (không nhập trùng); 401 chờ lần đăng nhập đang chạy xong rồi mới coi là
  bị chiếm phiên; điều tốc kiểm nghỉ lại sau khi chờ; lần nhập Walmart thất bại không hiện "Chờ nhập kho"; lý do dừng của luồng lỗi không bị che.
- Test: BE 562 (+ luồng song song chạy xen thật — bỏ claim thì test đỏ, hàng chờ Walmart riêng, 429 dừng mọi luồng, một / hai luồng lỗi, trần ngày chung,
  khoảng giá, bộ điều tốc + client từ chối khi nghỉ, nhập Walmart bằng ZIK), FE 246 (+1), extension 53.

## AI1 — AI Studio: title 3 phương án + mô tả, chọn dịch vụ AI (DeepSeek) (AI, Opus 5.5, 2026-10-11)
- Spec `docs/superpowers/specs/2026-10-11-ai-studio-design.md` (Minsu duyệt: DeepSeek, chọn được dịch vụ; template dùng chung kiểu thư viện cho AI2), kế hoạch
  `docs/superpowers/plans/2026-10-11-ai-studio-ai1-text.md`.
- **Chọn dịch vụ:** bảng `AiStudioSettings` (DeepSeek mặc định / OpenAI / Tùy chỉnh, model, hạn mức ngày 500). Khóa chỉ trong `.env`
  (`DEEPSEEK_API_KEY`, `OPENAI_API_KEY`, `AI_API_KEY`) — nhập bằng `./scripts/set-ai-key.sh deepseek|openai` (khóa ẩn, kiểm băm, khởi động lại API).
  `HttpAiTextClient` đọc dịch vụ đang chọn → mọi chỗ dùng AI (đề xuất khi nhập kho, SEO, trả lời khách, biến thể listing) dùng DeepSeek khi có khóa;
  chưa có khóa thì như cũ (heuristic).
- **Title:** `POST api/ai-studio/products/{id}/titles` — tối đa 10 keyword nóng khớp sản phẩm (≥ 60% từ của keyword có trong tên / thông số), AI viết 3
  phương án; máy chủ bỏ tên Amazon / Walmart / AliExpress / eBay / dropship, ký tự spam, từ viết HOA dài, cắt ≤ 80 ở ranh giới từ, cảnh báo thương hiệu
  hay bị VeRO không có trong dữ liệu gốc; mỗi phương án kèm keyword đã có / còn thiếu. Lưu làm đề xuất (`AiTitleOptionsJson`, `AiSuggestedTitle`).
- **Mô tả:** AI trả chữ có cấu trúc (giới thiệu, tính năng, hộp gồm); máy chủ tự dựng HTML (`p, h3, ul, li, table`) và escape mọi chữ, bảng thông số
  chỉ lấy item specifics đã có (AI không bịa). Lưu `AiDescriptionDraftJson`, `AiSuggestedDescription`.
- **Dùng:** `POST …/apply {title?, description?{intro, features, package}}` mới ghi Title / Description (+ HasUserEdits, AiAppliedAt, audit). Hạn mức ngày 429,
  chưa có khóa 400 kèm lệnh nhập khóa.
- **Giao diện** `/dropship/ai`: tab "Tiêu đề & mô tả" (danh sách + tìm / lọc, 3 thẻ title sửa được, đếm ký tự, keyword có / thiếu, sửa mô tả từng phần,
  xem trước đúng khung) và "Cài đặt AI" (dịch vụ, khóa đã có / chưa có + lệnh, model, hạn mức, đã dùng hôm nay). `/pod/ai` giữ trang cũ.
- Sửa sau review: bộ lọc liên hệ riêng cho AI Studio (số điện thoại chỉ dạng điện thoại — không xóa năm "2019-2024", dải model, MPN; thông số giữ nguyên
  sự thật); hạn mức ngày giữ chỗ nguyên tử (ExecuteUpdate có điều kiện); AI Studio không đè `AiSuggestedTitle/Description` của đề xuất lúc nhập kho,
  "Dùng" chỉ đánh dấu đã duyệt khi đề xuất nhập kho đã xong (như sửa tay); bỏ tên sàn / nhà cung cấp khỏi mô tả AI, từ chối khi người dùng tự gõ;
  từ HOA giữ nguyên nếu dữ liệu gốc viết vậy (NVIDIA…), "Amazon's"; keyword chỉ lấy Đang quét / Tạm dừng (không lấy đề xuất chưa duyệt);
  timeout AI 45 giây (2 lần thử < 120 giây nginx); giao diện: lỗi từng ô hiện rõ, đề xuất vừa viết còn khi quay lại sản phẩm, đổi dịch vụ xóa model cũ,
  radio / ô title tách nhãn; script khóa: `%q`, lỗi kiểm thì trả lại .env cũ.
- Test: BE 570 (+8 AI Studio), FE 252 (+6).

## AI1b — Dán khóa AI ngay trong Cài đặt AI (AI, Opus 5.5, 2026-10-22)
- Minsu: "API key anh có rồi, em tạo bảng anh điền đi" → AI Studio → Cài đặt AI có thẻ **Khóa API** (DeepSeek, OpenAI): ô mật khẩu, "Lưu khóa" / "Xóa khóa",
  nhãn "Đã có khóa (dán trong app / .env máy chủ)" + giờ lưu. Chỉ quản trị hệ thống.
- Máy chủ kiểm dạng, **gọi thử dịch vụ** (`GET /models`; 401 / 403 → báo sai, không lưu; lỗi mạng → lưu kèm "chưa kiểm được"), lưu **mã hóa**
  (ITokenProtector) trong `keys/ai-keys.json` cạnh khóa mã hóa token (quyền 600, ghi tạm rồi đổi tên; deploy không đụng `keys/`). Khóa dán trong app
  dùng trước khóa `.env`. Không trả khóa ra API, không ghi log / audit (audit chỉ ghi dịch vụ + kết quả kiểm). `scripts/set-ai-key.sh` vẫn dùng được.
- Test: BE 571 (+1: sai dạng / bị từ chối / lưu mã hóa / quyền tệp / không lộ qua API, audit / ưu tiên trước .env / xóa), FE 254 (+2).

## AI2 — AI Studio: thư viện template mockup kiểu Canva + ảnh main 1600×1600 trên VPS (AI, Opus 5.5, 2026-10-22)
- Minsu: "Nền trắng nhưng anh sẽ thêm vài template, badge nhỏ không sao, cho anh tự custom template như Canva" · "template dùng chung như thư viện,
  cho phép up template mới vào giống Canva" · "Ảnh trên VPS manusops.com".
- **Thư viện template (dùng chung)** `MockupTemplates`: 6 mẫu có sẵn (Trắng trơn mặc định, Badge Free Shipping, Ruy băng Fast & Free, Badge tròn Best Seller,
  Thanh chữ dưới, Viền mảnh) — chỉ nhân bản; template tự tạo: sửa / xóa (người tạo hoặc Admin), đặt mặc định (Admin), xuất / nhập `.json`.
  **Tải PNG từ Canva** (1600×1600 nền trong) → thành template: PNG phủ trên, ô ảnh sản phẩm bên dưới. **Thư viện ảnh** `MockupAssets` (logo, badge;
  PNG / JPG / WebP ≤ 8 MB, máy chủ đọc lại thành PNG ≤ 1600 px, bỏ metadata).
- **Trình sửa** (Konva 10.7.1 + react-konva 19.2.7): khung 1600×1600, lớp ô sản phẩm / chữ (6 font mở: Inter, Montserrat, Poppins, Roboto Condensed,
  Bebas Neue, Oswald; cỡ, đậm, màu, nền, bo góc, đệm, căn) / hình (chữ nhật, tròn, ruy băng; màu, viền) / ảnh; kéo, đổi cỡ, xoay, thứ tự lớp, ẩn, khóa,
  nhân bản, xóa, căn giữa, hoàn tác / làm lại (gõ liên tục = 1 bước), phím mũi tên / Delete; lưu kèm ảnh thu nhỏ. Máy chủ kiểm thiết kế (≤ 64 KB, ≤ 40 lớp,
  đúng 1 ô sản phẩm, màu #RRGGBB(AA), font trong danh sách, ảnh chỉ từ /media của app).
- **Ảnh main**: chọn sản phẩm → ảnh gốc (máy chủ tải chống SSRF, **cắt viền trắng**, báo khi ảnh gốc không nền trắng) → template → xem trước →
  "Dùng làm ảnh chính": trình duyệt xuất đúng 1600×1600 JPEG (xem sao xuất vậy), máy chủ kiểm kích thước, ghi lại JPEG q90 sạch vào
  `media/mockups/yyyy/MM/{guid}.jpg`, thêm ảnh đầu (Processing = Mockup — eBay đăng được, xử lý ảnh / AI ảnh chính không đè), ảnh gốc lùi xuống; dựng lại
  thì thay (xóa tệp cũ); "Bỏ mockup" trả ảnh gốc về. Template có chữ / hình hiện nhãn "eBay có thể nhắc".
- **VPS**: `./media:/app/media` (api chạy root), nginx `/media/` (GET / HEAD) → api phục vụ tệp tĩnh (chỉ .jpg / .png, cache 30 ngày, nosniff); deploy
  `rsync --exclude=media/`, gói phát hành bỏ `media/` máy dev. URL ảnh chính: `PUBLIC_URL` hoặc gốc yêu cầu (https://manusops.com).
- Đã thử trên trình duyệt (trang thử tạm, không commit): 6 template vẽ đúng, xuất 1600×1600 JPEG ~50 KB, chọn / sửa chữ / kéo / đổi cỡ / hoàn tác / thêm ruy
  băng chạy đúng; sửa badge "Best Seller" bị cắt chữ, ruy băng mới nằm trong khung.
- Test: BE 576 (+5 template / kiểm thiết kế / thư viện ảnh / cắt viền / gắn-bỏ mockup + tệp phục vụ), FE 265 (+6 mô hình template, +5 hai tab).

- **Sửa sau review AI2:** `.gitignore` "media/" (macOS không phân biệt hoa thường) đã bỏ sót `Integrations/Media/MediaStore.cs` khỏi commit → neo `/media/`;
  cắt viền chỉ đọc đĩa với ảnh Mockup máy chủ tự lưu (URL khác luôn tải qua ImageDownloader — trước đó URL "https://x/media//dev/zero" đọc được tệp bất kỳ);
  đường dẫn media chỉ nhận dạng app tự đặt (thư mục / tên chữ số - _, .jpg / .png); ảnh trong template chỉ URL tương đối /media; xóa tệp sau khi DB lưu xong;
  trần ảnh mockup = 12 (UrlSafety); listing ghim thứ tự ảnh: mockup mới lên đầu, mockup cũ bị bỏ; TeamAdmin không sửa / xóa template / ảnh / mặc định
  của người khác (thư viện toàn hệ thống — chỉ người tạo hoặc quản trị hệ thống); kiểm kích thước ảnh từ header trước khi giải mã, trần 25 MP; giới hạn
  150 lệnh ảnh / phút / IP; lớp khóa (khung Canva) không bắt chuột → kéo được ô sản phẩm bên dưới; xuất ảnh chờ đủ ảnh lớp (không ra ô xám);
  hoàn tác / làm lại không gộp nhầm; phím tắt tạm ngưng khi hộp chọn ảnh mở (Esc đóng); deploy không nén media vào bản sao lưu mã; .dockerignore media;
  vite proxy /media.

## AI3 — AI Studio làm hàng loạt (AI, Opus 5.5, 2026-10-22)
- **Chữ:** tick tối đa 50 sản phẩm → "AI viết cho N sản phẩm" (title / mô tả) → lô chạy nền (Hangfire, ~2 giây / sản phẩm; kiểm hạn mức trước khi xếp lô;
  hết hạn mức / chưa có khóa giữa chừng thì dừng, phần còn lại ghi lý do; hủy được) → thẻ "Lô AI hàng loạt" (tiến độ tự cập nhật) → "Duyệt & dùng":
  bảng mỗi dòng phương án 1 chọn sẵn, sửa được, bỏ tick dòng không muốn, chọn dùng mô tả AI → "Dùng tất cả đã chọn" (lỗi dòng nào báo dòng đó).
- **Ảnh:** tick sản phẩm + chọn template → "Dựng ảnh main cho N sản phẩm": trình duyệt lần lượt cắt viền ảnh gốc đầu tiên, dựng 1600×1600, gửi lên làm ảnh
  chính; sản phẩm không có ảnh gốc / lỗi ghi riêng; dừng được.
- **Sao lưu:** `vps-backup.sh` (2 giờ sáng) thêm `media.tar.gz` (giữ 7 bản gần nhất) và `keys/ai-keys.json`.
- Test: BE 582 (+3 lô, +3 sửa AI2), FE 268 (+3 hàng loạt).

## DRX1 — Ghi công theo người làm listing + Việt hóa thuật ngữ (AI, Opus 5.5, 2026-10-23)
Từ buổi xem DoctorX (`docs/DOCTORX-COMPETITOR-AUDIT.md`, mục 23/10). Minsu chọn: ghi công theo người làm listing, Việt hóa thuật ngữ, giữ chữ "Listing".

- **Ghi công:** `ListingAttribution`: dòng đơn → listing cùng cửa hàng.
  - Khớp theo mã item eBay (`ItemId` = `Listing.EbayListingId`); không có thì theo SKU (SKU listing hoặc SKU biến thể, không phân biệt hoa thường).
  - Đơn nhiều dòng tính cho người làm dòng có giá trị lớn nhất.
  - Không nối được → "Chưa rõ người làm".
- **Báo cáo nhân viên** (`GET api/analytics/staff`):
  - thêm cột Listing đã tạo, Đơn từ listing của mình, Doanh thu listing của mình;
  - thêm số đơn chưa rõ người làm;
  - cột cũ đổi tên "Doanh thu cửa hàng được giao".
  - Trả về dạng `{ rows, orders, unattributedOrders, unattributedRevenue }`.
- **P&L:** thêm nhóm "Người làm listing" (`groupBy=creator`), không trừ phí cửa hàng (giống nhóm theo người phụ trách); "Nhân viên" đổi tên "Người phụ trách đơn".
- **Tổng quan:** bảng "Nhân viên nổi bật" tính đơn và doanh thu theo người làm listing (trước đây theo người phụ trách đơn, phần lớn chưa gán); "Unknown" → "Người dùng đã xóa".
- **Thuật ngữ:**
  - Settlement → Quyết toán; Payout → Tiền về; COGS → Giá vốn;
  - SLA → Hạn trả lời / Hạn gửi; Crawler → Thu thập sản phẩm (crawl → thu thập); Sẵn sàng listing → Sẵn sàng đăng;
  - Template → Mẫu (Mẫu listing, Thư viện mẫu, Mẫu ảnh chính); Seller → Người bán; AI agent → Trợ lý AI;
  - Refresh token / Token → Kết nối eBay; Shop → Cửa hàng; "#item" → mã item; "Hoạt động gần nhất" (thực là lần đăng nhập) → "Đăng nhập gần nhất".
- **Chưa làm (Minsu chưa chọn):**
  - Cột "Token hết hạn" ở trang Cửa hàng vẫn đọc access token (sống khoảng 2 giờ) nên gần như luôn báo "sắp hết hạn".
  - Cảnh báo "đơn quá hạn" tính theo tuổi đơn, không theo `ShipByDate`.
- Test: BE 583 (+1 ghi công: mã item, SKU chữ thường, SKU biến thể, đơn hai dòng, ngoài app; sửa test Tổng quan theo quy tắc mới), FE 268 (P&L nhóm theo người làm listing).

## SEC1 — Vá tạm lỗi bảo mật ImageSharp + Pkcs (AI, Opus 5.5, 2026-10-23)
- `dotnet build` báo NU1903 / NU1902: SixLabors.ImageSharp 3.1.11 (GHSA-j3p4-wp97-rph4, GHSA-j9gm-c75j-xc9q, GHSA-jjfr-hcj7-qf5w, GHSA-gwg2-r3hj-4w44,
  GHSA-wmxv-xphr-5c9g) và System.Security.Cryptography.Pkcs 9.0.0 (GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7).
- **Vướng:** bản ImageSharp đã vá (3.2.0 backport, 4.1.2+) có bước kiểm khóa Six Labors lúc build — Debug chỉ cảnh báo, **Release lỗi** ("No Six Labors
  license found"), Dockerfile VPS build Release → deploy hỏng. 3.1.12 không đòi khóa nhưng chưa vá. Minsu chọn vá tạm, sẽ xin khóa Community (miễn phí
  khi doanh thu < 1 triệu USD/năm, licensing.sixlabors.com, khóa có hạn).
- **Đã làm:** ImageSharp 3.1.12; mọi chỗ giải mã (`MockupImages`, `ImageNormalizer`) qua `SafeImageFormats.Decoder`: chỉ PNG / JPEG / WebP (bỏ TIFF, BMP,
  GIF, TGA… — bộ giải mã TIFF 3.1.x có lỗi ghi tràn GHSA-jj3q-cwqj-842r, GHSA-v76p-62qx-wwq2) và chỉ khung đầu (ảnh động không vượt trần pixel).
  Ảnh nhà cung cấp dạng GIF / BMP giờ báo "không xử lý được". Pkcs ghim 10.0.13 (bắc cầu từ EF Core Design) → hết 2 cảnh báo.
- **Còn lại:** 5 cảnh báo ImageSharp vẫn hiện (không tắt). Không dùng HistogramEqualization / ghi TIFF nên GHSA-j3p4, j9gm, jjfr không chạm tới; lỗi ICC
  (GHSA-gwg2, moderate) và các sửa trong bộ giải mã PNG / WebP / EXIF chỉ có ở bản mới.
- **Việc kế tiếp khi có khóa:** lên 4.1.3 (code API build được không sửa; 4 dòng test đổi `new Image<Rgba32>(w, h, Color)`), đưa khóa vào build Docker
  qua secret trên VPS (`SixLaborsLicenseKey`, không ghi vào git), nhớ gia hạn khóa.
- Test: BE 591 (+8: TIFF / BMP / GIF / TGA bị từ chối ở mockup và ảnh nhà cung cấp, PNG / JPEG / WebP vẫn chạy, ảnh động chỉ đọc khung đầu).
