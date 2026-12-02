import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'

/**
 * DataTable — bảng dữ liệu nền (thay TableShell, giữ nguyên props): sort theo cột + phân trang CLIENT
 * + chân bảng "Tổng cộng N dòng · Số dòng mỗi trang · Trang x/y". Kiểu Aven: header 12px/400, đường kẻ mảnh,
 * hàng 44px (52px khi có ảnh: `rowHeight="lg"`), không kẻ dọc, cột dính phải cho menu dòng, `tr.is-selected`.
 * Dữ liệu hiện ≤200 dòng/trang nên sort/paginate client là đủ — API giữ nguyên.
 */

export type TableColumn<T> = {
  key: string
  /** Nhãn header; bỏ qua nếu có `header` */
  label?: ReactNode
  /** Header tùy biến (vd: checkbox chọn tất cả) */
  header?: ReactNode
  width?: number | string
  align?: 'right'
  /** 'right' = cột dính mép phải khi bảng cuộn ngang — td của renderRow tự thêm class "sticky-r" */
  sticky?: 'right'
  /** Có hàm sort → cột bấm được để sắp xếp */
  sort?: (row: T) => string | number | null | undefined
}

const PAGE_SIZES = [10, 20, 50, 100]

function compareValues(a: string | number | null | undefined, b: string | number | null | undefined): number {
  const aEmpty = a === null || a === undefined || a === ''
  const bEmpty = b === null || b === undefined || b === ''
  if (aEmpty && bEmpty) return 0
  if (aEmpty) return 1 // giá trị thiếu luôn xuống cuối, bất kể chiều sort
  if (bEmpty) return -1
  if (typeof a === 'number' && typeof b === 'number') return a - b
  return String(a).localeCompare(String(b), 'vi', { numeric: true, sensitivity: 'base' })
}

