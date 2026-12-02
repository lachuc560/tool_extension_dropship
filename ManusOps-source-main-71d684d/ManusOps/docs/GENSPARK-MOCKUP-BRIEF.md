# Hướng dẫn cho Genspark vẽ lại mockup từng trang ManusOps (2026-09-05)

Cách làm: **Genspark là nhà thiết kế, không viết code app.** Mỗi trang Genspark giao **một file HTML tĩnh** (CSS nằm trong file, không
framework, dữ liệu giả giống thật). Minsu chọn phương án, lưu vào `releases/genspark-ref/<ten-trang>/` (ngoài Git, cạnh DoctorX), rồi AI
ghép vào code thật bằng component và token sẵn có, giữ nguyên dữ liệu, quyền và test. Làm **từng trang một**, trang sau chỉ bắt đầu khi trang
trước đã ghép và Minsu ưng.

## 0. Việc Minsu làm trước khi giao mỗi trang
1. Chụp trang đó trên `https://manusops.com` (dữ liệu thật, 1440px), che tên người mua nếu có.
2. Dán cho Genspark: **mục 1 (quy tắc chung)** + **mục của trang đó** + ảnh chụp + 1–2 ảnh DoctorX cùng loại trong `releases/doctorx-ref/` nếu có.
3. Yêu cầu 2 phương án, chọn 1, gửi file HTML cho AI kèm câu "ghép trang X theo mockup này".

## 1. Quy tắc chung — dán nguyên khối này vào mọi lần giao

```
Bạn là nhà thiết kế giao diện cho ManusOps, phần mềm nội bộ quản lý bán hàng eBay cho đội 5–20 nhân viên Việt Nam. Hãy vẽ lại
MỘT trang theo mô tả bên dưới thành một file HTML tĩnh duy nhất (CSS nội tuyến trong <style>, không dùng framework, không JS ngoài
việc mở/đóng tab), kích thước 1440px, có dữ liệu giả giống thật bằng tiếng Việt.

GIỮ NGUYÊN, KHÔNG VẼ LẠI: thanh bên trái (sidebar) và thanh trên (header) — chỉ vẽ phần nội dung trang bên phải, rộng 1440−240 = 1200px.
Nếu cần bối cảnh, vẽ sidebar mờ đơn giản, không tốn công vào đó.

Hệ màu và chữ bắt buộc (không tự đổi):
- Nền trang #f6f8fb; thẻ/bảng nền #ffffff, viền #e2e8f0, bo góc 12px, bóng rất nhẹ.
- Chữ chính #0f172a, chữ phụ #334155, chữ mờ #58677d, chữ placeholder #94a3b8.
- Màu chủ đạo xanh dương #2f63d7 (nền nhạt #edf3ff, chữ trên nền nhạt #2858bd). Chỉ dùng cho hành động chính và mục đang chọn.
- Trạng thái: xanh lá #247a54 (nền #e9f7f0) = tốt/đã xong; hổ phách #9a620f (nền #fff6df) = chờ/cần xem; đỏ #b43c4b (nền #fff0f2) = lỗi/quá hạn.
- Font: Inter cho chữ, Plus Jakarta Sans cho tiêu đề và số lớn, JetBrains Mono cho mã đơn/SKU/số tiền trong bảng.
- Cỡ chữ bảng 13px, chữ phụ 12px, tiêu đề trang 22px. Số tiền canh phải, đơn vị USD dạng $1,234.56.

Nguyên tắc bố cục (gu của chủ dự án, tham chiếu app DoctorX và eBay Seller Hub):
- BẢNG DÀY: nhiều dòng trên một màn, hàng cao 44–48px, ảnh sản phẩm 40px, không thừa khoảng trắng. Cột quan trọng nhất bên trái.
- Mỗi hàng phải đọc được ngay: trạng thái bằng viên (pill) có màu, tiền bằng font mono, ngày dạng "05/09 14:20" hoặc "2 giờ trước".
- Thẻ số liệu (KPI) trên đầu trang: 4–5 thẻ, mỗi thẻ có nhãn nhỏ, số lớn, dòng phụ giải thích, không có biểu đồ mini nếu không cần.
- Hành động chính (nút xanh) chỉ một trên trang; hành động nguy hiểm (đăng eBay, kết thúc listing, xóa) phải có hộp xác nhận.
- Mọi bảng đều có: ô tìm kiếm, bộ lọc dạng chip, tab trạng thái có số đếm, phân trang cuối bảng, ô tick chọn nhiều + thanh thao tác hàng loạt.

BẮT BUỘC vẽ đủ 4 trạng thái cho vùng dữ liệu chính (đặt 4 khung nhỏ dưới cùng hoặc 4 tab trong file): đang tải (skeleton),
rỗng (có hướng dẫn bước tiếp theo), lỗi (banner đỏ + nút thử lại), có dữ liệu.

KHÔNG: chữ tiếng Anh trên giao diện (trừ tên riêng như eBay, SKU, POD, Dropship, Cloudflare), ảnh minh họa trang trí, gradient sặc sỡ,
biểu tượng cảm xúc, thêm tính năng ngoài mô tả, đổi tên mục hay luồng thao tác.
Ghi chú thiết kế ở cuối file: vì sao chọn bố cục này, phần nào khác bản hiện tại và tại sao.
```

