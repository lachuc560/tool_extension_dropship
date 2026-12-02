import { useState } from 'react'
import { CopySimple } from '@phosphor-icons/react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { TaskCard } from '../features/tasks/TaskCard'
import { TaskDetailDrawer } from '../features/tasks/TaskDetailDrawer'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { money, timeAgo, trackingUrl } from '../lib/format'
import { formatDateTime } from '../lib/catalog'
import { patchOrderCaches } from '../lib/optimistic'
import { buyerPlace, expectedHoldRelease, fundsState, isPaymentHeld, marketplaceStatus, orderMoneyText, orderSla, pipelineLabel, shipToLines, shippingServiceLabel, type OrderShipTo } from '../lib/orders'
import type { Order, OrderTimelineEntry, User, WorkTask } from '../types'
import { Badge, Banner, Button, Card, CardHeader, CardSection, EmptyState, ErrorBanner, Page, PageHeader, SkeletonRows, SkeletonText, badgeToneFromLegacy, type Crumb } from '../ui'
import { OrderDetailIssue } from './OrderDetailIssue'
import { OrderDetailMessage } from './OrderDetailMessage'
import './OrderDetailPage.css'

const CRUMBS: Crumb[] = [{ label: 'Tổng quan', to: '/' }, { label: 'Đơn hàng', to: '/orders' }]

/** Các bước chính của quy trình nội bộ (thanh bước ở thẻ Xử lý nội bộ); Chờ kéo (Queued) tính như Chưa kéo. */
const FLOW: { id: string; short: string }[] = [
  { id: 'Unprocessed', short: 'Chưa kéo' },
  { id: 'SentToSupplier', short: 'Đã kéo' },
  { id: 'InProduction', short: 'Sản xuất' },
  { id: 'Shipped', short: 'Đã gửi' },
  { id: 'Completed', short: 'Hoàn tất' },
]

/**
 * Một dòng lịch sử đọc được: "Chưa kéo đơn → Đã kéo đơn · ghi chú", "Giao cho Hà". Bỏ dòng do đồng bộ eBay tự chuyển
 * (trạng thái eBay đã hiện ở đầu trang) và không in JSON thô (Minsu 2026-09-29: "thừa mục này").
 */
function timelineText(entry: OrderTimelineEntry, users: User[]): string | null {
  let meta: { from?: string | null; to?: string | null; by?: string; note?: string | null } = {}
  try { meta = entry.metadataJson ? JSON.parse(entry.metadataJson) : {} } catch { meta = {} }
  if (meta.by === 'sync') return null
  if (entry.action === 'order.pipeline') {
    const change = meta.from && meta.to ? `${pipelineLabel(meta.from)} → ${pipelineLabel(meta.to)}` : 'Đổi quy trình'
    return meta.note?.trim() ? `${change} · ${meta.note.trim()}` : change
  }
  if (entry.action === 'order.message') return 'Nhắn người mua (mở hội thoại mới)'
  if (entry.action === 'order.assign') {
    const name = users.find((u) => u.id === meta.to)?.displayName
    return meta.to ? `Giao cho ${name ?? 'thành viên khác'}` : 'Bỏ người phụ trách'
  }
  return null
}

function financeSourceLabel(source: string): string {
  if (source === 'Settled') return 'đã quyết toán'
  if (source === 'Estimated') return 'ước tính'
  if (source === 'Actual') return 'giá xưởng thực tế'
  if (source === 'Cogs') return 'sổ giá vốn'
  if (source === 'EstimatedPercent') return '% ước tính'
  return 'chưa có'
}

function shortDate(iso?: string | null): string {
  return iso ? new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }) : '·'
}

function PayRow({ label, value, sub = false, total = false, negative = false }: { label: React.ReactNode; value: React.ReactNode; sub?: boolean; total?: boolean; negative?: boolean }) {
  return (
    <div className={`od-pay__row${sub ? ' od-pay__row--sub' : ''}${total ? ' od-pay__row--total' : ''}${negative ? ' od-pay__row--neg' : ''}${label === 'Thực nhận' ? ' od-pay__row--earnings' : ''}`}>
      <span>{label}</span>
      <span className="od-pay__value">{value}</span>
    </div>
  )
}

