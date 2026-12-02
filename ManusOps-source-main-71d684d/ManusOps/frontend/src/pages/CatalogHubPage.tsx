import { Link, useOutletContext } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { InfoPanel } from '../components/InfoPanel'
import { SourceIdentity } from '../components/SourceIdentity'
import { OrdersBarChart, RevenueProfitChart } from '../components/TrendCharts'
import { channelQuery, listingStatusLabel, sourceOptions, useCatalog } from '../lib/catalog'
import { fulfillmentLabel, initials, money, percent, timeAgo } from '../lib/format'
import { pipelineLabel } from '../lib/orders'
import { useAuth } from '../auth/AuthContext'
import { Badge, Card, CardHeader, EmptyState, ErrorBanner, KpiStrip, LinkButton, Page, PageHeader, SkeletonValue, type KpiItem } from '../ui'
import type { DashboardSummary, Listing, Product, SourceProduct, User } from '../types'
import './CatalogHubPage.css'

/*
 * Tổng quan kho (POD + Dropship) — P3 giao diện Shopify (HANDOFF-UI-SHOPIFY-20260905.md).
 * Chỉ đổi cách hiển thị: số liệu, query key và luồng bấm giữ nguyên như trước.
 */

type LayoutCtx = {
  days: string
  shopId: string
  userId: string
  users: User[]
  patchQuery: (next: Record<string, string>) => void
}

/** % so kỳ trước — kỳ trước không có dữ liệu thì API trả null và không hiện 0% giả. */
function deltaText(value?: number | null): string | null {
  if (value == null) return null
  const arrow = value > 0 ? '↑' : value < 0 ? '↓' : '→'
  return `${arrow} ${percent(value)} so kỳ trước`
}

function joinHelper(...parts: (string | null | undefined)[]): string {
  return parts.filter(Boolean).join(' · ')
}

function Avatar({ name }: { name?: string | null }) {
  return <span className="hub-avatar" aria-hidden="true">{initials(name)}</span>
}

