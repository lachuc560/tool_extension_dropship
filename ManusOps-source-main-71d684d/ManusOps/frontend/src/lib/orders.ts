import { money, paymentLabel } from './format'
import { csvCell } from './csv'
import type { Order, PipelineStatus } from '../types'

export type FundsTone = 'default' | 'success' | 'warning' | 'critical' | 'info'

export function adSourceLabel(state?: Order['adState']): string {
  if (state === 'Yes') return 'Quảng cáo (Promoted Listings)'
  if (state === 'No') return 'Tự nhiên'
  return 'Chưa rõ — đơn cũ, chờ đồng bộ lại'
}

export function isPaymentHeld(order: Order): boolean {
  return Boolean(order.paymentHoldReason || order.paymentHoldAmount != null)
    && order.paymentHoldState?.toUpperCase() !== 'RELEASED'
    && order.settlement?.payoutStatus !== 'SUCCEEDED'
}

export function expectedHoldRelease(order: Order): string | null {
  if (!order.paymentHoldExpectedRelease) return null
  const date = new Date(order.paymentHoldExpectedRelease)
  return Number.isNaN(date.getTime()) ? null : date.toLocaleDateString('vi-VN')
}

export function orderMoneyText(value: number, currency: string): string {
  return value < 0 ? `−${money(Math.abs(value), currency)}` : money(value, currency)
}

/** Tiền của đơn đã về tài khoản chưa — điều người vận hành cần thấy ngay (cột Tiền về ở Đơn hàng, badge ở Chi tiết đơn). */
export function fundsState(order: Order): { label: string; tone: FundsTone; hint: string } {
  const st = order.settlement
  if (st && st.refundAmount !== 0) return { label: 'Đã hoàn tiền', tone: 'critical', hint: `Người mua nhận lại ${money(Math.abs(st.refundAmount) + st.refundFeeCredit, st.currency)}; người bán chịu ${money(Math.abs(st.refundAmount), st.currency)}` }
  if (st?.payoutStatus === 'SUCCEEDED') return { label: 'Đã về tài khoản', tone: 'success', hint: st.payoutDate ? `Đợt thanh toán ${new Date(st.payoutDate).toLocaleDateString('vi-VN')}` : 'eBay đã chuyển tiền' }
  if (isPaymentHeld(order)) {
    const release = expectedHoldRelease(order)
    // Mã lý do giữ tiền của eBay (NEW_SELLER…) không giúp gì cho người vận hành — chỉ còn ngày nhả (Minsu 2026-09-29).
    return { label: 'eBay đang giữ', tone: 'warning', hint: `${st?.saleMemo ?? 'Chờ eBay giải phóng'}${release ? ` · dự kiến nhả ${release}` : ''}` }
  }
  if (st) return { label: 'Chờ đợt thanh toán', tone: 'info', hint: 'eBay đã trừ phí, chưa vào đợt thanh toán' }
  if (order.paymentStatus === 'PAID') return { label: 'Đã thanh toán', tone: 'default', hint: 'Chờ settlement từ eBay Finances' }
  return { label: paymentLabel(order.paymentStatus), tone: 'default', hint: 'Trạng thái thanh toán theo eBay' }
}

export const PIPELINE_STATUSES: { id: PipelineStatus; label: string; cls: string }[] = [
  // Chữ theo cách đội Fulfillment làm việc (L16): kéo đơn về → sản xuất/đóng gói → gửi.
  { id: 'Unprocessed', label: 'Chưa kéo đơn', cls: 'warn' },
  { id: 'SentToSupplier', label: 'Đã kéo đơn', cls: 'info' },
  { id: 'InProduction', label: 'Đang sản xuất', cls: 'info' },
  { id: 'Queued', label: 'Đã nhận, chờ kéo', cls: 'info' },
  { id: 'Shipped', label: 'Đã gửi hàng', cls: 'violet' },
  { id: 'Completed', label: 'Hoàn tất', cls: 'ok' },
  { id: 'Failed', label: 'Thất bại', cls: 'err' },
  { id: 'Cancelled', label: 'Đã hủy', cls: 'err' },
]

