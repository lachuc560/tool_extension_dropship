import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { money, timeAgo } from '../lib/format'
import { formatDateTime, listingStatusClass, listingStatusLabel, useCatalog } from '../lib/catalog'
import { useAppConfig } from '../lib/appConfig'
import type { Listing, ListingVariantSuggestion, Product } from '../types'
import {
  Badge,
  Banner,
  Button,
  Card,
  CardHeader,
  CardSection,
  ConfirmDialog,
  EmptyState,
  ErrorBanner,
  LinkButton,
  Page,
  PageHeader,
  SkeletonRows,
  badgeToneFromLegacy,
} from '../ui'
import './ListingDetailPage.css'

/* P5 (2026-09-06): Chi tiết listing chuyển sang bộ nền Shopify — chỉ đổi cách hiển thị,
 * giữ nguyên luồng đăng/thử lại/kết thúc/cập nhật giá & số lượng. */

export function ListingDetailPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { base } = useCatalog()
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const toast = useToast()
  const queryClient = useQueryClient()
  const listing = useQuery({
    queryKey: ['listings', id],
    queryFn: () => apiFetch<Listing>(`/api/listings/${id}`),
    enabled: Boolean(id),
  })
  const [price, setPrice] = useState('')
  const [quantity, setQuantity] = useState('')
  const [confirmEnd, setConfirmEnd] = useState(false)
  const [confirmPublish, setConfirmPublish] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const { isProduction } = useAppConfig()

  const act = useMutation({
    mutationFn: (path: string) => apiFetch<Listing>(path, { method: 'POST' }),
    onSuccess: async (row) => {
      toast.show(`Listing ${listingStatusLabel(row.status)}.`)
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể thực hiện thao tác listing.', 'error'),
  })

  const remove = useMutation({
    mutationFn: () => apiFetch<void>(`/api/listings/${id}`, { method: 'DELETE' }),
    onSuccess: async () => {
      toast.show('Đã xóa bản nháp.')
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
      navigate(`${base}/listings`)
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể xóa bản nháp.', 'error'),
  })

  const revise = useMutation({
    mutationFn: () => apiFetch<Listing>(`/api/listings/${id}/revise`, {
      method: 'POST',
      body: JSON.stringify({
        price: price ? Number(price) : undefined,
        quantity: quantity ? Number(quantity) : undefined,
      }),
    }),
    onSuccess: async () => {
      toast.show('Đã cập nhật listing trên eBay.')
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật listing.', 'error'),
  })

  if (listing.isLoading) return <Page><Card flush><SkeletonRows rows={8} label="Đang tải listing…" /></Card></Page>
  if (listing.isError || !listing.data) return <Page><ErrorBanner title="Không tải được listing" onRetry={() => void listing.refetch()} /></Page>
  const row = listing.data

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label: 'Listing', to: `${base}/listings` }, { label: row.sku }]}
        title={row.effectiveTitle || row.productTitle || row.sku}
        subtitle={`SKU ${row.sku}${canViewFinance ? ` · ${money(row.price, row.currency)}` : ''}`}
        meta={<Badge tone={badgeToneFromLegacy(listingStatusClass(row.status))}>{listingStatusLabel(row.status)}</Badge>}
      />

      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem listing.</Banner> : null}
      {row.lastError ? <Banner tone="critical" title={row.lastErrorCode ?? undefined}>{row.lastError}</Banner> : null}
      <ConfirmDialog
        open={confirmPublish}
        title={isProduction ? 'Đăng listing lên eBay PRODUCTION?' : 'Đăng listing lên eBay?'}
        description={`${isProduction ? 'PRODUCTION: ' : ''}Tạo listing thật trên eBay ${row.storeName ? `(${row.storeName})` : ''}${isProduction ? ', có thể phát sinh phí' : ''}?`}
        confirmLabel={isProduction ? 'Xác nhận đăng lên Production' : 'Xác nhận đăng'}
        danger={isProduction}
        busy={act.isPending}
        onCancel={() => setConfirmPublish(false)}
        onConfirm={() => { act.mutate(`/api/listings/${id}/${row.status === 'Failed' ? 'retry' : 'publish'}`); setConfirmPublish(false) }}
      />
      <ConfirmDialog
        open={confirmEnd}
        title="Kết thúc listing?"
        description="Listing sẽ được kết thúc trên eBay."
        confirmLabel="Xác nhận kết thúc"
        danger
        busy={act.isPending}
        onCancel={() => setConfirmEnd(false)}
        onConfirm={() => { act.mutate(`/api/listings/${id}/end`); setConfirmEnd(false) }}
      />
      <ConfirmDialog
        open={confirmDelete}
        title="Xóa bản nháp?"
        description={`SKU ${row.sku}${row.storeName ? ` · ${row.storeName}` : ''} sẽ bị xóa khỏi danh sách listing. Sản phẩm gốc trong kho vẫn được giữ nguyên.`}
        confirmLabel="Xóa bản nháp"
        danger
        busy={remove.isPending}
        onCancel={() => setConfirmDelete(false)}
        onConfirm={() => { remove.mutate(); setConfirmDelete(false) }}
      />

      <div className="ld-layout">
        <Card flush>
          {(row.effectiveImageUrls?.[0] || row.productImageUrl) ? <img className="ld-hero" src={row.effectiveImageUrls?.[0] || row.productImageUrl || ''} alt="" /> : <div className="ld-hero ld-hero--empty" />}
          <CardSection>
            <div className="ld-actions">
              {canOperate && (row.status === 'Draft' || row.status === 'Failed') && !confirmPublish && (
                <Button variant={row.status === 'Failed' ? 'secondary' : 'primary'} disabled={act.isPending || remove.isPending} onClick={() => setConfirmPublish(true)}>
                  {row.status === 'Failed' ? 'Thử đăng lại' : 'Đăng lên eBay'}
                </Button>
              )}
              {canOperate && (row.status === 'Draft' || row.status === 'Failed') && !row.ebayListingId ? (
                <Button variant="critical" disabled={remove.isPending || act.isPending} onClick={() => setConfirmDelete(true)}>Xóa bản nháp</Button>
              ) : null}
              {canOperate && row.status === 'Published' && !confirmEnd ? <Button variant="secondary" onClick={() => setConfirmEnd(true)}>Kết thúc listing</Button> : null}
              <LinkButton variant="secondary" to={`${base}/products/${row.productId}`}>{canOperate ? 'Sửa sản phẩm' : 'Xem sản phẩm'}</LinkButton>
            </div>
          </CardSection>
        </Card>
        <Card flush>
          <CardHeader icon="listing" iconTone="dark" title="Chi tiết listing" description="eBay" />
          <CardSection>
            <dl className="ld-kv">
              <div><dt>Cửa hàng</dt><dd>{row.storeName || '·'}</dd></div>
              <div><dt>Thị trường</dt><dd>{row.marketplaceId}</dd></div>
              <div><dt>Danh mục</dt><dd>{row.categoryId}</dd></div>
              <div><dt>SKU</dt><dd><code>{row.sku}</code></dd></div>
              {canViewFinance ? <div><dt>Giá / Số lượng</dt><dd>{money(row.price, row.currency)} · {row.quantity}</dd></div> : <div><dt>Số lượng</dt><dd>{row.quantity}</dd></div>}
              <div><dt>Địa điểm hàng</dt><dd>{row.itemLocation || row.merchantLocationKey}</dd></div>
              <div><dt>Chính sách fulfillment</dt><dd><code>{row.fulfillmentPolicyId || '·'}</code></dd></div>
              <div><dt>Chính sách thanh toán</dt><dd><code>{row.paymentPolicyId || '·'}</code></dd></div>
              <div><dt>Chính sách đổi trả</dt><dd><code>{row.returnPolicyId || '·'}</code></dd></div>
              <div><dt>Offer ID</dt><dd>{row.ebayOfferId ? <code>{row.ebayOfferId}</code> : '·'}</dd></div>
              <div><dt>Listing ID</dt><dd>{row.ebayListingId ? <code>{row.ebayListingId}</code> : '·'}</dd></div>
              <div><dt>Ngày tạo</dt><dd>{formatDateTime(row.createdAt)}</dd></div>
              <div><dt>Ngày đăng</dt><dd>{formatDateTime(row.publishedAt)}</dd></div>
              <div><dt>Ngày kết thúc</dt><dd>{formatDateTime(row.endedAt)}</dd></div>
              <div><dt>Đồng bộ</dt><dd>{row.lastSyncedAt ? timeAgo(row.lastSyncedAt) : 'Chưa đồng bộ'}</dd></div>
              <div><dt>Số lần thử</dt><dd>{row.attemptCount}</dd></div>
            </dl>
          </CardSection>
        </Card>
      </div>

      <ListingContentEditor key={`${row.id}-${row.updatedAt}`} row={row} canOperate={canOperate} />

      {canOperate && canViewFinance && row.status === 'Published' && (
        <Card flush>
          <CardHeader icon="finance" iconTone="green" title="Cập nhật giá / số lượng" />
          <CardSection>
            <form onSubmit={(event) => { event.preventDefault(); revise.mutate() }}>
              <div className="ld-form-grid">
                <label>Giá mới<input value={price} onChange={(event) => setPrice(event.target.value)} placeholder={String(row.price)} /></label>
                <label>Số lượng mới<input value={quantity} onChange={(event) => setQuantity(event.target.value)} placeholder={String(row.quantity)} /></label>
              </div>
              <Button type="submit" variant="primary" disabled={revise.isPending}>{revise.isPending ? 'Đang cập nhật…' : 'Cập nhật trên eBay'}</Button>
            </form>
          </CardSection>
        </Card>
      )}

      <Card flush>
        <CardHeader icon="clock" iconTone="sage" title="Nhật ký hoạt động" />
        {row.logs.length === 0 ? (
          <CardSection><EmptyState compact icon="clock" title="Chưa có nhật ký" description="Hoạt động đăng, thử lại, cập nhật hoặc kết thúc sẽ xuất hiện tại đây." /></CardSection>
        ) : (
          <ol className="ld-timeline">
            {row.logs.map((log, index) => (
              <li key={`${log.startedAt}-${index}`}>
                <strong>{log.operation}</strong>
                <small>{log.message} {log.ebayErrorCode ? `· ${log.ebayErrorCode}` : ''} {log.httpStatus ? `· HTTP ${log.httpStatus}` : ''}</small>
                <span className="ld-timeline__meta">
                  <Badge>lần thử {log.attempt}</Badge>
                  <small className="muted">{timeAgo(log.startedAt)}</small>
                </span>
              </li>
            ))}
          </ol>
        )}
      </Card>
    </Page>
  )
}

