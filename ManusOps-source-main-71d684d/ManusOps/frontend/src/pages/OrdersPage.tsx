import { useMemo, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { CopySimple } from '@phosphor-icons/react'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { InfoPanel } from '../components/InfoPanel'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { money, timeAgo, trackingUrl } from '../lib/format'
import { useListParams, useParamListState, useParamSearch, useParamState } from '../lib/useListParams'
import { patchOrderCaches } from '../lib/optimistic'
import { PIPELINE_STATUSES, buyerDisplayName, buyerPlace, expectedHoldRelease, exportOrdersCsv, fundsState, loadViews, netBreakdown, orderMoneyText, orderSla, orderSlaKey, orderStatusSummary, pipelineLabel, saveViews, type OrdersView } from '../lib/orders'
import type { EbayAccount, Order, User } from '../types'
import { Badge, Banner, BulkBar, Button, Card, CardHeader, DataTable, Drawer, EmptyState, ErrorBanner, FilterChip, Filters, LinkButton, Page, PageHeader, SkeletonRows, Tabs, type BadgeTone, type TabItem, type TableColumn } from '../ui'
import { OrderFlowBoard } from './OrderFlowBoard'
import './OrdersPage.css'

// P1 (2026-09-05): trang Đơn hàng chuyển sang bộ nền Shopify (HANDOFF-UI-SHOPIFY-20260905.md mục 2–4).
// Giữ nguyên dữ liệu, cột tùy chọn, quyền, bộ lọc, thao tác hàng loạt và Xem nhanh; chỉ đổi cách hiển thị:
// khung Page/PageHeader, tab trạng thái trong thẻ bảng, hàng lọc chuẩn, badge xám nhạt, vạch đỏ chỉ cho quá hạn.
// Mốc "bây giờ" lấy từ lúc dữ liệu về (react-query) — không gọi Date.now() trong render.

type TabId = '' | 'overdue' | 'dueToday' | 'unprocessed' | 'processing' | 'shipped' | 'done'

const TABS: { id: TabId; label: string; tone?: TabItem['tone'] }[] = [
  { id: '', label: 'Tất cả' },
  { id: 'overdue', label: 'Quá hạn', tone: 'critical' },
  { id: 'dueToday', label: 'Đến hạn hôm nay', tone: 'warning' },
  { id: 'unprocessed', label: 'Chưa kéo đơn' },
  { id: 'processing', label: 'Đang xử lý', tone: 'info' },
  { id: 'shipped', label: 'Đã gửi', tone: 'success' },
  { id: 'done', label: 'Đã xong' },
]

function matchTab(order: Order, tab: TabId, now: number): boolean {
  const sla = orderSla(order, now)
  switch (tab) {
    case 'overdue': return sla.overdue
    case 'dueToday': return !sla.overdue && sla.dueToday
    case 'unprocessed': return fulfillState(order) === 'todo'
    case 'processing': return fulfillState(order) === 'doing'
    case 'shipped': return fulfillState(order) === 'shipped'
    case 'done': return fulfillState(order) === 'closed' || order.pipelineStatus === 'Completed'
    default: return true
  }
}

const SLA_OPTIONS = [
  { id: 'overdue', label: 'Quá hạn' },
  { id: 'dueToday', label: 'Đến hạn hôm nay' },
  { id: 'ok', label: 'Đúng hạn' },
  { id: 'none', label: 'Không có hạn gửi' },
]

/** Cột bật/tắt được — Sản phẩm, Trạng thái, Thực nhận luôn hiện. Mặc định gọn như bảng vận hành. */
const COLUMN_OPTIONS = [
  { id: 'funds', label: 'Tiền về' },
  { id: 'internal', label: 'Xử lý nội bộ' },
  { id: 'buyer', label: 'Người mua' },
  { id: 'soldAt', label: 'Ngày đặt' },
  { id: 'paidAt', label: 'Ngày thanh toán' },
  { id: 'subtotal', label: 'Tạm tính' },
  { id: 'fee', label: 'Phí eBay' },
  { id: 'ads', label: 'Phí quảng cáo' },
  { id: 'discount', label: 'Giảm giá' },
  { id: 'shipPaid', label: 'Phí vận chuyển người mua trả' },
  { id: 'assignee', label: 'Người phụ trách' },
]
// P1 (2026-09-06, Minsu chốt): bộ mặc định vừa màn 1440 không cuộn — người mua ở dòng phụ ô Đơn hàng, tổng cộng + phí dưới Thực nhận,
// mã vận đơn nằm trong ô Xử lý của đơn đã gửi. Bật thêm cột ở "Cột dữ liệu" thì bảng cuộn ngang, cột menu dính phải.
// O2 (2026-09-25, Minsu: mã đơn lặp, ba cột cùng báo "đã gửi"): bỏ hẳn cột Mã đơn / Tổng cộng / Vận đơn / Hạn gửi — mã ở ô Đơn hàng,
// tổng ở dòng phụ Thực nhận, vận đơn ở ô Xử lý, hạn gửi gộp vào cột Tình trạng.
const DEFAULT_COLUMNS = ['soldAt', 'funds', 'internal']
// Đổi key để reset lựa chọn cột cũ khi bộ mặc định thay đổi
const COLUMNS_KEY = 'em.orders.columns.v9'

function loadColumns(): string[] {
  try {
    const raw = localStorage.getItem(COLUMNS_KEY)
    const parsed = raw ? (JSON.parse(raw) as string[]) : null
    return parsed && parsed.length > 0 ? parsed : [...DEFAULT_COLUMNS]
  } catch {
    return [...DEFAULT_COLUMNS]
  }
}

/** Fulfillment đã xử lý tới đâu — suy từ cả sàn lẫn quy trình nội bộ, để "Chưa xử lý" không bao giờ trùng với đơn eBay đã gửi. */
type FulfillState = 'todo' | 'doing' | 'shipped' | 'closed'
function fulfillState(order: Order): FulfillState {
  if (order.cancelState === 'CANCELED' || order.paymentStatus === 'FULLY_REFUNDED' || order.pipelineStatus === 'Cancelled' || order.pipelineStatus === 'Failed') return 'closed'
  if (order.fulfillmentStatus === 'FULFILLED' || order.pipelineStatus === 'Shipped' || order.pipelineStatus === 'Completed') return 'shipped'
  if (order.pipelineStatus === 'Queued' || order.pipelineStatus === 'SentToSupplier' || order.pipelineStatus === 'InProduction') return 'doing'
  return 'todo'
}
/** Đơn vừa về trong 24 giờ và chưa ai đụng — Fulfillment cần thấy ngay cái mới. */
function isFreshOrder(order: Order, now: number): boolean {
  return fulfillState(order) === 'todo' && now - new Date(order.orderDate).getTime() < 24 * 3_600_000
}
function internalState(order: Order): { label: string; tone: BadgeTone } {
  const fs = fulfillState(order)
  if (fs === 'closed') return { label: 'Đã đóng', tone: 'default' }
  if (fs === 'shipped') return { label: order.pipelineStatus === 'Completed' ? 'Hoàn tất' : 'Đã gửi hàng', tone: 'success' }
  if (fs === 'doing') return { label: pipelineLabel(order.pipelineStatus), tone: 'info' }
  return { label: 'Chưa kéo đơn', tone: 'warning' }
}

/** Chữ cái đầu cho avatar người phụ trách: "Nguyễn Văn An" → "VA"; một chữ thì lấy 2 ký tự đầu. */
function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return '·'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return (parts[parts.length - 2][0] + parts[parts.length - 1][0]).toUpperCase()
}