export function pipelineLabel(status: string): string {
  return PIPELINE_STATUSES.find((s) => s.id === status)?.label ?? status
}

export function pipelineClass(status: string): string {
  return PIPELINE_STATUSES.find((s) => s.id === status)?.cls ?? 'mute'
}

/** Pipeline coi như "đã ship xong" - SLA ship không còn áp dụng */
const SHIPPED_OR_DONE: PipelineStatus[] = ['Shipped', 'Completed', 'Cancelled']

export type SlaState = {
  /** null nếu đơn không có shipBy hoặc đã ship/hủy */
  hoursLeft: number | null
  overdue: boolean
  dueToday: boolean
  label: string
  cls: '' | 'sla-warn' | 'sla-late'
}

/** Sàn đã chốt đơn (ship / hủy / hoàn toàn bộ) → SLA ship không còn ý nghĩa */
export function marketplaceClosed(order: Order): boolean {
  return order.fulfillmentStatus === 'FULFILLED'
    || order.cancelState === 'CANCELED'
    || order.paymentStatus === 'FULLY_REFUNDED'
}

export function orderSla(order: Order, now = Date.now()): SlaState {
  if (!order.shipByDate || SHIPPED_OR_DONE.includes(order.pipelineStatus) || marketplaceClosed(order)) {
    // Không còn SLA thì nói rõ vì sao thay vì một dấu chấm: đã gửi / đã hủy / đã hoàn tiền / eBay không cho hạn.
    const label = order.cancelState === 'CANCELED' ? 'Đã hủy'
      : order.paymentStatus === 'FULLY_REFUNDED' ? 'Đã hoàn tiền'
      : order.fulfillmentStatus === 'FULFILLED' || order.pipelineStatus === 'Shipped' || order.pipelineStatus === 'Completed' ? 'Đã gửi'
      : 'Không có hạn'
    return { hoursLeft: null, overdue: false, dueToday: false, label, cls: '' }
  }
  const ms = new Date(order.shipByDate).getTime() - now
  const hours = ms / 3_600_000
  if (hours < 0) {
    const late = Math.abs(hours)
    const label = late >= 24 ? `Quá hạn ${Math.floor(late / 24)} ngày ${Math.round(late % 24)} giờ` : `Quá hạn ${Math.round(late)} giờ`
    return { hoursLeft: hours, overdue: true, dueToday: false, label, cls: 'sla-late' }
  }
  const label = hours >= 24 ? `Còn ${Math.floor(hours / 24)} ngày ${Math.round(hours % 24)} giờ` : `Còn ${Math.round(hours)} giờ`
  return { hoursLeft: hours, overdue: false, dueToday: hours < 24, label, cls: hours < 24 ? 'sla-warn' : '' }
}

