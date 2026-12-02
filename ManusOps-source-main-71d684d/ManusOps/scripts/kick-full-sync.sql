-- Kích kéo lại toàn bộ: xoá checkpoint đơn / tài chính / tin nhắn để job định kỳ (đơn & tin 5 phút, tài chính mỗi giờ)
-- kéo lại đủ 90 ngày. Upsert theo mã đơn / mã giao dịch / mã tin nên KHÔNG tạo trùng; quy trình nội bộ, người phụ trách,
-- dòng kế toán đã ghép tay hoặc bỏ qua đều giữ nguyên. Dùng sau khi lên bản có sửa cách đồng bộ (deploy.sh --sync).
\pset pager off
delete from "SyncCheckpoints" where "JobName" in ('orders', 'finance-sync', 'inbox');
select 'đã xoá checkpoint, job định kỳ sẽ kéo lại' as ket_qua;