## 2. Thứ tự làm và mô tả từng trang

Thứ tự: **A Đơn hàng → B Chi tiết đơn → C Tin nhắn → D Tổng quan → E Sản phẩm → F Listing → G Phân tích → H Tài chính → I Chi tiết sản phẩm
→ J Lịch sử crawl → K Mẫu listing → L Cửa hàng + Sức khỏe tài khoản → M Công việc → N Cài đặt, Thành viên, Team, Cảnh báo, Nhật ký → O Đăng nhập.**
Lý do: A–C là nơi nhân viên ở cả ngày; D–H là nơi chủ nhìn số; phần còn lại ít dùng.

### A. Đơn hàng (`/orders`)
- Ai dùng: nhân viên xử lý đơn, cả ngày. Đồng bộ eBay mỗi 5 phút; trạng thái nội bộ do người cập nhật, sàn báo đã gửi thì tự tiến.
- KPI: Chưa kéo đơn · Đang sản xuất · Chờ gửi (kèm quá hạn) · Đã gửi hôm nay · Tiền eBay đang giữ.
- Tab trạng thái có số: Tất cả · Chưa kéo đơn · Đã kéo đơn · Đang sản xuất · Đã gửi hàng · Đã xong. Lọc chip: Cửa hàng, Người phụ trách, Hạn gửi.
- Cột bảng (giữ đúng thứ tự): ô tick · Ảnh 40px + Tiêu đề + SKU (2 dòng, cắt …) · Mã đơn + Người mua (mono, ZIP đủ) · SL · Tổng tiền · Phí eBay · **Thực nhận** (kèm cờ "eBay giữ tiền" hổ phách nếu có) · Trạng thái (pill) + dòng phụ chỉ khi cần ("Chưa nhận việc" cam) · Hạn gửi ("Còn 1 ngày" / "Quá hạn 2 ngày" đỏ / "Đã gửi" / "Đã hủy") · Ngày đặt · nút hành động (Đã kéo đơn / Bắt đầu SX / Đã gửi).
- Thanh hàng loạt khi tick: Gán người phụ trách · Đã kéo đơn (kèm ghi chú) · Xuất CSV. Ngăn xem nhanh bên phải khi bấm một dòng: ảnh lớn, 3 dòng tiền (tổng · phí · thực nhận), hoàn tiền tách riêng, tracking, nút mở chi tiết.
- Chưa ổn hiện tại: dòng phụ trạng thái đôi khi thừa; cột nhiều nên chữ nhỏ; cần cách nhìn rõ đơn quá hạn nhất.

