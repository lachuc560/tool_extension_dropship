import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { channelQuery, useCatalog } from '../lib/catalog'
import { Badge, Card, CardHeader, DataTable, EmptyState, ErrorBanner, KpiStrip, LinkButton, Page, PageHeader, SkeletonRows, type TableColumn } from '../ui'
import type { ListingTemplate, Product } from '../types'
import './AiJobsPage.css'

export function AiJobsPage() {
  const { channel, base, label } = useCatalog()
  const products = useQuery({ queryKey: ['products', channel], queryFn: () => apiFetch<Product[]>(`/api/products${channelQuery(channel)}`) })
  const templates = useQuery({
    queryKey: ['listing-templates', channel],
    queryFn: () => apiFetch<ListingTemplate[]>(`/api/listing-templates${channelQuery(channel)}`),
    enabled: channel === 'Pod',
  })
  const rows = products.data ?? []
  const needsSeo = rows.filter((row) => !row.hasUserEdits)
  const pod = channel === 'Pod'
  const listRows = pod ? rows : needsSeo

  const columns: TableColumn<Product>[] = [
    { key: 'title', label: 'Sản phẩm', sort: (product) => product.title },
    { key: 'sku', label: 'SKU', sort: (product) => product.sku },
    { key: 'edited', label: 'Trạng thái', sort: (product) => (product.hasUserEdits ? 1 : 0) },
    { key: 'action', label: '', width: 140 },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'AI Studio' }]}
        title="AI Studio"
        subtitle={pod
          ? 'POD sử dụng mẫu listing. Áp dụng mẫu trong trang sản phẩm; AI chỉ đề xuất khi nhân viên chủ động yêu cầu.'
          : 'Dropship: AI đề xuất SEO cho tiêu đề và mô tả. Đề xuất chỉ được lưu sau khi nhân viên duyệt và áp dụng.'}
        primaryAction={<LinkButton to={pod ? `${base}/templates` : `${base}/products`} variant="primary" icon="zap">{pod ? 'Mở mẫu listing' : 'Mở kho sản phẩm'}</LinkButton>}
      />
      <KpiStrip ariaLabel="Số liệu AI Studio" items={[
        { label: `Sản phẩm ${label}`, icon: 'product', iconTone: 'dark', value: products.isError ? '·' : rows.length },
        { label: pod ? 'Mẫu listing đang bật' : 'Chưa chỉnh nội dung', icon: 'sparkles', iconTone: 'sage', value: products.isError || (pod && templates.isError) ? '·' : pod ? templates.data?.length ?? 0 : needsSeo.length, tone: !pod && needsSeo.length > 0 ? 'warning' : 'default' },
        { label: 'Tự động đăng eBay', icon: 'listing', iconTone: 'green', value: 'Tắt · nhân viên bấm đăng' },
      ]} />
      {pod && templates.isError ? <ErrorBanner title="Không tải được mẫu listing" onRetry={() => void templates.refetch()} /> : null}
      <Card flush>
        <CardHeader icon="sparkles" iconTone="sage" description={pod ? "AI chỉ đề xuất khi nhân viên chủ động yêu cầu." : "Đề xuất chỉ được lưu sau khi nhân viên duyệt và áp dụng."} title={pod ? 'Sản phẩm chờ áp dụng mẫu' : 'Sản phẩm chờ tối ưu SEO'} count={listRows.length} />
        {products.isLoading ? <SkeletonRows rows={6} label="Đang tải sản phẩm…" /> : null}
        {products.isError ? <ErrorBanner message="Không tải được danh sách sản phẩm." onRetry={() => void products.refetch()} /> : null}
        {!products.isLoading && !products.isError && rows.length === 0 ? (
          <EmptyState icon="inbox" title={`Chưa có sản phẩm ${label}`} description="Hãy nhập sản phẩm nguồn vào kho để bắt đầu xử lý." action={<LinkButton to={`${base}/source-products`} size="sm">Mở kho nguồn</LinkButton>} />
        ) : null}
        {!products.isLoading && !products.isError && rows.length > 0 && listRows.length === 0 ? (
          <EmptyState icon="check" title="Không còn sản phẩm cần xử lý" description="Mọi sản phẩm đã được chỉnh nội dung." compact />
        ) : null}
        {listRows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={listRows}
            renderRow={(product) => (
              <tr key={product.id}>
                <td><strong>{product.title}</strong></td>
                <td className="cell-sub">{product.sku}</td>
                <td><Badge tone={product.hasUserEdits ? 'success' : 'warning'}>{product.hasUserEdits ? 'Đã chỉnh' : 'Chưa chỉnh'}</Badge></td>
                <td><LinkButton to={`${base}/products/${product.id}`} size="sm">{pod ? 'Áp dụng mẫu' : 'Xem đề xuất AI'}</LinkButton></td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </Page>
  )
}
