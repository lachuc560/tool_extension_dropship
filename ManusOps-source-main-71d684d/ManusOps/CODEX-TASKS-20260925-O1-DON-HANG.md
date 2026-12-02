# ĐỀ BÀI CHO CODEX — O1: Đơn hàng rõ tiền, rõ quảng cáo, bấm mã đơn ra chi tiết (2026-09-25)

**Ai + model:** Codex · GPT-6 Sol. Làm trong worktree `../Ebay-Manager-Grok-g2a`, **tạo nhánh từ nhánh tích hợp Aven** (đã có G1 + G2a +
G2b + G2c + sửa nền sau review): `git switch -c codex/O1-don-hang aven/tich-hop`. Hai commit: `O1a dữ liệu` (backend) rồi `O1b giao diện`.
Không push. AI review, ghép sau khi Minsu duyệt Aven.

Đọc trước: `AGENTS.md`; `CODEX-TASKS-20260925-AVEN-UI.md` (quyết định, token, công thức trang — O1 giữ đúng phong cách Aven);
`docs/SPEC-TINH-NANG.md` mục 5 (công thức tiền); `src/EbayManager.Api/Features/Finance/FinanceMath.cs`;
`Features/Orders/OrderService.cs`; `Integrations/Ebay/EbaySellClient.cs` (khối đọc `pricingSummary` / `paymentSummary`);
`Features/Finance/FinanceSyncService.cs` (chỗ ghi phí Settled); `frontend/src/lib/orders.ts`; `pages/OrdersPage.tsx`;
`pages/OrderDetailPage.tsx`. Lệnh kiểm tra chuẩn và quy ước chung như đề Aven.

## Vì sao
Minsu xem ảnh G1 (2026-09-25): *"phần tiền còn chưa rõ ràng, đơn có ra bằng việc chạy quảng cáo hay không chưa rõ ràng, khi ấn vào
Order ID chưa thấy hiển thị thông tin cụ thể về đơn rõ ràng"*, kèm ảnh trang chi tiết đơn của một công cụ khác làm mẫu. AI soát code:
- Bấm mã đơn ở bảng = **sao chép** mã (`orders-copy` → `copyId`), không mở đơn.
- Quảng cáo chỉ lộ ra dạng chữ nhỏ "(qc $x)" trong ô Tổng khi bật cột đó; không chỗ nào nói thẳng đơn ra từ quảng cáo. Chưa đọc cờ
  `soldViaAdCampaign` của eBay.
- Phí sàn chỉ có sau khi finance sync (mỗi giờ) khớp giao dịch; trước đó cột Thực nhận hiện "·" / "phí chờ eBay". eBay đã trả
  `totalMarketplaceFee` ngay trong đơn nhưng mình chưa đọc.
- Trang chi tiết thiếu dòng Phí sàn, Phí quảng cáo, Lợi nhuận + biên; giữ tiền chỉ có lý do, thiếu số tiền và ngày dự kiến nhả; thiếu
  số phiếu bán hàng và biến thể (size/màu — quan trọng với POD).

## Mẫu bố cục trang chi tiết (mô tả lại; không đưa ảnh mẫu vào repo vì có dữ liệu người mua thật)
- **Đầu trang:** nút về · **mã đơn + nút icon sao chép** · hàng badge: trạng thái sàn, trạng thái nội bộ, hạn gửi, [Quảng cáo] · dòng phụ
  "Cửa hàng · Số phiếu bán hàng 1243 · Đặt lúc 01:36 25/09/2026" · bên phải: Nhắn người mua (`secondary`), chuyển bước quy trình
  (chính, sage).
- **Cột trái (1.7fr):** Sản phẩm · N (bảng: ảnh + tiêu đề + biến thể "Size: 2XL", SKU, SL, Giá, Tổng, Vận đơn) → Thông tin từ eBay →
  Tài chính → Lịch sử xử lý.
- **Cột phải (1fr):** Xử lý nội bộ → Người mua → Giao hàng ("Giao cho vận chuyển trước" = `ShipByDate`, "Giao đến trước" =
  `DeliverByDate`, ZIP, dịch vụ) → Vận đơn.

## O1a — Dữ liệu (backend, một migration)
Đọc thêm từ đơn eBay (tên trường đã đối chiếu đặc tả Fulfillment API v1.20):