### B. Chi tiết đơn (`/orders/:id`)
- Bố cục kiểu eBay Seller Hub: cột trái 2/3 gồm khối Sản phẩm (ảnh, tiêu đề, SKU, item eBay, SL, giá), khối Tiền (Tổng · Phí eBay · Phí quảng cáo · **Thực nhận**; hoàn tiền tách 3 dòng: đã hoàn khách, phí được trả lại, chênh lệch), khối Giao hàng (tracking, hãng, ngày gửi, địa chỉ chỉ tên + ZIP), khối Lịch sử (audit: ai, làm gì, lúc nào — có cả "hệ thống" khi sàn tự tiến).
- Cột phải 1/3: Trạng thái nội bộ + nút chuyển bước (Đã kéo đơn kèm ghi chú và ngày/người kéo), Người phụ trách + nút "Giao cho tôi", Ghi chú nội bộ, Tin nhắn với người mua (link sang Tin nhắn), Việc liên quan.
- Trạng thái đặc biệt phải có mẫu: đơn bị hủy, đơn hoàn tiền toàn bộ, đơn eBay đang giữ tiền.

### C. Tin nhắn (`/inbox`)
- Ba cột kiểu eBay Messages: trái danh sách hội thoại (tab Người mua · Từ eBay; ô lọc Tất cả/Chờ phản hồi/Chưa đọc/Của tôi/Đang chờ khách/Hoàn tất có số; mục = tên khách hoặc tiêu đề thư eBay, dòng phụ "eBay · cửa hàng", chấm chưa đọc, giờ); giữa là hội thoại (bong bóng khách trái, cửa hàng phải kèm tên người gửi và giờ, mốc ngày Hôm nay/Hôm qua/dd/mm/yyyy; ảnh và tệp khách gửi hiện dạng thumbnail; ghi chú nội bộ màu vàng nhạt khác hẳn tin gửi khách); phải là thông tin: SLA còn bao lâu (12 giờ từ tin khách gần nhất), Người phụ trách + Giao cho tôi, HỘI THOẠI (item, cửa hàng), ĐƠN GẦN NHẤT của khách, nút Tạo việc từ thư.
- Thư eBay hệ thống có cột phải riêng: THƯ NÀY (loại, cửa hàng nhận, nhận lúc), XỬ LÝ.
- Ô soạn tin: mẫu trả lời nhanh (macro), đính kèm, nút Gửi; cảnh báo khi hội thoại không trả lời được (thư hệ thống).
- Chưa ổn: cột trái chật khi tên khách dài; chưa có cách nhìn nhanh hội thoại sắp quá SLA.

### D. Tổng quan (`/dropship` và `/pod`, cùng bố cục)
- Cho chủ và trưởng nhóm. Bộ lọc trên cùng: kỳ 7/30/90 ngày, cửa hàng, nhân viên.
- KPI: Đơn mới · Doanh thu · Lợi nhuận ròng (kèm % so kỳ trước) · Giá trị đơn TB · Tỷ lệ gửi đúng hạn · Listing đang bán · Listing lỗi · Tin chưa trả lời.
- Biểu đồ đường Doanh thu & Lợi nhuận theo ngày (đường nét đứt cho lợi nhuận), cột Đơn theo ngày. Phễu: crawl → sản phẩm → listing nháp → đã đăng.
- Khối "Cần làm ngay": đơn quá hạn, tin quá SLA, listing lỗi, token cửa hàng sắp hết hạn — mỗi dòng có link.
- Hai kho POD/Dropship đổi bằng công tắc ở sidebar; trang không cần nhắc lại.

### E. Kho sản phẩm (`/dropship/products`, `/pod/products`)
- Bảng: ô tick · Ảnh + Tiêu đề + SKU · Nguồn (chip AliExpress/Amazon/Walmart/Zoro/Staples/eBay; POD thêm loại 2D/3D/Poster) · Giá bán / Giá vốn (dấu · khi chưa có giá vốn) · Ảnh (đã lên Cloudflare x/y) · Nội dung AI (Đang xử lý/Sẵn sàng/Lỗi) · Mẫu đang áp · Trạng thái (Nháp/Sẵn sàng/Lưu trữ) · Cập nhật.
- Thanh hàng loạt: Đổi giá (theo %, ±$, đặt bằng) · Tìm & thay thế (có xem trước) · Áp dụng mẫu · Chọn cửa hàng & tạo listing nháp (panel: tick cửa hàng, mỗi cửa hàng chọn vị trí kho + 3 chính sách, phép tính "n sản phẩm × m cửa hàng = k listing nháp", kết quả từng cặp).
- Lọc chip: Nguồn, Trạng thái AI, Loại POD.

