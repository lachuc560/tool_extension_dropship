import { Link } from 'react-router-dom'
import { Icon } from '../components/Icon'
import { orderSla, PIPELINE_STATUSES } from '../lib/orders'
import type { Order } from '../types'
import { Badge } from '../ui'
import './OrderFlowBoard.css'

type Props = {
  orders: Order[]
  matchingIds: Set<string>
  isFiltering: boolean
  now: number
  onOpen: (order: Order) => void
  onShowTable: () => void
}

const MAX_CARDS = 50

// Thứ tự theo nút "Chuyển bước" (OrderDetailPage.nextStage): "Đã nhận, chờ kéo" nằm giữa Chưa kéo và Đã kéo, không theo thứ tự mảng
// PIPELINE_STATUSES. Không có cột "Đã hủy" vì đơn hủy/hoàn đã tách ra đếm ở chân luồng; "Thất bại" đứng cuối để dễ thấy.
const FLOW_ORDER = ['Unprocessed', 'Queued', 'SentToSupplier', 'InProduction', 'Shipped', 'Completed', 'Failed'] as const
const COLUMNS = FLOW_ORDER
  .map((id) => PIPELINE_STATUSES.find((status) => status.id === id))
  .filter((status): status is (typeof PIPELINE_STATUSES)[number] => Boolean(status))

/** Màu avatar cố định theo người mua (--av-1…12), không đổi khi thẻ đổi cột hay vị trí. */
function avatarTone(name: string): number {
  let hash = 0
  for (const char of name) hash = (hash * 31 + char.charCodeAt(0)) >>> 0
  return hash % 12 + 1
}

function isCancelledOrRefunded(order: Order): boolean {
  return order.cancelState === 'CANCELED' || order.paymentStatus === 'FULLY_REFUNDED' || order.pipelineStatus === 'Cancelled'
}

function initials(name: string): string {
  const parts = name.trim().replaceAll('_', ' ').split(/\s+/).filter(Boolean)
  if (parts.length === 0) return '·'
  return parts.length === 1 ? parts[0].slice(0, 2).toUpperCase() : `${parts[0][0]}${parts.at(-1)![0]}`.toUpperCase()
}

/** Dùng chính danh sách đơn trang Đơn hàng đã tải; cột theo thứ tự các bước xử lý (FLOW_ORDER). */
export function OrderFlowBoard({ orders, matchingIds, isFiltering, now, onOpen, onShowTable }: Props) {
  const boardOrders = orders.filter((order) => !isCancelledOrRefunded(order))
  const excludedCount = orders.length - boardOrders.length
  const highlightedCount = boardOrders.filter((order) => matchingIds.has(order.id)).length

  return (
    <section className="order-flow" aria-label="Luồng đơn hàng">
      <div className="order-flow__summary">
        <span>Cuộn ngang để xem các bước tiếp theo</span>
        <span className="order-flow__highlight">Đang làm nổi {highlightedCount}/{boardOrders.length}</span>
      </div>
      <div className="order-flow__scroll" role="region" aria-label="Các bước luồng đơn hàng" tabIndex={0}>
        <div className="order-flow__columns">
          {COLUMNS.map((status) => {
            const columnOrders = boardOrders.filter((order) => order.pipelineStatus === status.id)
            const dueSoon = columnOrders.filter((order) => orderSla(order, now).dueToday).length
            const overdue = columnOrders.filter((order) => orderSla(order, now).overdue).length
            const hint = overdue ? `${overdue} quá hạn` : dueSoon ? `${dueSoon} hạn 24h` : status.id === 'Shipped' || status.id === 'Completed' ? 'đã gửi' : 'chưa có hạn gần'
            return (
              <section key={status.id} className={`order-flow__column${status.id === 'Completed' ? ' order-flow__column--done' : ''}`} aria-label={`${status.label}: ${columnOrders.length} đơn`}>
                <div className="order-flow__column-head">
                  <h3>{status.label}</h3>
                  <span className="order-flow__count">{columnOrders.length}</span>
                  <small>{hint}</small>
                </div>
                <div className="order-flow__cards">
                  {columnOrders.slice(0, MAX_CARDS).map((order) => {
                    const buyer = order.buyerName || order.buyerUsername || 'Người mua'
                    const product = order.lines[0]
                    const sla = orderSla(order, now)
                    const timeTone = sla.overdue ? 'late' : sla.hoursLeft == null ? 'neutral' : 'soon'
                    // Thẻ hẹp cần giờ ngắn gọn; Xem nhanh và bảng vẫn giữ nguyên lời SLA đầy đủ.
                    const timeLabel = sla.hoursLeft == null ? sla.label : `${sla.overdue ? 'Quá' : 'Còn'} ${Math.round(Math.abs(sla.hoursLeft))} giờ`
                    const sku = product?.sku ? `SKU ${product.sku}` : product?.itemId ? `#${product.itemId}` : 'Chưa có SKU'
                    return (
                      <article key={order.id} className={`order-flow__card${isFiltering && !matchingIds.has(order.id) ? ' order-flow__card--dim' : ''}`}>
                        <button type="button" className="order-flow__open" onClick={() => onOpen(order)} aria-label={`Xem nhanh đơn ${order.ebayOrderId}`}>
                          <span className="order-flow__buyer">
                            <span className={`order-flow__avatar order-flow__avatar--${avatarTone(buyer)}`} aria-hidden="true">{initials(buyer)}</span>
                            <span className="order-flow__buyer-name">{buyer}</span>
                          </span>
                          <span className="order-flow__product" title={product?.title}>{product?.title || 'Chưa có tiêu đề sản phẩm'}</span>
                          <span className="order-flow__foot">
                            <span className="order-flow__source" title={`${sku} · ${order.storeName || 'Cửa hàng eBay'}`}>{sku} · {order.storeName || 'Cửa hàng eBay'}</span>
                            <span className={`order-flow__time order-flow__time--${timeTone}`} title={sla.label}>{timeLabel}</span>
                          </span>
                        </button>
                        <span className="order-flow__extras">
                          <Link to={`/orders/${order.id}`} className="order-flow__id" aria-label={`Mở đơn ${order.ebayOrderId}`}>{order.ebayOrderId}</Link>
                          {order.adState === 'Yes' ? <Badge tone="info"><Icon name="broadcast" size={12} />Quảng cáo</Badge> : null}
                        </span>
                      </article>
                    )
                  })}
                  {columnOrders.length === 0 ? <span className="order-flow__empty">Chưa có đơn</span> : null}
                  {columnOrders.length > MAX_CARDS ? <button type="button" className="order-flow__more" onClick={onShowTable}>+{columnOrders.length - MAX_CARDS} đơn · Xem thêm ở Bảng</button> : null}
                </div>
              </section>
            )
          })}
        </div>
      </div>
      <div className="order-flow__footer">
        <span>{excludedCount} đơn hủy/hoàn — xem ở Bảng</span>
        {excludedCount > 0 ? <button type="button" onClick={onShowTable}>Mở Bảng</button> : null}
      </div>
    </section>
  )
}
