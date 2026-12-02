import type { ReactNode } from 'react'

/**
 * Thanh hàng loạt nổi ở đáy màn hình, nền tối, hiện khi tick chọn (handoff mục 4, giống Shopify).
 * Con là các nút/ô chọn thao tác; luôn có nút Bỏ chọn ở cuối.
 */
export function BulkBar({ count, noun = 'mục', children, onClear, clearLabel = 'Bỏ chọn', ariaLabel = 'Thao tác hàng loạt' }: {
  count: number
  /** Danh từ sau số: "đơn", "sản phẩm", "listing"… */
  noun?: string
  children?: ReactNode
  onClear: () => void
  clearLabel?: string
  ariaLabel?: string
}) {
  if (count <= 0) return null
  return (
    <div className="ui-bulkbar" role="region" aria-label={ariaLabel}>
      <strong className="ui-bulkbar__count">Đã chọn {count} {noun}</strong>
      <span className="ui-bulkbar__sep" aria-hidden="true" />
      <div className="ui-bulkbar__actions">{children}</div>
      <span className="ui-bulkbar__sep" aria-hidden="true" />
      <button type="button" className="tsw ui-btn ui-btn--sm ui-bulkbar__clear" onClick={onClear}>{clearLabel}</button>
    </div>
  )
}
