import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { OrdersBarChart, RevenueProfitChart } from '../components/TrendCharts'
import { compactNumber, money } from '../lib/format'
import { Badge, Banner, Card, CardHeader, DataTable, EmptyState, ErrorBanner, KpiStrip, Page, PageHeader, SkeletonRows, SkeletonValue, Tabs, type TabItem, type TableColumn } from '../ui'
import type {
  AnalyticsOverview,
  AnalyticsRegion,
  AnalyticsRegions,
  AnalyticsTopProduct,
  AnalyticsTopProducts,
  EbayAccount,
} from '../types'
import './AnalyticsPage.css'

/*
 * Phân tích (T5) — P3 giao diện Shopify (HANDOFF-UI-SHOPIFY-20260905.md).
 * Chỉ đổi cách hiển thị: ba tab, query và số liệu giữ nguyên; bảng vẫn tải khi mở tab.
 */

type AnalyticsTab = 'overview' | 'products' | 'regions'

const tabs: TabItem<AnalyticsTab>[] = [
  { id: 'overview', label: 'Tổng quan' },
  { id: 'products', label: 'Sản phẩm nổi bật' },
  { id: 'regions', label: 'Khu vực' },
]

function reportPath(endpoint: string, days: number, shopId: string): string {
  const query = new URLSearchParams({ days: String(days) })
  if (shopId) query.set('shopId', shopId)
  return `/api/analytics/${endpoint}?${query}`
}

function CurrencyWarning({ currencies, mixed }: { currencies: string[]; mixed: boolean }) {
  if (!mixed) return null
  return (
    <Banner tone="warning" title="Báo cáo có nhiều tiền tệ">
      Gồm {currencies.join(', ')}; các số được giữ nguyên, không tự quy đổi.
    </Banner>
  )
}

export function AnalyticsPage() {
  const [tab, setTab] = useState<AnalyticsTab>('overview')
  const [params, setParams] = useSearchParams()
  const requestedDays = Number(params.get('days') ?? 30)
  const days = requestedDays === 7 || requestedDays === 90 ? requestedDays : 30
  const shopId = params.get('shopId') ?? ''
  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const overview = useQuery({
    queryKey: ['analytics', 'overview', days, shopId],
    queryFn: () => apiFetch<AnalyticsOverview>(reportPath('overview', days, shopId)),
    enabled: tab === 'overview',
  })
  const products = useQuery({
    queryKey: ['analytics', 'top-products', days, shopId],
    queryFn: () => apiFetch<AnalyticsTopProducts>(reportPath('top-products', days, shopId)),
    enabled: tab === 'products',
  })
  const regions = useQuery({
    queryKey: ['analytics', 'regions', days, shopId],
    queryFn: () => apiFetch<AnalyticsRegions>(reportPath('regions', days, shopId)),
    enabled: tab === 'regions',
  })

  function patchFilter(key: 'days' | 'shopId', value: string) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next, { replace: true })
  }

  return (
    <Page className="analytics-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tài chính & Phân tích' }, { label: 'Phân tích' }]}
        title="Phân tích"
        subtitle="Theo dõi doanh thu, lợi nhuận, sản phẩm và nơi phát sinh đơn hàng."
        secondaryActions={(
          <>
            <AppSelect value={days} onChange={(event) => patchFilter('days', event.target.value)} aria-label="Kỳ báo cáo">
              <option value="7">7 ngày</option>
              <option value="30">30 ngày</option>
              <option value="90">90 ngày</option>
            </AppSelect>
            <AppSelect value={shopId} onChange={(event) => patchFilter('shopId', event.target.value)} aria-label="Cửa hàng" className="analytics-store-select">
              <option value="">Tất cả cửa hàng</option>
              {(stores.data ?? []).map((store) => (
                <option key={store.id} value={store.id}>{store.displayName || store.storeName || store.username || store.ebayUserId}</option>
              ))}
            </AppSelect>
          </>
        )}
      >
        <Tabs variant="segmented" items={tabs} value={tab} onChange={setTab} ariaLabel="Nội dung phân tích" />
      </PageHeader>

      {tab === 'overview' ? <OverviewTab query={overview} /> : null}
      {tab === 'products' ? <ProductsTab query={products} /> : null}
      {tab === 'regions' ? <RegionsTab query={regions} /> : null}
    </Page>
  )
}

