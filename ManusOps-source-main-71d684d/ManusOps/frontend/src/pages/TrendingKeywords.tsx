import { useEffect, useRef, useState } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { money, timeAgo } from '../lib/format'
import { useParamState } from '../lib/useListParams'
import {
  HEAT_LABEL, HEAT_TONE, KEYWORD_SOURCE_LABEL, RESEARCH_STATUS_LABEL, amazonSearchUrl, growth, keywordSales, lookupLinks, whole,
  type AddResult, type KeywordSource, type ResearchEngine, type ResearchKeyword, type ResearchKeywordPage, type ResearchOverview,
} from '../lib/trending'
import { Badge, BulkBar, Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, Filters, SkeletonRows, Tabs, type TabItem, type TableColumn } from '../ui'
import { AddLinesDrawer } from './AddLinesDrawer'
import { KeywordDrawer } from './KeywordDrawer'
import { ResearchSettingsDrawer } from './ResearchSettingsDrawer'
import { dayTime, errorText, scoreTone, signedPercent, type GoTo } from './trendingShared'

type HeatTab = 'Hot' | 'Warm' | 'Cold' | 'New' | 'Paused' | 'Rejected' | 'Proposed' | 'all'
const HEAT_TABS: HeatTab[] = ['Hot', 'Warm', 'Cold', 'New', 'Proposed', 'Paused', 'Rejected', 'all']
const TAB_LABEL: Record<HeatTab, string> = { Hot: 'Nóng', Warm: 'Ấm', Cold: 'Nguội', New: 'Chưa quét', Proposed: 'Chờ duyệt', Paused: 'Tạm dừng', Rejected: 'Đã bỏ', all: 'Tất cả' }

