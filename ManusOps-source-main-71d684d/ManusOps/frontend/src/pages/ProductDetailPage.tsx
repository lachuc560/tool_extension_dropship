import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { ItemSpecificsForm } from '../components/ItemSpecificsForm'
import { useToast } from '../components/Toast'
import { Icon } from '../components/Icon'
import { useAuth } from '../auth/AuthContext'
import { money } from '../lib/format'
import { VariantsMatrix } from '../components/VariantsMatrix'
import { POD_KINDS, channelQuery, podKindLabel, processingStatusLabel, useCatalog } from '../lib/catalog'
import { Badge, Banner, Button, Card, CardHeader, CardSection, EmptyState, ErrorBanner, LinkButton, Page, PageHeader, SkeletonRows, badgeToneFromLegacy } from '../ui'
import type { ListingTemplate, Product, ProductAspect, ProductTag, SourceProduct, User } from '../types'
import './ProductDetailPage.css'

/** Server trả chuỗi; giá trị lạ không được làm trắng cả trang. */
const enrichmentFallback = { label: 'Chưa rõ', tone: 'mute', helper: 'Không đọc được trạng thái xử lý của sản phẩm này.' }
const enrichmentMeta: Record<Product['enrichmentStatus'], { label: string; tone: string; helper: string }> = {
  Processing: { label: 'Đang xử lý', tone: 'info', helper: 'Cloudflare và AI đang xử lý nền. Bạn có thể rời trang và quay lại sau.' },
  NeedsAttention: { label: 'Cần xử lý lỗi', tone: 'err', helper: 'Một bước xử lý chưa thành công. Kiểm tra thông báo và thử lại.' },
  NeedsReview: { label: 'Cần duyệt AI', tone: 'warn', helper: 'Ảnh đã sẵn sàng. Hãy kiểm tra đề xuất AI trước khi tạo listing.' },
  ReadyToList: { label: 'Sẵn sàng đăng', tone: 'ok', helper: 'Ảnh và nội dung đã được duyệt. Có thể chọn shop để tạo listing nháp.' },
}

const imageProcessingLabels: Record<string, string> = {
  Pending: 'Chờ rehost',
  Failed: 'Lỗi rehost',
  Cloudflare: 'Cloudflare',
  AiMain: 'AI + Cloudflare',
  Original: 'Ảnh gốc',
}

function imageProcessingLabel(value?: string | null) {
  return imageProcessingLabels[value || 'Original'] ?? value ?? 'Ảnh gốc'
}

/** Giá trị form suy từ sản phẩm — dùng để hydrate và để biết còn thay đổi chưa lưu. */
function formSnapshot(item: Product) {
  return {
    title: item.title,
    sku: item.sku,
    description: item.description ?? '',
    costPrice: String(item.costPrice ?? 0),
    salePrice: String(item.salePrice),
    quantity: String(item.quantity),
    status: item.status,
    imageUrls: item.images.map((image) => image.url).join('\n'),
    aspects: item.aspects,
    categoryId: item.categoryId ?? '',
    marketplaceId: item.marketplaceId || 'EBAY_US',
    podKind: item.podKind && item.podKind !== 'None' ? item.podKind : 'TShirt2D',
    templateId: item.listingTemplateId ?? '',
    assigneeUserId: item.assigneeUserId ?? '',
    tags: item.tags ?? [],
  }
}

function plainTextPreview(value?: string | null) {
  if (!value) return ''
  return value
    .replace(/<br\s*\/?>/gi, '\n')
    .replace(/<\/p>/gi, '\n')
    .replace(/<[^>]+>/g, '')
    .replace(/&nbsp;/gi, ' ')
    .replace(/&amp;/gi, '&')
    .replace(/&lt;/gi, '<')
    .replace(/&gt;/gi, '>')
    .replace(/\n{3,}/g, '\n\n')
    .trim()
}