export function DataTable<T>({ columns, rows, renderRow, footer, defaultPageSize = 20, caption = 'Bảng dữ liệu có sắp xếp và phân trang', rowHeight = 'md', fluid = false, server }: {
  server?: {
    page: number; pageSize: number; total: number
    onPageChange: (page: number) => void
    onPageSizeChange: (size: number) => void
    sort?: { key: string; dir: 'asc' | 'desc' }
    onSortChange?: (key: string, dir: 'asc' | 'desc') => void
  }
  columns: TableColumn<T>[]
  rows: T[]
  /** Trả về <tr key=…> hoàn chỉnh — DataTable chỉ lo sort + trang */
  renderRow: (row: T) => ReactNode
  /** Dòng tổng cố định, không tham gia sort hoặc phân trang. */
  footer?: ReactNode
  defaultPageSize?: number
  /** Tên bảng cho screen reader (caption ẩn) */
  caption?: string
  /** 'lg' = hàng 52px khi có ảnh sản phẩm. */
  rowHeight?: 'md' | 'lg'
  /** Bảng nhỏ trong cột hẹp: co theo container, không ép 720px. */
  fluid?: boolean
}) {
  const [sortKey, setSortKey] = useState<string | null>(null)
  const [sortDir, setSortDir] = useState<1 | -1>(1)
  const [pageSize, setPageSize] = useState(defaultPageSize)
  const [page, setPage] = useState(1)
  // Bảng tràn ngang → data-scrollable để CSS thêm bóng ở cột dính phải.
  const wrapRef = useRef<HTMLDivElement>(null)
  const [scrollable, setScrollable] = useState(false)
  useEffect(() => {
    const wrap = wrapRef.current
    if (!wrap) return
    const measure = () => setScrollable(wrap.scrollWidth > wrap.clientWidth + 1)
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(wrap)
    const table = wrap.querySelector('table')
    if (table) observer.observe(table)
    return () => observer.disconnect()
  }, [])

  const sorted = useMemo(() => {
    if (server || !sortKey) return rows
    const column = columns.find((col) => col.key === sortKey)
    if (!column?.sort) return rows
    const getter = column.sort
    return [...rows].sort((a, b) => {
      const base = compareValues(getter(a), getter(b))
      // giữ "thiếu xuống cuối": chỉ đảo chiều khi cả hai có giá trị
      const aEmpty = getter(a) === null || getter(a) === undefined || getter(a) === ''
      const bEmpty = getter(b) === null || getter(b) === undefined || getter(b) === ''
      return aEmpty || bEmpty ? base : base * sortDir
    })
  }, [rows, columns, sortKey, sortDir, server])

  const activeSize = server?.pageSize ?? pageSize
  const pageCount = Math.max(1, Math.ceil((server?.total ?? sorted.length) / activeSize))
  const current = server?.page ?? Math.min(page, pageCount)
  const visible = server ? rows : sorted.slice((current - 1) * pageSize, current * pageSize)
  const changePage = server?.onPageChange ?? setPage
  const activeKey = server?.sort?.key ?? sortKey
  const activeDir = server ? (server.sort?.dir === 'desc' ? -1 : 1) : sortDir

  function toggleSort(key: string) {
    if (server) {
      server.onSortChange?.(key, activeKey === key && activeDir === 1 ? 'desc' : 'asc')
      return
    }
    if (sortKey === key) {
      setSortDir((dir) => (dir === 1 ? -1 : 1))
    } else {
      setSortKey(key)
      setSortDir(1)
    }
  }

  function changePageSize(next: number) {
    if (server) { server.onPageSizeChange(next); return }
    setPageSize(next)
    setPage(1)
  }

  return (
    <>
      <div className="ui-table-wrap" ref={wrapRef} data-scrollable={scrollable || undefined}>
        <table className={`ui-table${rowHeight === 'lg' ? ' ui-table--lg' : ''}${fluid ? ' ui-table--fluid' : ''}`}>
          <caption className="sr-only">{caption}</caption>
          <thead>
            <tr>
              {columns.map((col) => {
                const sortable = Boolean(col.sort) && (!server || Boolean(server.onSortChange))
                const active = activeKey === col.key
                return (
                  <th
                    key={col.key}
                    scope="col"
                    style={col.width !== undefined ? { width: col.width } : undefined}
                    className={[col.align === 'right' ? 'align-r' : '', col.sticky === 'right' ? 'sticky-r' : ''].filter(Boolean).join(' ') || undefined}
                    aria-sort={sortable ? (active ? (activeDir === 1 ? 'ascending' : 'descending') : 'none') : undefined}
                  >
                    {col.header ?? (sortable ? (
                      <button type="button" className="tsw ui-sort" onClick={() => toggleSort(col.key)}>
                        <span>{col.label}</span>
                        <Icon name={active ? (activeDir === 1 ? 'sortAsc' : 'sortDesc') : 'sort'} size={12} />
                      </button>
                    ) : col.label)}
                  </th>
                )
              })}
            </tr>
          </thead>
          <tbody>{visible.map((row) => renderRow(row))}</tbody>
          {footer ? <tfoot>{footer}</tfoot> : null}
        </table>
      </div>
      <div className="ui-table-foot">
        <span>Tổng cộng <b>{server?.total ?? sorted.length}</b> dòng{!server && sorted.length >= 200 ? <small title="API chỉ trả tối đa 200 dòng mới nhất"> · chỉ 200 dòng mới nhất, lọc để xem phần còn lại</small> : null}</span>
        <label className="ui-table-foot__size">
          Số dòng mỗi trang
          <AppSelect compact value={activeSize} onChange={(event) => changePageSize(Number(event.target.value))} aria-label="Số dòng mỗi trang">
            {(server ? [25, 50, 100, 200] : PAGE_SIZES).map((size) => <option key={size} value={size}>{size}</option>)}
          </AppSelect>
        </label>
        <span className="ui-table-foot__pager">
          <span className="ui-table-foot__page">Trang <b>{current}</b>/{pageCount}</span>
          <button type="button" className="tsw ui-btn ui-btn--icon ui-btn--sm" onClick={() => changePage(1)} disabled={current <= 1} aria-label="Trang đầu"><Icon name="first" size={12} /></button>
          <button type="button" className="tsw ui-btn ui-btn--icon ui-btn--sm" onClick={() => changePage(current - 1)} disabled={current <= 1} aria-label="Trang trước"><Icon name="previous" size={12} /></button>
          <button type="button" className="tsw ui-btn ui-btn--icon ui-btn--sm" onClick={() => changePage(current + 1)} disabled={current >= pageCount} aria-label="Trang sau"><Icon name="next" size={12} /></button>
          <button type="button" className="tsw ui-btn ui-btn--icon ui-btn--sm" onClick={() => changePage(pageCount)} disabled={current >= pageCount} aria-label="Trang cuối"><Icon name="last" size={12} /></button>
        </span>
      </div>
    </>
  )
}