function OverviewTab({ query }: { query: ReturnType<typeof useQuery<AnalyticsOverview>> }) {
  const data = query.data
  if (query.isError) return <ErrorBanner title="Không tải được dữ liệu phân tích" onRetry={() => void query.refetch()} />
  const currency = data?.currencies[0] ?? 'USD'
  const coverage = data?.coverage
  // Badge chỉ hiện khi còn đơn thiếu giá vốn/phí — giống thẻ Lợi nhuận ròng ở Lãi lỗ, để 100% không thành nhiễu
  const coverageBadge = coverage && (coverage.cogsPct < 100 || coverage.feePct < 100) ? (
    <Badge tone="warning" title={`Giá vốn phủ ${coverage.cogsPct}%, phí sàn phủ ${coverage.feePct}% số đơn — phần thiếu tính bằng 0 nên lợi nhuận đang cao hơn thực tế`}>
      Phủ {Math.min(coverage.cogsPct, coverage.feePct)}%
    </Badge>
  ) : null
  const loading = query.isLoading
  return (
    <>
      <CurrencyWarning currencies={data?.currencies ?? []} mixed={data?.mixedCurrencies ?? false} />
      <KpiStrip
        ariaLabel={`Số liệu ${data?.days ?? 30} ngày`}
        items={[
          { key: 'revenue', icon: 'finance', iconTone: 'green', label: 'Doanh thu', value: loading ? <SkeletonValue /> : money(data?.cards.revenue ?? 0, currency), helper: 'Tổng tiền đơn hợp lệ, gồm thuế sàn thu hộ' },
          { key: 'profit', icon: 'finance', iconTone: 'green', label: 'Lợi nhuận ròng', value: loading ? <SkeletonValue /> : money(data?.cards.netProfit ?? 0, currency), helper: 'Sau thuế, giá vốn, phí sàn, phí vận chuyển sàn và phí cửa hàng', badge: loading ? null : coverageBadge },
          { key: 'orders', icon: 'orders', iconTone: 'dark', label: 'Đơn hàng', value: loading ? <SkeletonValue /> : compactNumber(data?.cards.orders ?? 0), helper: `Đơn hợp lệ trong ${data?.days ?? 30} ngày` },
          { key: 'net', icon: 'finance', iconTone: 'green', label: 'Thực nhận', value: loading ? <SkeletonValue /> : money(data?.cards.netReceived ?? 0, currency), helper: 'Sau phí sàn và phí vận chuyển sàn' },
        ]}
      />
      {loading ? (
        <Card><SkeletonRows rows={5} label="Đang tải biểu đồ phân tích…" /></Card>
      ) : null}
      {!loading && data ? (
        <div className="analytics-chart-grid">
          <Card flush>
            <CardHeader
              icon="finance" iconTone="green" title="Doanh thu & lợi nhuận"
              description="Theo ngày, gồm thuế sàn thu hộ"
              actions={(
                <span className="chart-legend">
                  <span className="legend-item"><span className="legend-dot" aria-hidden="true" /> Doanh thu</span>
                  <span className="legend-item"><span className="legend-dot legend-dot--profit" aria-hidden="true" /> Lợi nhuận ước tính</span>
                </span>
              )}
            />
            <div className="chart-body">
              {data.daily.length === 0
                ? <EmptyState compact icon="finance" title="Chưa có đơn trong kỳ này" description="Biểu đồ chỉ hiển thị dữ liệu thật." />
                : <RevenueProfitChart points={data.daily} />}
            </div>
          </Card>
          <Card flush>
            <CardHeader icon="orders" title="Đơn hàng theo ngày" description="Ngày bận nhất tô đậm" />
            <div className="chart-body">
              {data.daily.length === 0
                ? <EmptyState compact icon="orders" title="Chưa có đơn trong kỳ này" />
                : <OrdersBarChart points={data.daily} />}
            </div>
          </Card>
        </div>
      ) : null}
    </>
  )
}