/** Xuất CSV client-side từ dữ liệu đã tải (dữ liệu thật, không bịa) */
export function exportOrdersCsv(orders: Order[]): void {
  const esc = csvCell
  const header = ['ebayOrderId', 'store', 'buyer', 'orderDate', 'shipByDate', 'pipelineStatus', 'assignee', 'paymentStatus', 'fulfillmentStatus', 'total', 'currency', 'skus']
  const rows = orders.map((o) => [
    o.ebayOrderId, o.storeName ?? '', o.buyerUsername ?? '', o.orderDate, o.shipByDate ?? '',
    o.pipelineStatus, o.assigneeName ?? '', o.paymentStatus, o.fulfillmentStatus,
    o.total, o.currency, o.lines.map((l) => l.sku ?? l.lineItemId).join('|'),
  ].map(esc).join(','))
  const blob = new Blob(['﻿' + [header.join(','), ...rows].join('\n')], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = `orders-${new Date().toISOString().slice(0, 10)}.csv`
  link.click()
  URL.revokeObjectURL(url)
}

export type OrdersView = {
  name: string
  tab: string
  search: string
  shopId: string
  assignee: string
  /** UI-3 filter chips (multi-chọn) - view cũ không có thì fallback sang shopId/assignee đơn */
  stores?: string[]
  pipelines?: string[]
  slas?: string[]
  assignees?: string[]
}

/** Trạng thái SÀN của đơn - đúng như eBay hiển thị, ưu tiên: hủy > hoàn tiền > ship/giao.
 * eBay KHÔNG trả xác nhận "Delivered" thật qua Fulfillment API (Seller Hub tự tra hãng
 * vận chuyển nội bộ) - nên đơn đã ship và ĐÃ QUA mốc giao dự kiến eBay báo
 * (maxEstimatedDeliveryDate) hiện "Đã giao (dự kiến d/m)" - ước tính có nhãn, không bịa. */
export function marketplaceStatus(order: Order, now = Date.now()): { label: string; cls: string; hint?: string } {
  if (order.cancelState === 'CANCELED') return { label: 'Đã hủy', cls: 'err' }
  if (order.cancelState === 'CANCEL_REQUESTED') return { label: 'Yêu cầu hủy', cls: 'warn' }
  if (order.paymentStatus === 'FULLY_REFUNDED') return { label: 'Đã hoàn tiền', cls: 'err' }
  if (order.paymentStatus === 'PARTIALLY_REFUNDED') return { label: 'Hoàn tiền một phần', cls: 'warn' }
  if (order.fulfillmentStatus === 'FULFILLED') {
    if (order.deliverByDate && new Date(order.deliverByDate).getTime() < now) {
      const due = new Date(order.deliverByDate)
      return {
        label: `Đã giao (dự kiến ${due.toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })})`,
        cls: 'ok',
        hint: 'Đã gửi và đã qua ngày giao dự kiến eBay báo. eBay không xác nhận giao thật qua API — bấm mã vận đơn để xem trạng thái hãng vận chuyển.',
      }
    }
    return { label: 'Đã gửi hàng', cls: 'violet' }
  }
  if (order.fulfillmentStatus === 'IN_PROGRESS') return { label: 'Đang xử lý', cls: 'info' }
  return { label: 'Chờ gửi hàng', cls: 'warn' }
}

/** Nhóm SLA của một đơn cho filter chip: overdue / dueToday / ok / none */
export function orderSlaKey(order: Order, now = Date.now()): 'overdue' | 'dueToday' | 'ok' | 'none' {
  const sla = orderSla(order, now)
  if (sla.overdue) return 'overdue'
  if (sla.dueToday) return 'dueToday'
  return sla.hoursLeft == null ? 'none' : 'ok'
}

/** Người mua trên danh sách đơn: tên (thiếu tên thì username) — Minsu 2026-09-25: không hiện cả tên lẫn username. */
export function buyerDisplayName(order: Order): string {
  return order.buyerName?.trim() || order.buyerUsername || 'Người mua'
}

/** Nơi nhận ngắn gọn "ZIP Thành phố, Bang" (thiếu phần nào bỏ phần đó) — không có số nhà, đường. */
export function buyerPlace(order: Order): string {
  const cityState = [order.shipToCity?.trim(), order.shipToState?.trim()].filter(Boolean).join(', ')
  return [order.shipToPostalCode?.trim(), cityState].filter(Boolean).join(' ')
}

/**
 * Dòng phụ dưới Thực nhận đọc như phép trừ: "$32.98 − $5.88 phí − $1.81 QC" (Minsu 2026-09-29: dãy "tổng · phí · QC" khó hiểu).
 * Phần nào đã có cột riêng đang bật thì bỏ khỏi dòng phụ; đơn đã hoàn tiền chỉ ghi số đã hoàn, phép tính đủ nằm ở tooltip.
 */
export function netBreakdown(order: Order, hide: { subtotal?: boolean; fee?: boolean; ads?: boolean } = {}): { sub: string | null; title: string } {
  const m = order.money
  if (!m) return { sub: null, title: '' }
  const cur = order.currency
  const refunded = order.settlement && order.settlement.refundAmount !== 0
    ? Math.abs(order.settlement.refundAmount) + order.settlement.refundFeeCredit : null
  const fee = m.sellingFee != null ? `− ${money(m.sellingFee, cur)} phí` : null
  const ads = m.adFee ? `− ${money(m.adFee, cur)} QC` : null
  const bySeller = m.refundBySeller ? `− ${money(m.refundBySeller, cur)} hoàn` : null
  const estimated = m.netSource === 'Estimated' ? ' (tạm tính)' : ''
  const title = [`Tổng ${money(m.totalSellerReceives, cur)}`, fee, ads, bySeller].filter(Boolean).join(' ')
    + (m.net != null ? ` = ${orderMoneyText(m.net, cur)}${estimated}` : '')
  if (refunded != null) return { sub: `đã hoàn ${money(refunded, cur)}`, title }
  const parts = [hide.subtotal ? null : money(m.totalSellerReceives, cur), hide.fee ? null : fee, hide.ads ? null : ads].filter(Boolean)
  return { sub: parts.length > 0 ? `${estimated ? 'tạm tính ' : ''}${parts.join(' ')}` : null, title }
}

/** Người nhận + địa chỉ đầy đủ đọc trực tiếp từ eBay (GET /api/orders/{id}/ship-to); app không lưu số nhà, đường. */
export type OrderShipTo = {
  fullName?: string | null
  addressLine1?: string | null
  addressLine2?: string | null
  city?: string | null
  stateOrProvince?: string | null
  postalCode?: string | null
  countryCode?: string | null
  shippingServiceCode?: string | null
}

/** Địa chỉ theo kiểu nhãn gửi hàng Mỹ: đường · (căn hộ) · "Thành phố, Bang ZIP" · quốc gia khi không phải US. */
export function shipToLines(shipTo: OrderShipTo): string[] {
  const cityLine = [[shipTo.city, shipTo.stateOrProvince].map((part) => part?.trim()).filter(Boolean).join(', '), shipTo.postalCode?.trim()].filter(Boolean).join(' ')
  const country = shipTo.countryCode && shipTo.countryCode !== 'US' ? shipTo.countryCode : null
  return [shipTo.addressLine1, shipTo.addressLine2, cityLine, country].map((line) => line?.trim() ?? '').filter(Boolean)
}

const SHIPPING_SERVICES: Record<string, string> = {
  USPSPriority: 'USPS Priority Mail',
  USPSPriorityFlatRateEnvelope: 'USPS Priority Mail Flat Rate Envelope',
  USPSFirstClass: 'USPS First Class',
  USPSGroundAdvantage: 'USPS Ground Advantage',
  USPSParcel: 'USPS Parcel Select',
  USPSMedia: 'USPS Media Mail',
  UPSGround: 'UPS Ground',
  UPS3rdDay: 'UPS 3 Day Select',
  UPS2ndDay: 'UPS 2nd Day Air',
  UPSNextDay: 'UPS Next Day Air',
  FedExHomeDelivery: 'FedEx Home Delivery',
  FedExGround: 'FedEx Ground',
  FedEx2Day: 'FedEx 2Day',
}

/** Mã dịch vụ vận chuyển của eBay (shippingServiceCode) → chữ đọc được; mã lạ thì tách chữ hoa. */
export function shippingServiceLabel(code?: string | null): string | null {
  const value = code?.trim()
  if (!value) return null
  if (SHIPPING_SERVICES[value]) return SHIPPING_SERVICES[value]
  const generic = /^ShippingMethod(.+)$/.exec(value)
  if (generic) return `${generic[1].replace(/([a-z])([A-Z])/g, '$1 $2')} Shipping`
  return value.replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2').replace(/([a-z\d])([A-Z])/g, '$1 $2')
}

export type OrderStatusSummary = {
  label: string
  tone: FundsTone
  /** Một dòng phụ theo giai đoạn: hạn gửi khi chưa gửi, ngày giao dự kiến khi đã gửi. */
  sub?: string
  /** Chữ trạng thái gốc của sàn — chỉ để tooltip, không in thêm cột. */
  title?: string
  /** Thứ tự sắp xếp: cần làm trước ở đầu. */
  rank: number
}

function dayMonth(iso: string): string {
  return new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })
}