| Trường eBay | Lưu vào | Ghi chú |
|---|---|---|
| `lineItems[].properties.soldViaAdCampaign` | `EbayOrderLine.SoldViaAdCampaign` (`bool?`) | eBay **chỉ trả khi true** → đơn đồng bộ sau O1: vắng = `false`; dòng cũ chưa đồng bộ lại giữ `null` (chưa rõ). |
| `lineItems[].variationAspects[]` (name/value) | `EbayOrderLine.VariationSummary` (`string?`) | Dạng `Size: 2XL · Color: Black`. |
| `salesRecordReference` | `EbayOrder.SalesRecordReference` | Số phiếu bán hàng trong Seller Hub. |
| `paymentSummary.payments[].paymentHolds[]`: `holdAmount`, `expectedReleaseDate`, `holdState` | `EbayOrder.PaymentHoldAmount`, `PaymentHoldExpectedRelease`, `PaymentHoldState` | Cạnh `PaymentHoldReason` đang có. Nhiều hold → cộng tiền, lấy ngày muộn nhất. |
| `totalMarketplaceFee` | `OrderFinance.MarketplaceFee` + `MarketplaceFeeSource = Estimated` | **Chỉ** khi chưa có số `Settled`; finance sync vẫn ghi đè thành `Settled`. Không bao giờ để Estimated đè Settled. |

DTO: thêm các trường trên vào `OrderDto` / `OrderLineDto`, và khối tính sẵn **`OrderMoneyDto`** do backend tính bằng `FinanceMath`
(một nguồn công thức, frontend chỉ hiển thị): `TotalSellerReceives`, `BuyerPaid` (gồm thuế), `Tax`, `SellingFee` (phí bán, **không**
gồm quảng cáo), `AdFee`, `FeeSource` (`Settled` | `Estimated` | `None`), `Net` (thực nhận), `NetSource`, `RefundBySeller`,
`ProductionCost` + nguồn, `Profit`, `Margin`. Thêm `AdState`: `Yes` nếu có dòng `SoldViaAdCampaign == true` hoặc `AdFee > 0`;
`No` nếu mọi dòng `false` và `AdFee` là null hoặc 0; còn lại `Unknown`.
**Không đổi số của trang Tài chính / Phân tích:** `NetReceived` / `NetProfit` / `Margin` hiện tính phí chưa đối chiếu = 0 và báo cáo
dựa vào đó — **không sửa ba hàm này**. Thêm hàm mới trong `FinanceMath` cho số hiển thị ở màn đơn: phí = Settled, không có thì Estimated,
trả kèm nguồn; lợi nhuận/biên của màn đơn tính từ số đó. Số Estimated chỉ hiện ở màn đơn và luôn kèm nhãn "tạm tính". Không lưu thêm dữ liệu cá nhân người mua (email, SĐT, địa chỉ đầy đủ) — ngoài phạm vi O1.

Test: parse fixture JSON có đủ trường (có và không có `soldViaAdCampaign`, hai hold, `variationAspects`, `totalMarketplaceFee`);
Estimated không đè Settled và finance sync vẫn ghi Settled; `OrderMoneyDto` đúng hai ví dụ:
1. Hàng 21.99 + ship 4.99 − giảm 1.10 = **tổng bạn nhận 25.88**; thuế 1.57 → người mua trả **27.45**; phí bán 4.64 (Settled), QC 0
   → **thực nhận 21.24**; chi phí sản xuất 0 → lợi nhuận 21.24, **biên 82.1%** (`Margin` làm tròn 1 chữ số).
2. Cùng đơn, SaleFee 5.89 trong đó AdFee 1.25 → phí bán **4.64**, phí QC **1.25**, thực nhận **19.99**, biên **77.2%**, `AdState = Yes`.

## O1b — Giao diện (`OrdersPage`, `OrderDetailPage`, `lib/orders.ts`, `types.ts`, CSS hai trang + test)
1. **Bấm mã đơn → mở chi tiết.** Ở ô Đơn hàng, cột Mã đơn và tiêu đề ngăn Xem nhanh, mã đơn là `Link` tới `/orders/:id`. Sao chép bằng
   nút icon nhỏ cạnh mã (`aria-label="Sao chép mã đơn"`, toast như cũ). Menu hàng giữ "Sao chép mã đơn".
