import { useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { FilterChip } from '../components/FilterChip'
import { InfoPanel } from '../components/InfoPanel'
import { apiFetch } from '../api/client'
import { money, timeAgo } from '../lib/format'
import {
  Badge,
  Banner,
  Button,
  Card,
  CardHeader,
  DataTable,
  EmptyState,
  ErrorBanner,
  Filters,
  KpiStrip,
  LinkButton,
  Page,
  PageHeader,
  SkeletonRows,
  type TableColumn,
} from '../ui'
import type { AccountHealthReport, AccountHealthRow } from '../types'
import './AccountHealthPage.css'

const riskMeta = {
  Healthy: { label: 'Ổn định', tone: 'success' as const },
  Warning: { label: 'Cần theo dõi', tone: 'warning' as const },
  Critical: { label: 'Cần xử lý ngay', tone: 'critical' as const },
}

function dateVi(iso?: string | null): string {
  if (!iso) return 'Chưa có dữ liệu'
  return new Intl.DateTimeFormat('vi-VN', {
    dateStyle: 'short',
    timeStyle: 'short',
    timeZone: 'Asia/Ho_Chi_Minh',
  }).format(new Date(iso))
}

function expiryLabel(iso: string | null | undefined, nowMs: number): string {
  if (!iso) return 'Chưa ghi nhận'
  const days = Math.ceil((new Date(iso).getTime() - nowMs) / 86_400_000)
  if (days < 0) return `Đã hết hạn ${Math.abs(days)} ngày`
  if (days === 0) return 'Hết hạn hôm nay'
  return `Còn ${days} ngày`
}

function connectionLabel(status: string): string {
  if (status === 'Active') return 'Đã kết nối'
  if (status === 'Expired') return 'Kết nối hết hạn'
  if (status === 'NeedsReconnect') return 'Cần kết nối lại'
  return 'Đã ngắt kết nối'
}

export function AccountHealthPage() {
  const [search, setSearch] = useState('')
  const [risks, setRisks] = useState<string[]>([])
  const report = useQuery({
    queryKey: ['account-health'],
    queryFn: () => apiFetch<AccountHealthReport>('/api/account-health'),
    refetchInterval: 60_000,
  })
  const rows = useMemo(() => {
    const needle = search.trim().toLowerCase()
    return (report.data?.accounts ?? []).filter((row) =>
      (!needle || `${row.storeName} ${row.status} ${row.lastError ?? ''}`.toLowerCase().includes(needle))
      && (risks.length === 0 || risks.includes(row.riskLevel)),
    )
  }, [report.data?.accounts, search, risks])
  const columns = useMemo<TableColumn<AccountHealthRow>[]>(() => [
    { key: 'store', label: 'Cửa hàng', sort: (row) => row.storeName },
    { key: 'risk', label: 'Sức khỏe', sort: (row) => row.riskLevel },
    { key: 'token', label: 'Hạn kết nối eBay', sort: (row) => row.refreshTokenExpiresAt ? new Date(row.refreshTokenExpiresAt).getTime() : null },
    { key: 'sync', label: 'Đồng bộ gần nhất', sort: (row) => row.lastSyncedAt ? new Date(row.lastSyncedAt).getTime() : null },
    { key: 'hold', label: 'Tiền đang giữ', align: 'right', sort: (row) => row.onHoldFunds },
    { key: 'orders', label: 'Đơn 30 ngày', align: 'right', sort: (row) => row.orders30Days },
    { key: 'actions', label: '', width: 118, sticky: 'right' },
  ], [])
  const holdSummary = report.data?.holdsByCurrency.map((item) => money(item.amount, item.currency)).join(' · ') || 'Không có'

  return (
    <Page className="account-health-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Cửa hàng', to: '/ebay-accounts' }, { label: 'Sức khỏe tài khoản' }]}
        title="Sức khỏe tài khoản"
        info={<InfoPanel title="Cách đọc sức khỏe tài khoản" sections={[
          { h: 'Hạn kết nối', p: 'Kết nối eBay (refresh token) sắp hết hạn là rủi ro chính: hết hạn thì phải kết nối lại cửa hàng. Mã truy cập ngắn hạn (access token) được hệ thống tự làm mới nên chỉ dùng để chẩn đoán.' },
          { h: 'Đồng bộ', p: 'Cửa hàng quá 30 phút chưa đồng bộ hoặc lần đồng bộ gần nhất bị lỗi sẽ được đánh dấu cần theo dõi.' },
          { h: 'Tiền đang giữ', p: 'Số dư giữ lấy trực tiếp từ eBay. Số đơn hold chỉ đếm các đơn có lý do giữ tiền trong 30 ngày gần nhất.' },
        ]} />}
        subtitle="Phát hiện sớm kết nối sắp hết hạn, lỗi đồng bộ và tiền eBay đang giữ trên từng cửa hàng."
        secondaryActions={<Badge>Tự làm mới mỗi 60 giây</Badge>}
        primaryAction={<Button variant="primary" icon="refresh" disabled={report.isFetching} onClick={() => report.refetch()}>{report.isFetching ? 'Đang kiểm tra…' : 'Kiểm tra lại'}</Button>}
      />

      <KpiStrip items={[
        { key: 'total', icon: 'store', iconTone: 'dark', label: 'Tổng cửa hàng', value: report.data?.total ?? 0, helper: 'trong phạm vi được xem' },
        { key: 'healthy', icon: 'store', iconTone: 'green', label: 'Ổn định', value: report.data?.healthy ?? 0, helper: 'không có tín hiệu rủi ro', tone: 'success' },
        { key: 'warning', icon: 'alert', iconTone: 'sage', label: 'Cần theo dõi', value: report.data?.warning ?? 0, helper: 'đồng bộ, kết nối hoặc tiền bị giữ', tone: 'warning' },
        { key: 'critical', icon: 'alert', iconTone: 'sage', label: 'Cần xử lý ngay', value: report.data?.critical ?? 0, helper: 'mất kết nối hoặc kết nối hết hạn ≤7 ngày', tone: 'critical' },
        { key: 'expiring', icon: 'clock', iconTone: 'sage', label: 'Kết nối hết hạn ≤30 ngày', value: report.data?.tokenExpiring30Days ?? 0, helper: 'cần lên lịch kết nối lại' },
      ]} />

      {(report.data?.critical ?? 0) > 0 ? (
        <Banner tone="critical" title={`Có ${report.data?.critical} cửa hàng cần xử lý ngay.`}>
          Mở từng cửa hàng để kết nối lại trước khi đồng bộ đơn, tin nhắn hoặc tài chính bị gián đoạn.
        </Banner>
      ) : (
        <Banner tone="info" title={`Tiền đang giữ: ${holdSummary}`}>
          Dữ liệu này lấy từ seller funds summary; không cộng gộp chéo các loại tiền tệ.
        </Banner>
      )}

      <Card flush>
        <CardHeader
          icon="store" iconTone="dark" title="Kiểm tra theo cửa hàng"
          description={`Cập nhật ${report.data ? timeAgo(report.data.generatedAt) : '·'}`}
          actions={<LinkButton to="/ebay-accounts" variant="secondary" size="sm">Quản lý cửa hàng</LinkButton>}
        />
        <Filters search={{ value: search, onChange: setSearch, placeholder: 'Tìm cửa hàng hoặc lỗi đồng bộ…', label: 'Tìm cửa hàng' }}>
          <FilterChip label="Mức sức khỏe" selected={risks} onChange={setRisks} options={[
            { id: 'Healthy', label: 'Ổn định' },
            { id: 'Warning', label: 'Cần theo dõi' },
            { id: 'Critical', label: 'Cần xử lý ngay' },
          ]} />
        </Filters>

        {report.isLoading ? <SkeletonRows rows={5} label="Đang kiểm tra sức khỏe tài khoản…" /> : null}
        {report.isError ? <ErrorBanner message="Kiểm tra kết nối backend rồi thử lại." onRetry={() => report.refetch()} /> : null}
        {!report.isLoading && !report.isError && rows.length === 0 ? (
          <EmptyState icon="store" title="Không có cửa hàng phù hợp" description="Xóa bộ lọc hoặc kết nối cửa hàng eBay đầu tiên." />
        ) : null}
        {rows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={rows}
            defaultPageSize={20}
            renderRow={(row) => {
              const risk = riskMeta[row.riskLevel]
              const reportTimeMs = new Date(report.data!.generatedAt).getTime()
              const tokenExpiresWithinSevenDays = Boolean(
                row.refreshTokenExpiresAt
                && new Date(row.refreshTokenExpiresAt).getTime() <= reportTimeMs + 7 * 86_400_000,
              )
              return (
                <tr key={row.id} className={row.riskLevel === 'Critical' ? 'row-critical' : undefined}>
                  <td><strong>{row.storeName}</strong><span className="cell-sub"><Badge tone={row.status === 'Active' ? 'success' : 'critical'}>{connectionLabel(row.status)}</Badge></span></td>
                  <td><Badge tone={risk.tone}>{risk.label}</Badge><span className="cell-sub health-reasons" title={row.reasons.join(' ')}>{row.reasons[0] ?? 'Không có cảnh báo'}</span>{row.reasons.length > 1 ? <span className="cell-meta">+{row.reasons.length - 1} tín hiệu khác</span> : null}</td>
                  <td><strong className={tokenExpiresWithinSevenDays ? 'danger-text' : ''}>{expiryLabel(row.refreshTokenExpiresAt, reportTimeMs)}</strong><span className="cell-sub" title={dateVi(row.refreshTokenExpiresAt)}>{dateVi(row.refreshTokenExpiresAt)} · GMT+7</span></td>
                  <td><strong>{row.lastSyncedAt ? timeAgo(row.lastSyncedAt) : 'Chưa đồng bộ'}</strong><span className={`cell-sub${row.lastError ? ' danger-text' : ''}`} title={row.lastError ?? dateVi(row.lastSyncedAt)}>{row.lastError || dateVi(row.lastSyncedAt)}</span></td>
                  <td className="align-r"><strong className={row.onHoldFunds && row.onHoldFunds > 0 ? 'money hold' : 'money'}>{money(row.onHoldFunds ?? 0, row.fundsCurrency || 'USD')}</strong><span className="cell-sub">{row.holdOrders} đơn có hold</span></td>
                  <td className="align-r"><strong className="tnum">{row.orders30Days}</strong><span className="cell-sub">30 ngày gần nhất</span></td>
                  <td className="sticky-r"><LinkButton to={`/ebay-accounts?shopId=${encodeURIComponent(row.id)}`} variant="secondary" size="sm">Mở cửa hàng</LinkButton></td>
                </tr>
              )
            }}
          />
        ) : null}
      </Card>
    </Page>
  )
}
