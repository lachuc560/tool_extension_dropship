import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { SourceIdentity } from '../components/SourceIdentity'
import { useToast } from '../components/Toast'
import { money } from '../lib/format'
import { formatDateTime, podKindLabel, sourceLabel, useCatalog } from '../lib/catalog'
import type { SourceProduct } from '../types'
import { Badge, Button, Card, CardHeader, CardSection, ErrorBanner, LinkButton, Page, PageHeader, SkeletonRows } from '../ui'
import './SourceProductDetailPage.css'

function asRecord(value: unknown): Record<string, unknown> | null {
  return value && typeof value === 'object' && !Array.isArray(value) ? value as Record<string, unknown> : null
}

function variantRows(value: unknown): { name: string; value: string }[] {
  if (!value) return []
  if (Array.isArray(value)) {
    return value.map((item, index) => {
      if (typeof item === 'string' || typeof item === 'number') return { name: `Tùy chọn ${index + 1}`, value: String(item) }
      const record = asRecord(item)
      if (!record) return { name: `Tùy chọn ${index + 1}`, value: JSON.stringify(item) }
      const name = String(record.name ?? record.title ?? record.sku ?? `Tùy chọn ${index + 1}`)
      const detail = record.options ?? record.values ?? record.value ?? record.price ?? record
      return { name, value: typeof detail === 'string' ? detail : JSON.stringify(detail) }
    })
  }
  const record = asRecord(value)
  if (!record) return [{ name: 'Biến thể', value: String(value) }]
  return Object.entries(record).map(([name, item]) => ({
    name,
    value: typeof item === 'string' || typeof item === 'number' ? String(item) : JSON.stringify(item),
  }))
}