export function ProductDetailPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { channel, base, label } = useCatalog()
  const { id = '' } = useParams()
  const toast = useToast()
  const queryClient = useQueryClient()
  const product = useQuery({
    queryKey: ['products', id],
    queryFn: () => apiFetch<Product>(`/api/products/${id}`),
    enabled: Boolean(id),
  })
  const source = useQuery({
    queryKey: ['source-products', product.data?.sourceProductId],
    queryFn: () => apiFetch<SourceProduct>(`/api/source-products/${product.data?.sourceProductId}`),
    enabled: Boolean(product.data?.sourceProductId),
  })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const tagOptions = useQuery({ queryKey: ['product-tags', channel], queryFn: () => apiFetch<ProductTag[]>(`/api/products/tags${channelQuery(channel)}`) })
  // SystemAdmin không thuộc team nhưng Extension của họ tự gán họ làm người phụ trách; giữ họ trong danh sách để lưu không báo lỗi.
  const teamUsers = (users.data ?? []).filter((member) => member.isActive && (member.teamId === product.data?.teamId || (member.teamId === null && member.role === 'SystemAdmin')))
  const [assigneeUserId, setAssigneeUserId] = useState('')
  const [tags, setTags] = useState<string[]>([])
  const [tagInput, setTagInput] = useState('')
  const [tagError, setTagError] = useState('')
  function addTag() {
    const tag = tagInput.replace(/\s+/g, ' ').trim()
    if (!tag) return
    if (tag.length > 40 || (tags.length >= 20 && !tags.some((value) => value.toLowerCase() === tag.toLowerCase()))) {
      setTagError('Tối đa 20 tag, mỗi tag không quá 40 ký tự.')
      return
    }
    setTags((current) => current.some((value) => value.toLowerCase() === tag.toLowerCase()) ? current : [...current, tag])
    setTagInput('')
    setTagError('')
  }
  const [title, setTitle] = useState('')
  const [sku, setSku] = useState('')
  const [description, setDescription] = useState('')
  const [costPrice, setCostPrice] = useState('0')
  const [salePrice, setSalePrice] = useState('0')
  const [quantity, setQuantity] = useState('1')
  const [status, setStatus] = useState('Draft')
  const [imageUrls, setImageUrls] = useState('')
  const [aspects, setAspects] = useState<ProductAspect[]>([])
  const [aspectsValid, setAspectsValid] = useState(true)
  const [marketplaceId, setMarketplaceId] = useState('EBAY_US')
  const [aiDescription, setAiDescription] = useState('')
  const [aiWarnings, setAiWarnings] = useState<string[]>([])
  const [categoryId, setCategoryId] = useState('')
  const [aiTitle, setAiTitle] = useState('')
  const [podKind, setPodKind] = useState('TShirt2D')
  const [templateId, setTemplateId] = useState('')

  /* oxlint-disable react/set-state-in-effect -- API data hydrates this editable form */
  useEffect(() => {
    if (!product.data) return
    const snapshot = formSnapshot(product.data)
    setTitle(snapshot.title)
    setSku(snapshot.sku)
    setDescription(snapshot.description)
    setCostPrice(snapshot.costPrice)
    setSalePrice(snapshot.salePrice)
    setQuantity(snapshot.quantity)
    setStatus(snapshot.status)
    setImageUrls(snapshot.imageUrls)
    setAspects(snapshot.aspects)
    setCategoryId(snapshot.categoryId)
    setMarketplaceId(snapshot.marketplaceId)
    setPodKind(snapshot.podKind)
    setTemplateId(snapshot.templateId)
    setAssigneeUserId(snapshot.assigneeUserId)
    setTags(snapshot.tags)
    setTagInput('')
    setTagError('')
  }, [product.data])
  /* oxlint-enable react/set-state-in-effect */

  const saved = product.data ? formSnapshot(product.data) : null
  const dirty = Boolean(saved) && (
    title !== saved!.title || sku !== saved!.sku || description !== saved!.description || costPrice !== saved!.costPrice
    || salePrice !== saved!.salePrice || quantity !== saved!.quantity || status !== saved!.status || imageUrls !== saved!.imageUrls
    || assigneeUserId !== saved!.assigneeUserId || JSON.stringify(tags) !== JSON.stringify(saved!.tags)
    || JSON.stringify(aspects) !== JSON.stringify(saved!.aspects) || categoryId !== saved!.categoryId || marketplaceId !== saved!.marketplaceId
    || (channel === 'Pod' && (podKind !== saved!.podKind || templateId !== saved!.templateId))
  )

  const save = useMutation({
    mutationFn: () => apiFetch<Product>(`/api/products/${id}`, {
      method: 'PUT',
      body: JSON.stringify({
        title,
        sku,
        // Null giữ phân công cũ, cho phép sửa nội dung ngay cả khi người được giao đã bị khóa.
        assigneeUserId: assigneeUserId !== saved?.assigneeUserId ? assigneeUserId || null : null,
        tags,
        description,
        costPrice: Number(costPrice),
        salePrice: Number(salePrice),
        currency: product.data?.currency ?? 'USD',
        quantity: Number(quantity),
        status,
        categoryId,
        marketplaceId,
        channel,
        podKind: channel === 'Pod' ? podKind : 'None',
        listingTemplateId: channel === 'Pod' && templateId ? templateId : null,
        imageUrls: imageUrls.split('\n').map((line) => line.trim()).filter(Boolean),
        aspects: aspects.filter((row) => row.name.trim() && row.value.trim()).map((row, sortOrder) => ({
          name: row.name.trim(), value: row.value.trim(), source: row.source ?? 'user', sortOrder,
        })),
      }),
    }),
    onSuccess: async () => {
      toast.show('Đã lưu sản phẩm.')
      await Promise.all([queryClient.invalidateQueries({ queryKey: ['products'] }), queryClient.invalidateQueries({ queryKey: ['product-tags'] })])
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không lưu được sản phẩm.', 'error'),
  })

  const suggestDescription = useMutation({
    mutationFn: () => apiFetch<{ description: string; warnings: string[]; label: string }>(`/api/products/${id}/ai/description`, { method: 'POST' }),
    onSuccess: (result) => {
      setAiDescription(result.description)
      setAiWarnings(result.warnings ?? [])
      toast.show(result.label)
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'AI không thể đề xuất mô tả.', 'error'),
  })

  const templates = useQuery({
    queryKey: ['listing-templates', channel, podKind],
    queryFn: () => apiFetch<ListingTemplate[]>(`/api/listing-templates${channelQuery(channel, `podKind=${encodeURIComponent(podKind)}`)}`),
    enabled: channel === 'Pod',
  })

  const suggestSeo = useMutation({
    mutationFn: () => apiFetch<{ title: string; description: string; warnings: string[]; label: string }>(`/api/products/${id}/ai/seo`, { method: 'POST' }),
    onSuccess: (result) => {
      setAiTitle(result.title)
      setAiDescription(result.description)
      setAiWarnings(result.warnings ?? [])
      toast.show(result.label)
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'AI không thể đề xuất nội dung SEO.', 'error'),
  })

  const applyTemplate = useMutation({
    mutationFn: () => apiFetch<Product>(`/api/products/${id}/apply-template`, {
      method: 'POST',
      body: JSON.stringify({ templateId }),
    }),
    onSuccess: async (result) => {
      toast.show('Đã áp dụng template. Sản phẩm chưa được đăng lên eBay.')
      setTitle(result.title)
      setDescription(result.description ?? '')
      setAspects(result.aspects)
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể áp dụng template.', 'error'),
  })

  const processImages = useMutation({
    mutationFn: () => apiFetch<{ usedAiForMain: boolean; processedCount: number; failedCount?: number; warnings: string[]; product: Product }>(
      `/api/products/${id}/process-images`,
      { method: 'POST' },
    ),
    onSuccess: async (result) => {
      const extra = result.warnings?.length ? ` Cảnh báo: ${result.warnings[0]}` : ''
      const failed = result.failedCount ?? 0
      toast.show(
        `Đã xử lý ${result.processedCount} ảnh${failed > 0 ? `, ${failed} ảnh lỗi chưa rehost` : ''}.${result.usedAiForMain ? ' Ảnh chính đã được AI hỗ trợ.' : ''}${extra}`,
        failed > 0 ? 'error' : undefined,
      )
      setImageUrls(result.product.images.map((image) => image.url).join('\n'))
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể xử lý ảnh.', 'error'),
  })

  const applyAutomaticAi = useMutation({
    mutationFn: () => apiFetch<Product>(`/api/products/${id}/ai/apply`, { method: 'POST' }),
    onSuccess: async (result) => {
      setTitle(result.title)
      setDescription(result.description ?? '')
      setAspects(result.aspects)
      toast.show('Đã áp dụng đề xuất AI. Sản phẩm sẵn sàng để chọn shop.')
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không áp dụng được đề xuất AI.', 'error'),
  })

  const retryEnrichment = useMutation({
    mutationFn: () => apiFetch<{ productId: string; status: string }>(`/api/products/${id}/enrichment/retry`, { method: 'POST' }),
    onSuccess: async () => {
      toast.show('Đã đưa sản phẩm vào hàng đợi xử lý lại.')
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thử lại được.', 'error'),
  })

  if (product.isLoading) return <Page><Card><SkeletonRows rows={8} label="Đang tải sản phẩm…" /></Card></Page>
  if (product.isError) return <Page><ErrorBanner message="Không tải được sản phẩm." onRetry={() => void product.refetch()} /></Page>
  if (!product.data) return <Page><EmptyState icon="product" title="Không tìm thấy sản phẩm" description="Sản phẩm có thể đã bị xóa hoặc đường dẫn không đúng." /></Page>
  const enrichmentInfo = enrichmentMeta[product.data.enrichmentStatus] ?? enrichmentFallback

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label: `Kho ${label}`, to: `${base}/products` }, { label: sku || '…' }]}
        title={`${canOperate ? 'Chỉnh sửa' : 'Xem'} sản phẩm ${label}`}
        subtitle={`SKU ${sku || '…'} · snapshot gốc luôn được giữ để đối chiếu`}
        secondaryActions={product.data.sourceProductId ? <LinkButton to={`${base}/source-products/${product.data.sourceProductId}`}>Xem snapshot gốc</LinkButton> : null}
      />
      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem thông tin sản phẩm.</Banner> : null}

      {product.data.sourceProductId ? (
        <Card>
          <CardHeader
            icon="sparkles" iconTone="sage" title="Duyệt AI"
            description={enrichmentInfo.helper}
            actions={<Badge tone={badgeToneFromLegacy(enrichmentInfo.tone)}>{enrichmentInfo.label}</Badge>}
          />
          <div className="pd-steps">
            <div className="pd-step is-done"><span>1</span><strong>Đã lưu snapshot</strong><small>{source.data?.source ?? 'Nguồn crawl'} · kho dùng chung</small></div>
            <div className={`pd-step ${product.data.imageProcessingStatus === 'Ready' ? 'is-done' : product.data.imageProcessingStatus === 'Failed' ? 'is-failed' : 'is-active'}`}><span>2</span><strong>Ảnh Cloudflare</strong><small>{processingStatusLabel(product.data.imageProcessingStatus)}</small></div>
            <div className={`pd-step ${product.data.aiProcessingStatus === 'Ready' ? 'is-done' : product.data.aiProcessingStatus === 'Failed' ? 'is-failed' : 'is-active'}`}><span>3</span><strong>Nội dung AI</strong><small>{processingStatusLabel(product.data.aiProcessingStatus)}</small></div>
          </div>
          {product.data.imageProcessingError || product.data.aiProcessingError ? (
            <ErrorBanner title="Xử lý nền gặp lỗi" message={product.data.imageProcessingError || product.data.aiProcessingError || undefined} />
          ) : null}
          {product.data.enrichmentStatus === 'NeedsAttention' && canOperate ? (
            <Button disabled={retryEnrichment.isPending} onClick={() => retryEnrichment.mutate()}>{retryEnrichment.isPending ? 'Đang đưa vào hàng đợi…' : 'Thử xử lý lại'}</Button>
          ) : null}
          {product.data.enrichmentStatus === 'NeedsReview' ? (
            <div className="pd-ai-review">
              <div className="pd-ai-review-grid">
                <article><span>Bản gốc</span><strong>{source.data?.title ?? product.data.title}</strong><p>{source.data?.description || 'Nguồn không có mô tả.'}</p></article>
                <article className="is-suggested"><span>Đề xuất AI · chưa lưu</span><strong>{product.data.aiSuggestedTitle || product.data.title}</strong><p>{plainTextPreview(product.data.aiSuggestedDescription) || 'AI không thay đổi mô tả.'}</p></article>
              </div>
              {Object.keys(product.data.aiSuggestedAspects ?? {}).length > 0 ? (
                <div className="pd-ai-aspect-preview"><span>Item specifics AI đề xuất</span>{Object.entries(product.data.aiSuggestedAspects).map(([name, value]) => <b key={name}>{name}: <em>{value}</em></b>)}</div>
              ) : null}
              {product.data.aiWarnings?.length ? <Banner tone="warning">{product.data.aiWarnings.join(' ')}</Banner> : null}
              {canOperate ? (
                <div className="pd-inline-action">
                  <Button variant="primary" disabled={applyAutomaticAi.isPending} onClick={() => applyAutomaticAi.mutate()}>{applyAutomaticAi.isPending ? 'Đang áp dụng…' : 'Duyệt & áp dụng đề xuất AI'}</Button>
                  <span className="cell-sub">Bạn vẫn có thể chỉnh sửa lại sau khi áp dụng.</span>
                </div>
              ) : null}
            </div>
          ) : null}
        </Card>
      ) : null}

      <form id="product-form" className="pd-form" onSubmit={(event: FormEvent) => { event.preventDefault(); if (canOperate && aspectsValid && !tagInput.trim()) save.mutate() }}>
        <div className="pd-fieldset">
          <div className="pd-main">
          <Card className="pd-block">
            <fieldset className="pd-fieldset-section" disabled={!canOperate}>
            <CardHeader icon="note" iconTone="dark" title="Nội dung bán" description="Tiêu đề, giá, mô tả" actions={aiTitle || aiDescription ? <Badge tone="warning">Đề xuất AI chưa lưu</Badge> : null} />
            <CardSection className="pd-block-body">
              <div className="form-grid">
                <label>Tiêu đề<input value={title} onChange={(event) => setTitle(event.target.value)} maxLength={80} /></label>
                <label>SKU<input value={sku} onChange={(event) => setSku(event.target.value)} /></label>
                {canViewFinance ? <label>Giá vốn<input type="number" step="0.01" value={costPrice} onChange={(event) => setCostPrice(event.target.value)} /></label> : null}
                {canViewFinance ? <label>Giá bán<input type="number" step="0.01" value={salePrice} onChange={(event) => setSalePrice(event.target.value)} /></label> : null}
                <label>Số lượng<input type="number" value={quantity} onChange={(event) => setQuantity(event.target.value)} /></label>
                <label>Trạng thái
                  <AppSelect value={status} onChange={(event) => setStatus(event.target.value)}>
                    <option value="Draft">Nháp</option>
                    <option value="Ready">Sẵn sàng</option>
                    <option value="Archived">Đã lưu trữ</option>
                  </AppSelect>
                </label>
                {channel === 'Pod' ? (
                  <label>Loại POD
                    <AppSelect value={podKind} onChange={(event) => setPodKind(event.target.value)}>
                      {POD_KINDS.map((kind) => <option key={kind.id} value={kind.id}>{kind.label}</option>)}
                    </AppSelect>
                  </label>
                ) : null}
              </div>
              <label>Mô tả<textarea value={description} onChange={(event) => setDescription(event.target.value)} rows={6} /></label>
              {channel === 'Dropship' ? (
                <div className="pd-inline-action">
                  <Button variant="secondary" disabled={suggestSeo.isPending} onClick={() => suggestSeo.mutate()} icon="sparkles">
                    {suggestSeo.isPending ? 'AI đang viết…' : 'AI đề xuất tiêu đề & mô tả'}
                  </Button>
                  <Button variant="secondary" disabled={suggestDescription.isPending} onClick={() => suggestDescription.mutate()}>
                    {suggestDescription.isPending ? 'AI đang viết…' : 'AI đề xuất mô tả'}
                  </Button>
                  <span className="cell-sub">AI chỉ đề xuất; nội dung vào biểu mẫu khi bạn bấm áp dụng và chỉ lưu khi bấm Lưu thay đổi.</span>
                </div>
              ) : (
                <div className="form-grid">
                  <label>Template listing
                    <AppSelect value={templateId} onChange={(event) => setTemplateId(event.target.value)}>
                      <option value="">Chọn template {podKindLabel(podKind)}</option>
                      {templates.data?.map((template) => <option key={template.id} value={template.id}>{template.name}</option>)}
                    </AppSelect>
                  </label>
                  <Button variant="secondary" disabled={!templateId || applyTemplate.isPending} onClick={() => applyTemplate.mutate()}>
                    {applyTemplate.isPending ? 'Đang áp dụng…' : 'Áp dụng template vào sản phẩm'}
                  </Button>
                </div>
              )}
              {aiTitle || aiDescription ? (
                <Banner title="Đề xuất AI · chưa lưu">
                  {aiTitle ? <label>Tiêu đề SEO<input value={aiTitle} onChange={(event) => setAiTitle(event.target.value)} maxLength={80} /></label> : null}
                  {aiDescription ? <textarea value={aiDescription} onChange={(event) => setAiDescription(event.target.value)} rows={5} /> : null}
                  <Button variant="secondary" onClick={() => {
                    if (aiTitle) setTitle(aiTitle)
                    if (aiDescription) setDescription(aiDescription)
                  }}>Áp dụng vào biểu mẫu</Button>
                </Banner>
              ) : null}
            </CardSection>
            </fieldset>
          </Card>

          <Card className="pd-block">
            <CardHeader icon="listing" iconTone="green" title="Item specifics theo danh mục eBay" description="Điền thuộc tính từ danh mục, kiểm tra đề xuất rồi lưu." />
            <CardSection className="pd-block-body">
              <ItemSpecificsForm productId={id} title={title} categoryId={categoryId} marketplaceId={marketplaceId}
                aspects={aspects} canOperate={canOperate} onAspectsChange={setAspects} onCategoryChange={setCategoryId} onValidityChange={setAspectsValid} />
            </CardSection>
          </Card>
          </div>
          <div className="pd-rail">
          <Card className="pd-block">
            <fieldset className="pd-fieldset-section" disabled={!canOperate}>
            <CardHeader icon="product" iconTone="sage" title="Ảnh sản phẩm" description="Ảnh Cloudflare" actions={<span className="cell-sub">{product.data?.images.length ?? 0} ảnh</span>} />
            <CardSection className="pd-block-body">
              {product.data && product.data.images.length > 0 ? (
                <div className="image-strip">
                  {product.data.images.map((image) => (
                    <figure key={image.id}>
                      <img src={image.url} alt="" />
                      <figcaption>{image.sortOrder === 0 ? 'Ảnh chính' : `Ảnh ${image.sortOrder + 1}`} · {imageProcessingLabel(image.processing)}</figcaption>
                    </figure>
                  ))}
                </div>
              ) : <EmptyState compact icon="product" title="Chưa có ảnh" description="Dán URL ở trên hoặc chạy xử lý ảnh sau khi lưu." />}
              <label>Ảnh (mỗi dòng một URL)<textarea value={imageUrls} onChange={(event) => setImageUrls(event.target.value)} rows={4} /></label>
              <p className="cell-sub">Ảnh chính: AI hỗ trợ làm sạch nền/watermark khi chạy thủ công. Ảnh từ Extension được chuyển lên Cloudflare và giữ URL gốc để đối chiếu.</p>
              {aiWarnings.length > 0 ? <Banner tone="warning">{aiWarnings.join(' ')}</Banner> : null}
            </CardSection>
            </fieldset>
          </Card>
          <Card flush className="pd-rail-summary">
            <CardHeader icon="activity" iconTone="green" title="Tóm tắt sản phẩm" />
            <CardSection>
              {canViewFinance ? <div className="pd-rail-price"><span>Giá bán</span><strong>{money(product.data.salePrice, product.data.currency)}</strong></div> : null}
              <div className="pd-rail-status"><span>Trạng thái xử lý</span><Badge tone={badgeToneFromLegacy(enrichmentInfo.tone)}>{enrichmentInfo.label}</Badge></div>
              {canOperate && product.data.canCreateListing
                ? <LinkButton to={`${base}/listings?productId=${encodeURIComponent(id)}`} variant="dark" fullWidth>Chọn cửa hàng & tạo listing nháp</LinkButton>
                : canOperate ? <Badge tone="warning" title="Hoàn tất xử lý ảnh và duyệt đề xuất AI trước khi chọn cửa hàng">Chưa sẵn sàng chọn cửa hàng</Badge> : null}
            </CardSection>
          </Card>
          <Card className="pd-classification">
            <fieldset className="pd-fieldset-section" disabled={!canOperate}>
            <CardHeader icon="users" iconTone="dark" title="Phân loại" description="Người phụ trách và tag nội bộ" />
            <CardSection className="pd-block-body">
              <label>Người phụ trách
                <AppSelect aria-label="Người phụ trách sản phẩm" value={assigneeUserId} disabled={!canOperate || users.isLoading || users.isError} onChange={(event) => setAssigneeUserId(event.target.value)}>
                  <option value="" disabled={Boolean(product.data?.assigneeUserId)}>Chưa giao</option>
                  {assigneeUserId && !teamUsers.some((member) => member.id === assigneeUserId) ? <option value={assigneeUserId} disabled>{product.data?.assigneeName ?? 'Người phụ trách hiện tại'} (không còn khả dụng)</option> : null}
                  {teamUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
                </AppSelect>
              </label>
              <p className="cell-sub">Đổi người tại đây và lưu chung với sản phẩm. Để bỏ giao người, dùng Giao người → Chưa giao ở kho.</p>
              <div className="pd-tags" aria-label="Tag sản phẩm">{tags.length ? tags.map((tag) => <Button key={tag} size="sm" disabled={!canOperate} aria-label={`Gỡ tag ${tag}`} onClick={() => setTags((current) => current.filter((value) => value !== tag))}>{tag} ×</Button>) : <span className="cell-sub">Chưa có tag</span>}</div>
              <label>Thêm tag<input aria-label="Thêm tag" value={tagInput} list="product-tag-suggestions" placeholder="Nhập tag rồi Enter" onChange={(event) => setTagInput(event.target.value)} onKeyDown={(event) => { if (event.key === 'Enter' && !event.nativeEvent.isComposing) { event.preventDefault(); addTag() } }} /></label>
              <datalist id="product-tag-suggestions">{tagOptions.data?.map((item) => <option key={item.tag} value={item.tag} />)}</datalist>
              <Button size="sm" onClick={addTag}>Thêm tag</Button>
              <p className="cell-sub">{tags.length}/20 tag · Tối đa 40 ký tự mỗi tag. Thay đổi chỉ lưu khi bấm Lưu thay đổi.</p>
              {tagError ? <span role="alert">{tagError}</span> : null}
              {users.isError || tagOptions.isError ? <ErrorBanner message="Không tải được gợi ý phân loại." onRetry={() => { void users.refetch(); void tagOptions.refetch() }} /> : null}
            </CardSection>
            </fieldset>
          </Card>
          </div>
        </div>
      </form>
      {product.data && canOperate && canViewFinance ? <VariantsMatrix productId={id} skuPrefix={product.data.sku} /> : null}
      {/* Thanh hành động đặt cuối .page (ngoài form, nối bằng form="product-form") để dính đáy ngay từ đầu trang. */}
      {canOperate ? (
        <div className="pd-save-bar" role="region" aria-label="Hành động với sản phẩm">
          <span className={`pd-save-status${dirty ? ' is-dirty' : ''}`} role="status">
            {dirty ? <><Icon name="alert" size={14} /> Có thay đổi chưa lưu</> : <><Icon name="check" size={14} /> Đã lưu · không có thay đổi</>}
          </span>
          <Button variant="secondary" disabled={processImages.isPending} onClick={() => processImages.mutate()}>
            {processImages.isPending ? 'Đang xử lý ảnh…' : 'Xử lý ảnh bằng AI + Cloudflare'}
          </Button>
          <Button type="submit" form="product-form" variant="primary" disabled={save.isPending || !dirty || !aspectsValid || Boolean(tagInput.trim())}>{save.isPending ? 'Đang lưu…' : 'Lưu thay đổi'}</Button>
        </div>
      ) : null}
    </Page>
  )
}