/** Tab "Keyword": kho keyword máy chủ quét liên tục — xếp theo điểm, thêm tay, quét ngay, tạm dừng / bỏ / duyệt keyword agent. */
export function TrendingKeywords({ now, go, canEditSettings }: { now: number; go: GoTo; canEditSettings: boolean }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [tabParam, setTabParam] = useParamState('heat', 'Hot')
  const tab: HeatTab = (HEAT_TABS as string[]).includes(tabParam) ? tabParam as HeatTab : 'Hot'
  const [pageParam, setPageParam] = useParamState('page', '1')
  const page = Math.max(1, Math.trunc(Number(pageParam)) || 1)
  const [pageSize, setPageSize] = useState(50)
  const [sort, setSort] = useState('score')
  const [dir, setDir] = useState<'asc' | 'desc'>('desc')
  const [source, setSource] = useState<KeywordSource | ''>('')
  const [risingOnly, setRisingOnly] = useState(false)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [openId, setOpenId] = useState<string | null>(null)
  const [adding, setAdding] = useState(false)
  const [settingsOpen, setSettingsOpen] = useState(false)
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(searchInput), 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])
  const filterKey = JSON.stringify([tab, source, risingOnly, search, sort, dir, pageSize])
  const previous = useRef(filterKey)
  useEffect(() => {
    if (filterKey !== previous.current) {
      previous.current = filterKey
      setSelected(new Set())
      if (pageParam !== '1') setPageParam('1')
    }
  }, [filterKey, pageParam, setPageParam])

  const params = new URLSearchParams({ sort, dir, page: String(page), pageSize: String(pageSize) })
  if (tab === 'Hot' || tab === 'Warm' || tab === 'Cold' || tab === 'New') params.set('heat', tab)
  if (tab === 'Paused' || tab === 'Rejected' || tab === 'Proposed') params.set('status', tab)
  if (source) params.set('source', source)
  if (risingOnly) params.set('rising', 'true')
  if (search.trim()) params.set('search', search.trim())
  const list = useQuery({
    queryKey: ['research', 'keywords', params.toString()],
    queryFn: () => apiFetch<ResearchKeywordPage>(`/api/trending/research/keywords?${params}`),
    placeholderData: keepPreviousData,
  })
  // Quyền duyệt lấy từ tổng quan (đã có trong cache khi đi từ tab đầu).
  const overview = useQuery({ queryKey: ['research', 'overview'], queryFn: () => apiFetch<ResearchOverview>('/api/trending/research/overview') })
  const canReview = overview.data?.canReview ?? false
  const engine = overview.data?.engine

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['research'] })
  const add = useMutation({
    mutationFn: (text: string) => apiFetch<AddResult>('/api/trending/research/keywords', { method: 'POST', body: JSON.stringify({ text }) }),
    onSuccess: async (result) => {
      toast.show(`Đã thêm ${result.added} keyword${result.existing ? `, ${result.existing} đã có (đưa lên đầu hàng)` : ''}${result.invalid ? `, bỏ ${result.invalid} dòng không hợp lệ` : ''}.`)
      setAdding(false)
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không thêm được keyword.'), 'error'),
  })
  const run = useMutation({
    mutationFn: ({ id, terapeak }: { id: string; terapeak: boolean }) => apiFetch(`/api/trending/research/keywords/${id}/run`, { method: 'POST', body: JSON.stringify({ terapeak }) }),
    onSuccess: async (_, { terapeak }) => { toast.show(terapeak ? 'Đã xếp quét ZIK + nhờ agent tra Terapeak.' : 'Đã đưa lên đầu hàng quét.'); await refresh() },
    onError: (error) => toast.show(errorText(error, 'Không xếp được lượt quét.'), 'error'),
  })
  const setStatus = useMutation({
    mutationFn: ({ ids, status }: { ids: string[]; status: 'Active' | 'Paused' | 'Rejected' }) =>
      apiFetch<{ updated: number }>('/api/trending/research/keywords/status', { method: 'POST', body: JSON.stringify({ ids, status }) }),
    onSuccess: async (result, { status }) => {
      toast.show(`Đã chuyển ${result.updated} keyword sang ${RESEARCH_STATUS_LABEL[status]}.`)
      setSelected(new Set())
      await refresh()
    },
    onError: (error) => toast.show(errorText(error, 'Không đổi được trạng thái keyword.'), 'error'),
  })

  const counts = list.data?.counts
  const rows = list.data?.items ?? []
  const allChecked = rows.length > 0 && rows.every((row) => selected.has(row.id))
  const countFor = (id: HeatTab): number | null | undefined => {
    if (id === 'all') return undefined // tab "Tất cả" không có số đếm riêng
    if (!counts) return null
    const map: Record<Exclude<HeatTab, 'all'>, number> = { Hot: counts.hot, Warm: counts.warm, Cold: counts.cold, New: counts.new, Proposed: counts.proposed, Paused: counts.paused, Rejected: counts.rejected }
    return map[id]
  }
  const tabs: TabItem<HeatTab>[] = HEAT_TABS
    .filter((id) => id !== 'Proposed' || (counts?.proposed ?? 0) > 0 || tab === 'Proposed')
    .map((id) => ({ id, label: TAB_LABEL[id], count: countFor(id), tone: id === 'Hot' && (counts?.hot ?? 0) > 0 ? 'critical' : id === 'Proposed' && (counts?.proposed ?? 0) > 0 ? 'info' : 'default' }))

  const columns: TableColumn<ResearchKeyword>[] = [
    ...(canReview ? [{ key: 'check', width: 36, header: <input type="checkbox" className="row-check" checked={allChecked} onChange={() => setSelected(allChecked ? new Set() : new Set(rows.map((r) => r.id)))} aria-label="Chọn tất cả keyword trên trang" /> }] : []),
    { key: 'keyword', label: 'Keyword', sort: (r) => r.keyword },
    { key: 'score', label: 'Điểm', align: 'right', width: 72, sort: (r) => r.score },
    { key: 'terapeak', label: 'Bán 90 ngày', align: 'right', width: 120, sort: (r) => r.terapeakSold },
    { key: 'zik', label: 'Bán (ZIK)', align: 'right', width: 110, sort: (r) => r.zikSales },
    { key: 'sellthrough', label: 'Sell-through', align: 'right', width: 104, sort: (r) => r.terapeakSellThroughPercent },
    { key: 'price', label: 'Giá TB', align: 'right', width: 88, sort: (r) => r.terapeakAveragePrice ?? r.zikAveragePrice },
    { key: 'lastRun', label: 'Quét gần nhất', width: 132, sort: (r) => r.lastRunAt },
    { key: 'actions', label: '', width: 150, sticky: 'right' },
  ]

  return (
    <>
      <Card flush className="trend-card">
        <CardHeader icon="search" iconTone="dark" title="Kho keyword" count={list.data?.total}
          description={engine ? `${engineState(engine)}: ${whole(engine.callsToday)}/${whole(engine.dailyCap)} lệnh hôm nay · nhịp ${engine.intervalSeconds} giây · ${whole(engine.dueKeywords)} keyword đang chờ.` : 'Máy chủ quét liên tục theo nhiệt: nóng 2 ngày, ấm 7 ngày, nguội 21 ngày một lần.'}
          actions={
            <>
              {canEditSettings ? <Button size="sm" variant="plain" icon="settings" onClick={() => setSettingsOpen(true)}>Cài đặt quét</Button> : null}
              <Button size="sm" variant="primary" icon="plus" onClick={() => setAdding(true)}>Thêm keyword</Button>
            </>
          } />
        <Tabs items={tabs} value={tab} onChange={(next) => setTabParam(next)} ariaLabel="Lọc keyword theo nhiệt / trạng thái" />
        <Filters search={{ value: searchInput, onChange: setSearchInput, placeholder: 'Tìm keyword…', label: 'Tìm keyword' }}>
          <AppSelect compact value={source} onChange={(event) => setSource(event.target.value as KeywordSource | '')} aria-label="Lọc theo nguồn keyword">
            <option value="">Mọi nguồn</option>
            {(Object.keys(KEYWORD_SOURCE_LABEL) as KeywordSource[]).map((id) => <option key={id} value={id}>{KEYWORD_SOURCE_LABEL[id]}</option>)}
          </AppSelect>
          <label className="trend-check"><input type="checkbox" checked={risingOnly} onChange={(event) => setRisingOnly(event.target.checked)} /> Đang lên</label>
        </Filters>

        {list.isLoading ? <SkeletonRows rows={8} label="Đang tải kho keyword…" /> : null}
        {list.isError ? <ErrorBanner message="Không tải được kho keyword." onRetry={() => void list.refetch()} /> : null}
        {!list.isLoading && !list.isError && rows.length === 0 ? (
          <EmptyState icon="search" compact title={search || source || risingOnly ? 'Không có keyword hợp bộ lọc' : `Chưa có keyword ${TAB_LABEL[tab].toLowerCase()}`}
            description={tab === 'Hot' ? 'Keyword thành "nóng" khi đạt 70 điểm. Máy chủ đang quét — hoặc thêm keyword tay.' : 'Thêm keyword tay hoặc chờ máy chủ nạp từ ZIK / kho sản phẩm.'}
            action={<Button size="sm" icon="plus" onClick={() => setAdding(true)}>Thêm keyword</Button>} />
        ) : null}
        {!list.isLoading && !list.isError && rows.length > 0 ? (
          <DataTable columns={columns} rows={rows} caption="Kho keyword nghiên cứu"
            server={{
              page, pageSize, total: list.data?.total ?? 0,
              onPageChange: (next) => { setSelected(new Set()); setPageParam(String(next)) },
              onPageSizeChange: setPageSize,
              sort: { key: sort, dir },
              onSortChange: (key, direction) => { setSort(key); setDir(key === sort ? direction : key === 'keyword' ? 'asc' : 'desc') },
            }}
            renderRow={(row) => (
              <KeywordRow key={row.id} row={row} now={now} canReview={canReview} checked={selected.has(row.id)}
                onToggle={() => setSelected((current) => { const next = new Set(current); if (next.has(row.id)) next.delete(row.id); else next.add(row.id); return next })}
                onOpen={() => setOpenId(row.id)}
                onRun={(terapeak) => run.mutate({ id: row.id, terapeak })}
                onStatus={(status) => setStatus.mutate({ ids: [row.id], status })}
                onProducts={() => go('products', { keyword: row.id, keywordName: row.keyword })} />
            )} />
        ) : null}
      </Card>

      {selected.size > 0 && canReview ? (
        <BulkBar count={selected.size} noun="keyword" onClear={() => setSelected(new Set())}>
          {tab !== 'Paused' && tab !== 'Rejected' && tab !== 'Proposed' ? <Button size="sm" disabled={setStatus.isPending} onClick={() => setStatus.mutate({ ids: [...selected], status: 'Paused' })}>Tạm dừng</Button> : null}
          {tab !== 'Rejected' ? <Button size="sm" disabled={setStatus.isPending} onClick={() => setStatus.mutate({ ids: [...selected], status: 'Rejected' })}>{tab === 'Proposed' ? 'Từ chối' : 'Bỏ'}</Button> : null}
          {tab === 'Paused' || tab === 'Rejected' || tab === 'Proposed' ? <Button size="sm" disabled={setStatus.isPending} onClick={() => setStatus.mutate({ ids: [...selected], status: 'Active' })}>{tab === 'Proposed' ? 'Duyệt' : 'Bật lại'}</Button> : null}
        </BulkBar>
      ) : null}

      <AddLinesDrawer open={adding} onClose={() => setAdding(false)} busy={add.isPending} onSubmit={(text) => add.mutate(text)}
        title="Thêm keyword" label="Keyword (mỗi dòng một keyword, tối đa 500)"
        placeholder={'insulated tumbler 40 oz\npacking cubes set\nsunset projection lamp'}
        hint="Keyword tiếng Anh như người mua gõ trên eBay. Tránh tên thương hiệu VeRO. Keyword đã có sẽ được đưa lên đầu hàng quét." />
      <KeywordDrawer id={openId} onClose={() => setOpenId(null)} go={go} canReview={canReview} />
      {canEditSettings ? <ResearchSettingsDrawer open={settingsOpen} onClose={() => setSettingsOpen(false)} /> : null}
    </>
  )
}