export function CatalogHubPage() {
  const { channel, base } = useCatalog()
  const { user } = useAuth()
  const outlet = useOutletContext<LayoutCtx | undefined>()
  const days = outlet?.days ?? '30'
  const shopId = outlet?.shopId ?? ''
  const userId = outlet?.userId ?? ''
  const patchQuery = outlet?.patchQuery ?? (() => undefined)
  const sources = useQuery({ queryKey: ['source-products', channel], queryFn: () => apiFetch<SourceProduct[]>(`/api/source-products${channelQuery(channel)}`) })
  const products = useQuery({ queryKey: ['products', channel], queryFn: () => apiFetch<Product[]>(`/api/products${channelQuery(channel)}`) })
  const listings = useQuery({ queryKey: ['listings', channel], queryFn: () => apiFetch<Listing[]>(`/api/listings${channelQuery(channel)}`) })
  // Trùng query key với AppLayout → dùng chung cache; đổi kỳ/shop trên topbar là dashboard đổi theo
  const dashboard = useQuery({
    queryKey: ['dashboard', days, shopId, userId],
    queryFn: () => {
      const query = new URLSearchParams({ days })
      if (shopId) query.set('shopId', shopId)
      if (userId) query.set('userId', userId)
      return apiFetch<DashboardSummary>(`/api/dashboard/summary?${query}`)
    },
  })
  const pending = (sources.data ?? []).filter((row) => !row.productId).length
  const failed = (listings.data ?? []).filter((row) => row.status === 'Failed').length
  const drafts = (listings.data ?? []).filter((row) => row.status === 'Draft').length
  const productDrafts = (products.data ?? []).filter((row) => row.status === 'Draft').length
  const pendingOrders = dashboard.data?.pendingFulfillment ?? 0
  const pod = channel === 'Pod'
  // Dùng chung danh sách nguồn với Crawler/Kho nguồn để không lệch (Staples, eBay từng bị thiếu ở đây).
  const brands = sourceOptions(channel)
  const sourceTotal = sources.data?.length ?? 0
  const bySource = (name: string) => (sources.data ?? []).filter((row) => row.source === name).length
  const data = dashboard.data
  const loading = dashboard.isLoading
  const pipeline = data?.pipeline ?? []
  const pipelineTotal = pipeline.reduce((sum, step) => sum + step.count, 0)
  const staffRanking = data?.staffRanking ?? []
  const topStaffRevenue = staffRanking[0]?.revenue ?? 0
  const canViewFinance = user?.role !== 'Employee'
  const showStaffCard = canViewFinance
  const listingActivity = data?.listingActivity ?? []
  const trend = data?.orderTrend ?? []
  const trendHasOrders = trend.some((point) => point.orders > 0)
  const busiest = trendHasOrders
    ? trend.reduce((best, point) => (point.orders > best.orders ? point : best), trend[0])
    : null
  const recentOrders = data?.recentOrders ?? []

  const profitWarn = Boolean(data?.profitEstimated) || (data?.missingCogsLines ?? 0) > 0
  const kpis: KpiItem[] = canViewFinance
    ? [
      {
        key: 'revenue',
        icon: 'finance', iconTone: 'green',
        label: `Doanh thu, ${days} ngày`,
        value: loading ? <SkeletonValue /> : data ? money(data.revenue30Days) : '—',
        helper: joinHelper(deltaText(data?.revenueChangePct), data?.previousRevenue != null ? `Kỳ trước ${money(data.previousRevenue)}` : 'Chưa có dữ liệu kỳ trước'),
        to: '/finance',
      },
      {
        key: 'orders',
        icon: 'orders', iconTone: 'dark',
        label: 'Đơn hàng',
        value: loading ? <SkeletonValue /> : data?.newOrders ?? 0,
        helper: joinHelper(deltaText(data?.ordersChangePct), data?.previousOrders != null ? `Kỳ trước ${data.previousOrders}` : 'Chưa có dữ liệu kỳ trước'),
        to: '/orders',
      },
      {
        key: 'aov',
        icon: 'finance', iconTone: 'green',
        label: 'Giá trị đơn trung bình',
        value: loading ? <SkeletonValue /> : money(data?.averageOrderValue ?? 0),
        helper: joinHelper(deltaText(data?.aovChangePct), `Tỷ lệ fulfillment ${data?.fulfillmentRate ?? 0}%`),
        to: '/orders',
      },
      {
        key: 'profit',
        icon: 'finance', iconTone: 'green',
        label: 'Lợi nhuận',
        value: loading ? <SkeletonValue /> : data?.netProfit != null ? money(data.netProfit) : '—',
        helper: data && data.missingCogsLines > 0
          ? `${data.missingCogsLines} dòng thiếu COGS; lợi nhuận thực sẽ thấp hơn`
          : joinHelper(data?.profitEstimated ? 'Ước tính' : deltaText(data?.profitChangePct), data?.profitMargin != null ? `Biên lợi nhuận ${data.profitMargin}%` : 'Chưa có dữ liệu lợi nhuận'),
        tone: profitWarn ? 'warning' : 'default',
        to: '/finance',
      },
    ]
    : [
      { key: 'pending', icon: 'source', iconTone: 'sage', label: 'Hàng chờ nguồn', value: sources.isLoading ? <SkeletonValue /> : pending, helper: 'Snapshot đang chờ tạo sản phẩm', tone: pending > 0 ? 'warning' : 'default', to: `${base}/source-products` },
      {
        key: 'orders',
        icon: 'orders', iconTone: 'dark',
        label: 'Đơn hàng',
        value: loading ? <SkeletonValue /> : data?.newOrders ?? 0,
        helper: joinHelper(deltaText(data?.ordersChangePct), data?.previousOrders != null ? `Kỳ trước ${data.previousOrders}` : 'Chưa có dữ liệu kỳ trước'),
        to: '/orders',
      },
      { key: 'failed', icon: 'listing', iconTone: 'sage', label: 'Listing cần xử lý', value: listings.isLoading ? <SkeletonValue /> : failed, helper: `${drafts} bản nháp đang chờ nhân viên duyệt`, tone: failed > 0 ? 'critical' : 'default', to: `${base}/listings` },
      { key: 'unread', icon: 'chat', iconTone: 'sage', label: 'Tin nhắn chưa đọc', value: loading ? <SkeletonValue /> : data?.unreadMessages ?? 0, helper: 'Nhân viên luôn chủ động gửi phản hồi người mua', to: '/inbox' },
    ]

  const steps = [
    { to: `${base}/source-products`, n: pending, unit: 'snapshot', label: 'Crawl → Sản phẩm', desc: 'Dữ liệu nguồn đang chờ xử lý', tone: pending > 0 ? 'att' : '' },
    { to: `${base}/products`, n: productDrafts, unit: 'bản nháp', label: pod ? 'Áp dụng template' : 'AI SEO', desc: pod ? 'Tiêu đề và mô tả từ template POD' : 'Đề xuất đang chờ nhân viên duyệt', tone: productDrafts > 0 ? 'att' : '' },
    { to: `${base}/listings`, n: failed > 0 ? failed : drafts, unit: failed > 0 ? 'lỗi' : 'bản nháp', label: 'Đăng lên eBay', desc: failed > 0 ? 'Ưu tiên xử lý listing lỗi' : 'Bạn chủ động bấm đăng, không tự động', tone: failed > 0 ? 'hot' : drafts > 0 ? 'att' : '' },
    { to: '/orders', n: pendingOrders, unit: 'đơn', label: 'Xử lý đơn', desc: 'Đơn eBay đang chờ fulfillment', tone: pendingOrders > 0 ? 'att' : '' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: pod ? 'Kho POD' : 'Kho Dropship' }, { label: 'Tổng quan' }]}
        title="Tổng quan"
        info={<InfoPanel title="Hướng dẫn Tổng quan" sections={[
          { h: 'Phạm vi số liệu', p: `Mọi số liệu được tính trong ${days} ngày gần nhất. Bộ lọc thời gian và cửa hàng áp dụng cho toàn trang; hệ thống không chèn dữ liệu mẫu khi chưa có dữ liệu thật.` },
          ...(canViewFinance ? [{ h: 'Lợi nhuận ước tính', p: 'Lợi nhuận bằng doanh thu trừ các chi phí đã biết. Đơn thiếu COGS đang tạm tính bằng 0 nên lợi nhuận thực có thể thấp hơn. Hãy bổ sung tại Tài chính → Giá vốn.' }] : []),
          { h: 'Luồng hôm nay', p: 'Bốn bước tương ứng quy trình: crawl → duyệt sản phẩm → đăng eBay → xử lý đơn. Bấm vào từng bước để mở đúng hàng chờ.' },
          { h: 'Quy trình xử lý đơn', p: 'Thẻ này hiển thị trạng thái nội bộ do nhân viên cập nhật, không phải trạng thái marketplace. “Mở hàng chờ” đưa bạn tới các đơn chưa xử lý.' },
        ]} />}
        subtitle={`${pending} snapshot chờ xử lý · ${failed} listing lỗi · ${pendingOrders} đơn chờ fulfillment. Extension thực hiện crawl; hệ thống không tự đăng eBay.`}
        secondaryActions={(
          <AppSelect value={days} onChange={(event) => patchQuery({ days: event.target.value })} aria-label="Khoảng thời gian">
            <option value="7">7 ngày</option>
            <option value="30">30 ngày</option>
            <option value="90">90 ngày</option>
          </AppSelect>
        )}
        primaryAction={(
          <LinkButton variant="primary" icon={pod ? 'sparkles' : 'scan'} to={pod ? `${base}/templates` : `${base}/source-products`}>
            {pod ? 'Tạo template' : 'Kho nguồn'}
          </LinkButton>
        )}
      />

      {dashboard.isError ? <ErrorBanner title="Không tải được số liệu tổng quan" onRetry={() => void dashboard.refetch()} /> : null}

      <KpiStrip items={kpis} ariaLabel={`Số liệu ${days} ngày`} />

      <Card flush>
        <CardHeader icon="activity" iconTone="green" title="Luồng công việc hôm nay" description="Bấm vào bước cần xử lý để mở đúng hàng chờ." />
        <ol className="hub-steps">
          {steps.map((step, index) => (
            <li key={step.label} className="hub-steps__item">
              {index > 0 ? <span className="hub-steps__arrow" aria-hidden="true"><Icon name="arrow" size={14} /></span> : null}
              <Link to={step.to} className={`hub-step${step.tone ? ` hub-step--${step.tone}` : ''}`}>
                <span className="hub-step__num"><b>{step.n}</b> <small>{step.unit}</small></span>
                <span className="hub-step__label">{step.label}</span>
                <span className="hub-step__desc">{step.desc}</span>
              </Link>
            </li>
          ))}
        </ol>
      </Card>

      <div className={`hub-grid hub-grid--charts${canViewFinance ? '' : ' hub-grid--single'}`}>
        {canViewFinance ? (
          <Card flush>
            <CardHeader
              icon="finance" iconTone="green" title="Doanh thu & lợi nhuận"
              description={`${days} ngày gần nhất`}
              actions={(
                <span className="chart-legend">
                  <span className="legend-item"><span className="legend-dot" aria-hidden="true" /> Doanh thu</span>
                  <span className="legend-item"><span className="legend-dot legend-dot--profit" aria-hidden="true" /> Lợi nhuận ước tính</span>
                </span>
              )}
            />
            <div className="chart-body">
              {trendHasOrders
                ? <RevenueProfitChart points={trend} />
                : <EmptyState compact icon="finance" title="Chưa có đơn trong kỳ này" description="Biểu đồ chỉ hiển thị dữ liệu thật, không dùng số liệu mẫu." />}
            </div>
          </Card>
        ) : null}
        <Card flush>
          <CardHeader
            icon="orders" title="Đơn hàng theo ngày"
            description={busiest
              ? <>Bận nhất: <b>{new Date(`${busiest.date}T00:00:00Z`).toLocaleDateString('vi-VN', { month: 'short', day: 'numeric', timeZone: 'UTC' })}</b> · {busiest.orders} đơn</>
              : `${days} ngày gần nhất`}
          />
          <div className="chart-body">
            {trendHasOrders
              ? <OrdersBarChart points={trend} />
              : <EmptyState compact icon="orders" title="Chưa có đơn trong kỳ này" description="Mỗi cột tương ứng một ngày; ngày bận nhất sẽ được làm nổi bật." />}
          </div>
        </Card>
      </div>

      <div className="hub-grid hub-grid--2">
        <Card flush>
          <CardHeader icon="orders" title="Đơn hàng gần đây" count={recentOrders.length} actions={<LinkButton variant="plain" size="sm" to="/orders">Xem tất cả</LinkButton>} />
          {recentOrders.length === 0 ? (
            <EmptyState compact icon="orders" title="Chưa có đơn trong kỳ này" description="Đơn hàng xuất hiện sau khi eBay đồng bộ, khoảng 5 phút một lần." />
          ) : (
            <ul className="hub-list">
              {recentOrders.slice(0, 7).map((order) => (
                <li key={order.id}>
                  <Link to={`/orders/${order.id}`} className="hub-list__row">
                    <Avatar name={order.buyerUsername} />
                    <span className="hub-list__body">
                      <strong>{order.title}</strong>
                      <small>{order.buyerUsername || 'Người mua'} · {order.storeName || 'Cửa hàng eBay'} · {timeAgo(order.orderDate)}</small>
                    </span>
                    <span className="hub-list__meta">
                      {canViewFinance ? <b>{money(order.total, order.currency)}</b> : null}
                      <Badge tone={order.fulfillmentStatus === 'FULFILLED' ? 'success' : order.fulfillmentStatus === 'IN_PROGRESS' ? 'info' : 'warning'}>{fulfillmentLabel(order.fulfillmentStatus)}</Badge>
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card flush>
          <CardHeader icon="activity" iconTone="sage" title="Quy trình xử lý đơn" description={`${pipelineTotal} đơn · ${days} ngày`} actions={<LinkButton size="sm" to="/orders?tab=unprocessed">Mở hàng chờ</LinkButton>} />
          {pipelineTotal === 0 ? (
            <EmptyState compact icon="activity" title="Chưa có đơn trong kỳ này" description="Phân bổ trạng thái sẽ xuất hiện khi có đơn hàng." />
          ) : (
            <ul className="hub-bars">
              {pipeline.map((step) => (
                <li className="hub-bars__row" key={step.key}>
                  <span className="hub-bars__line"><span className="hub-bars__label">{pipelineLabel(step.key)}</span><b>{step.count}</b></span>
                  <span className={`hub-bar${step.key === 'Completed' ? ' hub-bar--success' : step.key === 'Failed' || step.key === 'Cancelled' ? ' hub-bar--critical' : ''}`}>
                    <i style={{ width: `${Math.round((100 * step.count) / pipelineTotal)}%` }} />
                  </span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>

      <div className={`hub-grid ${showStaffCard ? 'hub-grid--3' : 'hub-grid--2'}`}>
        <Card flush>
          <CardHeader icon="listing" title="Hoạt động listing" count={listingActivity.length} actions={<LinkButton variant="plain" size="sm" to={`${base}/listings`}>Quản lý listing</LinkButton>} />
          {listingActivity.length === 0 ? (
            <EmptyState compact icon="listing" title="Chưa có listing" description="Hoạt động listing gần đây sẽ hiển thị tại đây." />
          ) : (
            <ul className="hub-list">
              {listingActivity.slice(0, 5).map((row) => (
                <li key={row.id}>
                  <Link to={`${base}/listings/${row.id}`} className="hub-list__row hub-list__row--plain">
                    <span className="hub-list__body">
                      <strong>{row.title}</strong>
                      <small>{row.sku} · {timeAgo(row.updatedAt)}{row.lastError ? ` · ${row.lastError}` : ''}</small>
                    </span>
                    <span className="hub-list__meta">
                      <Badge tone={row.status === 'Published' ? 'success' : row.status === 'Failed' ? 'critical' : 'default'}>{listingStatusLabel(row.status)}</Badge>
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card flush>
          <CardHeader icon="source" iconTone="sage" title="Nguồn sản phẩm" description={`${sourceTotal} snapshot`} actions={<LinkButton variant="plain" size="sm" to={`${base}/crawler`}>Hướng dẫn crawl</LinkButton>} />
          <ul className="hub-bars">
            {brands.map((brand) => (
              <li className="hub-bars__row" key={brand}>
                <Link to={`${base}/source-products`} className="hub-bars__link">
                  <span className="hub-bars__line"><span className="hub-bars__label"><SourceIdentity source={brand} /></span><b>{bySource(brand)}</b></span>
                  {sourceTotal > 0 ? (
                    <span className="hub-bar"><i style={{ width: `${Math.round((100 * bySource(brand)) / sourceTotal)}%` }} /></span>
                  ) : null}
                </Link>
              </li>
            ))}
          </ul>
        </Card>

        {showStaffCard ? (
          <Card flush>
            <CardHeader icon="users" title="Nhân viên nổi bật" description={`${days} ngày · theo người làm listing`} actions={<LinkButton variant="plain" size="sm" to="/users">Xem hiệu suất</LinkButton>} />
            {staffRanking.length === 0 ? (
              <EmptyState compact icon="users" title="Chưa có dữ liệu" description="Xếp hạng theo doanh thu từ listing mỗi người đã tạo." />
            ) : (
              <ol className="hub-rank">
                {staffRanking.map((member, index) => (
                  <li className="hub-rank__row" key={member.userId}>
                    <span className="hub-rank__n">{index + 1}</span>
                    <Avatar name={member.name} />
                    <span className="hub-rank__body">
                      <span className="hub-bars__line"><span className="hub-bars__label">{member.name}</span><b>{money(member.revenue)}</b></span>
                      <span className="hub-bar"><i style={{ width: `${topStaffRevenue > 0 ? Math.round((100 * member.revenue) / topStaffRevenue) : 0}%` }} /></span>
                      <small className="hub-rank__sub">{member.orders} đơn từ listing của mình · {member.listings} listing mới</small>
                    </span>
                  </li>
                ))}
              </ol>
            )}
          </Card>
        ) : null}
      </div>
    </Page>
  )
}
