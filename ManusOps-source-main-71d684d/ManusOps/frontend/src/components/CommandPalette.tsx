import { useDeferredValue, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { canOpenPage } from '../auth/pageAccess'
import type { GlobalSearchResult } from '../types'
import { Icon } from './Icon'
import './CommandPalette.css'

const pages = [
  { label: 'Tổng quan', to: '/dropship', hint: 'dashboard vận hành bàn làm việc' },
  { label: 'Việc của tôi', to: '/my-work', hint: 'công việc được giao deadline' },
  { label: 'Đơn hàng', to: '/orders', hint: 'khách hàng fulfillment giao hàng' },
  { label: 'Tin nhắn', to: '/inbox', hint: 'hộp thư khách trả lời' },
  { label: 'Settlement', to: '/finance', hint: 'đối chiếu payout phí sàn', finance: true },
  { label: 'Báo cáo lãi lỗ', to: '/finance/pnl', hint: 'lợi nhuận doanh thu', finance: true },
  { label: 'Giá vốn (COGS)', to: '/finance/cogs', hint: 'cost of goods giá vốn', finance: true },
  { label: 'Số dư và payout', to: '/finance/payouts', hint: 'dòng tiền số dư sàn', finance: true },
  { label: 'Cửa hàng', to: '/ebay-accounts', hint: 'tài khoản eBay OAuth' },
  { label: 'Sức khỏe tài khoản', to: '/account-health', hint: 'token đồng bộ tiền giữ kết nối eBay' },
  { label: 'Tổng quan Print on demand', to: '/pod', hint: 'áo poster print on demand' },
  { label: 'Tổng quan Dropship', to: '/dropship', hint: 'AliExpress Amazon Walmart' },
  { label: 'Mẫu listing POD', to: '/pod/templates', hint: 'template mẫu tiêu đề mô tả print on demand' },
  { label: 'Nguồn Dropship', to: '/dropship/source-products', hint: 'nhập crawl dropship' },
  { label: 'Sản phẩm Dropship', to: '/dropship/products', hint: 'SKU SEO dropship' },
  { label: 'Listing Dropship', to: '/dropship/listings', hint: 'nháp đăng dropship' },
  { label: 'Nguồn Print on demand', to: '/pod/source-products', hint: 'crawl mockup print on demand' },
  { label: 'Sản phẩm Print on demand', to: '/pod/products', hint: 'template 2D 3D poster' },
  { label: 'Listing Print on demand', to: '/pod/listings', hint: 'nháp đăng print on demand' },
  { label: 'Thu thập sản phẩm', to: '/dropship/crawler', hint: 'crawler extension crawl import' },
  { label: 'AI Studio', to: '/dropship/ai', hint: 'SEO title description suggestions' },
  { label: 'Thành viên', to: '/users', hint: 'vai trò người dùng phân quyền' },
  { label: 'Nhật ký hệ thống', to: '/audit-logs', hint: 'audit lịch sử thao tác thay đổi', admin: true },
  { label: 'Cài đặt', to: '/settings', hint: 'tài khoản API key' },
]

type Props = { open: boolean; onClose: () => void }
type SearchResult = { key: string; label: string; meta: string; to: string; kind?: GlobalSearchResult['kind'] }

export function CommandPalette({ open, onClose }: Props) {
  const { user } = useAuth()
  const navigate = useNavigate()
  const [query, setQuery] = useState('')
  const deferredQuery = useDeferredValue(query.trim())
  const remote = useQuery({
    queryKey: ['global-search', deferredQuery],
    queryFn: () => apiFetch<GlobalSearchResult[]>(`/api/search?q=${encodeURIComponent(deferredQuery)}&take=20`),
    enabled: open && deferredQuery.length >= 2,
    staleTime: 30_000,
  })

  const needle = query.trim().toLowerCase()
  const results = useMemo<SearchResult[]>(() => {
    const permittedPages = pages.filter((page) => canOpenPage(user?.role, page.to))
    const pageHits = permittedPages
      .filter((page) => !needle || `${page.label} ${page.hint} ${page.to}`.toLowerCase().includes(needle))
      .map((page) => ({ key: `page-${page.label}-${page.to}`, label: page.label, meta: 'Trang', to: page.to }))
    if (!needle) return pageHits.slice(0, 12)

    return [...pageHits, ...(remote.data ?? []).filter(row => canOpenPage(user?.role, row.to))].slice(0, 20)
  }, [needle, user?.role, remote.data])

  if (!open) return null

  function go(to: string) {
    navigate(to)
    onClose()
  }

  return (
    <div className="palette-backdrop" onMouseDown={onClose} role="presentation">
      <div className="palette" onMouseDown={(event) => event.stopPropagation()} role="dialog" aria-modal="true" aria-label="Tìm kiếm toàn cục">
        <label className="palette-search">
          <span className="sr-only">Tìm kiếm trong Manus Hub</span>
          <Icon name="search" size={18} />
          <input
            autoFocus
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder="Tìm trang, cửa hàng, SKU, đơn hoặc khách hàng"
            onKeyDown={(event) => {
              if (event.key === 'Escape') onClose()
              if (event.key === 'Enter' && results[0]) go(results[0].to)
            }}
          />
          <span className="kbd" aria-hidden="true">Esc</span>
        </label>
        <ul className="palette-results" aria-label="Kết quả tìm kiếm">
          {results.length === 0 ? (
            <li className="palette-empty"><strong>{remote.isFetching ? 'Đang tìm…' : 'Không có kết quả'}</strong><span>{needle.length < 2 ? 'Nhập ít nhất 2 ký tự để tìm dữ liệu vận hành.' : 'Thử mã đơn, tracking, khách hàng, SKU, cửa hàng hoặc tên trang.'}</span></li>
          ) : null}
          {results.map((row, index) => (
            <li key={row.key}>
              <button type="button" className="palette-row" onClick={() => go(row.to)}>
                <span className="palette-row-icon"><Icon name={row.meta === 'Trang' ? 'arrow' : row.kind === 'store' ? 'store' : row.kind === 'listing' ? 'listing' : row.kind === 'product' ? 'product' : row.kind === 'order' ? 'orders' : 'search'} size={14} /></span>
                <span className="palette-row-copy"><strong>{row.label}</strong><small>{row.meta}</small></span>
                {index === 0 ? <span className="kbd">Enter</span> : null}
              </button>
            </li>
          ))}
        </ul>
        <p className="palette-hint">Kết quả chỉ dùng dữ liệu mà vai trò hiện tại được phép xem.</p>
      </div>
    </div>
  )
}
