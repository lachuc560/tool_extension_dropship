import { useEffect, useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import type { AiStudioFilter, AiStudioRowPage } from '../lib/aiStudio'
import { Badge, Button, Card, CardHeader, EmptyState, ErrorBanner, SkeletonRows, Tabs, type TabItem } from '../ui'

/**
 * Danh sách sản phẩm Dropship của AI Studio (tìm, lọc, phân trang). Một sản phẩm đang mở (onSelect); khi có onToggle thì thêm ô chọn nhiều
 * (làm hàng loạt).
 */
export function AiStudioProductList({ selected, onSelect, description, checked, onToggle, onPageRows }: {
  selected: string | null
  onSelect: (id: string) => void
  description: string
  checked?: ReadonlySet<string>
  onToggle?: (id: string) => void
  onPageRows?: (ids: string[]) => void
}) {
  const [search, setSearch] = useState('')
  const [term, setTerm] = useState('')
  const [filter, setFilter] = useState<AiStudioFilter>('all')
  const [page, setPage] = useState(1)

  useEffect(() => {
    const timer = setTimeout(() => { setTerm(search.trim()); setPage(1) }, 300)
    return () => clearTimeout(timer)
  }, [search])

  const query = new URLSearchParams({ filter, page: String(page) })
  if (term) query.set('search', term)
  const list = useQuery({
    queryKey: ['ai-studio', 'products', filter, term, page],
    queryFn: () => apiFetch<AiStudioRowPage>(`/api/ai-studio/products?${query}`),
    placeholderData: keepPreviousData,
  })
  const filters: TabItem<AiStudioFilter>[] = [
    { id: 'all', label: 'Tất cả' },
    { id: 'todo', label: 'Chưa chỉnh' },
    { id: 'drafts', label: 'Có đề xuất' },
    { id: 'applied', label: 'Đã dùng AI' },
  ]
  const rows = list.data?.items ?? []
  const pages = list.data ? Math.max(1, Math.ceil(list.data.total / list.data.pageSize)) : 1
  const ids = rows.map((r) => r.id).join(',')
  useEffect(() => { onPageRows?.(ids ? ids.split(',') : []) }, [ids, onPageRows])

  return (
    <Card className="ai-studio__list">
      <CardHeader icon="product" iconTone="dark" title="Sản phẩm Dropship" count={list.data?.total} description={description} />
      <div className="ai-studio__list-tools">
        <input type="search" value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Tìm theo tên hoặc SKU" aria-label="Tìm sản phẩm" />
        <Tabs items={filters} value={filter} onChange={(next) => { setFilter(next); setPage(1) }} ariaLabel="Lọc sản phẩm AI Studio" />
      </div>
      {list.isLoading ? <SkeletonRows rows={6} label="Đang tải sản phẩm…" /> : null}
      {list.isError ? <ErrorBanner message="Không tải được danh sách sản phẩm." onRetry={() => void list.refetch()} /> : null}
      {list.data && rows.length === 0 ? (
        <EmptyState icon="inbox" compact title={term || filter !== 'all' ? 'Không có sản phẩm khớp' : 'Chưa có sản phẩm Dropship'}
          description={term || filter !== 'all' ? 'Đổi từ khóa hoặc bộ lọc.' : 'Nhập sản phẩm vào Kho nguồn để bắt đầu.'} />
      ) : null}
      {rows.length > 0 ? (
        <ul className="ai-studio__rows" aria-label="Sản phẩm">
          {rows.map((row) => (
            <li key={row.id} className={onToggle ? 'ai-studio__row-wrap' : undefined}>
              {onToggle ? (
                <input type="checkbox" className="ai-studio__check" checked={checked?.has(row.id) ?? false} onChange={() => onToggle(row.id)}
                  aria-label={`Chọn ${row.title} để làm hàng loạt`} />
              ) : null}
              <button type="button" className={`ai-studio__row${row.id === selected ? ' is-selected' : ''}`} aria-pressed={row.id === selected} onClick={() => onSelect(row.id)}>
                {row.imageUrl ? <img src={row.imageUrl} alt="" loading="lazy" /> : <span className="ai-studio__thumb" aria-hidden="true" />}
                <span className="ai-studio__row-text">
                  <span className="ai-studio__row-title">{row.title}</span>
                  <span className="cell-sub">{row.sku}</span>
                </span>
                {row.aiAppliedAt ? <Badge tone="success">Đã dùng AI</Badge> : row.hasTitleOptions || row.hasDescriptionDraft ? <Badge tone="info">Có đề xuất</Badge> : null}
              </button>
            </li>
          ))}
        </ul>
      ) : null}
      {pages > 1 ? (
        <div className="ai-studio__pager">
          <Button size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Trước</Button>
          <span className="cell-sub">Trang {page}/{pages}</span>
          <Button size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Sau</Button>
        </div>
      ) : null}
    </Card>
  )
}