### F. Listing (`/dropship/listings`, `/pod/listings`) — vừa làm lại 2026-09-05, ưu tiên vẽ đẹp hơn nhưng giữ luồng
- KPI: Tổng · Đã đăng · Bản nháp · Bị lỗi · Đã kết thúc. Tab trạng thái có số. Lọc: Cửa hàng.
- Bảng: ô tick (chỉ Nháp/Lỗi tick được) · Ảnh + Tiêu đề (2 dòng) · SKU · Cửa hàng · Giá · SL · Trạng thái · **Kiểm tra** (Sẵn sàng xanh / "Thiếu: Danh mục, Mô tả" đỏ, hover ra đủ) · eBay ID · Chi tiết / Đăng / Thử lại.
- Thanh hàng loạt: "Đã chọn N" · Kiểm tra N · Đăng N lên eBay (nút xanh; nếu Production thì đỏ) · Bỏ chọn. Hộp xác nhận nêu số listing, cửa hàng, cảnh báo Production.
- Form tạo nháp (mở dưới bộ lọc): Sản phẩm, Cửa hàng, ID danh mục lá + khối **Gợi ý danh mục** (ô từ khóa + nút + danh sách danh mục kèm đường dẫn để bấm chọn), Vị trí kho, 3 chính sách.
- Chi tiết listing: thông tin, nhật ký thao tác với eBay (mã lỗi nguyên văn), nút Đăng/Thử lại/Sửa giá-SL/Kết thúc.

### G. Phân tích (`/analytics`)
- Tab pill: Tổng quan · Sản phẩm nổi bật · Khu vực. Lọc: kỳ 7/30/90, cửa hàng.
- Tổng quan: 4 thẻ (Doanh thu · Lợi nhuận ròng kèm chip "Phủ 72%" chỉ khi thiếu giá vốn/phí · Đơn hàng · Thực nhận), biểu đồ đường Doanh thu & Lợi nhuận, cột Ngày bận rộn nhất.
- Sản phẩm nổi bật: bảng ảnh + tiêu đề, SKU/#item, số đơn, doanh thu, thực nhận. Khu vực: bảng bang (mã bang chip), số đơn, doanh thu, dòng "Không xác định".
- Tham chiếu DoctorX tab Phân tích. Sau này thêm tab Theo kênh, Nhân viên — để chỗ tab nhưng chưa vẽ nội dung.

### H. Tài chính (`/finance`)
- Tab: Settlement · Lãi lỗ · Giá vốn · Payout. Lọc: kỳ, cửa hàng, nhóm theo (cửa hàng / kênh / nhân viên).
- Settlement: bảng giao dịch eBay (loại, mã đơn, số tiền, phí, trạng thái ghép: Đã ghép/Cần xem/Chi phí cửa hàng), nút Đồng bộ ngay.
- Lãi lỗ: banner độ phủ ("Số liệu đang cao hơn thực tế, chỉ 72% đơn có giá vốn"), thẻ Doanh thu · Phí sàn · Phí ship sàn · Giá vốn · Phí cửa hàng · Lợi nhuận ròng (kèm chip Phủ), bảng theo nhóm với dòng "Tất cả" cố định cuối bảng, dòng "Chi phí cửa hàng" xám nghiêng khi nhóm theo kênh, nút Xuất CSV.
- Giá vốn: độ phủ + danh sách SKU thiếu giá vốn xếp theo doanh thu, ô nhập giá vốn có hiệu lực từ ngày.
- Payout: danh sách payout eBay, số tiền, ngày, số giao dịch, trạng thái.

### I. Chi tiết sản phẩm (`/dropship/products/:id`)
- Trái: ảnh lớn + dải ảnh nhỏ (kéo sắp xếp, đánh dấu ảnh chưa lên Cloudflare), tiêu đề (đếm ký tự/80), mô tả, thuộc tính (bảng Tên=Giá trị, đánh dấu thuộc tính bắt buộc còn thiếu), biến thể (chỉ xem).
- Phải: giá bán/giá vốn/SL, mẫu đang áp, gợi ý AI (tiêu đề/mô tả/thuộc tính: nút Áp dụng từng phần, nguồn AI), trạng thái xử lý ảnh/AI với nút Thử lại, link snapshot crawl gốc, nút Tạo listing nháp.