export function SourceProductDetailPage() {
  const { base } = useCatalog()
  const { id = '' } = useParams()
  const toast = useToast()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [activeImage, setActiveImage] = useState(0)
  const source = useQuery({
    queryKey: ['source-products', id],
    queryFn: () => apiFetch<SourceProduct>(`/api/source-products/${id}`),
    enabled: Boolean(id),
  })
  const convert = useMutation({
    mutationFn: () => apiFetch<{ productId: string }>(`/api/source-products/${id}/convert`, { method: 'POST' }),
    onSuccess: async (result) => {
      toast.show('Đã tạo sản phẩm trong kho.')
      await queryClient.invalidateQueries({ queryKey: ['source-products'] })
      await queryClient.invalidateQueries({ queryKey: ['products'] })
      navigate(`${base}/products/${result.productId}`)
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể chuyển vào kho sản phẩm.', 'error'),
  })

  if (source.isLoading) return <Page><Card flush><SkeletonRows rows={8} label="Đang tải dữ liệu crawl…" /></Card></Page>
  if (source.isError || !source.data) return <Page><ErrorBanner title="Không thể tải dữ liệu crawl." onRetry={() => void source.refetch()} /></Page>

  const row = source.data
  const images = row.images ?? []
  const current = images[activeImage] ?? images[0]
  const variants = variantRows(row.variants)
  const specifics = Object.entries(row.itemSpecifics ?? {})
  const raw = row.raw ? JSON.stringify(row.raw, null, 2) : ''

  return (
    <Page className="source-product-detail-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label: 'Nguồn đã crawl', to: `${base}/source-products` }, { label: 'Chi tiết' }]}
        title={row.title}
        subtitle={`${sourceLabel(row.source)} · ${money(row.price, row.currency)} · ${images.length} ảnh`}
        primaryAction={row.productId
          ? <LinkButton to={`${base}/products/${row.productId}`} variant="primary">Mở sản phẩm</LinkButton>
          : <Button variant="primary" disabled={convert.isPending} onClick={() => convert.mutate()}>{convert.isPending ? 'Đang chuyển…' : 'Chuyển vào kho sản phẩm'}</Button>}
      />
      <div className="spd-layout">
        <div className="spd-main">
          <Card flush>
            {current ? <img className="spd-hero" src={current} alt={row.title} width={440} height={440} /> : <div className="spd-hero spd-hero--empty" />}
            {images.length > 1 ? <CardSection><div className="spd-image-strip">
              {images.map((url, index) => <button type="button" key={url} className={`spd-thumb${index === activeImage ? ' is-active' : ''}`} aria-label={`Xem ảnh ${index + 1}`} aria-pressed={index === activeImage} onClick={() => setActiveImage(index)}><img src={url} alt="" width={56} height={56} /></button>)}
            </div></CardSection> : null}
          </Card>
          <Card flush>
            <CardHeader icon="note" iconTone="dark" title="Mô tả từ trang nguồn" />
            <CardSection>{row.description ? <div className="source-description">{row.description}</div> : <p className="muted">Extension không lấy được mô tả từ trang này.</p>}</CardSection>
          </Card>
          <Card flush>
            <CardHeader icon="note" iconTone="sage" title="Thuộc tính đã crawl" />
            {specifics.length === 0 ? <CardSection><p className="muted">Extension không lấy được thuộc tính từ trang này. Với Walmart hãy F5 trang sản phẩm rồi Đọc lại.</p></CardSection> : <div className="spd-table-scroll"><table className="spd-table"><thead><tr><th>Thuộc tính</th><th>Giá trị</th></tr></thead><tbody>{specifics.map(([name, value]) => <tr key={name}><td>{name}</td><td>{value}</td></tr>)}</tbody></table></div>}
          </Card>
          <Card flush>
            <CardHeader icon="product" iconTone="sage" title="Biến thể đã crawl" />
            {variants.length === 0 ? <CardSection><p className="muted">Dữ liệu này chưa có biến thể. Extension vẫn lưu JSON gốc; biến thể sẽ xuất hiện khi trang nguồn cung cấp dữ liệu.</p></CardSection> : <div className="spd-table-scroll"><table className="spd-table"><thead><tr><th>Thuộc tính</th><th>Giá trị</th></tr></thead><tbody>{variants.map((item) => <tr key={item.name}><td>{item.name}</td><td>{item.value}</td></tr>)}</tbody></table></div>}
          </Card>
          <Card><details className="spd-raw"><summary>JSON gốc từ Extension</summary>{raw ? <pre>{raw}</pre> : <p className="muted">Không có dữ liệu JSON gốc.</p>}</details></Card>
        </div>
        <Card flush className="spd-facts-card">
          <CardHeader icon="source" iconTone="green" title="Thông tin nguồn" actions={<Badge tone={row.productId ? 'success' : 'warning'}>{row.productId ? 'Đã chuyển' : 'Chưa chuyển'}</Badge>} />
          <CardSection><dl className="spd-facts">
            <div><dt>Nguồn</dt><dd><SourceIdentity source={row.source} /></dd></div>
            <div><dt>Kho</dt><dd>{row.channel === 'Pod' ? `POD ${podKindLabel(row.podKind)}` : 'Dropship'}</dd></div>
            <div><dt>ID sản phẩm nguồn</dt><dd><code>{row.sourceProductId}</code></dd></div>
            <div><dt>Giá lúc thu thập</dt><dd>{money(row.price, row.currency)}</dd></div>
            <div><dt>Số ảnh</dt><dd>{images.length}</dd></div>
            <div><dt>Thuộc tính</dt><dd>{specifics.length}</dd></div>
            <div><dt>Người nhập</dt><dd>{row.importedByName ?? 'Không rõ'}</dd></div>
            <div><dt>Đã nhập</dt><dd>{formatDateTime(row.createdAt)}</dd></div>
            <div><dt>Cập nhật</dt><dd>{formatDateTime(row.updatedAt)}</dd></div>
            <div><dt>Liên kết nguồn</dt><dd><a href={row.sourceUrl} target="_blank" rel="noreferrer">{row.sourceUrl}</a></dd></div>
          </dl></CardSection>
        </Card>
      </div>
    </Page>
  )
}
