import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { useListParams } from '../lib/useListParams'
import type { ZikStatus } from '../lib/trending'
import { Banner, Button, ConfirmDialog, ErrorBanner, Page, PageHeader, Tabs, type TabItem } from '../ui'
import { TrendingAgents } from './TrendingAgents'
import { TrendingKeywords } from './TrendingKeywords'
import { TrendingOverview } from './TrendingOverview'
import { TrendingProducts } from './TrendingProducts'
import { TrendingSellers } from './TrendingSellers'
import { TrendingSettings } from './TrendingSettings'
import { dayTime, errorText, useNow, type TrendingView } from './trendingShared'
import './TrendingPage.css'

const VIEWS: TrendingView[] = ['overview', 'products', 'keywords', 'sellers', 'agents']

export function TrendingPage() {
  const toast = useToast()
  const queryClient = useQueryClient()
  const now = useNow()
  // Đọc thẳng từ URL (không qua state cục bộ) để Back/Forward của trình duyệt đổi đúng tab.
  const { params, patch } = useListParams()
  const viewParam = params.get('view') ?? 'overview'
  const [confirmScan, setConfirmScan] = useState(false)
  const [settingsOpen, setSettingsOpen] = useState(false)

  const zik = useQuery({
    queryKey: ['trending-zik'],
    queryFn: () => apiFetch<ZikStatus>('/api/trending/zik'),
    refetchInterval: 60_000,
  })
  const status0 = zik.data
  const canManage = status0?.canManage ?? false
  const view: TrendingView = (VIEWS as string[]).includes(viewParam) && (viewParam !== 'agents' || canManage) ? viewParam as TrendingView : 'overview'
  const scansText = status0?.scansLeft != null ? `${status0.scansLeft}/${status0.scanLimit ?? '?'}` : null

  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: ['trending'] })
    await queryClient.invalidateQueries({ queryKey: ['trending-zik'] })
    await queryClient.invalidateQueries({ queryKey: ['research'] })
  }

  const sync = useMutation({
    mutationFn: () => apiFetch<{ queued: boolean }>('/api/trending/zik/sync', { method: 'POST' }),
    onSuccess: () => toast.show('Đã xếp lượt đồng bộ ZIK — dữ liệu mới về sau vài phút.'),
    onError: (error) => toast.show(errorText(error, 'Không xếp được lượt đồng bộ.'), 'error'),
  })
  const scan = useMutation({
    mutationFn: () => apiFetch<{ name: string; scansLeft: number }>('/api/trending/zik/scan', { method: 'POST' }),
    onSuccess: async (result) => {
      setConfirmScan(false)
      toast.show(`Đã bắt đầu "${result.name}" — còn ${result.scansLeft} lượt. Kết quả về sau khoảng 10 phút.`)
      await queryClient.invalidateQueries({ queryKey: ['trending-zik'] })
    },
    onError: (error) => { setConfirmScan(false); toast.show(errorText(error, 'Không bắt đầu được lượt quét.'), 'error') },
  })
  const yieldUntil = status0?.sessionYieldUntil ?? null
  const reconnect = useMutation({
    mutationFn: () => apiFetch<{ connected: boolean }>('/api/trending/zik/reconnect', { method: 'POST' }),
    onSuccess: async () => { toast.show('Đã đăng nhập lại ZIK, đang đồng bộ.'); await refresh() },
    onError: (error) => toast.show(errorText(error, 'ZIK vẫn chưa nhận đăng nhập.'), 'error'),
  })

  /** Chuyển tab kèm bộ lọc (ví dụ Sản phẩm theo một keyword) — giữ trên URL để gửi link được. */
  function go(next: TrendingView, params: Record<string, string> = {}) {
    patch({ view: next, page: null, status: null, keyword: null, keywordName: null, seller: null, rising: null, heat: null, ...params })
  }

  const viewTabs: TabItem<TrendingView>[] = [
    { id: 'overview', label: 'Nên bán ngay', icon: 'sparkles' },
    { id: 'products', label: 'Sản phẩm', icon: 'product' },
    { id: 'keywords', label: 'Keyword', icon: 'search' },
    { id: 'sellers', label: 'Người bán', icon: 'store' },
    ...(canManage ? [{ id: 'agents' as const, label: 'Trợ lý AI', icon: 'activity' as const }] : []),
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/dropship' }, { label: 'Dropship' }, { label: 'Sản phẩm trending' }]}
        title="Sản phẩm trending"
        subtitle="Nên bán gì, keyword nào — cập nhật liên tục từ ZIK và Terapeak."
        info={<InfoPanel title="Hướng dẫn Sản phẩm trending" sections={[
          { h: 'Nên bán ngay', p: 'Xếp hạng keyword và sản phẩm theo điểm 0–100 (bán ra, sell-through, mức cạnh tranh, giá hợp dropship, lãi). Tab đầu là nơi xem mỗi sáng.' },
          { h: 'Dữ liệu từ đâu?', p: 'Máy chủ quét ZIK Analytics liên tục theo kho keyword và seller (không tốn lượt gói), kéo Trending + Autopilot 6 giờ một lần, trợ lý AI (Muse / Grokbot) tra Terapeak 90 ngày và tìm hàng Amazon. Lịch sử giữ lâu dài.' },
          { h: 'Kho keyword tự lớn', p: 'Keyword lấy từ ngách / sự kiện / bán chạy tuần của ZIK, từ tên sản phẩm trong kho, tự mở rộng từ tên listing bán chạy, thêm tay hoặc do trợ lý AI đề xuất.' },
          { h: 'AI chỉ đề xuất', p: 'Sản phẩm agent đề xuất nằm ở "Agent đề xuất" tới khi Admin hoặc nhân viên được chỉ định duyệt. Agent không chọn, nhập hay đăng gì.' },
          { h: 'Nhập vào kho', p: 'Bấm "Mở Amazon" rồi dùng Chrome Extension nhập như thường. Mã ASIN trùng thì dòng tự chuyển sang "Đã nhập".' },
        ]} />}
        secondaryActions={canManage ? (
          <Button icon="refresh" loading={sync.isPending} disabled={!status0?.configured || !!yieldUntil} onClick={() => sync.mutate()}>Đồng bộ ZIK</Button>
        ) : null}
        primaryAction={canManage ? (
          <Button variant="primary" icon="scan" disabled={!status0?.configured || status0?.scansLeft === 0 || !!yieldUntil} onClick={() => setConfirmScan(true)}>Quét Autopilot</Button>
        ) : null}
      />

      {zik.isError ? <ErrorBanner title="Không tải được trạng thái ZIK" message="Dữ liệu đã có vẫn xem được; thử lại sau." onRetry={() => void zik.refetch()} /> : null}
      {status0 && !status0.configured ? (
        <Banner tone="warning" title="Chưa kết nối ZIK">
          Máy chủ cần <code>ZIK_EMAIL</code> và <code>ZIK_PASSWORD</code> trong file <code>.env</code> trên VPS (quản trị tự điền, không gửi qua chat), rồi khởi động lại API. Dữ liệu đã có vẫn xem được.
        </Banner>
      ) : null}
      {status0?.configured && (status0.loginBlocked || status0.loginError) ? (
        <Banner tone="critical" title="ZIK chưa nhận đăng nhập" action={status0.canEditSettings ? (
          <Button size="sm" loading={reconnect.isPending} onClick={() => reconnect.mutate()}>Thử kết nối lại</Button>
        ) : null}>
          {status0.loginError ?? 'ZIK từ chối email/mật khẩu.'} Sửa <code>.env</code> nếu cần rồi bấm thử lại.
        </Banner>
      ) : null}
      {status0?.configured && yieldUntil ? (
        <Banner tone="info" title={`ZIK đang dùng trên trình duyệt — máy chủ nhường phiên tới ${dayTime(yieldUntil)}`} action={status0.canEditSettings ? (
          <Button size="sm" loading={reconnect.isPending} onClick={() => reconnect.mutate()}>Lấy lại phiên ngay</Button>
        ) : null}>
          ZIK chỉ cho một phiên đăng nhập, nên máy chủ tạm ngừng quét để anh dùng ZIK, tới giờ trên thì tự lấy lại. Dữ liệu đã có vẫn xem được.
          {status0.canEditSettings ? ' Bấm "Lấy lại phiên ngay" thì ZIK trên trình duyệt sẽ bị đăng xuất.' : null}
        </Banner>
      ) : null}
      {status0?.configured && !yieldUntil && !status0.loginBlocked && !status0.loginError && status0.lastSyncError ? (
        <Banner tone="warning" title="Lần đồng bộ gần nhất bị lỗi" action={
          // Lỗi phiên / giãn đăng nhập: đồng bộ lại chỉ gặp lại lỗi cũ → đưa nút kết nối lại (bỏ giãn cách) cho SystemAdmin.
          status0.canEditSettings && status0.lastSyncErrorCode?.startsWith('login')
            ? <Button size="sm" loading={reconnect.isPending} onClick={() => reconnect.mutate()}>Thử kết nối lại</Button>
            : canManage ? <Button size="sm" onClick={() => sync.mutate()}>Đồng bộ lại</Button> : null
        }>
          {status0.lastSyncError}
        </Banner>
      ) : null}

      <Tabs variant="segmented" className="trend-views" items={viewTabs} value={view} onChange={(next) => go(next)} ariaLabel="Màn trong Sản phẩm trending" />

      {view === 'overview' ? <TrendingOverview now={now} go={go} /> : null}
      {view === 'products' ? (
        <TrendingProducts zik={status0} zikLoading={zik.isLoading} now={now}
          onSync={() => sync.mutate()} onOpenSettings={() => setSettingsOpen(true)} />
      ) : null}
      {view === 'keywords' ? <TrendingKeywords now={now} go={go} canEditSettings={status0?.canEditSettings ?? false} /> : null}
      {view === 'sellers' ? <TrendingSellers now={now} go={go} /> : null}
      {view === 'agents' && canManage ? <TrendingAgents now={now} /> : null}

      <ConfirmDialog
        open={confirmScan}
        title="Quét Autopilot mới?"
        eyebrow="Tốn 1 lượt ZIK"
        description={`Dùng 1 lượt Autopilot của gói ZIK${scansText ? ` (còn ${scansText})` : ''}. Bộ lọc: ${status0?.settings.filters.name ?? ''}, giá $${status0?.settings.filters.priceFrom ?? '?'}–${status0?.settings.filters.priceTo ?? '?'}, bán ≥ ${status0?.settings.filters.salesFrom ?? '?'} trong ${status0?.settings.filters.saleRange ?? 30} ngày. Kết quả về sau khoảng 10 phút.`}
        confirmLabel="Quét"
        busy={scan.isPending}
        onCancel={() => setConfirmScan(false)}
        onConfirm={() => scan.mutate()}
      />
      {status0 ? <TrendingSettings open={settingsOpen} settings={status0.settings} onClose={() => setSettingsOpen(false)} /> : null}
    </Page>
  )
}
