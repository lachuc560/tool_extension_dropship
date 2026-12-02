-- Kéo lại toàn bộ đơn 90 ngày cho mọi cửa hàng (LOI-CAN-SUA-20260904.md, L10).
-- Vì sao: đồng bộ đơn chỉ lấy đơn "sửa sau checkpoint", nên các trường mới (tên người nhận, ngày thanh toán,
-- ghi chú lúc mua) và ảnh sản phẩm chỉ có ở đơn vừa sửa. Xoá checkpoint "orders" thì lượt kế tiếp (tối đa 5 phút,
-- hoặc bấm Đồng bộ ngay ở trang Cửa hàng) kéo lại 90 ngày; upsert theo mã đơn nên KHÔNG tạo trùng, quy trình nội bộ
-- và người phụ trách giữ nguyên.
-- Chạy trên VPS:
--   cd /opt/ebay-manager && docker compose -f docker-compose.prod.yml exec -T postgres \
--     sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -v ON_ERROR_STOP=1' < scripts/backfill-orders-90d.sql
\pset pager off
delete from "SyncCheckpoints" where "JobName" = 'orders';
select count(*) as don, count("BuyerName") as co_ten, count("PaidAt") as co_ngay_thanh_toan from "EbayOrders";
select count(*) as dong, count("ImageUrl") as co_anh from "EbayOrderLines";
