import { useState, type ReactNode } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { exportCsv } from '../lib/csv'
import { money } from '../lib/format'
import { Badge, Banner, Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, KpiStrip, LinkButton, Page, PageHeader, SkeletonRows, SkeletonValue, Tabs, type BadgeTone, type TabItem, type TableColumn } from '../ui'
import type {
  BalanceReport, BalanceStore, CogsCoverage, CogsMissingRow, EbayAccount, FinanceSyncResult,
  Order, PayoutRow, PnlReport, SettlementSummary, SettlementTx,
} from '../types'
import './FinancePage.css'

/*
 * 4 màn Tài chính (Phase 6) — P3 giao diện Shopify (HANDOFF-UI-SHOPIFY-20260905.md): một khung trang, hàng tab, đổi nội dung theo tab.
 * Công thức chuẩn ở backend (FinanceMath, theo SPEC-TINH-NANG mục 5) — frontend chỉ hiển thị.
 * Số nào chưa có nguồn thật thì hiện "chưa có / tạm tính", không bịa.
 */

function useFinanceParams() {
  const [params, setParams] = useSearchParams()
  const days = params.get('days') ?? '30'
  const shopId = params.get('shopId') ?? ''
  const patch = (next: Record<string, string>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value) merged.set(key, value)
      else merged.delete(key)
    }
    setParams(merged, { replace: true })
  }
  return { days, shopId, patch }
}

function financeQuery(days: string, shopId: string): string {
  const search = new URLSearchParams({ days })
  if (shopId) search.set('shopId', shopId)
  return search.toString()
}

const NONE = <span className="dot-empty" aria-label="Không có">·</span>

function FinanceFilters({ days, shopId, patch, hideDays = false }: { days: string; shopId: string; patch: (next: Record<string, string>) => void; hideDays?: boolean }) {
  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  return (
    <>
      <AppSelect value={shopId} onChange={(event) => patch({ shopId: event.target.value })} aria-label="Cửa hàng" className="finance-store-select">
        <option value="">Tất cả cửa hàng</option>
        {(stores.data ?? []).map((store) => <option key={store.id} value={store.id}>{store.storeName ?? store.username}</option>)}
      </AppSelect>
      {hideDays ? null : (
        <AppSelect value={days} onChange={(event) => patch({ days: event.target.value })} aria-label="Khoảng thời gian">
          <option value="7">7 ngày</option>
          <option value="30">30 ngày</option>
          <option value="90">90 ngày</option>
        </AppSelect>
      )}
    </>
  )
}

type FinanceTabId = 'settlement' | 'pnl' | 'cogs' | 'payouts'

const FINANCE_TABS: (TabItem<FinanceTabId> & { to: string })[] = [
  { id: 'settlement', label: 'Quyết toán', to: '/finance' },
  { id: 'pnl', label: 'Báo cáo lãi/lỗ', to: '/finance/pnl' },
  { id: 'cogs', label: 'Giá vốn', to: '/finance/cogs' },
  { id: 'payouts', label: 'Số dư & tiền về', to: '/finance/payouts' },
]

/** Khung chung 4 tab: breadcrumb → tiêu đề "Tài chính" + (i) → bộ lọc/nút chính → hàng tab; giữ ?days&shopId khi đổi tab. */
function FinanceShell({ tab, info, subtitle, secondaryActions, primaryAction, children }: {
  tab: FinanceTabId
  info?: ReactNode
  subtitle: ReactNode
  secondaryActions?: ReactNode
  primaryAction?: ReactNode
  children: ReactNode
}) {
  const location = useLocation()
  // Tab là liên kết (mở tab mới / copy link được), mang theo ?days&shopId đang lọc.
  const tabs = FINANCE_TABS.map((item) => ({ ...item, to: `${item.to}${location.search}` }))
  return (
    <Page className="finance-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Tài chính' }]}
        title="Tài chính"
        info={info}
        subtitle={subtitle}
        secondaryActions={secondaryActions}
        primaryAction={primaryAction}
      >
        <Tabs variant="segmented" items={tabs} value={tab} ariaLabel="Mục tài chính" onChange={() => undefined} />
      </PageHeader>
      {children}
    </Page>
  )
}

function FinanceForbidden() {
  return (
    <Page className="finance-page">
      <PageHeader breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Tài chính' }]} title="Tài chính" />
      <Banner tone="critical" title="Vai trò Nhân viên không được truy cập tài chính.">
        Hãy liên hệ quản lý nếu bạn cần quyền Kế toán.
      </Banner>
    </Page>
  )
}