function KeywordRow({ row, now, canReview, checked, onToggle, onOpen, onRun, onStatus, onProducts }: {
  row: ResearchKeyword
  now: number
  canReview: boolean
  checked: boolean
  onToggle: () => void
  onOpen: () => void
  onRun: (terapeak: boolean) => void
  onStatus: (status: 'Active' | 'Paused' | 'Rejected') => void
  onProducts: () => void
}) {
  const zikGrowth = growth(row.zikSales, row.zikPreviousSales)
  const tpGrowth = growth(row.terapeakSold, row.terapeakPreviousSold)
  const links = lookupLinks(row.keyword)
  const sales = keywordSales(row)
  // Máy chủ chỉ cho "Quét ngay" keyword đang quét, hoặc đang tạm dừng nếu là người duyệt (bật lại luôn).
  const canRun = row.status === 'Active' || (row.status === 'Paused' && canReview)
  const menu = [
    ...(canRun ? [{ label: 'Quét ngay + tra Terapeak', onClick: () => onRun(true) }] : []),
    { label: 'Xem sản phẩm của keyword', onClick: onProducts },
    ...links.slice(0, 2).map((link) => ({ label: link.label, onClick: () => window.open(link.url, '_blank', 'noopener') })),
    { label: 'Tìm trên Amazon', onClick: () => window.open(amazonSearchUrl(row.keyword), '_blank', 'noopener') },
    ...(canReview ? [
      ...(row.status === 'Active' ? [{ label: 'Tạm dừng', onClick: () => onStatus('Paused') }] : [{ label: row.status === 'Proposed' ? 'Duyệt (bắt đầu quét)' : 'Bật lại', onClick: () => onStatus('Active') }]),
      ...(row.status !== 'Rejected' ? [{ label: row.status === 'Proposed' ? 'Từ chối' : 'Bỏ khỏi kho', onClick: () => onStatus('Rejected') }] : []),
    ] : []),
  ]
  return (
    <tr className={checked ? 'is-selected' : ''}>
      {canReview ? <td><input type="checkbox" className="row-check" checked={checked} onChange={onToggle} aria-label={`Chọn ${row.keyword}`} /></td> : null}
      <td>
        <button type="button" className="trend-link trend-rank__kw" onClick={onOpen}>{row.keyword}</button>
        <span className="cell-sub">
          {row.status === 'Active' ? <Badge tone={HEAT_TONE[row.heat]}>{HEAT_LABEL[row.heat]}</Badge> : <Badge>{RESEARCH_STATUS_LABEL[row.status]}</Badge>}
          {' '}{KEYWORD_SOURCE_LABEL[row.source]}{row.sourceDetail ? ` · ${row.sourceDetail}` : ''}
        </span>
      </td>
      <td className="align-r">{row.score != null ? <Badge tone={scoreTone(row.score)} className="trend-score">{row.score}</Badge> : <span className="dot-empty">·</span>}{row.rising ? <span className="cell-sub trend-up">Đang lên</span> : null}</td>
      <td className="align-r" title={sales.label}>
        {row.terapeakSold != null ? <><strong>{whole(row.terapeakSold)}</strong>{tpGrowth != null ? <span className={`cell-sub ${tpGrowth >= 0 ? 'trend-up' : 'trend-down'}`}>{signedPercent(tpGrowth)}</span> : <span className="cell-sub">{row.terapeakSellers != null ? `${whole(row.terapeakSellers)} seller` : ''}</span>}</> : <span className="cell-sub">chưa tra</span>}
      </td>
      <td className="align-r">
        {row.zikSales != null ? <><strong>{whole(row.zikSales)}</strong>{zikGrowth != null ? <span className={`cell-sub ${zikGrowth >= 0 ? 'trend-up' : 'trend-down'}`}>{signedPercent(zikGrowth)}</span> : row.zikTotalListings != null ? <span className="cell-sub">{whole(row.zikTotalListings)} listing</span> : null}</> : <span className="dot-empty">·</span>}
      </td>
      <td className="align-r">{row.terapeakSellThroughPercent != null ? `${whole(row.terapeakSellThroughPercent)}%` : <span className="dot-empty">·</span>}</td>
      <td className="align-r">{row.terapeakAveragePrice != null ? money(row.terapeakAveragePrice) : row.zikAveragePrice != null ? money(row.zikAveragePrice) : <span className="dot-empty">·</span>}</td>
      <td>
        <span>{row.lastRunAt ? timeAgo(row.lastRunAt, now) : 'Chưa quét'}</span>
        <span className="cell-sub" title={row.lastError ?? undefined}>{row.lastError ? 'Lỗi lần trước' : `${row.runCount} lượt`}</span>
      </td>
      <td className="sticky-r">
        <div className="trend-actions">
          {canRun ? <Button size="sm" variant="plain" onClick={() => onRun(false)}>Quét ngay</Button> : null}
          <RowMenu ariaLabel={`Thao tác ${row.keyword}`} items={menu} />
        </div>
      </td>
    </tr>
  )
}

function engineState(engine: ResearchEngine) {
  if (!engine.enabled) return 'Máy chủ đang tắt quét'
  if (engine.yieldUntil) return `Nhường phiên ZIK tới ${dayTime(engine.yieldUntil)}`
  if (engine.pausedUntil) return `Tạm dừng tới ${dayTime(engine.pausedUntil)} (ZIK báo lỗi)`
  return 'Máy chủ quét liên tục'
}