function ProductsTab({ query }: { query: ReturnType<typeof useQuery<AnalyticsTopProducts>> }) {
  if (query.isError) return <ErrorBanner title="Không tải được sản phẩm nổi bật" onRetry={() => void query.refetch()} />
  const data = query.data
  const currency = data?.currencies[0] ?? 'USD'
  const columns: TableColumn<AnalyticsTopProduct>[] = [
    { key: 'product', label: 'Sản phẩm', sort: (row) => row.title },
    { key: 'reference', label: 'SKU / mã item', sort: (row) => row.sku ?? row.itemId },
    { key: 'orders', label: 'Số đơn', align: 'right', sort: (row) => row.orders },
    { key: 'revenue', label: 'Doanh thu', align: 'right', sort: (row) => row.revenue },
    { key: 'net', label: 'Thực nhận', align: 'right', sort: (row) => row.netReceived },
  ]
  return (
    <Card flush>
      <CardHeader icon="product" title="Sản phẩm nổi bật" count={query.isLoading ? undefined : data?.items.length ?? 0} description="Theo sản phẩm eBay, xếp theo doanh thu trong kỳ" />
      <CurrencyWarning currencies={data?.currencies ?? []} mixed={data?.mixedCurrencies ?? false} />
      {query.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải sản phẩm nổi bật…" /> : null}
      {!query.isLoading && (data?.items.length ?? 0) === 0 ? (
        <EmptyState icon="product" title="Chưa có dữ liệu" description="Chưa có sản phẩm trong kỳ đã chọn." />
      ) : null}
      {(data?.items.length ?? 0) > 0 ? (
        <DataTable columns={columns} rows={data?.items ?? []} rowHeight="lg" caption="Bảng sản phẩm nổi bật" renderRow={(row) => (
          <tr key={row.itemId || row.sku || row.title}>
            <td>
              <div className="analytics-product">
                {row.imageUrl ? <img src={row.imageUrl} alt="" width={40} height={40} loading="lazy" /> : <span className="analytics-product__placeholder" aria-hidden="true" />}
                <strong>{row.title}</strong>
              </div>
            </td>
            <td><span className="mono">{row.sku || 'Chưa có SKU'}</span>{row.itemId ? <small className="cell-sub mono">#{row.itemId}</small> : null}</td>
            <td className="mono align-r">{row.orders}</td>
            <td className="mono align-r">{money(row.revenue, currency)}</td>
            <td className="mono align-r pos">{money(row.netReceived, currency)}</td>
          </tr>
        )} />
      ) : null}
    </Card>
  )
}

function RegionsTab({ query }: { query: ReturnType<typeof useQuery<AnalyticsRegions>> }) {
  if (query.isError) return <ErrorBanner title="Không tải được khu vực" onRetry={() => void query.refetch()} />
  const data = query.data
  const currency = data?.currencies[0] ?? 'USD'
  const columns: TableColumn<AnalyticsRegion>[] = [
    { key: 'state', label: 'Bang', sort: (row) => row.stateName },
    { key: 'orders', label: 'Số đơn', align: 'right', sort: (row) => row.orders },
    { key: 'revenue', label: 'Doanh thu', align: 'right', sort: (row) => row.revenue },
  ]
  return (
    <Card flush>
      <CardHeader icon="truck" iconTone="sage" title="Khu vực" count={query.isLoading ? undefined : data?.items.length ?? 0} description="Theo ZIP giao hàng của đơn trong kỳ" />
      <CurrencyWarning currencies={data?.currencies ?? []} mixed={data?.mixedCurrencies ?? false} />
      {query.isLoading ? <SkeletonRows rows={6} label="Đang tải khu vực…" /> : null}
      {!query.isLoading && (data?.items.length ?? 0) === 0 ? (
        <EmptyState icon="truck" title="Chưa có dữ liệu" description="Chưa có ZIP giao hàng trong kỳ đã chọn." />
      ) : null}
      {(data?.items.length ?? 0) > 0 ? (
        <DataTable columns={columns} rows={data?.items ?? []} caption="Bảng doanh thu theo bang" renderRow={(row) => (
          <tr key={row.stateCode || 'unknown'}>
            <td><span className="analytics-state"><strong>{row.stateName}</strong>{row.stateCode ? <Badge>{row.stateCode}</Badge> : null}</span></td>
            <td className="mono align-r">{row.orders}</td>
            <td className="mono align-r">{money(row.revenue, currency)}</td>
          </tr>
        )} />
      ) : null}
    </Card>
  )
}
