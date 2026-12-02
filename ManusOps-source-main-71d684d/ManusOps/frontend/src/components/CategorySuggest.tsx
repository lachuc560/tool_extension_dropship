import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { HttpError, apiFetch } from '../api/client'
import type { EbayCategorySuggestion } from '../types'
import { useToast } from './Toast'
import './CategorySuggest.css'

/**
 * Gợi ý danh mục lá từ Taxonomy API của eBay bằng token của cửa hàng đang chọn.
 * eBay chỉ nhận danh mục lá khi đăng (lỗi 25709) nên nhân viên nên chọn từ đây thay vì gõ ID theo trí nhớ.
 */
export function CategorySuggest({ accountId, defaultQuery, onPick }: { accountId?: string; defaultQuery?: string; onPick: (categoryId: string) => void }) {
  const toast = useToast()
  const [query, setQuery] = useState(defaultQuery ?? '')
  const [items, setItems] = useState<EbayCategorySuggestion[] | null>(null)
  const suggest = useMutation({
    mutationFn: () => apiFetch<EbayCategorySuggestion[]>(`/api/ebay-accounts/${accountId}/category-suggestions?q=${encodeURIComponent(query.trim())}&marketplaceId=EBAY_US`),
    onSuccess: (rows) => {
      setItems(rows)
      if (rows.length === 0) toast.show('eBay không gợi ý được danh mục cho từ khóa này. Thử từ khóa ngắn hơn bằng tiếng Anh.', 'error')
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không lấy được gợi ý danh mục.', 'error'),
  })
  const canAsk = Boolean(accountId) && query.trim().length >= 3 && !suggest.isPending
  return (
    <div className="category-suggest">
      <div className="category-suggest-row">
        <input value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Từ khóa tiếng Anh, ví dụ: side mirror camry" aria-label="Từ khóa gợi ý danh mục" />
        <button type="button" className="btn sm" disabled={!canAsk} title={accountId ? '' : 'Chọn cửa hàng eBay trước'} onClick={() => suggest.mutate()}>
          {suggest.isPending ? 'Đang hỏi eBay…' : 'Gợi ý danh mục'}
        </button>
      </div>
      {items && items.length > 0 ? (
        <ul className="category-suggest-list" aria-label="Danh mục gợi ý">
          {items.map((item) => (
            <li key={item.categoryId}>
              <button type="button" className="category-suggest-item" onClick={() => onPick(item.categoryId)}>
                <code>{item.categoryId}</code>
                <span>{item.path || item.name}</span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  )
}