function shortDate(iso?: string | null): string {
  return iso ? new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }) : '·'
}

export function OrdersPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const toast = useToast()
  const queryClient = useQueryClient()
  const { patch: patchParams } = useListParams()
  const [search, setSearch] = useParamSearch('search')
  const [tabParam, setTab] = useParamState('tab')
  const view = params.get('view') === 'board' ? 'board' : 'table'
  // Link/bộ lọc cũ còn ghi completed/closed → gộp về "Đã xong".
  const tab = (tabParam === 'completed' || tabParam === 'closed' ? 'done' : tabParam) as TabId
  const [storeFilter, setStoreFilter] = useParamListState('stores')
  const [pipelineFilter, setPipelineFilter] = useParamListState('pipelines')
  const [slaFilter, setSlaFilter] = useParamListState('slas')
  const [assigneeFilter, setAssigneeFilter] = useParamListState('assignees')
  const [visibleColumns, setVisibleColumns] = useState<string[]>(loadColumns)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [drawerId, setDrawerId] = useState<string | null>(null)
  const [views, setViews] = useState<OrdersView[]>(loadViews)
  const [bulkAssignee, setBulkAssignee] = useState('')
  const [bulkPipeline, setBulkPipeline] = useState('')
  const [openedAt] = useState(() => Date.now())
  const ebayAccountId = params.get('shopId') ?? ''

  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const orders = useQuery({
    queryKey: ['orders', ebayAccountId],
    queryFn: () => {
      const query = new URLSearchParams()
      if (ebayAccountId) query.set('ebayAccountId', ebayAccountId)
      return apiFetch<Order[]>(`/api/orders${query.size ? `?${query}` : ''}`)
    },
  })
  // Mốc thời gian để tính SLA/"n giờ trước": lúc dữ liệu về, hoặc lúc mở trang khi chưa có dữ liệu.
  const now = orders.dataUpdatedAt || openedAt

  const rows = useMemo(() => orders.data ?? [], [orders.data])
  const counts = useMemo(() => {
    const byTab = Object.fromEntries(TABS.map((t) => [t.id, rows.filter((o) => matchTab(o, t.id, now)).length])) as Record<TabId, number>
    return { ...byTab, revenue: rows.reduce((sum, o) => sum + (o.total ?? 0), 0) }
  }, [rows, now])

  const filtered = useMemo(() => {
    const needle = search.trim().toLowerCase()
    return rows.filter((order) => {
      if (!matchTab(order, tab, now)) return false
      if (storeFilter.length > 0 && !storeFilter.includes(order.ebayAccountId)) return false
      if (pipelineFilter.length > 0 && !pipelineFilter.includes(order.pipelineStatus)) return false
      if (slaFilter.length > 0 && !slaFilter.includes(orderSlaKey(order, now))) return false
      if (assigneeFilter.length > 0) {
        const key = order.assigneeUserId ?? 'none'
        if (!assigneeFilter.includes(key)) return false
      }
      if (!needle) return true
      const hay = `${order.ebayOrderId} ${order.buyerUsername ?? ''} ${order.buyerName ?? ''} ${order.storeName ?? ''} ${order.assigneeName ?? ''} ${order.lines.map((line) => `${line.title} ${line.sku ?? ''} ${line.itemId ?? ''} ${line.trackingNumber ?? ''}`).join(' ')}`
      return hay.toLowerCase().includes(needle)
    })
  }, [rows, tab, now, search, storeFilter, pipelineFilter, slaFilter, assigneeFilter])

  const drawerOrder = drawerId ? rows.find((o) => o.id === drawerId) ?? null : null
  const teamUsers = (users.data ?? []).filter((u) => u.isActive)
  const hasFilters = Boolean(tab) || search.trim() !== '' || storeFilter.length > 0 || pipelineFilter.length > 0 || slaFilter.length > 0 || assigneeFilter.length > 0
  const matchingIds = useMemo(() => new Set(filtered.map((order) => order.id)), [filtered])

  async function mutateOrders(ids: string[], path: (id: string) => string, body: unknown, done: string) {
    let ok = 0
    let fail = 0
    for (const id of ids) {
      try {
        await apiFetch<Order>(path(id), { method: 'PUT', body: JSON.stringify(body) })
        ok += 1
      } catch {
        fail += 1
      }
    }
    await queryClient.invalidateQueries({ queryKey: ['orders'] })
    toast.show(fail === 0 ? `${done} ${ok} đơn.` : `${done} ${ok}/${ids.length} đơn; ${fail} đơn thất bại.`, fail === 0 ? undefined : 'error')
  }

  const bulkAssign = useMutation({
    mutationFn: () => mutateOrders([...selected], (id) => `/api/orders/${id}/assignee`, { assigneeUserId: bulkAssignee || null }, 'Đã giao'),
    onSuccess: () => setSelected(new Set()),
  })
  const bulkMove = useMutation({
    mutationFn: () => mutateOrders([...selected], (id) => `/api/orders/${id}/pipeline`, { status: bulkPipeline }, 'Đã chuyển'),
    onSuccess: () => setSelected(new Set()),
  })
  // Cập nhật lạc quan: badge đổi ngay lúc bấm; máy chủ từ chối thì trả lại và báo lỗi.
  // Ô ghi chú inline khi bấm "Đã kéo đơn" (mã đơn NCC, lưu ý đóng gói…) — lưu kèm ngày và người kéo.
  const [pullingId, setPullingId] = useState<string | null>(null)
  const [pullNote, setPullNote] = useState('')
  const setPipeline = useMutation({
    mutationFn: ({ id, status, note }: { id: string; status: string; note?: string }) => apiFetch<Order>(`/api/orders/${id}/pipeline`, { method: 'PUT', body: JSON.stringify({ status, note: note?.trim() || undefined }) }),
    onMutate: async ({ id, status, note }) => {
      await queryClient.cancelQueries({ queryKey: ['orders'] })
      const patch: Partial<Order> = { pipelineStatus: status as Order['pipelineStatus'] }
      if (status !== 'Unprocessed') { patch.pulledAt = new Date().toISOString(); patch.pulledByName = user?.displayName ?? null }
      if (note?.trim()) patch.fulfillmentNote = note.trim()
      return { rollback: patchOrderCaches(queryClient, id, patch) }
    },
    onSuccess: (row) => {
      toast.show(`Đơn #${row.ebayOrderId} → ${pipelineLabel(row.pipelineStatus)}.`)
      patchOrderCaches(queryClient, row.id, row)
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật trạng thái.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['orders'] }),
  })
  const setAssignee = useMutation({
    mutationFn: ({ id, userId }: { id: string; userId: string }) => apiFetch<Order>(`/api/orders/${id}/assignee`, { method: 'PUT', body: JSON.stringify({ assigneeUserId: userId || null }) }),
    onMutate: async ({ id, userId }) => {
      await queryClient.cancelQueries({ queryKey: ['orders'] })
      const member = teamUsers.find((u) => u.id === userId)
      return { rollback: patchOrderCaches(queryClient, id, { assigneeUserId: userId || null, assigneeName: member?.displayName ?? null }) }
    },
    onSuccess: (row) => {
      toast.show(row.assigneeName ? `Đã giao cho ${row.assigneeName}.` : 'Đã bỏ người phụ trách.')
      patchOrderCaches(queryClient, row.id, row)
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể giao người phụ trách.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['orders'] }),
  })

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }
  function toggleAll() {
    setSelected((current) => current.size === filtered.length ? new Set() : new Set(filtered.map((o) => o.id)))
  }
  function changeTab(next: TabId) {
    setTab(next)
    setSelected(new Set())
  }
  function clearFilters() {
    patchParams({ tab: '', search: '', stores: [], pipelines: [], slas: [], assignees: [] })
    setSelected(new Set())
  }
  function saveCurrentView() {
    const name = window.prompt('Tên bộ lọc (ví dụ: "Đơn US chưa gửi"):')?.trim()
    if (!name) return
    const next = [...views.filter((v) => v.name !== name), { name, tab, search, shopId: ebayAccountId, assignee: '', stores: storeFilter, pipelines: pipelineFilter, slas: slaFilter, assignees: assigneeFilter }]
    setViews(next)
    saveViews(next)
    toast.show(`Đã lưu bộ lọc “${name}”.`)
  }
  function applyView(view: OrdersView) {
    patchParams({ tab: view.tab, search: view.search, stores: view.stores ?? [], pipelines: view.pipelines ?? [], slas: view.slas ?? [], assignees: view.assignees ?? (view.assignee ? [view.assignee] : []), shopId: view.shopId })
  }
  function changeColumns(next: string[]) {
    const value = next.length > 0 ? next : [...DEFAULT_COLUMNS]
    setVisibleColumns(value)
    try { localStorage.setItem(COLUMNS_KEY, JSON.stringify(value)) } catch { /* localStorage bị chặn thì chỉ mất ghi nhớ */ }
  }
  function removeView(name: string) {
    const next = views.filter((v) => v.name !== name)
    setViews(next)
    saveViews(next)
  }
  function copyId(id: string) {
    void navigator.clipboard.writeText(id)
    toast.show(`Đã sao chép ${id}.`)
  }

  const multiStore = (stores.data?.length ?? 0) > 1
  const showCol = new Set(visibleColumns)
  const financialColumns = new Set(['subtotal', 'fee', 'ads', 'discount', 'shipPaid', 'net', 'funds'])
  const orderColumns: TableColumn<Order>[] = ([
    ...(canOperate ? [{ key: 'check', width: 36, header: <input type="checkbox" checked={selected.size === filtered.length && filtered.length > 0} onChange={toggleAll} aria-label="Chọn tất cả" /> }] : []),
    { key: 'soldAt', label: 'Ngày đặt', sort: (o) => o.orderDate },
    { key: 'product', label: 'Đơn hàng', sort: (o) => o.ebayOrderId },
    { key: 'status', label: 'Tình trạng', sort: (o) => orderStatusSummary(o, now).rank * 1e6 + (orderSla(o, now).hoursLeft ?? 0) },
    { key: 'funds', label: 'Tiền về', sort: (o) => fundsState(o).label },
    { key: 'internal', label: 'Xử lý', sort: (o) => o.pipelineStatus },
    { key: 'net', label: <span title="Thực nhận = tổng người bán nhận (không gồm thuế eBay thu hộ) − phí bán eBay − phí quảng cáo (QC). ≈ là số tạm tính, chờ eBay đối chiếu.">Thực nhận</span>, align: 'right', sort: (o) => o.money?.net ?? null },
    { key: 'subtotal', label: 'Tạm tính', align: 'right', sort: (o) => o.finance?.itemSubtotal ?? null },
    { key: 'fee', label: 'Phí bán eBay', align: 'right', sort: (o) => o.money?.sellingFee ?? null },
    { key: 'ads', label: 'Phí quảng cáo', align: 'right', sort: (o) => o.money?.adFee ?? null },
    { key: 'discount', label: 'Giảm giá', align: 'right', sort: (o) => o.finance?.discount ?? null },
    { key: 'shipPaid', label: 'Phí vận chuyển', align: 'right', sort: (o) => o.finance?.shippingPaidByBuyer ?? null },
    { key: 'buyer', label: 'Người mua', sort: (o) => o.buyerName ?? o.buyerUsername ?? null },
    { key: 'assignee', label: 'Người phụ trách', sort: (o) => o.assigneeName ?? null },
    { key: 'paidAt', label: 'Ngày thanh toán', sort: (o) => o.paidAt ?? null },
    { key: 'menu', width: 44, sticky: 'right' },
  ] as TableColumn<Order>[]).filter((col) => {
    if (!canViewFinance && financialColumns.has(col.key)) return false
    return col.key === 'check' || col.key === 'product' || col.key === 'status' || col.key === 'net' || col.key === 'menu' || showCol.has(col.key)
  })

  const ready = !orders.isLoading && !orders.isError
  const tabItems: TabItem<TabId>[] = TABS.map((item) => ({ ...item, count: ready ? counts[item.id] : null }))
  const filteredTotal = filtered.reduce((sum, o) => sum + (o.total ?? 0), 0)

  return (
    <Page width="full">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Đơn hàng' }]}
        title="Đơn hàng"
        info={<InfoPanel title="Hướng dẫn Đơn hàng" sections={[
          { h: 'Đọc bảng', p: 'Mỗi đơn một dòng. Cột Tiền về cho biết tiền đã về tài khoản chưa. Thực nhận trừ phí đã đối chiếu; nếu eBay mới báo phí dự kiến sẽ có nhãn tạm tính. Chưa có phí thì chờ eBay tính. Vạch đỏ bên trái là đơn quá hạn gửi; dòng chữ xám là đơn đã hủy hoặc hoàn tiền.' },
          { h: 'Cột Xử lý', p: 'Chưa kéo đơn = Fulfillment chưa kéo và eBay chưa ghi nhận gửi. Bấm "Đã kéo đơn" khi kéo về xử lý, ghi chú nếu cần; hệ thống ghi ngày và người kéo. Gửi hàng trên Seller Hub thì eBay báo và hệ thống tự chuyển sang Đã gửi hàng. eBay hủy thì tự Đã đóng. Nhãn "Mới" là đơn về trong 24 giờ chưa ai kéo.' },
          { h: 'Cột và bộ lọc', p: 'Nút Cột dữ liệu bật thêm Phí eBay, Phí quảng cáo, Giảm giá, Người phụ trách… Lưu bộ lọc ghi nhớ tab và bộ lọc hiện tại.' },
        ]} />}
        meta={ready ? (
          <span className="orders-meta">
            <b>{rows.length}</b> đơn
            {canViewFinance ? <> · <b>{money(counts.revenue)}</b></> : null}
            {' · '}
            <span title="Đồng bộ với eBay mỗi 5 phút; trạng thái nội bộ do bạn cập nhật">Tải lúc {orders.dataUpdatedAt ? new Date(orders.dataUpdatedAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : '…'}</span>
          </span>
        ) : null}
      />

      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem, lọc và xuất dữ liệu đơn hàng.</Banner> : null}

      <div className="orders-toolbar">
        <div className="orders-toolbar__scope">
          {multiStore ? <FilterChip label="Cửa hàng" selected={storeFilter} onChange={setStoreFilter} options={(stores.data ?? []).map((store) => ({ id: store.id, label: store.storeName || store.username || 'Cửa hàng eBay' }))} /> : null}
        </div>
        <div className="orders-toolbar__actions">
          <Tabs variant="segmented" items={[{ id: 'table', label: 'Bảng' }, { id: 'board', label: 'Luồng' }]} value={view} onChange={(next) => patchParams({ view: next === 'board' ? 'board' : '' })} ariaLabel="Chế độ xem đơn hàng" />
          {canViewFinance ? <Button variant="dark" icon="source" onClick={() => exportOrdersCsv(filtered)} disabled={filtered.length === 0}>Xuất CSV</Button> : null}
          <Button icon="refresh" loading={orders.isFetching} onClick={() => void orders.refetch()}>Tải lại</Button>
        </div>
      </div>

      <Card flush>
        <CardHeader icon="orders" title={view === 'board' ? 'Luồng đơn hàng' : 'Danh sách đơn hàng'} count={ready ? rows.length : undefined} description={view === 'board' ? 'Theo dõi các bước xử lý; mở thẻ để Xem nhanh.' : 'Lọc theo trạng thái và xử lý từng đơn trong bảng.'} />
        <Tabs items={tabItems} value={tab} onChange={changeTab} ariaLabel="Lọc nhanh đơn hàng" />

        <Filters
          search={{ value: search, onChange: setSearch, placeholder: 'Tìm mã đơn, người mua, sản phẩm, tracking…', label: 'Tìm đơn hàng' }}
          onSave={saveCurrentView}
          trailing={<>
            {ready && filtered.length > 0 ? (
              <span className="orders-results"><b>{filtered.length}</b>{filtered.length !== rows.length ? <span>/{rows.length}</span> : null} kết quả{canViewFinance ? <> · <b>{money(filteredTotal)}</b></> : null}</span>
            ) : null}
            {view === 'table' ? <FilterChip gear label="Cột dữ liệu" selected={visibleColumns} onChange={changeColumns} options={canViewFinance ? COLUMN_OPTIONS : COLUMN_OPTIONS.filter((column) => !financialColumns.has(column.id))} /> : null}
          </>}
        >
          <FilterChip label="Trạng thái nội bộ" selected={pipelineFilter} onChange={setPipelineFilter} options={PIPELINE_STATUSES.map((status) => ({ id: status.id, label: status.label }))} />
          <FilterChip label="Hạn gửi" selected={slaFilter} onChange={setSlaFilter} options={SLA_OPTIONS} />
          <FilterChip label="Người phụ trách" selected={assigneeFilter} onChange={setAssigneeFilter} options={[{ id: 'none', label: 'Chưa giao' }, ...teamUsers.map((member) => ({ id: member.id, label: member.displayName }))]} />
        </Filters>

        {views.length > 0 ? (
          <div className="orders-views" aria-label="Bộ lọc đã lưu">
            <span>Bộ lọc đã lưu:</span>
            {views.map((view) => (
              <span key={view.name} className="orders-view">
                <button type="button" className="tsw" onClick={() => applyView(view)}>{view.name}</button>
                <button type="button" className="tsw orders-view__x" aria-label={`Xóa bộ lọc ${view.name}`} onClick={() => removeView(view.name)}><Icon name="close" size={12} /></button>
              </span>
            ))}
          </div>
        ) : null}

        {orders.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải đơn hàng…" /> : null}
        {orders.isError ? <div className="orders-state"><ErrorBanner title="Không tải được đơn hàng" message={orders.error instanceof HttpError ? orders.error.message : 'Kiểm tra kết nối rồi thử lại.'} onRetry={() => void orders.refetch()} /></div> : null}
        {ready && rows.length === 0 ? <EmptyState icon="inbox" title="Chưa có đơn hàng" description="Đơn hàng sẽ xuất hiện sau khi eBay đồng bộ (mỗi 5 phút). Hệ thống không hiển thị dữ liệu mẫu." /> : null}
        {ready && view === 'table' && rows.length > 0 && filtered.length === 0 ? (
          <EmptyState icon="search" title="Không có đơn nào khớp bộ lọc" description="Thử bỏ bớt bộ lọc hoặc chọn tab Tất cả." action={hasFilters ? <Button onClick={clearFilters}>Xóa bộ lọc</Button> : undefined} />
        ) : null}

        {ready && view === 'board' && rows.length > 0 ? <OrderFlowBoard orders={rows} matchingIds={matchingIds} isFiltering={hasFilters} now={now} onOpen={(order) => setDrawerId(order.id)} onShowTable={() => patchParams({ view: '' })} /> : null}

        {ready && view === 'table' && filtered.length > 0 ? (
          <div className="orders-table"><DataTable
            columns={orderColumns}
            rows={filtered}
            rowHeight="lg"
            caption="Danh sách đơn hàng"
            renderRow={(order) => {
              const sla = orderSla(order, now)
              const qty = order.lines.reduce((sum, line) => sum + line.quantity, 0)
              const status = orderStatusSummary(order, now)
              const first = order.lines[0]
              const funds = fundsState(order)
              const displayMoney = order.money
              // Cột riêng đang bật thì dòng phụ bỏ phần đó; số tổng chỉ bỏ khi đúng bằng Tạm tính (không ship / giảm giá) để phép trừ vẫn khớp.
              const net = netBreakdown(order, { subtotal: showCol.has('subtotal') && order.finance?.itemSubtotal === displayMoney?.totalSellerReceives, fee: showCol.has('fee'), ads: showCol.has('ads') })
              const closedByMarket = order.cancelState === 'CANCELED' || order.paymentStatus === 'FULLY_REFUNDED'
              const shipped = order.fulfillmentStatus === 'FULFILLED' || order.pipelineStatus === 'Shipped' || order.pipelineStatus === 'Completed'
              const tracking = order.lines.find((line) => line.trackingNumber)
              const paidAt = order.paidAt ?? (order.paymentStatus === 'PAID' ? order.orderDate : null)
              const fs = fulfillState(order)
              const fresh = isFreshOrder(order, now)
              const internal = internalState(order)
              // Người mua = tên + "ZIP Thành phố, Bang", không kèm username (Minsu 2026-09-25).
              const buyerLine = [buyerDisplayName(order), buyerPlace(order)].filter(Boolean).join(' · ')
              const rowClass = ['orders-row', closedByMarket ? 'orders-row--closed' : '', sla.overdue && !closedByMarket ? 'orders-row--overdue' : '', selected.has(order.id) ? 'is-selected' : ''].filter(Boolean).join(' ')
              return (
                <tr key={order.id} className={rowClass}>
                  {canOperate ? <td><input type="checkbox" checked={selected.has(order.id)} onChange={() => toggle(order.id)} aria-label={`Chọn ${order.ebayOrderId}`} /></td> : null}
                  {showCol.has('soldAt') ? <td className="orders-date" title={new Date(order.orderDate).toLocaleString('vi-VN')}><span>{new Date(order.orderDate).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })}</span><small>{timeAgo(order.orderDate, now)}</small></td> : null}
                  <td>
                    <div className="orders-product">
                      <Link to={`/orders/${order.id}`} className="orders-thumb" aria-label={`Mở đơn ${order.ebayOrderId}`}>{first?.imageUrl ? <img src={first.imageUrl} alt="" width={40} height={40} loading="lazy" /> : <Icon name="product" size={18} />}</Link>
                      <div className="orders-product__copy">
                        <span className="orders-product__id">
                          {fresh ? <Badge tone="attention" title="Về trong 24 giờ qua, chưa ai kéo đơn">Mới</Badge> : null}
                          <Link to={`/orders/${order.id}`} className="orders-copy">{order.ebayOrderId}</Link>
                          <button type="button" className="tsw orders-copy-icon" aria-label="Sao chép mã đơn" title="Sao chép mã đơn" onClick={() => copyId(order.ebayOrderId)}><CopySimple size={13} aria-hidden="true" /></button>
                          {order.buyerCheckoutNote ? <span className="orders-note" role="img" aria-label="Có ghi chú người mua" title={`Ghi chú người mua: ${order.buyerCheckoutNote}`}><Icon name="note" size={12} /></span> : null}
                          {multiStore && order.storeName ? <span className="orders-product__store">· {order.storeName}</span> : null}
                          {order.adState === 'Yes' ? <Badge tone="info"><Icon name="broadcast" size={12} />Quảng cáo</Badge> : null}
                        </span>
                        <Link to={`/orders/${order.id}`} className="orders-product__title" title={first?.title}>{qty}x {first?.title || 'Chưa có tiêu đề sản phẩm'}</Link>
                        <span className="orders-product__sub" title={buyerLine}>{[first?.sku ? `SKU ${first.sku}` : first?.itemId ? `#${first.itemId}` : '', order.lines.length > 1 ? `+${order.lines.length - 1} sản phẩm` : '', showCol.has('buyer') ? '' : buyerLine].filter(Boolean).join(' · ')}</span>
                      </div>
                    </div>
                  </td>
                  <td>
                    <span className="orders-status" title={status.title}>
                      <Badge tone={status.tone} dot={status.rank <= 1}>{status.label}</Badge>
                      {status.sub ? <small>{status.sub}</small> : null}
                      {/* Vận đơn là thông tin giao hàng → ở Tình trạng, dưới "Giao dự kiến"; cột Xử lý chỉ còn việc nội bộ (Minsu 2026-09-29). */}
                      {fs === 'shipped' ? (tracking
                        ? <a className="orders-track" href={trackingUrl(tracking.trackingNumber!, tracking.shippingCarrier)} target="_blank" rel="noreferrer" title={`${tracking.shippingCarrier ?? 'Hãng vận chuyển'} ${tracking.trackingNumber} — bấm để theo dõi`}><Icon name="truck" size={13} /><span>{tracking.trackingNumber}</span></a>
                        : <small>chưa có mã vận đơn</small>) : null}
                    </span>
                  </td>
                  {canViewFinance && showCol.has('funds') ? <td><Badge tone={funds.tone} title={funds.hint}>{funds.label}</Badge></td> : null}
                  {showCol.has('internal') ? (
                    <td>
                      {/* Lưới đặt ở div: td mang display:grid thì mất tính ô bảng, dòng đổi nền (hover/chọn) để lại mảng trắng (O2.1). */}
                      <div className="orders-internal">
                        {fs === 'shipped' ? (
                          // Đã gửi: việc nội bộ xong — trạng thái + vận đơn nằm ở cột Tình trạng, ô này để trống (O2.4, O2.11).
                          null
                        ) : fs === 'closed' ? (
                          order.pipelineStatus === 'Failed' ? <Badge tone="critical">{pipelineLabel('Failed')}</Badge> : null
                        ) : (
                          <>
                          <Badge tone={internal.tone}>{internal.label}</Badge>
                          {order.pulledAt ? <small title={order.fulfillmentNote ?? undefined}>Kéo {shortDate(order.pulledAt)}{order.pulledByName ? ` · ${order.pulledByName}` : ''}</small> : order.assigneeName ? <small>{order.assigneeName}</small> : null}
                          {order.fulfillmentNote && fs !== 'todo' ? <small className="orders-fnote" title={order.fulfillmentNote}>{order.fulfillmentNote}</small> : null}
                          {canOperate && fs === 'todo' && pullingId !== order.id ? (
                            <Button size="sm" disabled={setPipeline.isPending} onClick={() => { setPullingId(order.id); setPullNote('') }}>Đã kéo đơn</Button>
                          ) : null}
                          {canOperate && pullingId === order.id ? (
                            <form className="orders-pull" onSubmit={(event) => { event.preventDefault(); setPipeline.mutate({ id: order.id, status: 'SentToSupplier', note: pullNote }); setPullingId(null) }}>
                              <input autoFocus value={pullNote} onChange={(event) => setPullNote(event.target.value)} placeholder="Ghi chú (mã đơn NCC, lưu ý…) — không bắt buộc" aria-label="Ghi chú fulfillment" onKeyDown={(event) => { if (event.key === 'Escape') setPullingId(null) }} />
                              <span className="orders-pull__actions"><Button type="submit" size="sm">Lưu</Button><Button size="sm" variant="plain" onClick={() => setPullingId(null)}>Hủy</Button></span>
                            </form>
                          ) : null}
                          {canOperate && fs === 'doing' ? <Button size="sm" disabled={setPipeline.isPending} onClick={(event) => { setPipeline.mutate({ id: order.id, status: 'Shipped' }); event.currentTarget.blur() }} title="Đã gửi hàng. Gửi trên Seller Hub thì eBay tự báo, không cần bấm.">Đã gửi</Button> : null}
                          </>
                        )}
                      </div>
                    </td>
                  ) : null}
                  {canViewFinance ? (
                    <td className="align-r orders-money">
                      {/* Số đen; chỉ âm mới đỏ, 0 thì nhạt — màu xanh "đã về tài khoản" bỏ vì đã có cột Tiền về (Minsu 2026-09-29). */}
                      {displayMoney?.net != null ? <strong className={displayMoney.net < 0 ? 'neg' : displayMoney.net === 0 ? 'muted' : undefined} title={net.title}>{displayMoney.netSource === 'Estimated' ? '≈ ' : ''}{orderMoneyText(displayMoney.net, order.currency)}</strong> : <span className="orders-money__missing">Chờ eBay tính phí</span>}
                      {net.sub ? <small title={net.title}>{net.sub}</small> : null}
                    </td>
                  ) : null}
                  {canViewFinance && showCol.has('subtotal') ? <td className="align-r orders-money">{order.finance?.itemSubtotal != null ? money(order.finance.itemSubtotal, order.finance.currency) : null}</td> : null}
                  {canViewFinance && showCol.has('fee') ? <td className="align-r orders-money">{displayMoney?.sellingFee != null ? <span className="neg">−{money(displayMoney.sellingFee, order.currency)}</span> : null}</td> : null}
                  {canViewFinance && showCol.has('ads') ? <td className="align-r orders-money">{/* Chỉ đơn quảng cáo mới có phí: có số thì in, đơn QC chưa đối chiếu ghi "Chờ eBay", đơn thường để trống (Minsu 2026-09-29). */}{displayMoney?.adFee != null && displayMoney.adFee > 0 ? <span className="neg">−{money(displayMoney.adFee, order.currency)}</span> : order.adState === 'Yes' && displayMoney?.adFee == null ? <span className="muted" title="eBay thu phí quảng cáo thành khoản riêng, thường vài giờ sau khi bán">Chờ eBay</span> : null}</td> : null}
                  {canViewFinance && showCol.has('discount') ? <td className="align-r orders-money">{order.finance?.discount != null ? <span className="neg">−{money(order.finance.discount, order.currency)}</span> : <span className="muted">Chưa có</span>}</td> : null}
                  {canViewFinance && showCol.has('shipPaid') ? <td className="align-r orders-money">{order.finance?.shippingPaidByBuyer != null ? money(order.finance.shippingPaidByBuyer, order.currency) : <span className="muted">Chưa có</span>}</td> : null}
                  {showCol.has('buyer') ? <td className="orders-buyer"><strong>{buyerDisplayName(order)}</strong>{buyerPlace(order) ? <small>{buyerPlace(order)}</small> : null}</td> : null}
                  {showCol.has('assignee') ? <td>{order.assigneeName ? <span className="orders-assignee"><span className="orders-avatar" aria-hidden="true">{initials(order.assigneeName)}</span>{order.assigneeName}</span> : <span className="orders-assignee orders-assignee--none">Chưa giao</span>}</td> : null}
                  {showCol.has('paidAt') ? <td className="tnum">{paidAt ? shortDate(paidAt) : <span className="muted">Chưa</span>}</td> : null}
                  <td className="sticky-r">
                    <RowMenu ariaLabel={`Thao tác cho đơn ${order.ebayOrderId}`} items={[
                      { label: !closedByMarket && !shipped ? 'Xử lý đơn' : 'Mở chi tiết', onClick: () => navigate(`/orders/${order.id}`) },
                      { label: 'Xem nhanh', onClick: () => setDrawerId(order.id) },
                      { label: 'Sao chép mã đơn', onClick: () => copyId(order.ebayOrderId) },
                      ...(order.buyerUsername ? [{ label: 'Nhắn người mua', onClick: () => navigate(`/inbox?box=member&q=${encodeURIComponent(order.buyerUsername!)}`) }] : []),
                    ]} />
                  </td>
                </tr>
              )
            }}
          /></div>
        ) : null}
      </Card>

      {canOperate ? (
        <BulkBar count={selected.size} noun="đơn" onClear={() => setSelected(new Set())}>
          <AppSelect compact value={bulkAssignee} onChange={(event) => setBulkAssignee(event.target.value)} aria-label="Giao cho">
            <option value="">Bỏ giao</option>
            {teamUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
          </AppSelect>
          <Button size="sm" disabled={bulkAssign.isPending} onClick={() => bulkAssign.mutate()}>Giao việc</Button>
          <AppSelect compact value={bulkPipeline} onChange={(event) => setBulkPipeline(event.target.value)} aria-label="Chuyển trạng thái">
            <option value="">Chọn trạng thái…</option>
            {PIPELINE_STATUSES.map((status) => <option key={status.id} value={status.id}>{status.label}</option>)}
          </AppSelect>
          <Button size="sm" disabled={!bulkPipeline || bulkMove.isPending} onClick={() => bulkMove.mutate()}>Chuyển trạng thái</Button>
          <Button size="sm" onClick={() => exportOrdersCsv(rows.filter((o) => selected.has(o.id)))}>Xuất CSV</Button>
        </BulkBar>
      ) : null}

      <Drawer open={Boolean(drawerOrder)} onClose={() => setDrawerId(null)} className="orders-drawer" kicker="Xem nhanh đơn hàng" title={drawerOrder ? <span className="orders-drawer__title"><Link to={`/orders/${drawerOrder.id}`}>#{drawerOrder.ebayOrderId}</Link><button type="button" className="tsw orders-copy-icon" aria-label="Sao chép mã đơn" title="Sao chép mã đơn" onClick={() => copyId(drawerOrder.ebayOrderId)}><CopySimple size={16} aria-hidden="true" /></button></span> : ''} description={drawerOrder ? `${drawerOrder.storeName || 'Cửa hàng eBay'} · ${timeAgo(drawerOrder.orderDate, now)}` : undefined} closeLabel="Đóng xem nhanh">
        {drawerOrder ? (
          <>
            {drawerOrder.adState === 'Yes' ? <Badge tone="info"><Icon name="broadcast" size={12} />Quảng cáo</Badge> : null}
            <dl className="orders-kv">
              <div><dt>Người mua</dt><dd>{buyerDisplayName(drawerOrder)}</dd></div>
              <div><dt>Cửa hàng</dt><dd>{drawerOrder.storeName || '·'}</dd></div>
              <div><dt>Tình trạng</dt><dd>{(() => { const st = orderStatusSummary(drawerOrder, now); return <span className="orders-status orders-status--end" title={st.title}><Badge tone={st.tone} dot={st.rank <= 1}>{st.label}</Badge>{st.sub ? <small>{st.sub}</small> : null}</span> })()}</dd></div>
              {buyerPlace(drawerOrder) ? <div><dt>Nơi nhận</dt><dd>{buyerPlace(drawerOrder)}</dd></div> : null}
              {drawerOrder.lines[0]?.trackingNumber ? <div><dt>Mã vận đơn</dt><dd className="mono">{drawerOrder.lines[0].trackingNumber}{drawerOrder.lines[0].shippingCarrier ? ` · ${drawerOrder.lines[0].shippingCarrier}` : ''}</dd></div> : null}
              {drawerOrder.buyerCheckoutNote ? <div><dt>Ghi chú người mua</dt><dd>{drawerOrder.buyerCheckoutNote}</dd></div> : null}
            </dl>
            {canViewFinance ? <section className="orders-drawer__money" aria-label="Tiền đơn">
              <h3>Tiền đơn</h3>
              <dl className="orders-kv">
                {drawerOrder.money ? <div><dt>Tổng bạn nhận</dt><dd>{money(drawerOrder.money.totalSellerReceives, drawerOrder.currency)}</dd></div> : null}
                {drawerOrder.money?.sellingFee != null ? <div><dt>Phí bán eBay</dt><dd className="neg">{`−${money(drawerOrder.money.sellingFee, drawerOrder.currency)}`}<small>{drawerOrder.money.feeSource === 'Estimated' ? 'Tạm tính theo eBay' : 'Đã đối chiếu'}</small></dd></div> : null}
                {drawerOrder.money?.adFee != null && drawerOrder.money.adFee > 0 ? <div><dt>Phí quảng cáo</dt><dd className="neg">−{money(drawerOrder.money.adFee, drawerOrder.currency)}</dd></div> : null}
                {/* Chưa có phí thì báo một lần ở Thực nhận — không lặp "Chờ eBay tính phí" ở cả dòng phí (Minsu 2026-09-25). */}
                {drawerOrder.money?.net != null ? (
                  <div className="orders-drawer__net"><dt>Thực nhận</dt><dd>{orderMoneyText(drawerOrder.money.net, drawerOrder.currency)}{drawerOrder.money.netSource === 'Estimated' ? <small>tạm tính</small> : null}</dd></div>
                ) : (
                  <div className="orders-drawer__pending"><dt>Thực nhận</dt><dd>Chờ eBay tính phí<small>thường trong 1 giờ</small></dd></div>
                )}
                <div><dt>Tiền về</dt><dd><Badge tone={fundsState(drawerOrder).tone} title={fundsState(drawerOrder).hint}>{fundsState(drawerOrder).label}</Badge>{expectedHoldRelease(drawerOrder) && fundsState(drawerOrder).label === 'eBay đang giữ' ? <small>Dự kiến nhả {expectedHoldRelease(drawerOrder)}</small> : null}</dd></div>
              </dl>
            </section> : null}
            {canOperate ? (
              <div className="orders-drawer__form">
                <label>Quy trình
                  <AppSelect fullWidth value={drawerOrder.pipelineStatus} onChange={(event) => setPipeline.mutate({ id: drawerOrder.id, status: event.target.value })} disabled={setPipeline.isPending}>
                    {PIPELINE_STATUSES.map((status) => <option key={status.id} value={status.id}>{status.label}</option>)}
                  </AppSelect>
                </label>
                <label>Người phụ trách
                  <AppSelect fullWidth value={drawerOrder.assigneeUserId ?? ''} onChange={(event) => setAssignee.mutate({ id: drawerOrder.id, userId: event.target.value })} disabled={setAssignee.isPending}>
                    <option value="">Chưa giao</option>
                    {teamUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
                  </AppSelect>
                </label>
              </div>
            ) : <Banner tone="info" className="orders-drawer__note">Quy trình: {pipelineLabel(drawerOrder.pipelineStatus)}. Người phụ trách: {drawerOrder.assigneeName ?? 'Chưa giao'}.</Banner>}
            <ul className="orders-drawer__lines" aria-label="Sản phẩm trong đơn">
              {drawerOrder.lines.map((line) => (
                <li key={line.lineItemId}>
                  <span className="orders-thumb">{line.imageUrl ? <img src={line.imageUrl} alt="" width={40} height={40} loading="lazy" /> : <Icon name="product" size={16} />}</span>
                  <div><strong>{line.title}</strong>{line.variationSummary ? <small>{line.variationSummary}</small> : null}<small>{line.sku || line.itemId || line.lineItemId} · x{line.quantity}</small></div>
                  {canViewFinance ? <span className="orders-money">{money(line.price, drawerOrder.currency)}</span> : null}
                </li>
              ))}
            </ul>
            <div className="drawer-actions"><LinkButton variant="primary" to={`/orders/${drawerOrder.id}`}>Mở chi tiết</LinkButton></div>
          </>
        ) : null}
      </Drawer>
    </Page>
  )
}
