import { useEffect, useMemo, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { BulkJobProgress } from '../components/BulkJobProgress'
import { BulkPushPanel } from '../components/BulkPushPanel'
import { RowMenu } from '../components/RowMenu'
import { SourceIdentity } from '../components/SourceIdentity'
import { useAuth } from '../auth/AuthContext'
import { money, timeAgo } from '../lib/format'
import { useParamListState, useParamSearch, useParamState } from '../lib/useListParams'
import { POD_KINDS, PRODUCT_STATUSES, channelQuery, podKindLabel, processingStatusLabel, productStatusLabel, useCatalog } from '../lib/catalog'
import { filterProducts, productSourceOptions } from '../features/products/productFilters'
import {
  Badge, Banner, BulkBar, Button, Card, CardHeader, CardSection, DataTable, EmptyState, ErrorBanner, Filters, FilterChip,
  KpiStrip, LinkButton, Money, Page, PageHeader, SkeletonRows, Tabs, badgeToneFromLegacy, type TabItem, type TableColumn,
} from '../ui'
import type { BulkJob, BulkJobQueued, PagedResult, BulkResult, EbayAccount, ListingTemplate, Product, ProductTag, User } from '../types'
import './ProductsPage.css'

type BulkMode = '' | 'price' | 'text' | 'template' | 'push' | 'assign' | 'tags' | 'suggest-category' | 'map-aspects' | 'reprocess'

const EMPTY_PRODUCTS: Product[] = []

/** Server trả chuỗi; giá trị lạ (thêm trạng thái mới, dữ liệu cũ) không được làm trắng cả trang. */
const enrichmentFallback = { label: 'Chưa rõ', tone: 'mute' }
const enrichmentMeta: Record<Product['enrichmentStatus'], { label: string; tone: string }> = {
  Processing: { label: 'Đang xử lý', tone: 'info' },
  NeedsAttention: { label: 'Cần xử lý lỗi', tone: 'err' },
  NeedsReview: { label: 'Cần duyệt AI', tone: 'warn' },
  ReadyToList: { label: 'Sẵn sàng đăng', tone: 'ok' },
}

// URL có thể chứa số lẻ, Infinity hoặc giá trị vượt kiểu int của API.
function pagingInteger(raw: string, fallback: number, min: number, max: number) {
  const value = raw.trim() ? Number(raw) : fallback
  return Number.isFinite(value) ? Math.min(max, Math.max(min, Math.trunc(value))) : fallback
}

function sourceDomain(url?: string | null): string | null {
  if (!url) return null
  try {
    return new URL(url).hostname.replace(/^www\./i, '')
  } catch {
    return null
  }
}

export function ProductsPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { channel, base, label } = useCatalog()
  const toast = useToast()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  // Bộ lọc phản ánh vào URL (replace) để Back/Forward khôi phục; tên state giữ nguyên.
  const [pageParam, setPageParam] = useParamState('page', '1')
  const [sizeParam] = useParamState('pageSize', '50')
  const [sort] = useParamState('sort', 'updatedAt')
  const [direction] = useParamState('dir', 'desc')
  const page = pagingInteger(pageParam, 1, 1, 2147483647)
  const pageSize = pagingInteger(sizeParam, 50, 10, 200)
  const dir = direction === 'asc' ? 'asc' : 'desc'
  const [search, setSearch] = useParamSearch('q')
  const [status, setStatus] = useParamState('status')
  const [enrichment, setEnrichment] = useParamState('enrichment')
  const [podKinds, setPodKinds] = useParamListState('podKinds')
  const [sources, setSources] = useParamListState('sources')
  const [params, setParams] = useSearchParams()
  // Tag có thể chứa dấu phẩy nên dùng query lặp thay vì nối bằng dấu phẩy.
  const tags = params.getAll('tag')
  function setTags(next: string[]) {
    setParams((previous) => {
      const updated = new URLSearchParams(previous)
      updated.delete('tag')
      next.forEach((tag) => updated.append('tag', tag))
      return updated
    }, { replace: true })
  }
  const [assignee, setAssignee] = useParamState('assignee')
  const [bulkAssignee, setBulkAssignee] = useState('')
  const [bulkTags, setBulkTags] = useState<string[]>([])
  const [tagInput, setTagInput] = useState('')
  const [tagError, setTagError] = useState('')
  const [classificationResult, setClassificationResult] = useState<BulkResult | null>(null)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [bulkMode, setBulkMode] = useState<BulkMode>('')
  const filterScope = JSON.stringify([channel, status, tags, assignee, search, podKinds, enrichment, sources])
  const previousFilters = useRef(filterScope)
  useEffect(() => {
    if (previousFilters.current !== filterScope) {
      previousFilters.current = filterScope
      setPageParam('1')
    }
  }, [filterScope, setPageParam])
  const scope = JSON.stringify([filterScope, page, pageSize, sort, dir])
  const [selectionScope, setSelectionScope] = useState(scope)
  if (selectionScope !== scope) {
    // Đổi bộ lọc không được để thao tác bulk ghi vào các dòng đã bị ẩn.
    setSelectionScope(scope)
    setSelected(new Set())
    setBulkMode('')
    setClassificationResult(null)
  }
  const [priceMode, setPriceMode] = useState('Percent')
  const [priceValue, setPriceValue] = useState('10')
  const [findText, setFindText] = useState('')
  const [replaceText, setReplaceText] = useState('')
  const [textTarget, setTextTarget] = useState('Title')
  const [textPreview, setTextPreview] = useState<BulkResult | null>(null)
  const [templateId, setTemplateId] = useState('')
  const [activeJobId, setActiveJobId] = useState<string | null>(null)
  const [reprocessTarget, setReprocessTarget] = useState('both')
  const [forceReprocess, setForceReprocess] = useState(false)
  const recentJobs = useQuery({ queryKey: ['product-bulk-recent'], queryFn: () => apiFetch<BulkJob[]>('/api/products/bulk/jobs?limit=5') })
  const syncFromStudio = useMutation({
    mutationFn: () => apiFetch<{ synced: number; created: number; updated: number; skipped: number }>('/api/csv-studio/sync-dropship', { method: 'POST' }),
    onSuccess: async (result) => {
      toast.show(
        result.synced === 0
          ? 'Chưa có sản phẩm nào trong Tool lấy dữ liệu để đồng bộ.'
          : `Đã đồng bộ ${result.synced} sản phẩm (${result.created} mới, ${result.updated} cập nhật).`,
      )
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['products'] }),
        queryClient.invalidateQueries({ queryKey: ['product-tags'] }),
        queryClient.invalidateQueries({ queryKey: ['source-products'] }),
      ])
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể đồng bộ từ Tool lấy dữ liệu.', 'error'),
  })
  const queueBulk = useMutation({
    mutationFn: () => apiFetch<BulkJobQueued>(`/api/products/bulk/${bulkMode}`, {
      method: 'POST', body: JSON.stringify({ productIds: [...selected],
        ...(bulkMode === 'suggest-category' ? { marketplaceId: 'EBAY_US' } : {}),
        ...(bulkMode === 'reprocess' ? { target: reprocessTarget, force: forceReprocess } : {}),
      }),
    }),
    onSuccess: result => {
      setActiveJobId(result.jobId)
      setBulkMode('')
      setSelected(new Set())
      void queryClient.invalidateQueries({ queryKey: ['product-bulk-recent'] })
    },
    onError: error => toast.show(error instanceof Error ? error.message : 'Không thể tạo đợt xử lý.', 'error'),
  })

  const products = useQuery({
    queryKey: ['products', channel, status, tags, assignee, search, page, pageSize, sort, dir],
    queryFn: () => {
      const query = new URLSearchParams({ channel, page: String(page), pageSize: String(pageSize), sort, dir })
      if (status) query.set('status', status)
      if (search.trim()) query.set('search', search.trim())
      if (assignee) query.set('assignee', assignee)
      tags.forEach((tag) => query.append('tag', tag))
      return apiFetch<PagedResult<Product>>(`/api/products?${query}`)
    },
  })
  const tagOptions = useQuery({ queryKey: ['product-tags', channel], queryFn: () => apiFetch<ProductTag[]>(`/api/products/tags${channelQuery(channel)}`) })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const teamUsers = (users.data ?? []).filter((member) => member.isActive && (user?.role === 'SystemAdmin' || member.teamId === user?.teamId))
  const stores = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const templates = useQuery({
    queryKey: ['listing-templates', channel],
    queryFn: () => apiFetch<ListingTemplate[]>(`/api/listing-templates${channelQuery(channel)}`),
    enabled: channel === 'Pod',
  })

  const rows = products.data?.items ?? EMPTY_PRODUCTS
  const sourceOptions = useMemo(() => productSourceOptions(rows), [rows])
  const filtered = useMemo(() => filterProducts(rows, { search: '', podKinds, enrichment, sources }), [rows, podKinds, enrichment, sources])
  const ready = rows.filter((product) => product.canCreateListing).length
  const processing = rows.filter((product) => product.enrichmentStatus === 'Processing').length
  const review = rows.filter((product) => product.enrichmentStatus === 'NeedsReview').length
  const failed = rows.filter((product) => product.enrichmentStatus === 'NeedsAttention').length
  const ids = [...selected]
  const pushIds = ids.filter((id) => rows.find((product) => product.id === id)?.canCreateListing)
  const templateNameById = useMemo(() => new Map((templates.data ?? []).map((template) => [template.id, template.name])), [templates.data])

  const tabItems: TabItem[] = [
    { id: '', label: 'Tất cả', count: rows.length },
    ...PRODUCT_STATUSES.map((option) => ({ id: option, label: productStatusLabel(option), count: rows.filter((product) => product.status === option).length })),
  ]

  // Bảng gọn vừa 1440px không cuộn ngang: gộp trạng thái & xử lý, mỗi thông tin hiện một lần, giá tiền rõ.
  const allChecked = filtered.length > 0 && filtered.every((product) => selected.has(product.id))
  const columns: TableColumn<Product>[] = [
    ...(canOperate ? [{ key: 'check', width: 36, header: <input type="checkbox" className="row-check" checked={allChecked} onChange={toggleAll} aria-label="Chọn tất cả" /> }] : []),
    { key: 'title', label: 'Sản phẩm', sort: (product) => product.title },
    { key: 'source', label: 'Nguồn', width: 132 },
    { key: 'assignee', label: 'Phụ trách', width: 124 },
    { key: 'tags', label: 'Tag', width: 128 },
    ...(channel === 'Pod' ? [
      { key: 'podKind', label: 'Loại POD' },
      { key: 'template', label: 'Mẫu listing' },
    ] : []),
    ...(canViewFinance ? [{ key: 'salePrice', label: 'Giá bán', align: 'right' as const, width: 126, sort: (product: Product) => product.salePrice }] : []),
    { key: 'qty', label: 'SL', align: 'right' as const, width: 52 },
    { key: 'status', label: 'Trạng thái', width: 152, sort: (product) => productStatusLabel(product.status) },
    { key: 'menu', label: '', width: 44, sticky: 'right' as const },
  ]

  function renderProductRow(product: Product) {
    const detail = `${base}/products/${product.id}`
    const domain = sourceDomain(product.sourceUrl)
    const isArchived = product.status === 'Archived'
    const enrich = enrichmentMeta[product.enrichmentStatus] ?? enrichmentFallback
    const hasProcessIssue = product.imageProcessingStatus === 'Failed' || product.aiProcessingStatus === 'Failed'
    const statusSub = hasProcessIssue
      ? `Ảnh ${processingStatusLabel(product.imageProcessingStatus)} · AI ${processingStatusLabel(product.aiProcessingStatus)}`
      : `${productStatusLabel(product.status)} · ${timeAgo(product.updatedAt)}`
    return (
      <tr key={product.id} className={selected.has(product.id) ? 'is-selected' : ''}>
        {canOperate ? <td><input type="checkbox" className="row-check" checked={selected.has(product.id)} onChange={() => toggle(product.id)} aria-label={`Chọn ${product.sku}`} /></td> : null}
        <td>
          <div className="prod-title">
            <Link to={detail} className="prod-thumb-link">
              {product.images[0]
                ? <img src={product.images[0].url} alt="" loading="lazy" referrerPolicy="no-referrer" />
                : <span className="prod-thumb" />}
            </Link>
            <div className="prod-title__copy">
              <strong className="prod-title__name"><Link to={detail} title={product.title}>{product.title}</Link></strong>
              <span className="cell-sub prod-title__meta">
                <span>{product.sku}</span>
                {product.images.length > 0 ? <span>· {product.images.length} ảnh</span> : null}
                {product.categoryId ? <span className="prod-cat-chip" title="Mã danh mục eBay">#{product.categoryId}</span> : null}
              </span>
            </div>
          </div>
        </td>
        <td>
          {product.source ? (
            product.source === 'Website' && domain && product.sourceUrl ? (
              <a className="prod-source-link" href={product.sourceUrl} target="_blank" rel="noreferrer" title={product.sourceUrl}>
                <span className="source-mark prod-source-dot" aria-hidden="true" />
                <span>{domain}</span>
              </a>
            ) : (
              <div className="prod-source-cell">
                <SourceIdentity source={product.source} />
                {product.sourceUrl ? <a className="cell-sub source-link" href={product.sourceUrl} target="_blank" rel="noreferrer">{domain ?? 'Mở nguồn'}</a> : null}
              </div>
            )
          ) : <Badge>Thủ công</Badge>}
        </td>
        <td>
          {product.assigneeName ? (
            <span className="product-assignee" title={product.assigneeName}>
              <span className="product-assignee__avatar" aria-hidden="true">{product.assigneeName.trim().split(/\s+/).slice(-2).map((part) => part[0]).join('').toUpperCase()}</span>
              <span className="product-assignee__name">{product.assigneeName}</span>
            </span>
          ) : <span className="dot-empty">—</span>}
          {(product.importers?.filter(person => person.userId !== product.assigneeUserId).length ?? 0) > 0
            ? <span className="cell-sub">+{product.importers!.filter(person => person.userId !== product.assigneeUserId).length} cùng crawl</span>
            : null}
        </td>
        <td>
          {product.tags?.length ? (
            <span className="product-tags">
              {product.tags.slice(0, 3).map((tag) => <Badge key={tag}>{tag}</Badge>)}
              {product.tags.length > 3 ? <Badge title={product.tags.slice(3).join(', ')}>+{product.tags.length - 3}</Badge> : null}
            </span>
          ) : <span className="dot-empty">—</span>}
        </td>
        {channel === 'Pod' ? <td>{product.podKind && product.podKind !== 'None' ? podKindLabel(product.podKind) : <span className="dot-empty">·</span>}</td> : null}
        {channel === 'Pod' ? <td>{templateNameById.get(product.listingTemplateId ?? '') ?? <span className="dot-empty">·</span>}</td> : null}
        {canViewFinance ? (
          <td className="align-r">
            <Money
              className="prod-price"
              amount={product.salePrice}
              tone="default"
              sub={product.costPrice != null ? <>Vốn {money(product.costPrice, product.currency)}</> : undefined}
            >
              {product.salePrice > 0 ? money(product.salePrice, product.currency) : <span className="dot-empty">Chưa đặt</span>}
            </Money>
          </td>
        ) : null}
        <td className={`align-r tnum${product.quantity === 0 ? ' prod-qty-zero' : ''}`} title={product.quantity === 0 ? 'Hết hàng ở nguồn' : undefined}>
          {product.quantity}
        </td>
        <td>
          <Badge tone={isArchived ? 'default' : badgeToneFromLegacy(enrich.tone)}>
            {isArchived ? productStatusLabel(product.status) : enrich.label}
          </Badge>
          <span className="cell-sub">{statusSub}</span>
        </td>
        <td className="sticky-r">
          <RowMenu ariaLabel={`Thao tác với ${product.sku}`} items={canOperate ? [
            { label: 'Chỉnh sửa sản phẩm', onClick: () => navigate(detail) },
            ...(product.canCreateListing
              ? [{ label: 'Tạo listing nháp', onClick: () => navigate(`${base}/listings?productId=${encodeURIComponent(product.id)}`) }]
              : [{ label: 'Duyệt trước khi listing', onClick: () => navigate(detail) }]),
          ] : [{ label: 'Xem sản phẩm', onClick: () => navigate(detail) }]} />
        </td>
      </tr>
    )
  }

  const bulkClassification = useMutation({
    mutationFn: (remove: boolean) => apiFetch<BulkResult>(`/api/products/bulk/${bulkMode === 'assign' ? 'assign' : 'tags'}`, {
      method: 'POST',
      body: JSON.stringify(bulkMode === 'assign' ? { productIds: ids, assigneeUserId: bulkAssignee || null }
        : { productIds: ids, add: remove ? [] : bulkTags, remove: remove ? bulkTags : [] }),
    }),
    onSuccess: async (result) => {
      setClassificationResult(result)
      if (assignee || tags.length > 0 || search.trim()) setSelected(new Set())
      toast.show(`Đã cập nhật ${result.changed} sản phẩm, bỏ qua ${result.skipped}, lỗi ${result.failed}.`, result.failed ? 'error' : undefined)
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['products'] }),
        queryClient.invalidateQueries({ queryKey: ['product-tags'] }),
      ])
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật phân loại.', 'error'),
  })

  function addBulkTag() {
    const tag = tagInput.replace(/\s+/g, ' ').trim()
    if (!tag) return
    if (tag.length > 40 || (bulkTags.length >= 20 && !bulkTags.some((value) => value.toLowerCase() === tag.toLowerCase()))) {
      setTagError('Tối đa 20 tag, mỗi tag không quá 40 ký tự.')
      return
    }
    setBulkTags((current) => current.some((value) => value.toLowerCase() === tag.toLowerCase()) ? current : [...current, tag])
    setTagInput('')
    setTagError('')
  }

  const bulkPrice = useMutation({
    mutationFn: () => apiFetch<BulkResult>('/api/products/bulk-price', {
      method: 'POST',
      body: JSON.stringify({ productIds: ids, mode: priceMode, value: Number(priceValue) }),
    }),
    onSuccess: async (result) => {
      toast.show(result.failed === 0 ? `Đã cập nhật giá cho ${result.changed} sản phẩm.` : `Đã cập nhật ${result.changed}, lỗi ${result.failed}.`, result.failed === 0 ? undefined : 'error')
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể thay đổi giá.', 'error'),
  })

  const bulkText = useMutation({
    mutationFn: (apply: boolean) => apiFetch<BulkResult>('/api/products/bulk-text', {
      method: 'POST',
      body: JSON.stringify({ productIds: ids, find: findText, replace: replaceText, target: textTarget, apply }),
    }),
    onSuccess: async (result) => {
      setTextPreview(result)
      if (result.applied) {
        toast.show(`Đã thay thế nội dung trong ${result.changed} sản phẩm (${result.skipped} sản phẩm không khớp).`)
        await queryClient.invalidateQueries({ queryKey: ['products'] })
      }
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể thay thế nội dung.', 'error'),
  })

  const bulkTemplate = useMutation({
    mutationFn: async () => {
      let ok = 0
      let fail = 0
      const messages: string[] = []
      for (const id of ids) {
        try {
          await apiFetch<Product>(`/api/products/${id}/apply-template`, { method: 'POST', body: JSON.stringify({ templateId }) })
          ok += 1
        } catch (error) {
          fail += 1
          if (error instanceof HttpError && messages.length < 3) messages.push(error.message)
        }
      }
      return { ok, fail, messages }
    },
    onSuccess: async ({ ok, fail, messages }) => {
      toast.show(fail === 0 ? `Đã áp dụng template cho ${ok} sản phẩm.` : `Đã áp dụng ${ok}, lỗi ${fail}. ${messages[0] ?? ''}`, fail === 0 ? undefined : 'error')
      await queryClient.invalidateQueries({ queryKey: ['products'] })
    },
  })

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  function toggleAll() {
    setSelected(allChecked ? new Set() : new Set(filtered.map((product) => product.id)))
  }

  function openBulk(mode: BulkMode) {
    setBulkMode((current) => current === mode ? '' : mode)
    setTextPreview(null)
    setClassificationResult(null)
  }

  const textPreviewColumns: TableColumn<BulkResult['items'][number]>[] = [
    { key: 'sku', label: 'SKU' },
    { key: 'before', label: 'Trước' },
    { key: 'after', label: 'Sau' },
    { key: 'outcome', label: 'Kết quả' },
  ]

  return (
    <Page className="products-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'Sản phẩm' }]}
        title={`Kho sản phẩm ${label}`}
        info={<InfoPanel title="Hướng dẫn Kho sản phẩm" sections={[
          { h: 'Sản phẩm là bản có thể chỉnh sửa', p: 'Mỗi sản phẩm được tạo từ snapshot crawl hoặc thêm thủ công. Hãy kiểm tra tiêu đề, giá, ảnh và item specifics trước khi tạo listing nháp; snapshot gốc luôn được giữ nguyên.' },
          { h: 'Giá bán và giá vốn', p: 'Cột Giá hiển thị cả giá bán và giá vốn. Dấu “·” nghĩa là chưa nhập giá vốn, báo cáo lợi nhuận sẽ tạm tính giá vốn bằng 0.' },
          { h: 'Thao tác hàng loạt', p: 'Chọn nhiều dòng để đổi giá, tìm và thay thế nội dung, áp dụng template POD hoặc tạo listing nháp cho nhiều shop.' },
        ]} />}
        subtitle={channel === 'Pod' ? 'Duyệt nội dung AI, áp dụng template 2D/3D/Poster rồi tạo listing nháp.' : 'Duyệt ảnh Cloudflare và nội dung AI trước khi chọn shop. Hệ thống không tự đăng eBay.'}
        secondaryActions={
          <>
            {channel === 'Dropship' && canOperate ? (
              <Button size="sm" loading={syncFromStudio.isPending} onClick={() => syncFromStudio.mutate()}>
                Đồng bộ từ Extension
              </Button>
            ) : null}
            <LinkButton to={`${base}/source-products`} icon="source">Lịch sử thu thập</LinkButton>
          </>
        }
        primaryAction={canOperate ? <LinkButton to={`${base}/ai`} variant="primary" icon="zap">{channel === 'Pod' ? 'Template / AI' : 'AI SEO'}</LinkButton> : null}
      />
      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem Kho sản phẩm.</Banner> : null}
      <KpiStrip ariaLabel="Số liệu kho sản phẩm" items={[
        { label: 'Tổng SP', value: rows.length, icon: 'product', iconTone: 'dark' },
        { label: 'Đang xử lý', value: processing, icon: 'activity', iconTone: 'sage' },
        { label: 'Cần duyệt', value: review, icon: 'sparkles', iconTone: 'sage', tone: review > 0 ? 'warning' : 'default' },
        { label: 'Sẵn sàng', value: ready, icon: 'listing', iconTone: 'dark', tone: ready > 0 ? 'success' : 'default' },
        { label: 'Cần sửa lỗi', value: failed, icon: 'alert', iconTone: 'sage', tone: failed > 0 ? 'critical' : 'default' },
      ]} />
      {activeJobId ? <BulkJobProgress jobId={activeJobId} base={base} /> : null}
      {(recentJobs.data?.length ?? 0) > 0 || recentJobs.isError ? (
        <Card><CardSection>
          <details className="bulk-job-recent"><summary>Đợt gần đây ({recentJobs.data?.length ?? 0})</summary>
            {recentJobs.isError ? <ErrorBanner message="Không tải được các đợt gần đây." onRetry={() => void recentJobs.refetch()} /> : null}
            {(recentJobs.data ?? []).slice(0, 5).map(job => <Button key={job.jobId} variant="plain" size="sm" onClick={() => setActiveJobId(job.jobId)}>
              {job.kind === 'SuggestCategory' ? 'Gợi ý danh mục' : job.kind === 'MapAspects' ? 'Ghép thuộc tính' : 'Xử lý lại ảnh/AI'} · {job.processed}/{job.total} · {job.status === 'Done' ? 'Đã xong' : job.status === 'Failed' ? 'Lỗi' : 'Đang xử lý'}
            </Button>)}
          </details>
        </CardSection></Card>
      ) : null}
      <Card flush>
        <CardHeader icon="product" iconTone="dark" title="Danh sách sản phẩm" count={products.isLoading || products.isError ? undefined : products.data?.total ?? 0} description="Bấm vào sản phẩm để xem đủ ảnh, thông số và duyệt trước khi tạo listing." />
        <Tabs items={tabItems} value={status} onChange={setStatus} ariaLabel="Lọc theo trạng thái" />
        <Filters search={{ value: search, onChange: setSearch, placeholder: 'Tìm tiêu đề, SKU hoặc tag', label: 'Tìm sản phẩm' }}>
          {channel === 'Pod' ? (
            <FilterChip label="Loại POD" options={POD_KINDS.map((kind) => ({ id: kind.id, label: kind.label }))} selected={podKinds} onChange={setPodKinds} />
          ) : null}
          {sourceOptions.length > 0 ? (
            <FilterChip label="Nguồn" options={sourceOptions.map((source) => ({ id: source, label: <SourceIdentity source={source} /> }))} selected={sources} onChange={setSources} />
          ) : null}
          <AppSelect compact value={enrichment} onChange={(event) => setEnrichment(event.target.value)} aria-label="Trạng thái xử lý">
            <option value="">Tất cả trạng thái xử lý</option>
            {Object.entries(enrichmentMeta).map(([value, meta]) => <option key={value} value={value}>{meta.label}</option>)}
          </AppSelect>
          <FilterChip label="Tag" options={[...(tagOptions.data ?? []).map((item) => ({ id: item.tag, label: `${item.tag} (${item.count})` })), ...tags.filter((tag) => !tagOptions.data?.some((item) => item.tag === tag)).map((tag) => ({ id: tag, label: tag }))]} selected={tags} onChange={setTags} />
          <FilterChip label="Người phụ trách" options={[{ id: 'me', label: 'Tôi' }, { id: 'none', label: 'Chưa giao' }, ...teamUsers.map((member) => ({ id: member.id, label: member.displayName }))]} selected={assignee ? [assignee] : []} onChange={(next) => setAssignee(next.at(-1) ?? '')} />
        </Filters>
        {tagOptions.isError || users.isError ? <CardSection><ErrorBanner message="Không tải được gợi ý tag hoặc người phụ trách." onRetry={() => { void tagOptions.refetch(); void users.refetch() }} /></CardSection> : null}

        {canOperate && selected.size > 0 && ['suggest-category', 'map-aspects', 'reprocess'].includes(bulkMode) ? <CardSection className="products-bulk-panel products-bulk-panel--job">
          {bulkMode === 'suggest-category' ? <><strong>Gợi ý danh mục · EBAY_US</strong><p>Chỉ tự chọn khi gợi ý rõ ràng là danh mục lá; còn lại đánh dấu cần chọn tay.</p></> : null}
          {bulkMode === 'map-aspects' ? <><strong>Ghép thuộc tính</strong><p>Chỉ điền ô trống, không đè giá trị đã có, không gọi AI.</p></> : null}
          {bulkMode === 'reprocess' ? <>
            <AppSelect value={reprocessTarget} onChange={event => setReprocessTarget(event.target.value)} aria-label="Bước xử lý lại">
              <option value="images">Chỉ ảnh</option><option value="ai">Chỉ AI</option><option value="both">Ảnh và AI</option>
            </AppSelect>
            <label><input type="checkbox" checked={forceReprocess} onChange={event => setForceReprocess(event.target.checked)} /> Sinh lại cả sản phẩm đã xong</label>
            <p>AI chỉ sinh lại đề xuất để bạn duyệt.</p>
          </> : null}
          <Button variant="primary" size="sm" disabled={queueBulk.isPending || ids.length > 500} onClick={() => queueBulk.mutate()}>{queueBulk.isPending ? 'Đang tạo đợt…' : `Bắt đầu xử lý ${ids.length} sản phẩm`}</Button>
        </CardSection> : null}

        {canOperate && selected.size > 0 && (bulkMode === 'assign' || bulkMode === 'tags') ? (
          <CardSection className="products-bulk-panel">
            {bulkMode === 'assign' ? <>
              <AppSelect value={bulkAssignee} disabled={users.isLoading || users.isError || bulkClassification.isPending} onChange={(event) => setBulkAssignee(event.target.value)} aria-label="Giao người phụ trách">
                <option value="">Chưa giao (bỏ người phụ trách)</option>
                {teamUsers.filter((member) => ids.every((id) => rows.find((product) => product.id === id)?.teamId === member.teamId)).map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
              </AppSelect>
              <Button variant="primary" size="sm" disabled={bulkClassification.isPending || users.isLoading || users.isError || ids.length > 500} onClick={() => bulkClassification.mutate(false)}>Áp dụng cho {ids.length} sản phẩm</Button>
            </> : <>
              <div className="product-tags">{bulkTags.map((tag) => <Button key={tag} size="sm" aria-label={`Bỏ tag ${tag} khỏi lựa chọn`} onClick={() => setBulkTags((current) => current.filter((value) => value !== tag))}>{tag} ×</Button>)}</div>
              <input aria-label="Tag hàng loạt" value={tagInput} list="bulk-tag-suggestions" placeholder="Nhập tag rồi Enter" onChange={(event) => setTagInput(event.target.value)} onKeyDown={(event) => { if (event.key === 'Enter' && !event.nativeEvent.isComposing) { event.preventDefault(); addBulkTag() } }} />
              <datalist id="bulk-tag-suggestions">{tagOptions.data?.map((item) => <option key={item.tag} value={item.tag} />)}</datalist>
              <Button size="sm" onClick={addBulkTag}>Thêm tag vào lựa chọn</Button>
              <Button variant="primary" size="sm" disabled={!bulkTags.length || Boolean(tagInput.trim()) || bulkClassification.isPending || ids.length > 500} onClick={() => bulkClassification.mutate(false)}>Gắn tag cho {ids.length} sản phẩm</Button>
              <Button size="sm" disabled={!bulkTags.length || Boolean(tagInput.trim()) || bulkClassification.isPending || ids.length > 500} onClick={() => bulkClassification.mutate(true)}>Gỡ tag</Button>
              {tagError ? <span role="alert">{tagError}</span> : null}
              <span className="products-bulk-panel__hint">Enter để chọn tag, sau đó bấm Gắn tag hoặc Gỡ tag cho các sản phẩm đã chọn.</span>
            </>}
            {ids.length > 500 ? <span role="alert">Chọn tối đa 500 sản phẩm.</span> : null}
            {classificationResult ? <span className="products-bulk-panel__hint" role="status">Đã cập nhật {classificationResult.changed} · Bỏ qua {classificationResult.skipped} · Lỗi {classificationResult.failed}</span> : null}
          </CardSection>
        ) : null}

        {canOperate && selected.size > 0 && bulkMode === 'price' ? (
          <CardSection className="products-bulk-panel">
            <AppSelect value={priceMode} onChange={(event) => setPriceMode(event.target.value)} aria-label="Cách thay đổi giá">
              <option value="Percent">± % theo giá hiện tại</option>
              <option value="Delta">± $ theo giá hiện tại</option>
              <option value="Set">Đặt một mức giá cố định</option>
            </AppSelect>
            <input value={priceValue} onChange={(event) => setPriceValue(event.target.value)} inputMode="decimal" aria-label="Giá trị thay đổi" style={{ maxWidth: 110 }} />
            <Button variant="primary" size="sm" disabled={bulkPrice.isPending} onClick={() => bulkPrice.mutate()}>
              {bulkPrice.isPending ? 'Đang cập nhật…' : `Áp dụng cho ${selected.size} sản phẩm`}
            </Button>
            <span className="products-bulk-panel__hint">{priceMode === 'Percent' ? 'Ví dụ: 10 = +10%, -5 = −5%' : priceMode === 'Delta' ? 'Ví dụ: 2 = +$2, -1.5 = −$1.50' : 'Đặt mọi sản phẩm về cùng một mức giá'}</span>
          </CardSection>
        ) : null}

        {canOperate && selected.size > 0 && bulkMode === 'text' ? (
          <CardSection className="products-bulk-panel">
            <AppSelect value={textTarget} onChange={(event) => setTextTarget(event.target.value)} aria-label="Trường dữ liệu">
              <option value="Title">Tiêu đề</option>
              <option value="Description">Mô tả</option>
            </AppSelect>
            <input value={findText} onChange={(event) => setFindText(event.target.value)} placeholder="Tìm nội dung…" aria-label="Nội dung cần tìm" />
            <input value={replaceText} onChange={(event) => setReplaceText(event.target.value)} placeholder="Thay bằng…" aria-label="Nội dung thay thế" />
            <Button size="sm" disabled={bulkText.isPending || !findText} onClick={() => bulkText.mutate(false)}>Xem trước</Button>
            <Button variant="primary" size="sm" disabled={bulkText.isPending || !findText || !textPreview} onClick={() => bulkText.mutate(true)}>Áp dụng</Button>
            {textPreview ? (
              <DataTable
                fluid
                caption="Xem trước tìm và thay thế"
                columns={textPreviewColumns}
                rows={textPreview.items}
                renderRow={(item) => (
                  <tr key={item.productId}>
                    <td>{item.sku}</td>
                    <td className="cell-sub">{item.before}</td>
                    <td>{item.after ?? '·'}</td>
                    <td>{item.outcome === 'Changed' ? <Badge tone="success">Đã thay đổi</Badge> : item.outcome === 'NoMatch' ? <Badge>Không khớp</Badge> : <Badge tone="critical" title={item.message ?? ''}>Bị lỗi</Badge>}</td>
                  </tr>
                )}
              />
            ) : null}
          </CardSection>
        ) : null}

        {canOperate && selected.size > 0 && bulkMode === 'template' ? (
          <CardSection className="products-bulk-panel">
            <AppSelect value={templateId} onChange={(event) => setTemplateId(event.target.value)} aria-label="Template">
              <option value="">Chọn template POD…</option>
              {templates.data?.map((template) => <option key={template.id} value={template.id}>{channel === 'Pod' ? `${template.name} · ${podKindLabel(template.podKind)}` : template.name}</option>)}
            </AppSelect>
            <Button variant="primary" size="sm" disabled={!templateId || bulkTemplate.isPending} onClick={() => bulkTemplate.mutate()}>
              {bulkTemplate.isPending ? 'Đang áp dụng…' : `Áp dụng cho ${selected.size} sản phẩm`}
            </Button>
            <span className="products-bulk-panel__hint">Template sẽ ghi tiêu đề và mô tả khi áp dụng; chỉ sản phẩm đúng loại 2D/3D/Poster mới được cập nhật.</span>
          </CardSection>
        ) : null}

        {canOperate && selected.size > 0 && bulkMode === 'push' ? (
          <CardSection>
            {pushIds.length < ids.length ? <Banner tone="warning">{ids.length - pushIds.length} sản phẩm chưa xử lý xong hoặc chưa duyệt AI nên chưa thể tạo listing.</Banner> : null}
            <BulkPushPanel productData={Object.fromEntries(rows.map(product => [product.id, product]))} productLabels={Object.fromEntries(rows.map(product => [product.id, product.sku || product.title]))} productIds={pushIds} stores={stores.data ?? []} base={base} onClose={() => setBulkMode('')} />
          </CardSection>
        ) : null}

        {products.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải sản phẩm…" /> : null}
        {products.isError ? <CardSection><ErrorBanner message="Không tải được danh sách sản phẩm." onRetry={() => void products.refetch()} /></CardSection> : null}
        {!products.isLoading && !products.isError && rows.length === 0 ? (
          <EmptyState
            icon="inbox"
            title="Chưa có sản phẩm"
            description={`Dùng Extension để crawl trực tiếp vào kho ${label}. Ảnh Cloudflare và thông số sẽ tự đồng bộ về đây.`}
            action={
              <div className="products-empty-actions">
                {channel === 'Dropship' && canOperate ? (
                  <Button variant="primary" size="sm" loading={syncFromStudio.isPending} onClick={() => syncFromStudio.mutate()}>
                    Đồng bộ từ Extension
                  </Button>
                ) : null}
                <LinkButton to={`${base}/source-products`} size="sm">Xem lịch sử crawl</LinkButton>
              </div>
            }
          />
        ) : null}
        {!products.isLoading && rows.length > 0 && filtered.length === 0 ? (
          <EmptyState icon="search" title="Không có sản phẩm phù hợp bộ lọc" description="Thử đổi từ khóa hoặc bỏ bớt bộ lọc đang chọn." compact />
        ) : null}
        {!products.isLoading && !products.isError && (products.data?.total ?? 0) > 0 ? (
          <DataTable columns={columns} rows={filtered} renderRow={renderProductRow} rowHeight="lg" server={{ page, pageSize, total: products.data?.total ?? 0,
            onPageChange: next => setPageParam(String(next)),
            onPageSizeChange: size => setParams(previous => { const next = new URLSearchParams(previous); next.set('pageSize', String(size)); next.set('page', '1'); return next }, { replace: true }),
            sort: { key: sort, dir }, onSortChange: (key, direction) => setParams(previous => { const next = new URLSearchParams(previous); next.set('sort', key); next.set('dir', direction); next.set('page', '1'); return next }, { replace: true }),
          }} />
        ) : null}
      </Card>
      {canOperate && selected.size > 0 ? (
        <BulkBar count={selected.size} noun="sản phẩm" onClear={() => { setSelected(new Set()); setBulkMode('') }}>
          <span className="products-selection-note">Đã chọn {selected.size} trên trang này (tối đa 500 cho thao tác hàng loạt)</span>
          <Button size="sm" disabled={queueBulk.isPending} onClick={() => openBulk('suggest-category')}>Gợi ý danh mục</Button>
          <Button size="sm" disabled={queueBulk.isPending} onClick={() => openBulk('map-aspects')}>Ghép thuộc tính</Button>
          <Button size="sm" disabled={queueBulk.isPending} onClick={() => openBulk('reprocess')}>Xử lý lại ảnh/AI</Button>
          <Button variant={bulkMode === 'assign' ? 'primary' : 'secondary'} size="sm" disabled={bulkClassification.isPending} onClick={() => openBulk('assign')}>Giao người</Button>
          <Button variant={bulkMode === 'tags' ? 'primary' : 'secondary'} size="sm" disabled={bulkClassification.isPending} onClick={() => openBulk('tags')}>Gắn tag</Button>
          <Button variant={bulkMode === 'price' ? 'primary' : 'secondary'} size="sm" onClick={() => openBulk('price')}>Đổi giá</Button>
          <Button variant={bulkMode === 'text' ? 'primary' : 'secondary'} size="sm" onClick={() => openBulk('text')}>Tìm & thay thế</Button>
          <Button variant={bulkMode === 'template' ? 'primary' : 'secondary'} size="sm" onClick={() => openBulk('template')}>Áp dụng mẫu</Button>
          <Button variant={bulkMode === 'push' ? 'primary' : 'secondary'} size="sm" onClick={() => openBulk('push')}>Chọn shop & tạo listing</Button>
        </BulkBar>
      ) : null}
    </Page>
  )
}
