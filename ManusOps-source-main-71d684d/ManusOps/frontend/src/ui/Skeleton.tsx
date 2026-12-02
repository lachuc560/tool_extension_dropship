/**
 * Skeleton thay chữ "Đang tải…", nằm trong đúng vùng dữ liệu (handoff mục 2.8).
 * Giữ role="status" + chữ ẩn cho screen reader; shimmer tôn trọng prefers-reduced-motion (CSS).
 */

export function SkeletonRows({ rows = 5, label = 'Đang tải dữ liệu…', thumb = false, className }: {
  rows?: number
  label?: string
  /** Cột đầu là ảnh vuông 40px (bảng sản phẩm/đơn). */
  thumb?: boolean
  className?: string
}) {
  return (
    <div className={`ui-skeleton-rows${className ? ` ${className}` : ''}`} role="status" aria-busy="true" aria-live="polite">
      <span className="sr-only">{label}</span>
      {Array.from({ length: rows }, (_, index) => (
        <div key={index} className={`ui-skeleton-row${thumb ? ' ui-skeleton-row--thumb' : ''}`} aria-hidden="true">
          {thumb ? <span className="ui-skeleton ui-skeleton--thumb" /> : null}
          <span className="ui-skeleton" />
          <span className="ui-skeleton" />
          <span className="ui-skeleton" />
          <span className="ui-skeleton" />
        </div>
      ))}
    </div>
  )
}

/** Giá trị KPI đang tải (thay số 0 giả). */
export function SkeletonValue({ className }: { className?: string }) {
  return <span className={`ui-skeleton ui-skeleton--kpi${className ? ` ${className}` : ''}`} aria-hidden="true" />
}

/** Khối chữ đang tải (đoạn mô tả, chi tiết). */
export function SkeletonText({ lines = 3, className }: { lines?: number; className?: string }) {
  return (
    <div className={`ui-skeleton-text${className ? ` ${className}` : ''}`} role="status" aria-busy="true">
      <span className="sr-only">Đang tải…</span>
      {Array.from({ length: lines }, (_, index) => <span key={index} className="ui-skeleton" aria-hidden="true" />)}
    </div>
  )
}
