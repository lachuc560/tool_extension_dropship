import type { ReactNode } from 'react'
import { Icon } from '../components/Icon'

/**
 * Hàng lọc (handoff mục 2.7): ô tìm + chip lọc (viền liền, "+ Tên lọc" — dùng <FilterChip>) + "Lưu bộ lọc"
 * + khe phải (số kết quả, nút Cột dữ liệu). Tab trạng thái KHÔNG nằm ở đây mà ở <Tabs> trong thẻ bảng.
 */

export function Filters({ search, children, onSave, saveLabel = 'Lưu bộ lọc', trailing, className }: {
  search?: {
    value: string
    onChange: (next: string) => void
    placeholder?: string
    /** Nhãn cho screen reader. */
    label?: string
  }
  /** Các <FilterChip>. */
  children?: ReactNode
  onSave?: () => void
  saveLabel?: string
  trailing?: ReactNode
  className?: string
}) {
  return (
    <div className={`ui-filters${className ? ` ${className}` : ''}`} role="search">
      {search ? (
        <label className="ui-filters__search">
          <span className="sr-only">{search.label ?? 'Tìm kiếm'}</span>
          <Icon name="search" size={16} className="ui-filters__search-icon" />
          <input type="search" value={search.value} onChange={(event) => search.onChange(event.target.value)} placeholder={search.placeholder} />
        </label>
      ) : null}
      {children}
      {onSave ? <button type="button" className="tsw ui-btn ui-btn--plain ui-btn--sm ui-filters__save" onClick={onSave}>{saveLabel}</button> : null}
      {trailing ? <div className="ui-filters__trailing">{trailing}</div> : null}
    </div>
  )
}