function SyncButton() {
  const toast = useToast()
  const queryClient = useQueryClient()
  const sync = useMutation({
    mutationFn: () => apiFetch<FinanceSyncResult>('/api/finance/sync', { method: 'POST' }),
    onSuccess: async (result) => {
      toast.show(`Đồng bộ xong: ${result.payouts} lần tiền về, ${result.transactions} giao dịch, ${result.matched} dòng đã đối chiếu.`)
      await queryClient.invalidateQueries({ queryKey: ['finance'] })
      await queryClient.invalidateQueries({ queryKey: ['orders'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể đồng bộ quyết toán.', 'error'),
  })
  return (
    <Button variant="primary" icon="refresh" loading={sync.isPending} onClick={() => sync.mutate()}>
      {sync.isPending ? 'Đang đồng bộ…' : 'Đồng bộ quyết toán'}
    </Button>
  )
}

function ExportButton({ onClick }: { onClick: () => void }) {
  return <Button size="sm" icon="source" onClick={onClick}>Xuất CSV</Button>
}

function payoutStatusTone(status: string): BadgeTone {
  const normalized = status.toUpperCase()
  if (normalized === 'SUCCEEDED') return 'success'
  if (normalized === 'REVERSED' || normalized.includes('FAILED')) return 'critical'
  return 'info'
}

// ==========================================================================
// Tab 1 - Settlement: KPI + kỳ payout + dòng chưa đối chiếu (match tay)
// ==========================================================================

function UnmatchedRow({ tx }: { tx: SettlementTx }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [orderId, setOrderId] = useState('')
  const orders = useQuery({
    queryKey: ['orders', tx.ebayAccountId],
    queryFn: () => apiFetch<Order[]>(`/api/orders?ebayAccountId=${tx.ebayAccountId}`),
  })
  const invalidate = async () => {
    await queryClient.invalidateQueries({ queryKey: ['finance'] })
    await queryClient.invalidateQueries({ queryKey: ['orders'] })
  }
  const match = useMutation({
    mutationFn: () => apiFetch<SettlementTx>(`/api/finance/transactions/${tx.id}/match`, {
      method: 'POST',
      body: JSON.stringify({ orderId }),
    }),
    onSuccess: async () => {
      toast.show(`Đã đối chiếu ${tx.externalTransactionId} và ghi vào nhật ký hệ thống.`)
      await invalidate()
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể đối chiếu.', 'error'),
  })
  const ignore = useMutation({
    mutationFn: () => apiFetch<void>(`/api/finance/transactions/${tx.id}/ignore`, { method: 'POST' }),
    onSuccess: async () => {
      toast.show('Đã đánh dấu bỏ qua và ghi vào nhật ký hệ thống.')
      await invalidate()
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể bỏ qua giao dịch.', 'error'),
  })

  return (
    <tr>
      <td className="id-cell">{tx.externalTransactionId}<small className="cell-sub">{tx.storeName}</small></td>
      <td><Badge>{tx.transactionType}</Badge></td>
      <td className={`mono align-r${tx.amount < 0 ? ' neg' : ''}`}>{money(tx.amount, tx.currency)}</td>
      <td className="mono align-r neg">{tx.feeAmount != null && tx.feeAmount !== 0 ? `−${money(Math.abs(tx.feeAmount), tx.currency)}` : NONE}</td>
      <td className="finance-date">{new Date(tx.transactionDate).toLocaleDateString('vi-VN')}{tx.memo ?? tx.externalOrderId ? <small className="cell-sub">{tx.memo ?? tx.externalOrderId}</small> : null}</td>
      <td>
        <div className="table-actions">
          <AppSelect value={orderId} onChange={(event) => setOrderId(event.target.value)} aria-label="Đối chiếu với đơn hàng" className="finance-match-select">
            <option value="">Chọn đơn để đối chiếu…</option>
            {(orders.data ?? []).map((order) => (
              <option key={order.id} value={order.id}>#{order.ebayOrderId} · {money(order.total, order.currency)}</option>
            ))}
          </AppSelect>
          <Button size="sm" disabled={!orderId} loading={match.isPending} onClick={() => match.mutate()}>Đối chiếu</Button>
          <Button size="sm" variant="plain" loading={ignore.isPending} onClick={() => ignore.mutate()}>Bỏ qua</Button>
        </div>
      </td>
    </tr>
  )
}

export function FinancePage() {
  const { user } = useAuth()
  const { days, shopId, patch } = useFinanceParams()
  const enabled = user?.role !== 'Employee'
  const summary = useQuery({
    queryKey: ['finance', 'settlement-summary', days, shopId],
    queryFn: () => apiFetch<SettlementSummary>(`/api/finance/settlement-summary?${financeQuery(days, shopId)}`),
    enabled,
  })
  const payouts = useQuery({
    queryKey: ['finance', 'payouts', days, shopId],
    queryFn: () => apiFetch<PayoutRow[]>(`/api/finance/payouts?${financeQuery(days, shopId)}`),
    enabled,
  })
  // Khoản cấp cửa hàng (phí thuê shop, điều chỉnh…): eBay không gắn mã đơn nên tự phân loại, chỉ để xem.
  const storeCharges = useQuery({
    queryKey: ['finance', 'store-charges', shopId],
    queryFn: () => apiFetch<SettlementTx[]>(`/api/finance/transactions?matchStatus=StoreCharge${shopId ? `&shopId=${shopId}` : ''}`),
  })
  const unmatched = useQuery({
    queryKey: ['finance', 'transactions', 'Unmatched', shopId],
    queryFn: () => apiFetch<SettlementTx[]>(`/api/finance/transactions?matchStatus=Unmatched${shopId ? `&shopId=${shopId}` : ''}`),
    enabled,
  })
  // UI-13: bảng "Số dư chờ thanh toán" - giải thích vì sao tiền chưa xuất hiện trong payout
  const balance = useQuery({
    queryKey: ['finance', 'balance', shopId],
    queryFn: () => apiFetch<BalanceReport>(`/api/finance/balance${shopId ? `?shopId=${shopId}` : ''}`),
    enabled,
  })
  if (!enabled) return <FinanceForbidden />
  const pendingStores = (balance.data?.stores ?? []).filter((s) => s.totalFunds !== null && s.totalFunds !== undefined)
  const data = summary.data
  const loading = summary.isLoading
  const unmatchedCount = data?.unmatchedCount ?? 0

  return (
    <FinanceShell
      tab="settlement"
      info={<InfoPanel title="Hướng dẫn quyết toán" sections={[
        { h: 'Quyết toán là gì?', p: 'Tiền về và phí lấy trực tiếp từ eBay Finances API, không phải dữ liệu mẫu. Hệ thống tự đồng bộ mỗi giờ; bấm "Đồng bộ quyết toán" để lấy ngay.' },
        { h: 'Số dư chờ thanh toán', p: 'eBay gộp nhiều đơn vào một lần tiền về. Tiền đã kiếm nhưng chưa nhận nằm trong bảng số dư chờ thanh toán theo ba trạng thái Khả dụng, Đang xử lý và Đang giữ.' },
        { h: 'Đối chiếu thủ công', p: 'Giao dịch không tự ghép được với đơn sẽ nằm trong bảng Chưa đối chiếu. Kế toán chọn đơn tương ứng hoặc bỏ qua; thao tác thủ công không bị lần đồng bộ sau ghi đè và luôn có nhật ký.' },
        { h: 'Dấu của số tiền', p: 'Hoàn tiền và khoản khấu trừ là số âm, hiển thị màu đỏ. Tiền về thành công hiển thị màu xanh. Một lần tiền về có thể gồm nhiều đơn.' },
      ]} />}
      subtitle="Tiền về và phí thực từ eBay Finances API; các dòng chưa ghép được sẽ được kế toán đối chiếu thủ công."
      secondaryActions={<FinanceFilters days={days} shopId={shopId} patch={patch} />}
      primaryAction={<SyncButton />}
    >
      {summary.isError ? <ErrorBanner title="Không thể tải quyết toán" message={summary.error instanceof HttpError ? summary.error.message : undefined} onRetry={() => void summary.refetch()} /> : null}

      <KpiStrip
        ariaLabel={`Settlement ${days} ngày`}
        items={[
          { key: 'payout', icon: 'finance', iconTone: 'green', label: `Tiền về (${days} ngày)`, value: loading ? <SkeletonValue /> : data ? money(data.payoutTotal, data.currency) : '—', helper: 'Tiền eBay đã chuyển về tài khoản', tone: (data?.payoutTotal ?? 0) > 0 ? 'success' : undefined },
          { key: 'fees', icon: 'finance', iconTone: 'green', label: 'Phí sàn đã quyết toán', value: loading ? <SkeletonValue /> : data ? money(data.settledFeeTotal, data.currency) : '—', helper: 'Số thật từ quyết toán, không ước tính' },
          { key: 'settled', icon: 'orders', iconTone: 'dark', label: 'Đơn có phí đã quyết toán', value: loading ? <SkeletonValue /> : data?.settledOrders ?? '—', helper: 'Đã khớp được dòng quyết toán vào đơn' },
          unmatchedCount > 0
            ? { key: 'unmatched', icon: 'activity', iconTone: 'sage', label: 'Cần kiểm tra', value: unmatchedCount, helper: 'Giao dịch có mã đơn nhưng chưa tìm thấy đơn', tone: 'warning' }
            : { key: 'store', icon: 'finance', iconTone: 'green', label: 'Chi phí cửa hàng', value: loading ? <SkeletonValue /> : data ? money(data.storeChargeTotal, data.currency) : '—', helper: `${data?.storeChargeCount ?? 0} khoản eBay thu ngoài đơn, đã tự phân loại` },
        ]}
      />

      {pendingStores.length > 0 ? (
        <Card flush>
          <CardHeader
            icon="finance" iconTone="green" title="Số dư chờ thanh toán"
            count={pendingStores.length}
            description="eBay báo qua seller_funds_summary. eBay gộp nhiều đơn vào một lần tiền về; tiền đã kiếm nhưng chưa nhận nằm tại đây trước khi xuất hiện trong bảng tiền về bên dưới."
          />
          <DataTable
            columns={([
              { key: 'store', label: 'Cửa hàng', sort: (s) => s.storeName },
              { key: 'available', label: 'Khả dụng', align: 'right', sort: (s) => s.availableFunds ?? null },
              { key: 'processing', label: 'Đang xử lý', align: 'right', sort: (s) => s.processingFunds ?? null },
              { key: 'hold', label: 'Đang giữ', align: 'right', sort: (s) => s.onHoldFunds ?? null },
            ] as TableColumn<BalanceStore>[])}
            rows={pendingStores}
            defaultPageSize={10}
            caption="Bảng số dư chờ thanh toán theo cửa hàng"
            renderRow={(store) => (
              <tr key={store.ebayAccountId}>
                <td><strong>{store.storeName}</strong></td>
                <td className={`mono align-r${(store.availableFunds ?? 0) < 0 ? ' neg' : ''}`}>{store.availableFunds != null ? money(store.availableFunds, store.fundsCurrency ?? 'USD') : NONE}</td>
                <td className="mono align-r">{store.processingFunds != null && store.processingFunds !== 0 ? money(store.processingFunds, store.fundsCurrency ?? 'USD') : NONE}</td>
                <td className={`mono align-r${(store.onHoldFunds ?? 0) > 0 ? ' status-need' : ''}`}>{store.onHoldFunds != null && store.onHoldFunds !== 0 ? money(store.onHoldFunds, store.fundsCurrency ?? 'USD') : NONE}</td>
              </tr>
            )}
          />
        </Card>
      ) : null}

      {(storeCharges.data ?? []).length > 0 ? (
        <Card flush>
          <CardHeader
            icon="finance" iconTone="green" title="Chi phí cửa hàng"
            count={storeCharges.data?.length}
            description="Khoản eBay thu hoặc trả ở cấp cửa hàng: phí thuê shop hàng tháng, điều chỉnh, trợ giá. eBay không gắn mã đơn nên hệ thống tự xếp vào đây, không cần đối chiếu tay."
            actions={<ExportButton onClick={() => exportCsv('store-charges', ['transaction', 'store', 'type', 'amount', 'date', 'memo'],
              (storeCharges.data ?? []).map((tx) => [tx.externalTransactionId, tx.storeName, tx.transactionType, tx.amount, tx.transactionDate, tx.memo ?? '']))} />}
          />
          <DataTable
            columns={([
              { key: 'id', label: 'Giao dịch', sort: (tx) => tx.externalTransactionId },
              { key: 'type', label: 'Loại', sort: (tx) => tx.transactionType },
              { key: 'amount', label: 'Số tiền', align: 'right', sort: (tx) => tx.amount },
              { key: 'date', label: 'Kỳ', sort: (tx) => tx.transactionDate },
            ] as TableColumn<SettlementTx>[])}
            rows={storeCharges.data ?? []}
            caption="Bảng chi phí cửa hàng"
            renderRow={(tx) => (
              <tr key={tx.id}>
                <td className="id-cell">{tx.externalTransactionId}<small className="cell-sub">{tx.storeName}</small></td>
                <td><Badge>{tx.transactionType}</Badge></td>
                <td className={`mono align-r ${tx.amount < 0 ? 'neg' : 'pos'}`}>{tx.amount < 0 ? '−' : ''}{money(Math.abs(tx.amount), tx.currency)}</td>
                <td className="finance-date">{new Date(tx.transactionDate).toLocaleDateString('vi-VN')}{tx.memo ? <small className="cell-sub">{tx.memo}</small> : null}</td>
              </tr>
            )}
          />
        </Card>
      ) : null}

      {unmatchedCount > 0 ? (
        <Card flush>
          <CardHeader
            icon="alert" iconTone="sage" title="Giao dịch chưa tìm thấy đơn"
            count={unmatched.data?.length ?? 0}
            description="Cần người kiểm tra: chọn đơn tương ứng để đối chiếu, hoặc bỏ qua. Mọi thao tác đều ghi nhật ký."
            actions={<ExportButton onClick={() => exportCsv('settlement-unmatched', ['transaction', 'store', 'type', 'amount', 'fee', 'date', 'memo'],
              (unmatched.data ?? []).map((tx) => [tx.externalTransactionId, tx.storeName, tx.transactionType, tx.amount, tx.feeAmount, tx.transactionDate, tx.memo ?? tx.externalOrderId ?? '']))} />}
          />
          {unmatched.isLoading ? <SkeletonRows rows={3} label="Đang tải giao dịch chưa đối chiếu…" /> : null}
          {unmatched.isError ? <ErrorBanner title="Không thể tải giao dịch chưa đối chiếu" onRetry={() => void unmatched.refetch()} /> : null}
          {(unmatched.data ?? []).length > 0 ? (
            <DataTable
              columns={([
                { key: 'id', label: 'Giao dịch', sort: (tx) => tx.externalTransactionId },
                { key: 'type', label: 'Loại', sort: (tx) => tx.transactionType },
                { key: 'amount', label: 'Số tiền', align: 'right', sort: (tx) => tx.amount },
                { key: 'fee', label: 'Phí', align: 'right', sort: (tx) => tx.feeAmount ?? null },
                { key: 'date', label: 'Ngày', sort: (tx) => tx.transactionDate },
                { key: 'match', label: 'Đối chiếu' },
              ] as TableColumn<SettlementTx>[])}
              rows={unmatched.data ?? []}
              caption="Bảng giao dịch chưa đối chiếu"
              renderRow={(tx) => <UnmatchedRow key={tx.id} tx={tx} />}
            />
          ) : null}
        </Card>
      ) : null}

      <Card flush>
        <CardHeader
          icon="finance" iconTone="green" title="Tiền về"
          count={payouts.isLoading ? undefined : payouts.data?.length ?? 0}
          description={`${days} ngày gần nhất`}
          actions={(payouts.data ?? []).length > 0 ? (
            <ExportButton onClick={() => exportCsv('payouts', ['payout', 'store', 'amount', 'currency', 'status', 'date', 'transactions'],
              (payouts.data ?? []).map((p) => [p.externalPayoutId, p.storeName, p.amount, p.currency, p.status, p.payoutDate, p.transactionCount]))} />
          ) : undefined}
        />
        {payouts.isLoading ? <SkeletonRows rows={5} label="Đang tải tiền về…" /> : null}
        {payouts.isError ? <ErrorBanner title="Không thể tải tiền về từ máy chủ" onRetry={() => void payouts.refetch()} /> : null}
        {!payouts.isLoading && !payouts.isError && (payouts.data ?? []).length === 0 ? (
          <EmptyState icon="finance" title="Chưa có lần tiền về nào từ eBay" description="Bảng chỉ hiển thị số liệu thật sau khi đồng bộ quyết toán và eBay trả dữ liệu; không dùng số mẫu." />
        ) : null}
        {(payouts.data ?? []).length > 0 ? (
          <DataTable
            columns={([
              { key: 'id', label: 'Mã tiền về', sort: (p) => p.externalPayoutId },
              { key: 'store', label: 'Cửa hàng', sort: (p) => p.storeName },
              { key: 'amount', label: 'Số tiền', align: 'right', sort: (p) => p.amount },
              { key: 'status', label: 'Trạng thái', sort: (p) => p.status },
              { key: 'date', label: 'Ngày', sort: (p) => p.payoutDate },
              { key: 'tx', label: 'Giao dịch', align: 'right', sort: (p) => p.transactionCount },
            ] as TableColumn<PayoutRow>[])}
            rows={payouts.data ?? []}
            caption="Bảng tiền về"
            renderRow={(payout) => (
              <tr key={payout.id}>
                <td className="id-cell">{payout.externalPayoutId}</td>
                <td>{payout.storeName}</td>
                <td className={`mono align-r finance-strong${payout.amount > 0 && payout.status.toUpperCase() === 'SUCCEEDED' ? ' pos' : payout.amount < 0 ? ' neg' : ''}`}>{money(payout.amount, payout.currency)}</td>
                <td><Badge tone={payoutStatusTone(payout.status)}>{payout.status}</Badge></td>
                <td>{new Date(payout.payoutDate).toLocaleDateString('vi-VN')}</td>
                <td className="mono align-r">{payout.transactionCount}</td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </FinanceShell>
  )
}

// ==========================================================================
// Tab 2 - Báo cáo lãi lỗ: banner độ phủ + bảng theo shop/nhân viên/nhóm
// ==========================================================================

export function PnlPage() {
  const { user } = useAuth()
  const { days, shopId, patch } = useFinanceParams()
  const [groupBy, setGroupBy] = useState('shop')
  const enabled = user?.role !== 'Employee'
  const report = useQuery({
    queryKey: ['finance', 'pnl', days, shopId, groupBy],
    queryFn: () => apiFetch<PnlReport>(`/api/finance/pnl?${financeQuery(days, shopId)}&groupBy=${groupBy}`),
    enabled,
  })
  if (!enabled) return <FinanceForbidden />
  const coverage = report.data?.coverage
  const totals = report.data?.totals
  const loading = report.isLoading
  const partial = Boolean(coverage && (coverage.cogsPct < 100 || coverage.feePct < 100))
  const groupLabel = groupBy === 'shop' ? 'cửa hàng' : groupBy === 'assignee' ? 'người phụ trách đơn' : groupBy === 'creator' ? 'người làm listing' : 'kênh'
  // Phí cửa hàng không phân bổ được cho một người → không trừ khi nhóm theo người
  const byPerson = groupBy === 'assignee' || groupBy === 'creator'
  const rows = report.data?.rows ?? []

  return (
    <FinanceShell
      tab="pnl"
      info={<InfoPanel title="Hướng dẫn báo cáo lãi/lỗ" sections={[
        { h: 'Công thức', p: 'Doanh thu = giá sản phẩm + phí vận chuyển người mua trả − giảm giá, không gồm thuế. Lợi nhuận = tiền thực nhận − phí sàn đã quyết toán − phí vận chuyển sàn − giá vốn + phí cửa hàng (khoản này đã mang dấu âm). Khi nhóm theo người (phụ trách đơn hoặc làm listing), phí cửa hàng không được phân bổ và không được trừ.' },
        { h: 'Vì sao có nhãn ước tính?', p: 'Đơn thiếu giá vốn hoặc phí sàn chưa quyết toán được tính phần thiếu là 0 nên lợi nhuận sẽ cao hơn thực tế. Banner độ phủ cho biết chính xác còn thiếu bao nhiêu.' },
        { h: 'Nhóm và xuất dữ liệu', p: 'Có thể xem theo cửa hàng, người phụ trách đơn, người làm listing hoặc kênh. Xuất CSV để tính lương hoặc hoa hồng bên ngoài hệ thống. Đơn đã hủy không được tính.' },
        { h: 'Người làm listing', p: 'Đơn được nối về listing qua mã item eBay, không có thì qua SKU. Đơn nhiều dòng tính cho người làm dòng có giá trị lớn nhất. Listing đăng ngoài app nằm ở dòng "Chưa rõ người làm".' },
      ]} />}
      subtitle="Lợi nhuận = tiền thực nhận − giá vốn − vận chuyển; dùng chung một công thức trên toàn hệ thống."
      secondaryActions={(
        <>
          <label className="finance-field">
            <span>Nhóm theo</span>
            <AppSelect aria-label="Nhóm theo" value={groupBy} onChange={(event) => setGroupBy(event.target.value)}>
              <option value="shop">Cửa hàng</option>
              <option value="creator">Người làm listing</option>
              <option value="assignee">Người phụ trách đơn</option>
              <option value="channel">Kênh</option>
            </AppSelect>
          </label>
          <FinanceFilters days={days} shopId={shopId} patch={patch} />
        </>
      )}
    >
      {report.isError ? <ErrorBanner title="Không thể tải báo cáo lãi/lỗ" onRetry={() => void report.refetch()} /> : null}
      {report.data?.mixedCurrencies ? (
        <Banner tone="warning" title={`Báo cáo gồm nhiều tiền tệ (${report.data.currencies.join(', ')})`}>
          Dòng tổng đang cộng chéo tiền tệ; hãy lọc theo từng cửa hàng để có số đúng.
        </Banner>
      ) : null}

      <KpiStrip
        ariaLabel={`Lãi/lỗ ${days} ngày`}
        items={[
          { key: 'revenue', icon: 'finance', iconTone: 'green', label: `Doanh thu (${days} ngày)`, value: loading ? <SkeletonValue /> : totals ? money(totals.revenue) : '—', helper: 'Người mua đã trả, đã trừ hoàn tiền' },
          {
            key: 'profit', icon: 'finance', iconTone: 'green',
            label: 'Lợi nhuận ròng',
            value: loading ? <SkeletonValue /> : totals ? money(totals.netProfit) : '—',
            helper: byPerson
              ? <span title="Phí cửa hàng không phân bổ cho từng người nên không được trừ ở chế độ này">Sau thuế, giá vốn, phí sàn và phí vận chuyển sàn; không gồm phí cửa hàng</span>
              : 'Sau thuế, giá vốn, phí sàn, phí vận chuyển sàn và phí cửa hàng',
            badge: partial && coverage ? <Badge tone="warning" title={`Giá vốn phủ ${coverage.cogsPct}%, phí sàn phủ ${coverage.feePct}% số đơn — phần thiếu tính bằng 0 nên lợi nhuận đang cao hơn thực tế`}>Phủ {Math.min(coverage.cogsPct, coverage.feePct)}%</Badge> : null,
            tone: totals ? (totals.netProfit > 0 ? 'success' : totals.netProfit < 0 ? 'critical' : undefined) : undefined,
          },
          { key: 'margin', icon: 'activity', iconTone: 'sage', label: 'Biên lợi nhuận TB', value: loading ? <SkeletonValue /> : totals?.marginPct != null ? `${totals.marginPct}%` : totals ? NONE : '—', helper: 'Lợi nhuận ròng trên doanh thu' },
          { key: 'orders', icon: 'orders', iconTone: 'dark', label: 'Đơn trong kỳ', value: loading ? <SkeletonValue /> : totals?.orders ?? '—', helper: 'Không tính đơn đã hủy' },
        ]}
      />

      {partial && coverage ? (
        <Banner tone="warning" title="Số liệu bên dưới đang cao hơn thực tế." action={<LinkButton size="sm" to="/finance/cogs">Nhập giá vốn</LinkButton>}>
          Chỉ {coverage.cogsPct}% đơn có giá vốn ({coverage.withCogs}/{coverage.orders}) và {coverage.feePct}% có phí sàn đã quyết toán ({coverage.withSettledFee}/{coverage.orders}); phần thiếu đang được ước tính là 0.
        </Banner>
      ) : coverage ? (
        <Banner tone="success" title="Dữ liệu đầy đủ">
          Toàn bộ {coverage.orders} đơn trong kỳ đã có giá vốn và phí sàn đã quyết toán.
        </Banner>
      ) : null}

      <Card flush>
        <CardHeader
          icon="finance" iconTone="green" title={`Lãi/lỗ theo ${groupLabel}`}
          count={loading ? undefined : rows.length}
          description={`${days} ngày gần nhất · không tính đơn đã hủy`}
          actions={rows.length > 0 ? (
            <ExportButton onClick={() => exportCsv(`pnl-by-${groupBy}`, ['group', 'orders', 'revenue', 'cogs', 'fees', 'shipping', 'storeCharges', 'profit', 'marginPct'],
              rows.map((row) => [row.label, row.orders, row.revenue, row.cogs, row.settledFees, row.shippingCost, row.storeCharges, row.netProfit, row.marginPct ?? '']))} />
          ) : undefined}
        />
        {loading ? <SkeletonRows rows={4} label="Đang tính báo cáo…" /> : null}
        {!loading && !report.isError && rows.length === 0 ? (
          <EmptyState icon="finance" title="Không có đơn trong kỳ" description="Báo cáo chỉ tính các đơn đã đồng bộ thật." />
        ) : null}
        {rows.length > 0 ? (
          <DataTable
            columns={([
              { key: 'label', label: 'Nhóm', sort: (row) => row.label },
              { key: 'orders', label: 'Đơn hàng', align: 'right', sort: (row) => row.orders },
              { key: 'revenue', label: 'Doanh thu', align: 'right', sort: (row) => row.revenue },
              { key: 'cogs', label: 'Giá vốn', align: 'right', sort: (row) => row.cogs },
              { key: 'fees', label: 'Phí sàn', align: 'right', sort: (row) => row.settledFees },
              { key: 'ship', label: 'Vận chuyển', align: 'right', sort: (row) => row.shippingCost },
              { key: 'storeCharges', label: byPerson ? <span title="Phí cửa hàng không phân bổ cho từng người nên không được trừ ở chế độ này">Chi phí cửa hàng</span> : 'Chi phí cửa hàng', align: 'right', sort: (row) => row.storeCharges },
              { key: 'profit', label: 'Lợi nhuận', align: 'right', sort: (row) => row.netProfit },
              { key: 'margin', label: 'Biên LN %', align: 'right', sort: (row) => row.marginPct ?? null },
            ] as TableColumn<PnlReport['rows'][number]>[])}
            rows={rows}
            caption={`Bảng lãi/lỗ theo ${groupLabel}`}
            footer={totals ? (
              <tr className="pnl-total-row">
                <td><strong>Tất cả</strong></td>
                <td className="mono align-r">{totals.orders}</td>
                <td className="mono align-r">{money(totals.revenue)}</td>
                <td className="mono align-r neg">{totals.cogs > 0 ? `−${money(totals.cogs)}` : NONE}</td>
                <td className="mono align-r neg">{totals.settledFees > 0 ? `−${money(totals.settledFees)}` : NONE}</td>
                <td className="mono align-r neg">{totals.shippingCost > 0 ? `−${money(totals.shippingCost)}` : NONE}</td>
                <td className="mono align-r neg">{totals.storeCharges !== 0 ? money(totals.storeCharges) : NONE}</td>
                <td className={`mono align-r ${totals.netProfit >= 0 ? 'pos' : 'neg'}`}><strong>{money(totals.netProfit)}</strong></td>
                <td className="mono align-r">{totals.marginPct != null ? `${totals.marginPct}%` : NONE}</td>
              </tr>
            ) : undefined}
            renderRow={(row) => {
              const storeChargeOnly = row.key === 'store-charges'
              return (
                <tr
                  key={row.key}
                  className={storeChargeOnly ? 'pnl-store-charge-row' : undefined}
                  title={storeChargeOnly ? 'Phí eBay thu ở cấp cửa hàng, không thuộc kênh nào' : undefined}
                >
                  <td>{row.unassigned ? <Badge tone="warning" dot>{row.label}</Badge> : <strong>{row.label}</strong>}</td>
                  {storeChargeOnly ? (
                    <>
                      <td />
                      <td />
                      <td />
                      <td />
                      <td />
                      <td className="mono align-r neg">{money(row.storeCharges)}</td>
                      <td className="mono align-r neg">{money(row.netProfit)}</td>
                      <td />
                    </>
                  ) : (
                    <>
                      <td className="mono align-r">{row.orders}</td>
                      <td className="mono align-r">{money(row.revenue)}</td>
                      <td className="mono align-r neg">{row.cogs > 0 ? `−${money(row.cogs)}` : <span className="muted">còn thiếu</span>}</td>
                      <td className="mono align-r neg">{row.settledFees > 0 ? `−${money(row.settledFees)}` : <span className="status-need">ước tính 0</span>}</td>
                      <td className="mono align-r neg">{row.shippingCost > 0 ? `−${money(row.shippingCost)}` : NONE}</td>
                      <td className="mono align-r neg">{row.storeCharges !== 0 ? money(row.storeCharges) : NONE}</td>
                      <td className={`mono align-r finance-strong ${row.netProfit >= 0 ? 'pos' : 'neg'}`}>{money(row.netProfit)}</td>
                      <td className="mono align-r">{row.marginPct != null ? `${row.marginPct}%` : NONE}</td>
                    </>
                  )}
                </tr>
              )
            }}
          />
        ) : null}
        <p className="fine-print finance-note">
          Công thức: doanh thu = giá sản phẩm + phí vận chuyển người mua trả − giảm giá, không gồm thuế ·
          lợi nhuận = tiền thực nhận − phí sàn đã quyết toán − phí vận chuyển sàn − giá vốn + phí cửa hàng (đã mang dấu âm). Phí cửa hàng không được phân bổ khi nhóm theo nhân viên. Phí chưa quyết toán được ghi nhãn và tạm tính là 0.
        </p>
      </Card>
    </FinanceShell>
  )
}

// ==========================================================================
// Tab 3 - COGS: độ phủ + danh sách thiếu sort theo doanh thu, nhập effective-dated
// ==========================================================================

function CogsMissingRowView({ row }: { row: CogsMissingRow }) {
  const [cost, setCost] = useState('')
  const toast = useToast()
  const queryClient = useQueryClient()
  const parsed = Number(cost)
  const valid = cost.trim() !== '' && Number.isFinite(parsed) && parsed > 0
  const save = useMutation({
    mutationFn: () => apiFetch(`/api/products/${row.productId}/cogs`, {
      method: 'POST',
      body: JSON.stringify({ costPrice: parsed }),
    }),
    onSuccess: async () => {
      toast.show(`Đã ghi giá vốn cho ${row.sku}.`)
      await queryClient.invalidateQueries({ queryKey: ['finance'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể lưu giá vốn.', 'error'),
  })
  const productLink = row.productId
    ? `${row.channel === 'Pod' ? '/pod' : '/dropship'}/products/${row.productId}`
    : null

  return (
    <tr>
      <td className="id-cell">{row.sku}</td>
      <td>{row.title}</td>
      <td className="mono align-r">{money(row.revenue)}</td>
      <td className="mono align-r">{row.orders}</td>
      <td>
        {row.productId ? (
          <div className="table-actions">
            <input
              inputMode="decimal"
              value={cost}
              onChange={(event) => setCost(event.target.value)}
              placeholder="0.00"
              aria-label={`Giá vốn cho ${row.sku}`}
              className="finance-cogs-input"
            />
            <Button size="sm" disabled={!valid} loading={save.isPending} onClick={() => save.mutate()}>
              {save.isPending ? 'Đang lưu…' : 'Ghi giá vốn'}
            </Button>
            {productLink ? <Link to={productLink} className="tlink">Mở sản phẩm</Link> : null}
          </div>
        ) : (
          <span className="muted">SKU chưa khớp với sản phẩm nào</span>
        )}
      </td>
    </tr>
  )
}

export function CogsPage() {
  const { user } = useAuth()
  const { days, shopId, patch } = useFinanceParams()
  const enabled = user?.role !== 'Employee'
  const coverage = useQuery({
    queryKey: ['finance', 'cogs-coverage', days, shopId],
    queryFn: () => apiFetch<CogsCoverage>(`/api/finance/cogs-coverage?${financeQuery(days, shopId)}`),
    enabled,
  })
  if (!enabled) return <FinanceForbidden />
  const data = coverage.data
  const loading = coverage.isLoading
  const missing = data?.missing ?? []

  return (
    <FinanceShell
      tab="cogs"
      info={<InfoPanel title="Hướng dẫn giá vốn" sections={[
        { h: 'Sổ giá vốn theo ngày hiệu lực', p: 'Bấm "Ghi giá vốn" sẽ tạo mức giá có hiệu lực từ hôm nay; thay đổi hiện tại không làm sai các tháng đã chốt. Muốn áp dụng cho đơn cũ, mở sản phẩm và thêm mức giá với ngày hiệu lực trước đó.' },
        { h: 'Nên bắt đầu ở đâu?', p: 'Danh sách SKU thiếu giá vốn được xếp theo doanh thu. Nhập từ trên xuống giúp báo cáo lãi/lỗ chính xác nhanh nhất.' },
        { h: 'Độ phủ', p: 'Độ phủ là tỷ lệ đơn trong kỳ tìm được giá vốn. Khi dưới 100%, lợi nhuận trong báo cáo lãi/lỗ mang nhãn ước tính.' },
      ]} />}
      subtitle="Sổ giá vốn theo ngày hiệu lực giúp thay đổi hôm nay không làm sai các kỳ đã chốt."
      secondaryActions={<FinanceFilters days={days} shopId={shopId} patch={patch} />}
    >
      {coverage.isError ? <ErrorBanner title="Không thể tải độ phủ giá vốn" onRetry={() => void coverage.refetch()} /> : null}

      <KpiStrip
        ariaLabel={`Độ phủ giá vốn ${days} ngày`}
        items={[
          { key: 'orders', icon: 'orders', iconTone: 'dark', label: 'Đơn trong kỳ', value: loading ? <SkeletonValue /> : data?.orders ?? '—' },
          { key: 'with', icon: 'orders', iconTone: 'dark', label: 'Đơn đã có giá vốn', value: loading ? <SkeletonValue /> : data?.withCogs ?? '—' },
          { key: 'pct', icon: 'activity', iconTone: 'sage', label: 'Độ phủ', value: loading ? <SkeletonValue /> : data ? `${data.pct}%` : '—', helper: 'Tỷ lệ đơn trong kỳ tìm được giá vốn', tone: data ? (data.pct < 80 ? 'warning' : 'success') : undefined },
          { key: 'missing', icon: 'orders', iconTone: 'dark', label: 'SKU còn thiếu', value: loading ? <SkeletonValue /> : missing.length, helper: 'Xếp theo doanh thu, nhập từ trên xuống', tone: missing.length > 0 ? 'warning' : undefined },
        ]}
      />

      <Card flush>
        <CardHeader
          icon="product" iconTone="dark" title="SKU thiếu giá vốn"
          count={loading ? undefined : missing.length}
          description="Xếp theo doanh thu trong kỳ; nhập từ trên xuống để báo cáo lãi/lỗ đúng nhanh nhất."
          actions={missing.length > 0 ? (
            <ExportButton onClick={() => exportCsv('skus-missing-cogs', ['sku', 'product', 'periodRevenue', 'orders'],
              missing.map((row) => [row.sku, row.title, row.revenue, row.orders]))} />
          ) : undefined}
        />
        {loading ? <SkeletonRows rows={4} label="Đang tải độ phủ giá vốn…" /> : null}
        {!loading && !coverage.isError && missing.length === 0 ? (
          <EmptyState icon="check" title="Giá vốn đã đầy đủ" description="Mọi đơn trong kỳ đều tìm được mức giá vốn tương ứng." />
        ) : null}
        {missing.length > 0 ? (
          <DataTable
            columns={([
              { key: 'sku', label: 'SKU', sort: (row) => row.sku },
              { key: 'title', label: 'Sản phẩm', sort: (row) => row.title },
              { key: 'revenue', label: 'Doanh thu trong kỳ', align: 'right', sort: (row) => row.revenue },
              { key: 'orders', label: 'Đơn hàng', align: 'right', sort: (row) => row.orders },
              { key: 'cogs', label: 'Giá vốn' },
            ] as TableColumn<CogsMissingRow>[])}
            rows={missing}
            caption="Bảng SKU thiếu giá vốn"
            renderRow={(row) => <CogsMissingRowView key={row.sku} row={row} />}
          />
        ) : null}
        <p className="fine-print finance-note">
          “Ghi giá vốn” tạo mức giá có hiệu lực từ hôm nay. Đơn cũ vẫn thiếu giá vốn nếu bạn chưa mở sản phẩm
          và thêm mức giá với ngày hiệu lực lùi về trước.
        </p>
      </Card>
    </FinanceShell>
  )
}

// ==========================================================================
// Tab 4 - Số dư & Payout: tiền đã về / đang xử lý / đang giữ, theo shop
// ==========================================================================

export function PayoutsPage() {
  const { user } = useAuth()
  const { shopId, patch } = useFinanceParams()
  const enabled = user?.role !== 'Employee'
  const balance = useQuery({
    queryKey: ['finance', 'balance', shopId],
    queryFn: () => apiFetch<BalanceReport>(`/api/finance/balance${shopId ? `?shopId=${shopId}` : ''}`),
    enabled,
  })
  if (!enabled) return <FinanceForbidden />
  const data = balance.data
  const loading = balance.isLoading
  const stores = data?.stores ?? []

  // Số eBay tự báo qua seller_funds_summary — chỉ cộng các cửa hàng đã đồng bộ được số dư.
  const withFunds = stores.filter((s) => s.totalFunds !== null && s.totalFunds !== undefined)
  const sum = (pick: (s: BalanceStore) => number | null | undefined) => withFunds.reduce((acc, s) => acc + (pick(s) ?? 0), 0)
  const marketplaceTotal = sum((s) => s.totalFunds)
  const onHold = sum((s) => s.onHoldFunds)
  const syncedAt = withFunds.map((s) => s.fundsSyncedAt).filter(Boolean).sort().at(-1)

  return (
    <FinanceShell
      tab="payouts"
      info={<InfoPanel title="Hướng dẫn số dư" sections={[
        { h: 'Nguồn số liệu', p: 'Số dư trên eBay do chính eBay báo qua seller_funds_summary; ứng dụng không tự tính từ giao dịch. Đã thanh toán là tổng payout thật đã đồng bộ.' },
        { h: 'Phương trình số dư', p: 'Số dư trên eBay = Khả dụng + Đang xử lý + Đang giữ. Nếu không khớp, dữ liệu có thể chưa đồng bộ xong; hãy bấm Đồng bộ quyết toán.' },
        { h: 'Tiền đang giữ', p: 'eBay có thể giữ tiền theo từng đơn do tranh chấp, tài khoản mới hoặc lý do khác. Xem lý do trong trang chi tiết đơn hàng.' },
      ]} />}
      subtitle="Theo dõi tiền đã về, đang xử lý và đang bị eBay giữ từ payout và đơn hàng thực."
      secondaryActions={<FinanceFilters days="30" shopId={shopId} patch={patch} hideDays />}
      primaryAction={<SyncButton />}
    >
      {balance.isError ? <ErrorBanner title="Không thể tải số dư" onRetry={() => void balance.refetch()} /> : null}
      {data?.mixedCurrencies ? (
        <Banner tone="warning" title={`Các cửa hàng dùng nhiều tiền tệ (${data.currencies.join(', ')})`}>
          Số tổng bên dưới không quy đổi tỷ giá; hãy xem theo từng cửa hàng.
        </Banner>
      ) : null}

      {withFunds.length > 0 ? (
        <KpiStrip
          ariaLabel="Số dư eBay báo"
          items={[
            { key: 'total', icon: 'finance', iconTone: 'green', label: 'Số dư trên eBay', value: money(marketplaceTotal), helper: 'Số eBay báo, app không tự cộng trừ', tone: marketplaceTotal < 0 ? 'critical' : marketplaceTotal > 0 ? 'success' : undefined },
            { key: 'available', icon: 'finance', iconTone: 'green', label: 'Khả dụng', value: money(sum((s) => s.availableFunds)) },
            { key: 'processing', icon: 'activity', iconTone: 'sage', label: 'Đang xử lý', value: money(sum((s) => s.processingFunds)) },
            { key: 'hold', icon: 'activity', iconTone: 'sage', label: 'Đang giữ', value: money(onHold), tone: onHold > 0 ? 'warning' : undefined },
            { key: 'synced', icon: 'activity', iconTone: 'sage', label: 'Cập nhật', value: <span className="finance-kpi-text">{syncedAt ? new Date(syncedAt).toLocaleString('vi-VN') : NONE}</span> },
          ]}
        />
      ) : null}

      <KpiStrip
        ariaLabel="Payout và tiền giữ"
        items={[
          { key: 'paid', icon: 'finance', iconTone: 'green', label: 'Đã thanh toán', value: loading ? <SkeletonValue /> : data ? money(data.paidOut) : '—', helper: 'Tổng payout thật đã đồng bộ', tone: (data?.paidOut ?? 0) > 0 ? 'success' : undefined },
          { key: 'processing', icon: 'activity', iconTone: 'sage', label: 'Payout đang xử lý', value: loading ? <SkeletonValue /> : data ? money(data.processing) : '—' },
          { key: 'hold', icon: 'activity', iconTone: 'sage', label: 'Tiền đang giữ', value: loading ? <SkeletonValue /> : data ? money(data.holdAmount) : '—', helper: 'eBay giữ theo từng đơn', tone: (data?.holdAmount ?? 0) > 0 ? 'warning' : undefined },
          { key: 'holdOrders', icon: 'orders', iconTone: 'dark', label: 'Đơn bị giữ tiền', value: loading ? <SkeletonValue /> : data?.holdOrders ?? '—', tone: (data?.holdOrders ?? 0) > 0 ? 'critical' : undefined },
        ]}
      />

      <Card flush>
        <CardHeader
          icon="store" iconTone="sage" title="Số dư từng cửa hàng"
          count={loading ? undefined : stores.length}
          actions={stores.length > 0 ? (
            <ExportButton onClick={() => exportCsv('store-balances', ['store', 'marketplaceBalance', 'paidOut', 'processing', 'onHold', 'heldOrders', 'lastPayout'],
              stores.map((s) => [s.storeName, s.totalFunds ?? '', s.paidOut, s.processing, s.holdAmount, s.holdOrders, s.lastPayoutDate ?? '']))} />
          ) : undefined}
        />
        {loading ? <SkeletonRows rows={4} label="Đang tải số dư cửa hàng…" /> : null}
        {!loading && !balance.isError && stores.length === 0 ? (
          <EmptyState icon="store" title="Chưa có cửa hàng" description="Hãy kết nối cửa hàng eBay để xem số dư." action={<LinkButton to="/ebay-accounts">Kết nối cửa hàng</LinkButton>} />
        ) : null}
        {stores.length > 0 ? (
          <DataTable
            columns={([
              { key: 'store', label: 'Cửa hàng', sort: (s) => s.storeName },
              { key: 'funds', label: 'Số dư trên eBay', align: 'right', sort: (s) => s.totalFunds ?? null },
              { key: 'paid', label: 'Đã thanh toán', align: 'right', sort: (s) => s.paidOut },
              { key: 'processing', label: 'Đang xử lý', align: 'right', sort: (s) => s.processing },
              { key: 'hold', label: 'Đang giữ', align: 'right', sort: (s) => s.holdAmount },
              { key: 'holdOrders', label: 'Đơn bị giữ', align: 'right', sort: (s) => s.holdOrders },
              { key: 'lastPayout', label: 'Tiền về gần nhất', sort: (s) => s.lastPayoutDate ?? null },
            ] as TableColumn<BalanceStore>[])}
            rows={stores}
            caption="Bảng số dư từng cửa hàng"
            renderRow={(store) => (
              <tr key={store.ebayAccountId}>
                <td><strong>{store.storeName}</strong></td>
                <td className={`mono align-r${(store.totalFunds ?? 0) < 0 ? ' neg finance-strong' : ''}`}>{store.totalFunds !== null && store.totalFunds !== undefined ? money(store.totalFunds, store.fundsCurrency ?? 'USD') : <span className="muted">chưa đồng bộ</span>}</td>
                <td className={`mono align-r${store.paidOut > 0 ? ' pos' : ''}`}>{money(store.paidOut)}</td>
                <td className="mono align-r">{store.processing > 0 ? money(store.processing) : NONE}</td>
                <td className={`mono align-r${store.holdAmount > 0 ? ' status-need finance-strong' : ''}`}>{store.holdAmount > 0 ? money(store.holdAmount) : NONE}</td>
                <td className="mono align-r">{store.holdOrders > 0 ? store.holdOrders : NONE}</td>
                <td>{store.lastPayoutDate ? new Date(store.lastPayoutDate).toLocaleDateString('vi-VN') : <span className="muted">chưa có</span>}</td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </FinanceShell>
  )
}