export function OrderDetailPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { id = '' } = useParams()
  const toast = useToast()
  const queryClient = useQueryClient()
  const [note, setNote] = useState('')
  const [taskComposerOpen, setTaskComposerOpen] = useState(false)
  const [messageOpen, setMessageOpen] = useState(false)
  const [selectedTask, setSelectedTask] = useState<WorkTask | null>(null)
  // Mốc "bây giờ" chốt lúc mở trang — đủ cho SLA và mốc giao dự kiến, tránh gọi Date.now() trong render
  const [openedAt] = useState(() => Date.now())
  const order = useQuery({ queryKey: ['orders', id], queryFn: () => apiFetch<Order>(`/api/orders/${id}`), enabled: Boolean(id) })
  const timeline = useQuery({ queryKey: ['orders', id, 'timeline'], queryFn: () => apiFetch<OrderTimelineEntry[]>(`/api/orders/${id}/timeline`), enabled: Boolean(id) })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const tasks = useQuery({ queryKey: ['tasks'], queryFn: () => apiFetch<WorkTask[]>('/api/tasks'), enabled: Boolean(id) })
  // Địa chỉ đầy đủ đọc thẳng từ eBay mỗi lần mở trang, không lưu DB (OD.5); lỗi thì vẫn còn tên + ZIP thành phố đã đồng bộ.
  const shipTo = useQuery({ queryKey: ['orders', id, 'ship-to'], queryFn: () => apiFetch<OrderShipTo>(`/api/orders/${id}/ship-to`), enabled: Boolean(id), retry: false, staleTime: 5 * 60_000 })
  const relatedTasks = (tasks.data ?? []).filter((task) => task.linkedEntityType === 'Order' && task.linkedEntityId === id)
  const history = (timeline.data ?? []).flatMap((entry) => {
    const text = timelineText(entry, users.data ?? [])
    return text ? [{ ...entry, text }] : []
  })

  const setPipeline = useMutation({
    mutationFn: (status: string) => apiFetch<Order>(`/api/orders/${id}/pipeline`, { method: 'PUT', body: JSON.stringify({ status, note: note.trim() || undefined }) }),
    onMutate: async (status) => {
      await queryClient.cancelQueries({ queryKey: ['orders'] })
      return { rollback: patchOrderCaches(queryClient, id, { pipelineStatus: status as Order['pipelineStatus'] }) }
    },
    onSuccess: (updated) => {
      toast.show(`Quy trình → ${pipelineLabel(updated.pipelineStatus)}.`)
      setNote('')
      patchOrderCaches(queryClient, id, updated)
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật trạng thái.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['orders'] }),
  })
  const setAssignee = useMutation({
    mutationFn: (userId: string) => apiFetch<Order>(`/api/orders/${id}/assignee`, { method: 'PUT', body: JSON.stringify({ assigneeUserId: userId || null }) }),
    onMutate: async (userId) => {
      await queryClient.cancelQueries({ queryKey: ['orders'] })
      const member = (users.data ?? []).find((u) => u.id === userId)
      return { rollback: patchOrderCaches(queryClient, id, { assigneeUserId: userId || null, assigneeName: member?.displayName ?? null }) }
    },
    onSuccess: (updated) => {
      toast.show(updated.assigneeName ? `Đã giao cho ${updated.assigneeName}.` : 'Đã bỏ người phụ trách.')
      patchOrderCaches(queryClient, id, updated)
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể giao người phụ trách.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['orders'] }),
  })

  if (order.isLoading) {
    return (
      <Page>
        <PageHeader breadcrumbs={[...CRUMBS, { label: 'Đang tải…' }]} title="Chi tiết đơn hàng" />
        <div className="od-layout" aria-busy="true">
          <div className="od-col">
            <Card><SkeletonRows rows={3} thumb label="Đang tải đơn hàng…" /></Card>
            <Card><SkeletonText lines={4} /></Card>
          </div>
          <div className="od-col"><Card><SkeletonText lines={5} /></Card></div>
        </div>
      </Page>
    )
  }
  if (order.isError || !order.data) {
    return (
      <Page>
        <PageHeader breadcrumbs={[...CRUMBS, { label: 'Không tải được' }]} title="Chi tiết đơn hàng" />
        <ErrorBanner title="Không tải được đơn hàng" message={order.error instanceof HttpError ? order.error.message : 'Kiểm tra kết nối rồi thử lại.'} onRetry={() => void order.refetch()} />
      </Page>
    )
  }
  const row = order.data
  const sla = orderSla(row, openedAt)
  const mkt = marketplaceStatus(row, openedAt)
  const funds = fundsState(row)
  const orderMoney = row.money
  const settlement = row.settlement
  const teamUsers = (users.data ?? []).filter((u) => u.isActive)
  const shipped = row.fulfillmentStatus === 'FULFILLED' || row.pipelineStatus === 'Shipped' || row.pipelineStatus === 'Completed'
  const cancelled = row.cancelState === 'CANCELED' || row.paymentStatus === 'FULLY_REFUNDED'
  const delivered = shipped && Boolean(row.deliverByDate) && new Date(row.deliverByDate!).getTime() < openedAt
  const paidAt = row.paidAt ?? (row.paymentStatus === 'PAID' ? row.orderDate : null)
  const holding = isPaymentHeld(row)
  const holdRelease = expectedHoldRelease(row)
  // Nút đi tiếp dùng đúng mutation và ghi chú đang có; danh sách chọn vẫn cho phép xử lý các trường hợp ngoại lệ.
  const nextStage = ({ Unprocessed: 'SentToSupplier', Queued: 'SentToSupplier', SentToSupplier: 'InProduction', InProduction: 'Shipped', Shipped: 'Completed' } as Record<string, string>)[row.pipelineStatus]
  const flowIndex = FLOW.findIndex((step) => step.id === (row.pipelineStatus === 'Queued' ? 'Unprocessed' : row.pipelineStatus))
  const offFlow = flowIndex < 0 // Thất bại / Đã hủy: không nằm trên thanh bước

  const slaBadge = !cancelled && !shipped && sla.hoursLeft != null
    ? <Badge tone={sla.overdue ? 'critical' : sla.dueToday ? 'warning' : 'success'} dot>{sla.label}</Badge>
    : null

  function copyId() {
    void navigator.clipboard.writeText(row.ebayOrderId)
    toast.show('Đã sao chép mã đơn.')
  }

  const trackings = [...new Map(row.lines.filter((line) => line.trackingNumber).map((line) => [line.trackingNumber!, line])).values()]
  const serviceLabel = shippingServiceLabel(shipTo.data?.shippingServiceCode ?? row.shippingSummary)
  const recipientName = shipTo.data?.fullName || row.buyerName || row.buyerUsername || 'Người mua'
  const addressLines = shipTo.data ? shipToLines(shipTo.data) : []
  const fallbackPlace = buyerPlace(row)

  function copyAddress() {
    void navigator.clipboard.writeText([recipientName, ...addressLines].join('\n'))
    toast.show('Đã sao chép tên + địa chỉ.')
  }

  const amount = (value?: number | null) => value == null ? 'Chưa có' : orderMoneyText(value, row.currency)
  const deduction = (value?: number | null) => value == null ? 'Chưa có' : `−${money(Math.abs(value), row.currency)}`
  const feeLabel = orderMoney?.feeSource === 'Settled' ? 'Đã đối chiếu' : orderMoney?.feeSource === 'Estimated' ? 'Tạm tính theo eBay' : 'Chờ eBay tính phí'

  return (
    <Page>
      <PageHeader
        breadcrumbs={[...CRUMBS, { label: `#${row.ebayOrderId}` }]}
        title={<span className="od-order-title"><span>#{row.ebayOrderId}</span><button type="button" className="od-copy" aria-label="Sao chép mã đơn" title="Sao chép mã đơn" onClick={copyId}><CopySimple size={17} /></button></span>}
        meta={<span className="od-badges"><Badge tone={badgeToneFromLegacy(mkt.cls)} title={mkt.hint}>{mkt.label}</Badge>{slaBadge}{row.adState === 'Yes' ? <span className="od-ad-badge"><Icon name="broadcast" size={13} /><Badge tone="info">Quảng cáo</Badge></span> : null}</span>}
        subtitle={`${row.storeName || 'Cửa hàng eBay'} · Đặt lúc ${formatDateTime(row.orderDate)}${row.salesRecordReference ? ` · Sales record #${row.salesRecordReference}` : ''}`}
        secondaryActions={row.buyerUsername && canOperate ? <Button icon="chat" onClick={() => setMessageOpen(true)}>Nhắn người mua</Button> : null}
      />

      {row.buyerCheckoutNote ? <Banner tone="warning" title="Ghi chú người mua">{row.buyerCheckoutNote}</Banner> : null}

      <div className="od-layout">
        <div className="od-col">
          <Card flush>
            <CardHeader icon="product" title="Sản phẩm" count={row.lines.length} />
            <CardSection flush>
              {row.lines.length === 0 ? <EmptyState compact icon="product" title="Chưa đồng bộ được sản phẩm từ eBay" /> : (
                <ul className="od-items" aria-label="Sản phẩm trong đơn">
                  {row.lines.map((line) => (
                    <li key={line.lineItemId} className="od-item">
                      {line.imageUrl ? <img src={line.imageUrl} alt="" width={56} height={56} loading="lazy" /> : <span className="od-item__ph"><Icon name="product" size={20} /></span>}
                      <div className="od-item__copy">
                        <strong>{line.title}</strong>
                        {line.variationSummary ? <small>{line.variationSummary}</small> : null}
                        <small>Mã sản phẩm <span className="mono">{line.itemId || line.lineItemId}</span>{line.sku ? <> · SKU <span className="mono">{line.sku}</span></> : null}</small>
                      </div>
                      <span className="od-item__qty">SL {line.quantity}{canViewFinance && line.quantity > 1 ? <> × {money(line.price, row.currency)}</> : null}</span>
                      {canViewFinance ? <strong className="od-item__total">{money(line.price * line.quantity, row.currency)}</strong> : null}
                    </li>
                  ))}
                </ul>
              )}
            </CardSection>
          </Card>

          {canViewFinance ? (
            <Card flush>
              <CardHeader icon="finance" iconTone="green" title="Tài chính" actions={<Badge tone={funds.tone} dot title={funds.hint}>{funds.label}{holding && holdRelease ? ` · nhả ${holdRelease}` : ''}</Badge>} />
              <CardSection>
                <div className="od-pay">
                  {/* Dòng nào eBay chưa trả thì ẩn, không in "Chưa có" từng dòng (Minsu 2026-09-25: tiền phải nhìn rõ). */}
                  {/* Tiền hàng chỉ tách dòng khi có ship/giảm giá; người mua trả chỉ hiện khi khác tổng (có thuế) — mỗi số một lần (Minsu 2026-09-29). */}
                  {row.finance?.itemSubtotal != null && (row.finance.shippingPaidByBuyer || row.finance.discount) ? <PayRow sub label="Tổng tiền hàng" value={amount(row.finance.itemSubtotal)} /> : null}
                  {row.finance?.shippingPaidByBuyer ? <PayRow sub label="Phí vận chuyển người mua trả" value={amount(row.finance.shippingPaidByBuyer)} /> : null}
                  {row.finance?.discount ? <PayRow sub negative label="Giảm giá" value={deduction(row.finance.discount)} /> : null}
                  <PayRow total label="Tổng bạn nhận" value={amount(orderMoney?.totalSellerReceives)} />
                  {orderMoney?.buyerPaid != null && orderMoney.buyerPaid !== orderMoney.totalSellerReceives ? (
                    <PayRow sub label={<>Người mua đã trả{orderMoney.tax ? <small className="od-fee-source">gồm thuế {money(orderMoney.tax, row.currency)} eBay nộp hộ</small> : null}</>} value={amount(orderMoney.buyerPaid)} />
                  ) : null}
                </div>
              </CardSection>
              <CardSection>
                <div className="od-pay">
                  {orderMoney?.sellingFee == null && orderMoney?.net == null ? (
                    // Chưa có phí lẫn thực nhận: một dòng chờ thay cho 3 dòng "Chưa có".
                    <p className="od-pending">Phí eBay và thực nhận: <strong>chờ eBay tính</strong> — thường trong 1 giờ sau khi khách thanh toán.</p>
                  ) : (
                    <>
                      <PayRow sub negative={orderMoney?.sellingFee != null} label={<>Phí bán hàng eBay <small className="od-fee-source">{feeLabel}</small></>} value={orderMoney?.sellingFee != null ? deduction(orderMoney.sellingFee) : 'Chưa có · chờ eBay đối chiếu, thường trong 1 giờ'} />
                      {orderMoney?.adFee ? <PayRow sub negative label="Phí quảng cáo" value={deduction(orderMoney.adFee)} /> : null}
                      {orderMoney?.shippingCostMarketplace ? <PayRow sub negative label="Phí vận chuyển eBay" value={deduction(orderMoney.shippingCostMarketplace)} /> : null}
                      {settlement && settlement.refundAmount !== 0 ? (
                        <>
                          <PayRow sub negative label="Đã hoàn cho người mua" value={`−${money(Math.abs(settlement.refundAmount) + settlement.refundFeeCredit, row.currency)}`} />
                          <PayRow sub label="eBay hoàn lại phí" value={`+${money(settlement.refundFeeCredit, row.currency)}`} />
                          <PayRow sub negative label="Người bán chịu" value={deduction(orderMoney?.refundBySeller)} />
                        </>
                      ) : null}
                      <PayRow total label="Thực nhận" value={orderMoney?.net != null ? <>{amount(orderMoney.net)}{orderMoney.netSource === 'Estimated' ? <small className="od-estimate">tạm tính</small> : null}</> : <span className="od-pay__missing">Chưa có · chờ eBay tính phí</span>} />
                    </>
                  )}
                </div>
              </CardSection>
              <CardSection>
                <div className="od-pay">
                  {holding && canViewFinance && row.paymentHoldAmount != null && Math.abs(row.paymentHoldAmount - (orderMoney?.net ?? 0)) > 0.005 ? <PayRow sub label="eBay đang giữ" value={amount(row.paymentHoldAmount)} /> : null}
                  {settlement?.payoutExternalId ? <PayRow sub label="Đợt thanh toán" value={<>{settlement.payoutExternalId}{settlement.payoutDate ? ` · ${formatDateTime(settlement.payoutDate)}` : ''}</>} /> : null}
                  {orderMoney?.productionCost != null ? <PayRow sub negative={orderMoney.productionCost > 0} label={<>Chi phí sản xuất <small className="od-fee-source">{financeSourceLabel(orderMoney.productionCostSource ?? 'None')}</small></>} value={orderMoney.productionCost > 0 ? deduction(orderMoney.productionCost) : amount(0)} /> : null}
                  {orderMoney?.profit != null ? (
                    <>
                      <PayRow total label="Lợi nhuận ước tính" value={amount(orderMoney.profit)} />
                      {orderMoney.margin != null ? <PayRow sub label="Biên lợi nhuận" value={`${orderMoney.margin.toFixed(1)}%`} /> : null}
                    </>
                  ) : <p className="od-pending">Lợi nhuận: {orderMoney?.productionCost == null ? (orderMoney?.net == null ? 'cần phí eBay và giá vốn để tính.' : 'chưa nhập giá vốn.') : 'chờ eBay tính phí.'}</p>}
                </div>
                {orderMoney?.feeSource === 'Estimated' || orderMoney?.netSource === 'Estimated' ? <p className="fine-print od-fine">Số tạm tính có thể thay đổi khi eBay đối chiếu phí. Báo cáo Tài chính dùng số liệu riêng.</p> : null}
              </CardSection>
            </Card>
          ) : null}

          {/* Task chỉ hiện khi có; lịch sử nằm trong thẻ Xử lý nội bộ (OD.6). */}
          {tasks.isError ? <ErrorBanner title="Không tải được task liên quan" message="Kiểm tra kết nối rồi thử lại." onRetry={() => void tasks.refetch()} /> : null}
          {relatedTasks.length > 0 ? (
            <Card flush>
              <CardHeader icon="check" title="Task liên quan" count={relatedTasks.length} />
              <div className="od-tasks">{relatedTasks.map((task) => <TaskCard key={task.id} task={task} variant="row" onOpen={setSelectedTask} />)}</div>
            </Card>
          ) : null}
        </div>

        <div className="od-col">
          {/* OD.6: thanh bước bấm được thay ô chọn; ghi chú ngay cạnh nút sang bước kế; lịch sử đọc được ở cuối thẻ (Minsu 2026-09-29: "chưa mượt mà"). */}
          <Card>
            <CardHeader icon="activity" iconTone="sage" title="Xử lý nội bộ" actions={canOperate ? <Button size="sm" icon="alert" onClick={() => setTaskComposerOpen(true)}>Báo vấn đề</Button> : null} />
            {offFlow ? (
              <div className="od-offflow"><Badge tone="critical">{pipelineLabel(row.pipelineStatus)}</Badge>{canOperate && row.pipelineStatus === 'Failed' ? <Button size="sm" variant="plain" onClick={() => setPipeline.mutate('Unprocessed')}>Mở lại đơn</Button> : null}</div>
            ) : (
              <ol className="od-flow" aria-label="Quy trình nội bộ">
                {FLOW.map((step, index) => {
                  const state = index < flowIndex ? 'done' : index === flowIndex ? 'current' : 'todo'
                  return (
                    <li key={step.id} className={`od-flow__step is-${state}`}>
                      {canOperate && state !== 'current' ? (
                        <button type="button" disabled={setPipeline.isPending} onClick={() => setPipeline.mutate(step.id)} title={`Chuyển sang ${pipelineLabel(step.id)}`} aria-label={`Chuyển sang ${pipelineLabel(step.id)}`}>{step.short}</button>
                      ) : <span aria-current={state === 'current' ? 'step' : undefined}>{step.short}</span>}
                    </li>
                  )
                })}
              </ol>
            )}
            {canOperate && nextStage ? (
              <form className="od-next" onSubmit={(event) => { event.preventDefault(); setPipeline.mutate(nextStage) }}>
                <input value={note} onChange={(event) => setNote(event.target.value)} placeholder="Ghi chú (tùy chọn)" title="Mã đơn NCC, lưu ý đóng gói… — lưu kèm lần chuyển bước" aria-label="Ghi chú kèm lần chuyển bước" />
                <Button type="submit" variant="primary" icon="arrow" loading={setPipeline.isPending}>{pipelineLabel(nextStage)}</Button>
              </form>
            ) : null}
            <dl className="od-kv od-kv--top">
              <div className="od-kv__control"><dt>Người phụ trách</dt><dd>{canOperate ? (
                <AppSelect compact fullWidth aria-label="Người phụ trách" value={row.assigneeUserId ?? ''} onChange={(event) => setAssignee.mutate(event.target.value)} disabled={setAssignee.isPending}>
                  <option value="">Chưa giao</option>
                  {teamUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
                </AppSelect>
              ) : (row.assigneeName ?? 'Chưa giao')}</dd></div>
              {row.pulledAt ? <div><dt>Kéo đơn</dt><dd>{formatDateTime(row.pulledAt)}{row.pulledByName ? ` · ${row.pulledByName}` : ''}</dd></div> : null}
              {row.fulfillmentNote ? <div><dt>Ghi chú</dt><dd>{row.fulfillmentNote}</dd></div> : null}
            </dl>
            {timeline.isError ? <p className="od-history__error">Không tải được lịch sử · <button type="button" className="od-link" onClick={() => void timeline.refetch()}>Thử lại</button></p> : null}
            {history.length > 0 ? (
              <ol className="od-history" aria-label="Lịch sử xử lý">
                {history.map((entry, index) => (
                  <li key={`${entry.createdAt}-${index}`}><span>{entry.text}</span><small>{entry.actorName ?? 'hệ thống'} · {timeAgo(entry.createdAt, openedAt)}</small></li>
                ))}
              </ol>
            ) : null}
          </Card>

          {/* OD.5: tên + địa chỉ đầy đủ để đối chiếu / đặt hàng NCC; username đã có ở nút Nhắn người mua (Minsu 2026-09-29). */}
          <Card>
            <CardHeader icon="account" title="Người mua" actions={addressLines.length > 0 ? <button type="button" className="od-copy" aria-label="Sao chép tên và địa chỉ" title="Sao chép tên + địa chỉ" onClick={copyAddress}><CopySimple size={17} /></button> : null} />
            <address className="od-address">
              <strong>{recipientName}</strong>
              {shipTo.isLoading ? <SkeletonText lines={2} /> : null}
              {addressLines.map((line) => <span key={line}>{line}</span>)}
              {shipTo.isError ? <>{fallbackPlace ? <span>{fallbackPlace}</span> : null}<small className="od-address__note">Chưa đọc được địa chỉ đầy đủ từ eBay · <button type="button" className="od-link" onClick={() => void shipTo.refetch()}>Thử lại</button></small></> : null}
            </address>
          </Card>

          {/* Giao hàng theo giai đoạn: chưa gửi → hạn gửi + hạn giao; đã gửi → vận đơn. Mỗi ngày chỉ hiện một lần, không còn thẻ Vận đơn trống. */}
          <Card>
            <CardHeader icon="truck" title="Giao hàng" />
            {cancelled ? <p className="od-pending">{mkt.label} — không còn hạn gửi hàng.</p> : (
              <ol className="od-steps" aria-label="Tiến trình đơn">
                <li className={paidAt ? 'is-done' : ''}><b>{paidAt ? 'Đã trả' : 'Chưa trả'}</b>{paidAt ? <small>{shortDate(paidAt)}</small> : null}</li>
                <li className={shipped ? 'is-done' : ''}><b>{shipped ? 'Đã gửi' : 'Gửi trước'}</b>{!shipped && row.shipByDate ? <small>{formatDateTime(row.shipByDate)}</small> : null}</li>
                <li className={delivered ? 'is-done' : ''}><b>{delivered ? 'Đã giao' : shipped ? 'Giao dự kiến' : 'Giao trước'}</b>{row.deliverByDate ? <small>{delivered ? shortDate(row.deliverByDate) : formatDateTime(row.deliverByDate)}</small> : null}</li>
              </ol>
            )}
            {serviceLabel || trackings.length > 0 || (shipped && !cancelled) ? (
              <dl className="od-kv">
                {serviceLabel ? <div><dt>Dịch vụ người mua chọn</dt><dd>{serviceLabel}</dd></div> : null}
                {trackings.map((line) => (
                  <div key={line.trackingNumber}><dt>Vận đơn{line.shippingCarrier ? <small>{line.shippingCarrier}</small> : null}</dt><dd><a className="tlink mono" href={trackingUrl(line.trackingNumber!, line.shippingCarrier)} target="_blank" rel="noreferrer">{line.trackingNumber}</a></dd></div>
                ))}
                {shipped && !cancelled && trackings.length === 0 ? <div><dt>Vận đơn</dt><dd className="muted">eBay ghi đã gửi, chưa có mã</dd></div> : null}
              </dl>
            ) : null}
          </Card>
        </div>
      </div>

      <TaskDetailDrawer task={selectedTask} onClose={() => setSelectedTask(null)} />
      <OrderDetailIssue order={row} open={taskComposerOpen} onClose={() => setTaskComposerOpen(false)} />
      <OrderDetailMessage order={row} open={messageOpen} onClose={() => setMessageOpen(false)} />
    </Page>
  )
}
