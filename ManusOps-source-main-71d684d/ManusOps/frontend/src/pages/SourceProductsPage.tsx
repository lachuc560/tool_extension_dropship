import { useEffect, useMemo, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { useToast } from '../components/Toast'
import { InfoPanel } from '../components/InfoPanel'
import { RowMenu } from '../components/RowMenu'
import { SourceIdentity } from '../components/SourceIdentity'
import { useAuth } from '../auth/AuthContext'
import { useParamState } from '../lib/useListParams'
import { money, timeAgo } from '../lib/format'
import { POD_KINDS, podKindLabel, sourceLabel, sourceOptions, useCatalog } from '../lib/catalog'
import {
  Badge, Banner, Card, CardHeader, DataTable, EmptyState, ErrorBanner, FilterChip, Filters, KpiStrip, LinkButton,
  Money, Page, PageHeader, SkeletonRows, Tabs, type TabItem, type TableColumn,
} from '../ui'
import type { PagedResult, SourceProduct } from '../types'
import './SourceProductsPage.css'

// URL có thể chứa số lẻ, Infinity hoặc giá trị vượt kiểu int của API.
function pagingInteger(raw: string, fallback: number, min: number, max: number) {
  const value = raw.trim() ? Number(raw) : fallback
  return Number.isFinite(value) ? Math.min(max, Math.max(min, Math.trunc(value))) : fallback
}

export function SourceProductsPage() {
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const canViewFinance = user?.role !== 'Employee'
  const { channel, base, label } = useCatalog()
  const toast = useToast()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [pageParam, setPageParam] = useParamState('page', '1')
  const [sizeParam] = useParamState('pageSize', '50')
  const [, setParams] = useSearchParams()
  const page = pagingInteger(pageParam, 1, 1, 2147483647)
  const pageSize = pagingInteger(sizeParam, 50, 10, 200)
  const [sort, setSort] = useState('updatedAt')
  const [dir, setDir] = useState<'asc' | 'desc'>('desc')
  const [source, setSource] = useState('')
  const [search, setSearch] = useState('')
  const [stage, setStage] = useState('')
  const [podKind, setPodKind] = useState('')
  // Lọc theo người nhập ('me' = tôi) vì nhiều nhân viên crawl chung một kho.
  const [importer, setImporter] = useState('')
  const filters = JSON.stringify([channel, source, search, stage, podKind, importer])
  const previousFilters = useRef(filters)
  useEffect(() => {
    if (filters !== previousFilters.current) { previousFilters.current = filters; setPageParam('1') }
  }, [filters, setPageParam])
  const sources = useQuery({
    queryKey: ['source-products', channel, source, search, page, pageSize, sort, dir],
    queryFn: () => apiFetch<PagedResult<SourceProduct>>(`/api/source-products?${new URLSearchParams({ channel, source, search, page: String(page), pageSize: String(pageSize), sort, dir })}`),
  })
  const convert = useMutation({
    mutationFn: (id: string) => apiFetch<{ productId: string }>(`/api/source-products/${id}/convert`, { method: 'POST' }),
    onSuccess: async (result) => {
      toast.show('Đã tạo sản phẩm nội bộ từ snapshot crawl.')
      await queryClient.invalidateQueries({ queryKey: ['source-products'] })
      await queryClient.invalidateQueries({ queryKey: ['products'] })
      navigate(`${base}/products/${result.productId}`)
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể chuyển snapshot thành sản phẩm.', 'error'),
  })

  const rows = sources.data?.items ?? []
  const filtered = useMemo(() => {
    const items = sources.data?.items ?? []
    return items.filter((item) => {
      if (stage === 'pending' && item.productId) return false
      if (stage === 'converted' && !item.productId) return false
      if (podKind && item.podKind !== podKind) return false
      if (importer && item.importedByUserId !== (importer === 'me' ? user?.id : importer)) return false
      return true
    })
  }, [sources.data, stage, podKind, importer, user?.id])
  const importers = useMemo(() => {
    const byId = new Map<string, string>()
    for (const item of sources.data?.items ?? []) if (!byId.has(item.importedByUserId)) byId.set(item.importedByUserId, item.importedByName ?? 'Không rõ tên')
    return [...byId].filter(([id]) => id !== user?.id).map(([id, label]) => ({ id, label }))
  }, [sources.data, user?.id])
  const pending = rows.filter((item) => !item.productId).length
  const converted = rows.length - pending
  const pod = channel === 'Pod'

  const tabItems: TabItem[] = [
    { id: '', label: 'Tất cả', count: rows.length },
    { id: 'pending', label: 'Chưa tạo sản phẩm', count: pending, tone: pending > 0 ? 'warning' : 'default' },
    { id: 'converted', label: 'Đã vào kho', count: converted },
  ]

  const sourceColumns: TableColumn<SourceProduct>[] = [
    { key: 'title', label: 'Sản phẩm nguồn', sort: (item) => item.title },
    { key: 'source', label: 'Nguồn' },
    { key: 'importer', label: 'Người nhập' },
    ...(canViewFinance ? [{ key: 'salePrice', label: 'Giá lúc thu thập', align: 'right' as const, sort: (item: SourceProduct) => item.price ?? null }] : []),
    { key: 'status', label: 'Trạng thái' },
    { key: 'menu', label: '', width: 44, sticky: 'right' as const },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'Lịch sử thu thập' }]}
        title="Lịch sử thu thập"
        info={<InfoPanel title="Hướng dẫn lịch sử crawl" sections={[
          { h: 'Snapshot đến từ đâu?', p: 'Mỗi dòng là dữ liệu gốc do Chrome Extension gửi bằng API key cá nhân. Snapshot dùng để đối chiếu và không bị AI ghi đè.' },
          { h: 'Tách riêng POD và Dropship', p: 'POD nhận Etsy, Amazon, eBay và Website. Dropship nhận AliExpress, Amazon, Walmart, Zoro, Staples và eBay. Chọn sai kho sẽ bị chặn ngay trên Extension.' },
          { h: 'Tự tạo sản phẩm', p: 'Extension mới tạo ngay một sản phẩm nháp trong kho. Nút chuyển đổi chỉ còn dành cho snapshot cũ chưa có sản phẩm.' },
        ]} />}
        subtitle={`Snapshot gốc từ Extension; sản phẩm nháp đã được tạo tự động trong kho ${label} để Cloudflare và AI xử lý.`}
        secondaryActions={<LinkButton to={`${base}/crawler`} icon="scan">Crawler</LinkButton>}
        primaryAction={canOperate ? <LinkButton to="/settings" variant="primary" icon="plus">API key</LinkButton> : null}
      />
      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem dữ liệu kho sản phẩm.</Banner> : null}

      <KpiStrip ariaLabel="Số liệu lịch sử crawl" items={[
        { label: 'Tổng snapshot', value: rows.length, icon: 'source', iconTone: 'dark' },
        { label: 'Snapshot cũ chưa chuyển', value: pending, icon: 'clock', iconTone: 'sage', tone: pending > 0 ? 'warning' : 'default' },
        { label: 'Đã vào kho sản phẩm', value: converted, icon: 'product', iconTone: 'green' },
        { label: 'Nguồn đang lọc', value: source ? sourceLabel(source) : 'Tất cả', icon: 'search', iconTone: 'dark' },
        { label: 'Kho', value: label, icon: 'store', iconTone: 'sage' },
      ]} />

      <Card flush>
        <CardHeader icon="source" iconTone="dark" title="Snapshot nguồn" count={sources.isLoading || sources.isError ? undefined : sources.data?.total ?? 0} description="Các chỉ số, bộ lọc người nhập, trạng thái và loại POD tính trên trang này." />
        <Tabs items={tabItems} value={stage} onChange={setStage} ariaLabel="Lọc theo trạng thái chuyển đổi" />
        <Filters search={{ value: search, onChange: setSearch, placeholder: 'Tìm tiêu đề hoặc mã nguồn…', label: 'Tìm snapshot nguồn' }}>
          <FilterChip label="Người nhập" options={[{ id: 'me', label: 'Tôi' }, ...importers]} selected={importer ? [importer] : []} onChange={(next) => setImporter(next.at(-1) ?? '')} />
          <AppSelect compact value={source} onChange={(event) => setSource(event.target.value)} aria-label="Lọc theo nguồn">
            <option value="">Tất cả nguồn</option>
            {sourceOptions(channel).map((option) => <option key={option} value={option}>{sourceLabel(option)}</option>)}
          </AppSelect>
          {pod ? (
            <AppSelect compact value={podKind} onChange={(event) => setPodKind(event.target.value)} aria-label="Lọc theo loại POD">
              <option value="">Tất cả loại POD</option>
              {POD_KINDS.map((kind) => <option key={kind.id} value={kind.id}>{kind.label}</option>)}
            </AppSelect>
          ) : null}
        </Filters>

        {sources.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải snapshot…" /> : null}
        {sources.isError ? <ErrorBanner message="Không tải được lịch sử crawl. Dữ liệu đã nhập không bị thay đổi." onRetry={() => void sources.refetch()} /> : null}
        {!sources.isLoading && !sources.isError && rows.length === 0 ? (
          <EmptyState
            icon="source"
            title="Chưa có dữ liệu crawl"
            description={`Cài Chrome Extension, chọn kho ${label}, mở trang sản phẩm rồi bấm Nhập vào kho. Hệ thống không tự đăng eBay.`}
            action={<LinkButton to={`${base}/crawler`} size="sm">Xem hướng dẫn crawl</LinkButton>}
          />
        ) : null}
        {!sources.isLoading && rows.length > 0 && filtered.length === 0 ? (
          <EmptyState icon="search" title="Không có dữ liệu phù hợp bộ lọc" description="Thử đổi từ khóa hoặc bỏ bớt bộ lọc đang chọn." compact />
        ) : null}

        {!sources.isLoading && !sources.isError && (sources.data?.total ?? 0) > 0 ? (
          <DataTable
            server={{ page, pageSize, total: sources.data?.total ?? 0, onPageChange: next => setPageParam(String(next)),
              onPageSizeChange: size => setParams(previous => { const next = new URLSearchParams(previous); next.set('pageSize', String(size)); next.set('page', '1'); return next }, { replace: true }), sort: { key: sort, dir },
              onSortChange: (key, direction) => { setSort(key); setDir(direction); setPageParam('1') },
            }}
            columns={sourceColumns}
            rows={filtered}
            rowHeight="lg"
            renderRow={(item) => (
              <tr key={item.id}>
                <td>
                  <div className="prod-title">
                    {item.images[0] ? <img src={item.images[0]} alt="" /> : <div className="src-thumb" />}
                    <div>
                      <Link to={`${base}/source-products/${item.id}`}>{item.title}</Link>
                      <div className="cell-sub">ID {item.sourceProductId} · {timeAgo(item.updatedAt)}</div>
                    </div>
                  </div>
                </td>
                <td><SourceIdentity source={item.source} />{pod && item.podKind && item.podKind !== 'None' ? <span className="cell-sub">{podKindLabel(item.podKind)}</span> : null}</td>
                <td>{item.importedByName ?? <span className="cell-sub">Không rõ</span>}</td>
                {canViewFinance ? <td className="align-r"><Money amount={item.price}>{money(item.price, item.currency)}</Money></td> : null}
                <td><Badge tone={item.productId ? 'success' : 'warning'}>{item.productId ? 'Đã vào kho' : 'Chưa tạo sản phẩm'}</Badge></td>
                <td className="sticky-r">
                  <RowMenu
                    ariaLabel={`Thao tác với ${item.title}`}
                    items={[
                      { label: 'Xem snapshot', onClick: () => navigate(`${base}/source-products/${item.id}`) },
                      item.productId
                        ? { label: 'Mở sản phẩm', onClick: () => navigate(`${base}/products/${item.productId}`) }
                        : canOperate ? { label: 'Tạo sản phẩm', onClick: () => convert.mutate(item.id) } : null,
                    ].filter((action): action is { label: string; onClick: () => void } => action !== null)}
                  />
                </td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </Page>
  )
}
