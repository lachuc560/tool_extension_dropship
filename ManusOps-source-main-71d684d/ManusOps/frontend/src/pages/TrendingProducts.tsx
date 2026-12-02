import { useEffect, useRef, useState } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router-dom'
import { apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { money, timeAgo } from '../lib/format'
import { useListParams, useParamState } from '../lib/useListParams'
import {
  ORIGIN_SHORT, STATUS_LABEL, SUPPLIER_LABEL, amazonSearchUrl, itemTitle, lookupLinks, originLabel, salesWindowLabel, trendKeywords, whole,
  type TrendingItem, type TrendingPage as TrendingPageData, type TrendingStatus, type TrendingSupplier, type ZikStatus,
} from '../lib/trending'
import {
  AnchorButton, Badge, BulkBar, Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, Filters,
  KpiStrip, SkeletonRows, SkeletonValue, Tabs, type TabItem, type TableColumn,
} from '../ui'
import { dayMonth, dayTime, errorText, scoreTone } from './trendingShared'

const STATUS_TABS: TrendingStatus[] = ['New', 'Shortlisted', 'Proposed', 'Imported', 'Dismissed']
const PRICE_RANGES: Record<string, { label: string; min?: number; max?: number }> = {
  '': { label: 'Mọi mức giá' },
  lt25: { label: 'Dưới $25', max: 25 },
  '25-75': { label: '$25–75', min: 25, max: 75 },
  '75-200': { label: '$75–200', min: 75, max: 200 },
  gt200: { label: 'Trên $200', min: 200 },
}

/** Tab "Sản phẩm": mọi listing tìm được (ZIK Trending / Autopilot / keyword / seller / agent), xếp theo điểm, duyệt đề xuất agent. */
export function TrendingProducts({ zik, zikLoading, now, onSync, onOpenSettings }: {
  zik: ZikStatus | undefined
  zikLoading: boolean
  now: number
  onSync: () => void
  onOpenSettings: () => void
}) {
  const toast = useToast()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [statusParam, setStatusParam] = useParamState('status', 'New')
  const status: TrendingStatus = (STATUS_TABS as string[]).includes(statusParam) ? statusParam as TrendingStatus : 'New'
  const [pageParam, setPageParam] = useParamState('page', '1')
  const page = Math.max(1, Math.trunc(Number(pageParam)) || 1)
  const { patch } = useListParams()
  const [keywordId] = useParamState('keyword', '')
  const [keywordName] = useParamState('keywordName', '')
  const [seller] = useParamState('seller', '')
  const [risingParam, setRisingParam] = useParamState('rising', '')
  const rising = risingParam === '1'
  const [pageSize, setPageSize] = useState(50)
  const [sort, setSort] = useState('score')
  const [dir, setDir] = useState<'asc' | 'desc'>('desc')
  const [supplier, setSupplier] = useState<TrendingSupplier | ''>('')
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [minSales, setMinSales] = useState('')
  const [minScore, setMinScore] = useState('')
  const [priceRange, setPriceRange] = useState('')
  const [origin, setOrigin] = useState('')
  const [selected, setSelected] = useState<Set<string>>(new Set())
  // Gõ xong 300ms mới tìm — không gọi API theo từng phím.
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(searchInput), 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const filterKey = JSON.stringify([status, supplier, search, minSales, minScore, priceRange, origin, sort, dir, pageSize, keywordId, seller, rising])
  const previousFilters = useRef(filterKey)
  useEffect(() => {
    if (filterKey !== previousFilters.current) {
      previousFilters.current = filterKey
      setSelected(new Set())
      if (pageParam !== '1') setPageParam('1')
    }
  }, [filterKey, pageParam, setPageParam])

  const range = PRICE_RANGES[priceRange] ?? PRICE_RANGES['']
  const params = new URLSearchParams({ status, sort, dir, page: String(page), pageSize: String(pageSize) })
  if (supplier) params.set('supplier', supplier)
  if (search.trim()) params.set('search', search.trim())
  if (minSales) params.set('minSales', minSales)
  if (minScore) params.set('minScore', minScore)
  if (range.min !== undefined) params.set('minPrice', String(range.min))
  if (range.max !== undefined) params.set('maxPrice', String(range.max))
  if (origin) params.set('origin', origin)
  if (keywordId) params.set('keywordId', keywordId)
  if (seller) params.set('seller', seller)
  if (rising) params.set('rising', 'true')
  const list = useQuery({
    queryKey: ['trending', params.toString()],
    queryFn: () => apiFetch<TrendingPageData>(`/api/trending?${params}`),
    // Đổi bộ lọc / trang: giữ bảng cũ tới khi có dữ liệu mới, không nháy khung xương.
    placeholderData: keepPreviousData,
  })
  // Thấy lượt đồng bộ ZIK mới thì tải lại bảng (bỏ qua lần đọc đầu).
  const lastSyncAt = zik?.lastSyncAt ?? null
  const seenSync = useRef<string | null | undefined>(undefined)
  useEffect(() => {
    if (zik === undefined) return
    if (seenSync.current !== undefined && seenSync.current !== lastSyncAt) void queryClient.invalidateQueries({ queryKey: ['trending'] })
    seenSync.current = lastSyncAt
  }, [zik, lastSyncAt, queryClient])

  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: ['trending'] })
    await queryClient.invalidateQueries({ queryKey: ['research'] })
  }

  const setStatus = useMutation({
    mutationFn: ({ id, next }: { id: string; next: TrendingStatus }) =>
      apiFetch<TrendingItem>(`/api/trending/${id}`, { method: 'PATCH', body: JSON.stringify({ status: next }) }),
    onSuccess: async (_, { id, next }) => {
      toast.show(next === 'New' ? 'Đã đưa về Mới.' : `Đã chuyển sang ${STATUS_LABEL[next]}.`)
      // Dòng đã rời tab hiện tại → bỏ khỏi lựa chọn, thanh hàng loạt không đếm dòng không còn thấy.
      setSelected((current) => { const rest = new Set(current); rest.delete(id); return rest })
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không đổi được trạng thái.'), 'error'),
  })
  const bulk = useMutation({
    mutationFn: (next: TrendingStatus) =>
      apiFetch<{ updated: number; skipped: number }>('/api/trending/status', { method: 'POST', body: JSON.stringify({ ids: [...selected], status: next }) }),
    onSuccess: async (result, next) => {
      toast.show(`Đã chuyển ${result.updated} sản phẩm sang ${STATUS_LABEL[next]}${result.skipped ? ` (bỏ qua ${result.skipped} dòng không đổi được)` : ''}.`)
      setSelected(new Set())
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không đổi được trạng thái hàng loạt.'), 'error'),
  })
  const review = useMutation({
    mutationFn: ({ ids, approve }: { ids: string[]; approve: boolean }) =>
      apiFetch<{ updated: number; skipped: number }>('/api/trending/review', { method: 'POST', body: JSON.stringify({ ids, approve }) }),
    onSuccess: async (result, { ids, approve }) => {
      toast.show(approve ? `Đã duyệt ${result.updated} đề xuất — chuyển sang Mới.` : `Đã từ chối ${result.updated} đề xuất.`)
      setSelected((current) => { const rest = new Set(current); ids.forEach((id) => rest.delete(id)); return rest })
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không duyệt được đề xuất.'), 'error'),
  })
  const findSupplier = useMutation({
    mutationFn: (id: string) => apiFetch<{ queued: boolean }>(`/api/trending/${id}/find-supplier`, { method: 'POST' }),
    onSuccess: (result) => toast.show(result.queued ? 'Đã nhờ trợ lý AI tìm hàng Amazon — kết quả hiện khi trợ lý làm xong.' : 'Việc tìm nguồn cho sản phẩm này đang chờ trợ lý AI.'),
    onError: (error) => toast.show(errorText(error, 'Không gửi được việc tìm nguồn.'), 'error'),
  })

  const canManage = zik?.canManage ?? false
  const canReview = zik?.canReview ?? false
  const counts = list.data?.counts
  const rows = list.data?.items ?? []
  const suppliers = list.data?.suppliers ?? []
  const filtered = Boolean(supplier || search.trim() || minSales || minScore || priceRange || origin || keywordId || seller || rising)
  const allChecked = rows.length > 0 && rows.every((row) => selected.has(row.id))
  const scansText = zik?.scansLeft != null ? `${zik.scansLeft}/${zik.scanLimit ?? '?'}` : null

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  function clearFilters() {
    setSupplier('')
    setSearchInput('')
    setSearch('')
    setMinSales('')
    setMinScore('')
    setPriceRange('')
    setOrigin('')
    // Nhiều tham số URL đổi cùng lúc phải đi một lần patch (setter riêng lẻ ghi đè nhau).
    patch({ keyword: null, keywordName: null, seller: null, rising: null })
  }

  const tabItems: TabItem<TrendingStatus>[] = STATUS_TABS
    .filter((id) => id !== 'Proposed' || (counts?.proposed ?? 0) > 0 || status === 'Proposed' || canReview)
    .map((id) => ({
      id,
      label: STATUS_LABEL[id],
      count: counts ? counts[id.charAt(0).toLowerCase() + id.slice(1) as keyof typeof counts] : null,
      tone: (id === 'New' && (counts?.new ?? 0) > 0) || (id === 'Proposed' && (counts?.proposed ?? 0) > 0) ? 'info' : 'default',
    }))

  const columns: TableColumn<TrendingItem>[] = [
    { key: 'check', width: 36, header: <input type="checkbox" className="row-check" checked={allChecked} onChange={() => setSelected(allChecked ? new Set() : new Set(rows.map((row) => row.id)))} aria-label="Chọn tất cả trên trang" /> },
    { key: 'product', label: 'Sản phẩm' },
    { key: 'score', label: 'Điểm', align: 'right', width: 64, sort: (row) => row.score },
    { key: 'price', label: 'Giá nguồn → eBay', align: 'right', width: 132, sort: (row) => row.supplierPrice ?? row.ebayPrice },
    { key: 'profit', label: 'Lãi', align: 'right', width: 88, sort: (row) => row.profit },
    { key: 'sales', label: 'Bán trên eBay', align: 'right', width: 122, sort: (row) => row.sales },
    { key: 'lastSeen', label: 'Nguồn', width: 140, sort: (row) => row.lastSeenAt },
    { key: 'actions', label: '', width: 236, sticky: 'right' },
  ]

  return (
    <>
      <KpiStrip ariaLabel="Tình trạng nguồn trending" items={[
        { key: 'new', label: 'Sản phẩm mới', value: counts ? whole(counts.new) : <SkeletonValue />, icon: 'zap', iconTone: 'dark', tone: (counts?.new ?? 0) > 0 ? 'success' : 'default' },
        { key: 'short', label: 'Đã chọn', value: counts ? whole(counts.shortlisted) : <SkeletonValue />, icon: 'check', iconTone: 'dark' },
        { key: 'proposed', label: 'Chờ duyệt (AI)', value: counts ? whole(counts.proposed) : <SkeletonValue />, icon: 'sparkles', iconTone: 'sage', tone: (counts?.proposed ?? 0) > 0 ? 'warning' : 'default' },
        { key: 'scans', label: 'Lượt Autopilot còn', value: zikLoading ? <SkeletonValue /> : scansText ?? 'Chưa kiểm', icon: 'scan', iconTone: 'dark', helper: zik?.scansLeft != null && zik.limitsCheckedAt ? `kiểm ${timeAgo(zik.limitsCheckedAt, now)}` : undefined },
        { key: 'sync', label: 'Đồng bộ ZIK lần cuối', value: zikLoading ? <SkeletonValue /> : zik?.lastSyncAt ? timeAgo(zik.lastSyncAt, now) : 'Chưa có', icon: 'refresh', iconTone: 'sage',
          helper: zik?.settings.enabled && zik.nextAutoScanAt ? `tự quét kế tiếp ${dayTime(zik.nextAutoScanAt)}` : zik?.lastSyncStats ? `+${zik.lastSyncStats.created} mới · ${zik.lastSyncStats.updated} cập nhật` : undefined },
      ]} />

      <Card flush className="trend-card">
        <CardHeader icon="product" iconTone="dark" title="Sản phẩm" count={list.isLoading || list.isError ? undefined : list.data?.total ?? 0}
          description="Xếp theo điểm nên bán (cao trước). Bấm tiêu đề cột để đổi cách xếp."
          actions={zik?.canEditSettings ? <Button size="sm" variant="plain" icon="settings" onClick={onOpenSettings}>Cài đặt Autopilot</Button> : null}
        />
        <Tabs items={tabItems} value={status} onChange={(next) => setStatusParam(next)} ariaLabel="Lọc theo trạng thái xử lý" />
        {suppliers.length > 1 ? (
          <Tabs variant="scope" ariaLabel="Lọc theo nhà cung cấp" value={supplier} onChange={setSupplier}
            items={[{ id: '' as const, label: 'Mọi nguồn' }, ...suppliers.map((s) => ({ id: s.supplier, label: SUPPLIER_LABEL[s.supplier] ?? s.supplier, count: s.count }))]} />
        ) : null}
        <Filters search={{ value: searchInput, onChange: setSearchInput, placeholder: 'Tìm tên sản phẩm, ASIN hoặc mã eBay…', label: 'Tìm sản phẩm trending' }}>
          {keywordId ? <Button size="sm" variant="secondary" icon="close" onClick={() => patch({ keyword: null, keywordName: null })} aria-label="Bỏ lọc keyword">Keyword: {keywordName || 'đã chọn'}</Button> : null}
          {seller ? <Button size="sm" variant="secondary" icon="close" onClick={() => patch({ seller: null })} aria-label="Bỏ lọc seller">Seller: {seller}</Button> : null}
          <AppSelect compact value={origin} onChange={(event) => setOrigin(event.target.value)} aria-label="Lọc theo nguồn">
            <option value="">Mọi nguồn tìm</option>
            {(Object.keys(ORIGIN_SHORT) as (keyof typeof ORIGIN_SHORT)[]).map((id) => <option key={id} value={id}>{ORIGIN_SHORT[id]}</option>)}
          </AppSelect>
          <AppSelect compact value={minScore} onChange={(event) => setMinScore(event.target.value)} aria-label="Lọc theo điểm">
            <option value="">Mọi điểm</option>
            <option value="70">Điểm ≥ 70 (nóng)</option>
            <option value="40">Điểm ≥ 40</option>
          </AppSelect>
          <AppSelect compact value={priceRange} onChange={(event) => setPriceRange(event.target.value)} aria-label="Lọc theo giá">
            {Object.entries(PRICE_RANGES).map(([id, option]) => <option key={id} value={id}>{option.label}</option>)}
          </AppSelect>
          <AppSelect compact value={minSales} onChange={(event) => setMinSales(event.target.value)} aria-label="Lọc theo số bán tối thiểu">
            <option value="">Mọi số bán</option>
            <option value="10">Bán ≥ 10</option>
            <option value="30">Bán ≥ 30</option>
            <option value="100">Bán ≥ 100</option>
          </AppSelect>
          <label className="trend-check">
            <input type="checkbox" checked={rising} onChange={(event) => setRisingParam(event.target.checked ? '1' : '')} /> Đang lên
          </label>
        </Filters>

        {list.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải sản phẩm…" /> : null}
        {list.isError ? <ErrorBanner message="Không tải được danh sách. Trạng thái đã lưu không bị thay đổi." onRetry={() => void list.refetch()} /> : null}
        {!list.isLoading && !list.isError && rows.length === 0 ? (
          filtered ? (
            <EmptyState icon="search" compact title="Không có sản phẩm hợp bộ lọc" description="Bỏ bớt điều kiện để xem thêm."
              action={<Button size="sm" onClick={clearFilters}>Xóa bộ lọc</Button>} />
          ) : (
            <EmptyState icon="zap" title={emptyTitle(status, zik)} description={emptyDescription(status, zik)}
              action={status === 'New' && canManage && zik?.configured ? <Button size="sm" icon="refresh" onClick={onSync}>Đồng bộ ZIK</Button> : null} />
          )
        ) : null}

        {!list.isLoading && !list.isError && rows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={rows}
            rowHeight="lg"
            caption="Sản phẩm trending xếp theo điểm"
            server={{
              page, pageSize, total: list.data?.total ?? 0,
              // Lựa chọn chỉ trong trang đang xem: sang trang khác thì bỏ, tránh "chọn tất cả" âm thầm thay lựa chọn cũ.
              onPageChange: (next) => { setSelected(new Set()); setPageParam(String(next)) },
              onPageSizeChange: (size) => setPageSize(size),
              sort: { key: sort, dir },
              // Cột số: lần bấm đầu xếp giảm dần (cao nhất lên đầu) — thứ người tìm hàng cần.
              onSortChange: (key, direction) => { setSort(key); setDir(key === sort ? direction : 'desc') },
            }}
            renderRow={(row) => (
              <ProductRow key={row.id} row={row} now={now} checked={selected.has(row.id)} onToggle={() => toggle(row.id)} canReview={canReview}
                busy={(setStatus.isPending && setStatus.variables?.id === row.id) || (review.isPending && review.variables?.ids.includes(row.id) === true)}
                onStatus={(next) => setStatus.mutate({ id: row.id, next })}
                onReview={(approve) => review.mutate({ ids: [row.id], approve })}
                onFindSupplier={() => findSupplier.mutate(row.id)}
                onOpenSource={(id) => navigate(`/dropship/source-products/${id}`)}
                onCopied={(text) => toast.show(text)} />
            )}
          />
        ) : null}
      </Card>

      {selected.size > 0 ? (
        <BulkBar count={selected.size} noun="sản phẩm" onClear={() => setSelected(new Set())}>
          {status === 'Proposed' ? (
            canReview ? (
              <>
                <Button size="sm" disabled={review.isPending} onClick={() => review.mutate({ ids: [...selected], approve: true })}>Duyệt</Button>
                <Button size="sm" disabled={review.isPending} onClick={() => review.mutate({ ids: [...selected], approve: false })}>Từ chối</Button>
              </>
            ) : null
          ) : (
            <>
              {status !== 'Shortlisted' ? <Button size="sm" disabled={bulk.isPending} onClick={() => bulk.mutate('Shortlisted')}>Chọn</Button> : null}
              {status !== 'Dismissed' ? <Button size="sm" disabled={bulk.isPending} onClick={() => bulk.mutate('Dismissed')}>Bỏ qua</Button> : null}
              {status !== 'New' ? <Button size="sm" disabled={bulk.isPending} onClick={() => bulk.mutate('New')}>Đưa về Mới</Button> : null}
            </>
          )}
        </BulkBar>
      ) : null}
    </>
  )
}

function emptyTitle(status: TrendingStatus, zik?: ZikStatus) {
  if (status === 'New') return zik?.lastSyncAt ? 'Không còn sản phẩm mới' : 'Chưa có dữ liệu trending'
  if (status === 'Shortlisted') return 'Chưa chọn sản phẩm nào'
  if (status === 'Proposed') return 'Không có đề xuất nào chờ duyệt'
  if (status === 'Imported') return 'Chưa nhập sản phẩm nào từ trang này'
  return 'Chưa bỏ qua sản phẩm nào'
}

function emptyDescription(status: TrendingStatus, zik?: ZikStatus) {
  if (status === 'New') {
    if (!zik?.configured) return 'Kết nối ZIK trên máy chủ để bắt đầu quét.'
    if (!zik.lastSyncAt) return 'Máy chủ quét keyword liên tục và kéo ZIK 6 giờ một lần. Bấm Đồng bộ ZIK để lấy luôn.'
    return 'Đã xử lý hết. Máy chủ vẫn quét keyword liên tục — sản phẩm mới sẽ hiện ở đây.'
  }
  if (status === 'Shortlisted') return 'Bấm "Chọn" ở tab Mới: sản phẩm đã có link Amazon / Walmart sẽ được extension Chrome của bạn tự nhập vào Kho nguồn.'
  if (status === 'Proposed') return 'Sản phẩm trợ lý AI (Muse / Grokbot) đề xuất sẽ nằm đây chờ Admin hoặc người được chỉ định duyệt.'
  if (status === 'Imported') return 'Sản phẩm "Đã chọn" được extension tự nhập (hoặc bạn nhập tay bằng extension — mã trùng sẽ tự chuyển sang đây).'
  return 'Sản phẩm bấm "Bỏ qua" nằm ở đây, có thể đưa về Mới bất cứ lúc nào.'
}

function ProductRow({ row, now, checked, busy, canReview, onToggle, onStatus, onReview, onFindSupplier, onOpenSource, onCopied }: {
  row: TrendingItem
  now: number
  checked: boolean
  busy: boolean
  canReview: boolean
  onToggle: () => void
  onStatus: (next: TrendingStatus) => void
  onReview: (approve: boolean) => void
  onFindSupplier: () => void
  onOpenSource: (sourceProductId: string) => void
  onCopied: (message: string) => void
}) {
  const title = itemTitle(row)
  const image = row.supplierImageUrl || row.ebayImageUrl
  const keywords = trendKeywords(row.ebayTitle || row.supplierTitle)
  const supplierName = SUPPLIER_LABEL[row.supplier] ?? 'nguồn'
  const openLabel = row.supplier === 'AmazonUS' || row.supplier === 'AmazonUK' ? 'Mở Amazon' : `Mở ${supplierName}`
  const hasSupplier = Boolean(row.supplierItemId && row.supplierUrl)
  const menu = [
    { label: 'Xem listing eBay', onClick: () => window.open(row.ebayUrl, '_blank', 'noopener') },
    ...(keywords ? lookupLinks(keywords).map((link) => ({ label: link.label, onClick: () => window.open(link.url, '_blank', 'noopener') })) : []),
    ...(!row.supplierItemId && row.status !== 'Imported' ? [{ label: 'Nhờ trợ lý AI tìm nguồn Amazon', onClick: onFindSupplier }] : []),
    ...(row.supplierItemId ? [{
      label: row.supplier.startsWith('Amazon') ? 'Sao chép ASIN' : 'Sao chép mã nguồn',
      onClick: () => { void navigator.clipboard?.writeText(row.supplierItemId!); onCopied(`Đã sao chép ${row.supplierItemId}.`) },
    }] : []),
  ]
  const supplierLine = row.supplierItemId
    ? `${row.supplier.startsWith('Amazon') ? 'ASIN' : 'Mã'} ${row.supplierItemId}${row.supplierFoundBy ? ` (${row.supplierFoundBy} tìm)` : ''}`
    : row.supplierCheckedAt ? 'ZIK chưa thấy hàng Amazon / Walmart'
    : row.supplier === 'Unknown' ? 'Chưa có nguồn' : `${supplierName} · chưa có mã`

  return (
    <tr className={checked ? 'is-selected' : ''}>
      <td><input type="checkbox" className="row-check" checked={checked} onChange={onToggle} aria-label={`Chọn ${title}`} /></td>
      <td>
        <div className="prod-title">
          {image ? <img src={image} alt="" loading="lazy" /> : <div className="src-thumb" />}
          <div>
            <a className="trend-title" href={row.supplierUrl ?? row.ebayUrl} target="_blank" rel="noopener noreferrer" title={title}>{title}</a>
            <span className="cell-sub">
              {supplierLine}{row.ebaySeller ? ` · ${row.ebaySeller}` : ''}
              {row.supplierInStock === false ? <Badge tone="critical" className="trend-stock">Amazon hết hàng</Badge> : null}
              {row.supplierPrime ? <Badge tone="info" className="trend-stock">Prime</Badge> : null}
            </span>
            {row.status === 'Proposed' && row.proposalReason ? <span className="cell-sub trend-reason" title={row.proposalReason}>{row.proposedByAgent ?? 'Trợ lý AI'}: {row.proposalReason}</span> : null}
          </div>
        </div>
      </td>
      <td className="align-r">
        {row.score != null ? <Badge tone={scoreTone(row.score)} className="trend-score">{row.score}</Badge> : <span className="dot-empty">·</span>}
        {row.rising ? <span className="cell-sub trend-up">Đang lên</span> : null}
      </td>
      <td className="align-r">
        {row.supplierPrice != null && row.ebayPrice != null ? (
          <>
            <span className="trend-price">{money(row.supplierPrice)} <span aria-hidden="true">→</span><span className="sr-only">bán trên eBay</span> <strong>{money(row.ebayPrice)}</strong></span>
            {row.supplierPriceAt ? (
              <span className="cell-sub" title="Giá nguồn tại thời điểm máy chủ lấy; hàng Amazon đã có ASIN được cập nhật mỗi ngày.">
                {priceChange(row.supplierPrice, row.supplierPreviousPrice)}giá lúc {dayTime(row.supplierPriceAt)}
              </span>
            ) : null}
          </>
        ) : row.ebayPrice != null ? (
          <><strong>{money(row.ebayPrice)}</strong><span className="cell-sub">giá eBay</span></>
        ) : null}
      </td>
      <td className="align-r">
        {row.profit != null ? <strong className={row.profit < 0 ? 'trend-loss' : undefined}>{money(row.profit)}</strong> : null}
        {row.roiPercent != null ? <span className="cell-sub">ROI {whole(row.roiPercent)}%</span> : null}
      </td>
      <td className="align-r" title={row.competition != null ? `Cạnh tranh: ${row.competition} listing cùng sản phẩm` : undefined}>
        {row.sales != null ? <strong>{whole(row.sales)}{row.salesWindowDays ? <span className="trend-unit"> / {salesWindowLabel(row.salesWindowDays)}</span> : null}</strong> : null}
        {row.sales7d != null ? <span className="cell-sub">7 ngày: {whole(row.sales7d)}</span>
          : row.sellThroughPercent != null ? <span className="cell-sub">sell-through {whole(row.sellThroughPercent)}%</span>
          : row.totalSold != null ? <span className="cell-sub">tổng {whole(row.totalSold)}</span> : null}
      </td>
      <td title={originLabel(row)}>
        <span className="trend-origin">{ORIGIN_SHORT[row.origin] ?? row.origin}{row.isFire ? <Badge tone="attention" className="trend-fire">Hot</Badge> : null}</span>
        <span className="cell-sub">{row.origin === 'ZikKeyword' && row.originKeyword ? `"${row.originKeyword}" · ` : ''}thấy {dayMonth(row.lastSeenAt)}{row.timesSeen > 1 ? ` · ${row.timesSeen} lần` : ''}{row.status !== 'New' && row.statusChangedAt ? ` · đổi ${timeAgo(row.statusChangedAt, now)}` : ''}</span>
      </td>
      <td className="sticky-r trend-actions-cell">
        <div className="trend-actions">
          {row.status === 'Imported' ? (
            row.sourceProductId ? <Button size="sm" variant="secondary" onClick={() => onOpenSource(row.sourceProductId!)}>Xem nguồn</Button> : <Badge tone="success">Đã nhập</Badge>
          ) : (
            <>
              {hasSupplier ? <AnchorButton size="sm" variant="secondary" href={row.supplierUrl!} target="_blank" rel="noopener noreferrer">{openLabel}</AnchorButton>
                : keywords ? <AnchorButton size="sm" variant="secondary" href={amazonSearchUrl(keywords)} target="_blank" rel="noopener noreferrer">Tìm Amazon</AnchorButton> : null}
              {row.status === 'Proposed' ? (
                canReview ? (
                  <>
                    <Button size="sm" variant="plain" disabled={busy} onClick={() => onReview(true)}>Duyệt</Button>
                    <Button size="sm" variant="plain" disabled={busy} onClick={() => onReview(false)}>Từ chối</Button>
                  </>
                ) : <Badge tone="info">Chờ duyệt</Badge>
              ) : row.status === 'New' ? (
                <>
                  <Button size="sm" variant="plain" disabled={busy} onClick={() => onStatus('Shortlisted')}>Chọn</Button>
                  <Button size="sm" variant="plain" disabled={busy} onClick={() => onStatus('Dismissed')}>Bỏ qua</Button>
                </>
              ) : (
                <>
                  {row.status === 'Shortlisted' && row.importQueued
                    ? <Badge tone="info" title="Extension Chrome của người bấm Chọn sẽ mở trang nguồn và nhập vào Kho nguồn (bật trong popup extension).">Chờ nhập kho</Badge>
                    : null}
                  <Button size="sm" variant="plain" disabled={busy} onClick={() => onStatus('New')}>{row.status === 'Dismissed' ? 'Khôi phục' : 'Bỏ chọn'}</Button>
                </>
              )}
            </>
          )}
          <RowMenu ariaLabel={`Tra cứu ${title}`} items={menu} />
        </div>
      </td>
    </tr>
  )
}

/** "↑ $1.50 · " / "↓ $0.80 · " khi giá nguồn đổi so lần trước. */
function priceChange(price: number, previous: number | null): string {
  if (previous == null || previous === price) return ''
  return `${price > previous ? '↑' : '↓'} ${money(Math.abs(price - previous))} · `
}
