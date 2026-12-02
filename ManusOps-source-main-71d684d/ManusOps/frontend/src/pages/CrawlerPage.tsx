import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { Icon } from '../components/Icon'
import { SourceIdentity } from '../components/SourceIdentity'
import { channelQuery, sourceOptions, useCatalog } from '../lib/catalog'
import { Badge, Card, CardHeader, CardSection, ErrorBanner, KpiStrip, LinkButton, Page, PageHeader } from '../ui'
import type { Product, SourceProduct } from '../types'
import './CrawlerPage.css'

export function CrawlerPage() {
  const { user } = useAuth()
  const { channel, base, label } = useCatalog()
  const sources = useQuery({
    queryKey: ['source-products', channel],
    queryFn: () => apiFetch<SourceProduct[]>(`/api/source-products${channelQuery(channel)}`),
  })
  const products = useQuery({
    queryKey: ['products', channel],
    queryFn: () => apiFetch<Product[]>(`/api/products${channelQuery(channel)}`),
  })
  const rows = sources.data ?? []
  const productRows = (products.data ?? []).filter((row) => row.sourceProductId)
  const processing = productRows.filter((row) => row.enrichmentStatus === 'Processing').length
  const review = productRows.filter((row) => row.enrichmentStatus === 'NeedsReview').length
  const ready = productRows.filter((row) => row.enrichmentStatus === 'ReadyToList').length
  const failed = productRows.filter((row) => row.enrichmentStatus === 'NeedsAttention').length
  const options = sourceOptions(channel)
  const metricsUnavailable = sources.isLoading || sources.isError || products.isLoading || products.isError
  const metric = (value: number) => metricsUnavailable ? '·' : value

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'Thu thập sản phẩm' }]}
        title="Thu thập sản phẩm"
        subtitle="Extension tạo sản phẩm ngay trong kho; Cloudflare và AI tiếp tục xử lý nền để nhân viên duyệt."
        secondaryActions={user?.role === 'SystemAdmin' ? <LinkButton to="/settings" icon="settings">Quản lý khóa Extension</LinkButton> : undefined}
      />

      <Card className="crawler-intro">
        <span className="crawler-intro__icon ui-icon-chip ui-icon-chip--green"><Icon name="scan" size={19} /></span>
        <div className="crawler-intro__copy">
          <strong>Nhập bằng Chrome Extension</strong>
          <p>Chọn kho {label}, mở trang sản phẩm được hỗ trợ rồi bấm Nhập vào kho.</p>
        </div>
        <Badge tone="success" dot>Tạo sản phẩm nháp, không tự đăng eBay</Badge>
      </Card>

      {sources.isError ? (
        <ErrorBanner title="Không tải được lịch sử crawl" message="Dữ liệu đã nhập không bị thay đổi." onRetry={() => void sources.refetch()} />
      ) : null}
      {products.isError ? <ErrorBanner title="Không tải được trạng thái sản phẩm" onRetry={() => void products.refetch()} /> : null}

      <KpiStrip ariaLabel="Tổng quan Crawler" items={[
        { label: 'Tổng lượt thu thập', value: metric(rows.length), icon: 'scan', iconTone: 'dark', helper: 'Mỗi lượt đều giữ snapshot gốc' },
        { label: 'Đang xử lý', value: metric(processing), icon: 'activity', iconTone: 'sage', helper: 'Cloudflare hoặc AI đang chạy', tone: processing > 0 ? 'warning' : 'default' },
        { label: 'Cần duyệt AI', value: metric(review), icon: 'sparkles', iconTone: 'sage', helper: 'Chờ nhân viên kiểm tra nội dung' },
        { label: 'Sẵn sàng đăng', value: metric(ready), icon: 'listing', iconTone: 'green', helper: 'Đã có thể chọn shop', tone: ready > 0 ? 'success' : 'default' },
        { label: 'Cần xử lý lỗi', value: metric(failed), icon: 'alert', iconTone: 'dark', helper: 'Có thể bấm thử lại trong sản phẩm', tone: failed > 0 ? 'critical' : 'default' },
      ]} />

      <div className="crawler-layout">
        <Card flush className="crawler-guide-panel">
          <CardHeader icon="activity" iconTone="dark" title="Quy trình import" description="Từ trang nguồn tới sản phẩm sẵn sàng listing" count="5 bước" />
          <CardSection>
            <ol className="crawler-steps">
              <li>
                <span className="crawler-step-number" aria-hidden="true">1</span>
                <div><strong>Dùng khóa Extension cá nhân</strong><p>Nhập khóa mà chủ hệ thống đã cấp cho tài khoản của bạn.</p></div>
              </li>
              <li>
                <span className="crawler-step-number" aria-hidden="true">2</span>
                <div><strong>Cài Chrome Extension</strong><p>Chọn đúng kho {label} trước khi nhập.</p></div>
              </li>
              <li>
                <span className="crawler-step-number" aria-hidden="true">3</span>
                <div><strong>Mở trang sản phẩm</strong><p>Extension đọc dữ liệu ngay trên tab đang mở.</p></div>
              </li>
              <li>
                <span className="crawler-step-number" aria-hidden="true">4</span>
                <div><strong>Chờ xử lý nền</strong><p>Ảnh được chuyển lên Cloudflare và AI chuẩn bị nội dung.</p></div>
              </li>
              <li>
                <span className="crawler-step-number" aria-hidden="true">5</span>
                <div><strong>Duyệt trong Kho sản phẩm</strong><p>Áp dụng đề xuất AI rồi chọn shop để tạo listing nháp.</p></div>
              </li>
            </ol>
          </CardSection>
        </Card>

        <Card flush className="crawler-sources-panel">
          <CardHeader icon="source" iconTone="green" title="Nguồn được hỗ trợ" description={`Dành cho kho ${label}`} count={`${options.length} nguồn`} />
          <CardSection>
            <div className="crawler-source-grid">
              {options.map((name) => {
                const itemCount = rows.filter((row) => row.source === name).length
                return (
                  <div key={name} className="crawler-source-item">
                    <SourceIdentity source={name} />
                    <small>{metricsUnavailable ? 'Chưa tải được số liệu' : `${itemCount} lượt crawl`}</small>
                  </div>
                )
              })}
            </div>
          </CardSection>
          <CardSection className="crawler-panel-footer">
            <p>{channel === 'Pod'
              ? 'POD hỗ trợ Etsy, Amazon, eBay và website có dữ liệu sản phẩm chuẩn.'
              : 'Dropship ưu tiên Walmart, Amazon, Zoro và AliExpress; item specifics được thu thập khi trang nguồn cung cấp.'}</p>
            <LinkButton to={`${base}/source-products`} variant="primary" icon="arrow">Xem lịch sử crawl</LinkButton>
          </CardSection>
        </Card>
      </div>
    </Page>
  )
}