### J. Lịch sử crawl (`/dropship/source-products`)
- Bảng snapshot từ Extension: ảnh, tiêu đề, nguồn, giá nguồn + tiền tệ (cảnh báo VND), số ảnh/thuộc tính/biến thể, người crawl, lúc, trạng thái (đã tạo sản phẩm / trùng), nút mở sản phẩm. Chi tiết snapshot: dữ liệu thô chỉ đọc.

### K. Mẫu listing (`/dropship/templates`, `/pod/templates`)
- Bảng mẫu: tên, (POD: loại 2D/3D/Poster), mẫu tiêu đề, danh mục mặc định, số sản phẩm đang dùng, trạng thái, Sửa/Tắt.
- Form: tên, loại POD (chỉ POD), danh mục eBay mặc định + khối Gợi ý danh mục, mẫu tiêu đề, mẫu mô tả (biến {{title}} {{sku}} {{description}} {{kind}}), thuộc tính mặc định (Tên=Giá trị), đang hoạt động.

### L. Cửa hàng (`/ebay-accounts`) và Sức khỏe tài khoản (`/account-health`)
- Cửa hàng: thẻ mỗi cửa hàng (tên, seller ID, môi trường Sandbox/Production, trạng thái Active/Cần kết nối lại, hạn token, lần đồng bộ cuối, nhân viên được phân công), nút Kết nối eBay (mở link ở hồ sơ Chrome khác — có ô chọn), Đồng bộ ngay, Kết nối lại.
- Sức khỏe: bảng cửa hàng × (token còn x ngày, lỗi đồng bộ liên tiếp, tiền eBay đang giữ, đơn quá hạn) với màu cảnh báo.

### M. Công việc (`/my-work`)
- Danh sách việc bàn giao giữa Support / Fulfillment / Tài Nguyên: tiêu đề, loại, gắn với (đơn / hội thoại / sản phẩm), người nhận, hạn, trạng thái; tab Của tôi / Tôi giao / Tất cả; tạo việc nhanh.

### N. Cài đặt, Thành viên, Team, Cảnh báo, Nhật ký hệ thống
- Cài đặt: tài khoản, môi trường eBay (chỉ đọc, cảnh báo Production), API key Extension (tạo/thu hồi, chỉ hiện một lần).
- Thành viên: bảng tên, email, vai trò (Quản trị hệ thống / Quản trị team / Nhân viên / Kế toán), team, cửa hàng được phân công, hoạt động; mời/khóa.
- Team: danh sách team, số thành viên, cửa hàng.
- Cảnh báo: quy tắc (điều kiện, kênh nhận: trong app/Telegram/email), lịch sử gửi.
- Nhật ký hệ thống: bảng ai · làm gì · đối tượng · lúc nào, lọc theo người/loại.

### O. Đăng nhập (`/login`)
- Một cột giữa: logo Manus Hub, câu "Quản lý toàn bộ quy trình eBay trên một bàn làm việc rõ ràng", email, mật khẩu, nút Đăng nhập, banner đỏ khi phiên hết hạn từ OAuth eBay.

## 3. Genspark giao gì, AI làm gì
| Bước | Ai |
|---|---|
| Chụp trang thật, gom tham chiếu, dán quy tắc + mô tả trang | Minsu |
| Vẽ 2 phương án HTML tĩnh, đủ 4 trạng thái, ghi chú thiết kế | Genspark |
| Chọn phương án, lưu `releases/genspark-ref/<trang>/` | Minsu |
| Ghép vào code thật: giữ component, token, dữ liệu, quyền, test; bổ sung CSS theo mockup; soát mắt 1440px; commit riêng từng trang | AI (Sonnet 5 đủ cho trang thuần giao diện; Fable cho Đơn hàng, Chi tiết đơn, Tài chính, Phân tích vì có số liệu) |
| Xem trên production, góp ý | Minsu |