2. **Badge Quảng cáo** (`Badge tone="info"`, icon `broadcast`): `AdState = Yes` → hiện ở bảng (cạnh mã đơn), Xem nhanh và hàng badge
   đầu trang chi tiết. Trong khối Thông tin từ eBay luôn có dòng **Nguồn đơn**: "Quảng cáo (Promoted Listings)" / "Tự nhiên" /
   "Chưa rõ — đơn cũ, chờ đồng bộ lại".
3. **Cột Thực nhận (bảng):** số chính = `Net`; `NetSource = Estimated` → chữ nhỏ "tạm tính" màu `--text-3`; chưa có phí → chữ
   "Chờ eBay tính phí" thay cho "·". Dòng phụ: "tổng $25.88 · phí $4.64", thêm " · QC $1.25" khi có phí quảng cáo.
4. **Ngăn Xem nhanh:** thêm khối tiền gọn — Tổng bạn nhận, Phí eBay (nhãn nguồn), Phí quảng cáo (nếu có), **Thực nhận** (số to),
   Tiền về (badge `fundsState` + ngày dự kiến nhả khi đang giữ); biến thể dưới tên sản phẩm; badge Quảng cáo.
5. **Trang chi tiết** theo mẫu bố cục trên:
   - **Thông tin từ eBay:** badge Đang giữ tiền / Không giữ; Lý do (mã eBay, chữ `--text-3`); Số tiền bị giữ; Dự kiến nhả tiền; Số phiếu
     bán hàng; Nguồn đơn.
   - **Tài chính**, thứ tự cố định: Tổng tiền hàng · Phí vận chuyển người mua trả · Giảm giá (âm) → **Tổng bạn nhận**; Thuế eBay thu hộ
     (ghi "không tính vào tổng") · Người mua đã trả (chữ nhỏ); − Phí bán hàng eBay [nhãn "Đã đối chiếu" hoặc "Tạm tính theo eBay"] ·
     − Phí quảng cáo (hoặc "Không có") · − Hoàn cho người mua (nếu có) → **Thực nhận** (22/400); Tiền về (`fundsState` + đợt thanh
     toán); − Chi phí sản xuất [nguồn] → **Lợi nhuận ước tính** + biên %.
   - Số tiền căn phải, `tabular-nums`, dấu "−" cho số trừ, **không dùng `--font-mono`** cho mã đơn và tiền ở hai trang này (Aven không
     dùng chữ đơn cách). Thiếu số nào ghi "Chưa có" + lý do ngắn (vd "chờ eBay đối chiếu, thường trong 1 giờ"), không hiện 0 giả.
6. **Không đổi:** quyền (`canViewFinance` vẫn ẩn toàn bộ số tiền với Employee), route, luồng chuyển bước, trang Tài chính / Phân tích.
   Không thêm nút Hủy đơn. Thiếu icon hay component nền thì ghi mục "Cần thêm ở nền (G2)" của đề Aven với tiền tố `[O1]`.

## Nghiệm thu
- Lệnh kiểm tra chuẩn xanh; migration build được (`dotnet ef migrations list` chạy được với biến môi trường giả như các migration trước).
- Test FE: bấm mã đơn điều hướng tới chi tiết; nút icon sao chép gọi clipboard; badge Quảng cáo đúng ba trạng thái; cột Thực nhận hiện
  "Chờ eBay tính phí" khi chưa có phí và "tạm tính" khi Estimated; chi tiết hiện đúng số của hai ví dụ; Employee không thấy số tiền.
- Ảnh 1440 + 390 vào `~/Desktop/Ebay-Manager-Grok/releases/aven-shots/o1/`: bảng Đơn hàng, Xem nhanh, trang chi tiết ở ba trạng thái
  (đã đối chiếu + quảng cáo + đang giữ tiền; đơn mới chỉ có phí tạm tính; chưa có phí). Dữ liệu giả, giờ cố định như G1.
- Ghi mục `O1` vào `LOI-CAN-SUA-20260904.md`.
- Khi Minsu cho deploy (AI làm): `./scripts/deploy.sh --sync` để đồng bộ lại 90 ngày → đơn cũ có cờ quảng cáo, số phiếu, biến thể,
  phí tạm tính.
