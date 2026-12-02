-- Xếp lại các khoản cấp cửa hàng đã đồng bộ trước bản có StoreCharge (LOI-CAN-SUA-20260904.md, L14).
-- Vì sao: giao dịch eBay không gắn mã đơn và không thuộc loại SALE/REFUND/DISPUTE (phí thuê shop hàng tháng,
-- điều chỉnh, trợ giá) trước đây bị xếp "Unmatched" nên nằm trong hàng chờ đối chiếu tay — nhưng chúng không
-- thuộc đơn nào, không đời nào ghép được. Bản mới tự phân loại StoreCharge (=4); câu lệnh này sửa dữ liệu cũ.
-- KHÔNG đụng tới dòng kế toán đã match tay (ManualMatched) hoặc đã bỏ qua (Ignored).
-- Cột MatchStatus lưu dạng CHỮ (EF HasConversion<string>), không phải số.
\pset pager off
select "MatchStatus", "TransactionType", count(*) from "SettlementTransactions" group by 1,2 order by 1,2;

update "SettlementTransactions"
set "MatchStatus" = 'StoreCharge'
where "MatchStatus" = 'Unmatched'
  and ("ExternalOrderId" is null or "ExternalOrderId" = '')
  and upper("TransactionType") not in ('SALE', 'REFUND', 'DISPUTE');

select "MatchStatus", count(*), sum("Amount") from "SettlementTransactions" group by 1 order by 1;
