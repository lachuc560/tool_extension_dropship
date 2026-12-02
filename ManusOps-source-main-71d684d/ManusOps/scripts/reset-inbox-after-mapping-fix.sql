-- Dọn hộp thư sau khi sửa ánh xạ eBay Message API (LOI-CAN-SUA-20260904.md, S2).
-- Vì sao cần: bản trước gán conversationId rỗng nên mọi tin khách bị gộp vào MỘT hội thoại và thư eBay
-- bị tạo trùng sau mỗi lượt đồng bộ (132 → 264 → 396). Xóa toàn bộ dữ liệu đồng bộ rồi để job kéo lại từ đầu.
-- AN TOÀN khi: chưa có ghi chú nội bộ / trả lời từ app (Direction Note/Outbound có SenderUserId) và chưa có
-- WorkTask gắn hội thoại. Kiểm tra trước bằng 2 câu SELECT đầu; nếu khác 0 thì DỪNG và hỏi lại.
-- Chạy trên VPS (chỉ một lần, ngay sau khi deploy bản có sửa ánh xạ):
--   cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml exec -T postgres \
--     sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -v ON_ERROR_STOP=1' < scripts/reset-inbox-after-mapping-fix.sql

\pset pager off
select count(*) as tin_noi_bo_phai_bang_0 from "InboxMessages" where "SenderUserId" is not null or "Direction" in ('Note');
select count(*) as task_gan_hoi_thoai_phai_bang_0 from "WorkTasks" where "LinkedEntityType" = 'Conversation';

begin;
-- InboxMessages xóa theo cascade của Conversations.
delete from "Conversations";
-- Bỏ checkpoint để lượt đồng bộ kế tiếp kéo lại toàn bộ hội thoại.
delete from "SyncCheckpoints" where "JobName" = 'inbox';
commit;

select "Kind", count(*) from "Conversations" group by 1;