function dayMonthTime(iso: string): string {
  const d = new Date(iso)
  return `${d.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })} ${dayMonth(iso)}`
}

/**
 * Một ô "Tình trạng" thay cho Trạng thái sàn + Hạn gửi (O2, Minsu 2026-09-25: đơn đã gửi từng bị báo "đã gửi" ở 3 cột).
 * Chưa gửi → thời gian còn/quá hạn, dòng phụ là hạn gửi; đã gửi → "Đã gửi", dòng phụ là ngày giao dự kiến.
 */
export function orderStatusSummary(order: Order, now = Date.now()): OrderStatusSummary {
  const market = marketplaceStatus(order, now)
  if (order.cancelState === 'CANCELED' || order.paymentStatus === 'FULLY_REFUNDED') {
    return { label: market.label, tone: 'critical', title: market.hint, rank: 4 }
  }
  if (order.cancelState === 'CANCEL_REQUESTED') {
    return { label: 'Khách xin hủy', tone: 'warning', sub: order.shipByDate ? `Gửi trước ${dayMonthTime(order.shipByDate)}` : undefined, title: 'Người mua yêu cầu hủy — xử lý trên eBay trước khi gửi hàng', rank: 0 }
  }
  if (order.paymentStatus === 'PARTIALLY_REFUNDED') {
    return { label: market.label, tone: 'warning', title: market.hint, rank: 2 }
  }
  if (order.fulfillmentStatus === 'FULFILLED' || order.pipelineStatus === 'Shipped' || order.pipelineStatus === 'Completed') {
    const deliverBy = order.deliverByDate
    const pastDelivery = deliverBy ? new Date(deliverBy).getTime() < now : false
    if (order.pipelineStatus === 'Completed') {
      return { label: 'Hoàn tất', tone: 'default', sub: deliverBy ? `Giao dự kiến ${dayMonth(deliverBy)}` : undefined, title: market.hint ?? market.label, rank: 3 }
    }
    return {
      label: pastDelivery ? 'Đã giao' : 'Đã gửi',
      tone: pastDelivery ? 'default' : 'info',
      sub: deliverBy ? `${pastDelivery ? 'Dự kiến' : 'Giao dự kiến'} ${dayMonth(deliverBy)}` : undefined,
      // eBay không xác nhận đã giao qua API — "Đã giao" là suy từ ngày dự kiến đã qua.
      title: pastDelivery ? market.hint : market.label,
      rank: 3,
    }
  }
  const sla = orderSla(order, now)
  if (sla.hoursLeft == null || !order.shipByDate) return { label: 'Chờ gửi', tone: 'default', sub: 'eBay không cho hạn gửi', title: market.label, rank: 2 }
  if (sla.overdue) return { label: sla.label, tone: 'critical', sub: `Hạn ${dayMonthTime(order.shipByDate)}`, title: market.label, rank: 0 }
  return { label: sla.label, tone: sla.dueToday ? 'warning' : 'success', sub: `Gửi trước ${dayMonthTime(order.shipByDate)}`, title: market.label, rank: 1 }
}

const VIEWS_KEY = 'em.orders.views'

export function loadViews(): OrdersView[] {
  try {
    const raw = localStorage.getItem(VIEWS_KEY)
    return raw ? (JSON.parse(raw) as OrdersView[]) : []
  } catch {
    return []
  }
}

export function saveViews(views: OrdersView[]): void {
  localStorage.setItem(VIEWS_KEY, JSON.stringify(views))
}
