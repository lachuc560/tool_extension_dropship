import { useEffect, useState } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { money, timeAgo } from '../lib/format'
import {
  HEAT_LABEL, HEAT_TONE, RESEARCH_STATUS_LABEL, SELLER_SOURCE_LABEL, ebayStoreUrl, growth, whole,
  type AddResult, type ResearchOverview, type ResearchSeller, type ResearchSellerPage, type ResearchStatus,
} from '../lib/trending'
import { Badge, Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, Filters, SkeletonRows, Tabs, type TableColumn } from '../ui'
import { AddLinesDrawer } from './AddLinesDrawer'
import { errorText, scoreTone, signedPercent, type GoTo } from './trendingShared'

type SellerTab = 'Active' | 'Paused' | 'Rejected'

/** Tab "Seller": shop eBay đang theo dõi bằng ZIK Competitor Research — bán 30 ngày, sell-through, có dropship Amazon không. */
export function TrendingSellers({ now, go }: { now: number; go: GoTo }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [tab, setTab] = useState<SellerTab>('Active')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(50)
  const [sort, setSort] = useState('score')
  const [dir, setDir] = useState<'asc' | 'desc'>('desc')
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [adding, setAdding] = useState(false)
  useEffect(() => {
    const timer = window.setTimeout(() => { setSearch(searchInput); setPage(1) }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const params = new URLSearchParams({ status: tab, sort, dir, page: String(page), pageSize: String(pageSize) })
  if (search.trim()) params.set('search', search.trim())
  const list = useQuery({
    queryKey: ['research', 'sellers', params.toString()],
    queryFn: () => apiFetch<ResearchSellerPage>(`/api/trending/research/sellers?${params}`),
    placeholderData: keepPreviousData,
  })
  const overview = useQuery({ queryKey: ['research', 'overview'], queryFn: () => apiFetch<ResearchOverview>('/api/trending/research/overview') })
  const canReview = overview.data?.canReview ?? false
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['research'] })

  const add = useMutation({
    mutationFn: (text: string) => apiFetch<AddResult>('/api/trending/research/sellers', { method: 'POST', body: JSON.stringify({ text }) }),
    onSuccess: async (result) => {
      toast.show(`Đã thêm ${result.added} seller${result.existing ? `, ${result.existing} đã theo dõi` : ''}${result.invalid ? `, bỏ ${result.invalid} tên không hợp lệ` : ''}.`)
      setAdding(false)
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không thêm được seller.'), 'error'),
  })
  const run = useMutation({
    mutationFn: (id: string) => apiFetch(`/api/trending/research/sellers/${id}/run`, { method: 'POST' }),
    onSuccess: async () => { toast.show('Đã đưa seller lên đầu hàng quét.'); await refresh() },
    onError: (error) => toast.show(errorText(error, 'Không xếp được lượt quét.'), 'error'),
  })
  const setStatus = useMutation({
    mutationFn: ({ id, status }: { id: string; status: ResearchStatus }) =>
      apiFetch('/api/trending/research/sellers/status', { method: 'POST', body: JSON.stringify({ ids: [id], status }) }),
    onSuccess: async (_, { status }) => { toast.show(`Đã chuyển sang ${RESEARCH_STATUS_LABEL[status]}.`); await refresh() },
    onError: (error) => toast.show(errorText(error, 'Không đổi được trạng thái.'), 'error'),
  })

  const rows = list.data?.items ?? []
  const columns: TableColumn<ResearchSeller>[] = [
    { key: 'name', label: 'Người bán', sort: (s) => s.sellerName },
    { key: 'score', label: 'Điểm', align: 'right', width: 72, sort: (s) => s.score },
    { key: 'sold', label: 'Bán 30 ngày', align: 'right', width: 120, sort: (s) => s.quantitySold },
    { key: 'sellthrough', label: 'Sell-through', align: 'right', width: 104, sort: (s) => s.sellThroughPercent },
    { key: 'listings', label: 'Listing', align: 'right', width: 96 },
    { key: 'price', label: 'Giá TB', align: 'right', width: 84 },
    { key: 'lastRun', label: 'Quét gần nhất', width: 128, sort: (s) => s.lastRunAt },
    { key: 'actions', label: '', width: 170, sticky: 'right' },
  ]

  return (
    <>
      <Card flush className="trend-card">
        <CardHeader icon="store" iconTone="dark" title="Seller đang theo dõi" count={list.data?.total}
          description="Seller nóng của ZIK, seller nổi trong keyword nóng, thêm tay hoặc agent đề xuất. Máy chủ quét lại 3–10 ngày một lần."
          actions={<Button size="sm" variant="primary" icon="plus" onClick={() => setAdding(true)}>Thêm seller</Button>} />
        <Tabs items={(['Active', 'Paused', 'Rejected'] as SellerTab[]).map((id) => ({ id, label: RESEARCH_STATUS_LABEL[id] }))} value={tab}
          onChange={(next) => { setTab(next); setPage(1) }} ariaLabel="Lọc seller theo trạng thái" />
        <Filters search={{ value: searchInput, onChange: setSearchInput, placeholder: 'Tìm tên shop…', label: 'Tìm seller' }} />
        {list.isLoading ? <SkeletonRows rows={6} label="Đang tải seller…" /> : null}
        {list.isError ? <ErrorBanner message="Không tải được danh sách seller." onRetry={() => void list.refetch()} /> : null}
        {!list.isLoading && !list.isError && rows.length === 0 ? (
          <EmptyState compact icon="store" title={search ? 'Không có seller hợp bộ lọc' : 'Chưa có seller'}
            description="Seller tự vào danh sách sau lượt đồng bộ ZIK và khi keyword nóng có shop bán ≥100. Có thể thêm tay tên shop eBay."
            action={<Button size="sm" icon="plus" onClick={() => setAdding(true)}>Thêm seller</Button>} />
        ) : null}
        {!list.isLoading && !list.isError && rows.length > 0 ? (
          <DataTable columns={columns} rows={rows} caption="Seller eBay đang theo dõi"
            server={{
              page, pageSize, total: list.data?.total ?? 0,
              onPageChange: setPage,
              onPageSizeChange: (size) => { setPageSize(size); setPage(1) },
              sort: { key: sort, dir },
              onSortChange: (key, direction) => { setSort(key); setDir(key === sort ? direction : key === 'name' ? 'asc' : 'desc'); setPage(1) },
            }}
            renderRow={(s) => {
              const g = growth(s.quantitySold, s.previousQuantitySold)
              return (
                <tr key={s.id}>
                  <td>
                    <button type="button" className="trend-link trend-rank__kw" onClick={() => go('products', { seller: s.sellerName })}>{s.sellerName}</button>
                    <span className="cell-sub">
                      {s.status === 'Active' ? <Badge tone={HEAT_TONE[s.heat]}>{HEAT_LABEL[s.heat]}</Badge> : null}
                      {s.isAmazonDropship ? <> <Badge tone="attention">Dropship Amazon</Badge></> : null}
                      {s.isWalmartDropship ? <> <Badge tone="attention">Walmart</Badge></> : null}
                      {' '}{SELLER_SOURCE_LABEL[s.source]}{s.countryCode ? ` · ${s.countryCode}` : ''}{s.itemCount ? ` · ${s.itemCount} sản phẩm đã lưu` : ''}
                    </span>
                  </td>
                  <td className="align-r">{s.score != null ? <Badge tone={scoreTone(s.score)} className="trend-score">{s.score}</Badge> : <span className="dot-empty">·</span>}</td>
                  <td className="align-r">{s.quantitySold != null ? <><strong>{whole(s.quantitySold)}</strong>{g != null ? <span className={`cell-sub ${g >= 0 ? 'trend-up' : 'trend-down'}`}>{signedPercent(g)}</span> : s.totalEarnings != null ? <span className="cell-sub">{money(s.totalEarnings)}</span> : null}</> : <span className="dot-empty">·</span>}</td>
                  <td className="align-r">{s.sellThroughPercent != null ? `${whole(s.sellThroughPercent)}%` : <span className="dot-empty">·</span>}</td>
                  <td className="align-r">{s.activeListings != null ? whole(s.activeListings) : <span className="dot-empty">·</span>}</td>
                  <td className="align-r">{s.averagePrice != null ? money(s.averagePrice) : <span className="dot-empty">·</span>}</td>
                  <td><span>{s.lastRunAt ? timeAgo(s.lastRunAt, now) : 'Chưa quét'}</span><span className="cell-sub" title={s.lastError ?? undefined}>{s.lastError ? 'Lỗi lần trước' : `${s.runCount} lượt`}</span></td>
                  <td className="sticky-r">
                    <div className="trend-actions">
                      <Button size="sm" variant="plain" onClick={() => go('products', { seller: s.sellerName })}>Sản phẩm</Button>
                      <RowMenu ariaLabel={`Thao tác ${s.sellerName}`} items={[
                        { label: 'Quét ngay', onClick: () => run.mutate(s.id) },
                        { label: 'Mở shop trên eBay', onClick: () => window.open(ebayStoreUrl(s.sellerName), '_blank', 'noopener') },
                        ...(canReview ? [
                          s.status === 'Active' ? { label: 'Tạm dừng theo dõi', onClick: () => setStatus.mutate({ id: s.id, status: 'Paused' }) } : { label: 'Theo dõi lại', onClick: () => setStatus.mutate({ id: s.id, status: 'Active' }) },
                          ...(s.status !== 'Rejected' ? [{ label: 'Bỏ khỏi danh sách', onClick: () => setStatus.mutate({ id: s.id, status: 'Rejected' }) }] : []),
                        ] : []),
                      ]} />
                    </div>
                  </td>
                </tr>
              )
            }} />
        ) : null}
      </Card>
      <AddLinesDrawer open={adding} onClose={() => setAdding(false)} busy={add.isPending} onSubmit={(text) => add.mutate(text)}
        title="Thêm seller" label="Tên shop eBay (mỗi dòng một tên)" placeholder={'greatstar_official_store\nvaluestorellc'}
        hint="Tên người bán đúng như trên eBay (phần sau ebay.com/usr/). Máy chủ quét shop bằng ZIK Competitor Research, không tốn lượt." />
    </>
  )
}