function ListingContentEditor({ row, canOperate }: { row: Listing; canOperate: boolean }) {
  const editable = canOperate && (row.status === 'Draft' || row.status === 'Failed')
  const toast = useToast()
  const queryClient = useQueryClient()
  const product = useQuery({ queryKey: ['products', row.productId], queryFn: () => apiFetch<Product>(`/api/products/${row.productId}`) })
  const [title, setTitle] = useState(row.title ?? '')
  const [description, setDescription] = useState(row.description ?? '')
  const [order, setOrder] = useState<string[] | null>(row.imageOrder?.length ? row.imageOrder : null)
  const [resetImages, setResetImages] = useState(false)
  const [proposal, setProposal] = useState<ListingVariantSuggestion | null>(null)
  const [seed, setSeed] = useState((row.variantSeed ?? 0) + 1)
  const [error, setError] = useState<string | null>(null)
  const images = [...(product.data?.images ?? [])].sort((a, b) => a.sortOrder - b.sortOrder)
  const selected = order === null ? images.map(image => image.id) : product.data ? order.filter(id => images.some(image => image.id === id)) : order
  const displayImages = [...images].sort((a, b) => {
    const aIndex = selected.indexOf(a.id), bIndex = selected.indexOf(b.id)
    return (aIndex < 0 ? images.length : aIndex) - (bIndex < 0 ? images.length : bIndex)
  })
  const suggest = useMutation({
    mutationFn: () => apiFetch<ListingVariantSuggestion>(`/api/listings/${row.id}/ai/variant`, { method: 'POST', body: JSON.stringify({ seed }) }),
    onSuccess: result => { setProposal(result); setSeed(value => value + 1); setError(null) },
    onError: reason => setError(reason instanceof Error ? reason.message : 'Chưa sinh được biến thể.'),
  })
  const save = useMutation({
    mutationFn: () => apiFetch<Listing>(`/api/listings/${row.id}/content`, { method: 'PUT', body: JSON.stringify({ title, description, imageOrder: order === null ? resetImages ? [] : null : selected }) }),
    onSuccess: async result => {
      queryClient.setQueryData(['listings', row.id], result)
      await queryClient.invalidateQueries({ queryKey: ['listings'] })
      toast.show('Đã lưu nội dung bản nháp.')
      setError(null)
    },
    onError: reason => setError(reason instanceof Error ? reason.message : 'Không thể lưu nội dung.'),
  })
  const pending = suggest.isPending || save.isPending
  const move = (id: string, index: number) => {
    const next = selected.filter(value => value !== id)
    next.splice(Math.max(0, index), 0, id)
    setOrder(next)
  }
  const diff = (value: string, original: string | null | undefined) => {
    const words = (text: string) => new Set(text.toLowerCase().match(/[\p{L}\p{N}]{2,}/gu) ?? [])
    const a = words(value), b = words(original ?? '')
    const union = new Set([...a, ...b]).size
    return union ? Math.round((100 - 100 * [...a].filter(word => b.has(word)).length / union) * 100) / 100 : 0
  }
  const titleDiff = title === (row.title ?? '') ? row.titleDiffPercent : title ? diff(title, product.data?.title ?? row.productTitle) : null
  const descriptionDiff = description === (row.description ?? '') ? row.descriptionDiffPercent : description ? diff(description, product.data?.description) : null
  const badge = (value: number | null | undefined) => value == null ? null : <Badge tone={value < 30 ? 'warning' : 'success'}>Khác {value}% so với bản gốc</Badge>
  return <Card flush>
    <CardHeader icon="store" iconTone="dark" title="Nội dung riêng cho cửa hàng này" description={row.storeName || undefined} />
    <CardSection>
      <div className="ld-content">
        <p className="muted">Lưu chỉ cập nhật bản nháp — đăng eBay vẫn do bạn bấm.</p>
        {!editable && row.status !== 'Draft' && row.status !== 'Failed' ? <Banner tone="info">Sửa nội dung sau khi đăng sẽ có ở đợt Revise</Banner> : null}
        {error ? <Banner tone="critical">{error}</Banner> : null}
        <label>Tiêu đề riêng <span className="muted">{title.length}/80</span>
          <input value={editable ? title : row.effectiveTitle ?? title} maxLength={80} disabled={!editable || pending} placeholder={row.effectiveTitle || row.productTitle || 'Chưa có tiêu đề'} onChange={event => setTitle(event.target.value)} />
        </label>
        {badge(titleDiff)}
        <label>Mô tả riêng
          <textarea rows={6} maxLength={50000} value={editable ? description : row.effectiveDescription ?? description} disabled={!editable || pending} placeholder={row.effectiveDescription || product.data?.description || 'Chưa có mô tả'} onChange={event => setDescription(event.target.value)} />
        </label>
        {badge(descriptionDiff)}
        <p className="muted">Để trống tiêu đề hoặc mô tả để dùng nội dung sản phẩm.</p>
        {product.isError ? <Button onClick={() => void product.refetch()}>Thử tải lại ảnh</Button> : null}
        <fieldset className="ld-images" disabled={!editable || pending || product.isLoading || product.isError}>
          <legend>Ảnh gửi lên eBay · {selected.length}/24</legend>
          {product.isLoading ? <p>Đang tải ảnh…</p> : product.isError ? <p>Không tải được ảnh.</p> : images.length === 0 ? <p>Chưa có ảnh sản phẩm.</p> : null}
          {displayImages.map(image => {
            const index = selected.indexOf(image.id)
            return <div className="ld-image-row" key={image.id}>
              <img src={image.url} alt={`Ảnh sản phẩm ${images.findIndex(item => item.id === image.id) + 1}`} />
              <label><input type="checkbox" checked={index >= 0} onChange={event => setOrder(event.target.checked ? [...selected, image.id] : selected.filter(id => id !== image.id))} />Gửi lên eBay</label>
              {index === 0 ? <Badge>Ảnh chính</Badge> : null}
              {editable ? <div className="ld-actions">
                <Button size="sm" disabled={index <= 0 || pending} aria-label={`Đưa ảnh ${index + 1} lên`} onClick={() => move(image.id, index - 1)}>▲</Button>
                <Button size="sm" disabled={index < 0 || index === selected.length - 1 || pending} aria-label={`Đưa ảnh ${index + 1} xuống`} onClick={() => move(image.id, index + 1)}>▼</Button>
                <Button size="sm" disabled={index <= 0 || pending} onClick={() => move(image.id, 0)}>Đặt làm ảnh chính</Button>
              </div> : null}
            </div>
          })}
        </fieldset>
        {editable && selected.length > 24 ? <Banner tone="warning">eBay nhận tối đa 24 ảnh. Bỏ chọn bớt ảnh trước khi lưu.</Banner> : null}
        {editable && order !== null && selected.length === 0 ? <Banner tone="warning">Chọn ít nhất một ảnh. Dùng lại nội dung sản phẩm sẽ khôi phục toàn bộ ảnh.</Banner> : null}
        {proposal ? <div className="ld-proposal">
          <h3>Đề xuất — chưa lưu</h3>
          <Badge>{proposal.source === 'heuristic' ? 'Heuristic' : 'AI'}</Badge>
          <strong>{proposal.title}</strong>{badge(proposal.titleDiffPercent)}
          <p className="ld-description">{proposal.description || 'Chưa có mô tả'}</p>{badge(proposal.descriptionDiffPercent)}
          {proposal.warnings.map((warning, index) => <Banner tone="warning" key={index}>{warning}</Banner>)}
          <div className="ld-actions"><Button disabled={!editable || pending} onClick={() => { setTitle(proposal.title); setDescription(proposal.description); setProposal(null) }}>Dùng bản này</Button><Button onClick={() => setProposal(null)}>Bỏ</Button></div>
        </div> : null}
        {editable ? <div className="ld-actions">
          <Button disabled={pending} onClick={() => suggest.mutate()}>{suggest.isPending ? 'Đang sinh biến thể…' : 'AI sinh biến thể'}</Button>
          <Button disabled={pending} onClick={() => { setTitle(''); setDescription(''); setOrder(null); setResetImages(true); setProposal(null) }}>Dùng lại nội dung sản phẩm</Button>
          <Button variant="primary" disabled={pending || (order !== null && (selected.length === 0 || product.isLoading || product.isError)) || selected.length > 24} onClick={() => save.mutate()}>{save.isPending ? 'Đang lưu…' : 'Lưu nội dung'}</Button>
        </div> : null}
      </div>
    </CardSection>
  </Card>
}
