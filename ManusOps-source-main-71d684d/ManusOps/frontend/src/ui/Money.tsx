import type { ReactNode } from 'react'

/**
 * Số tiền trong bảng: mono, tabular-nums, không xuống dòng, âm đỏ / dương xanh lá theo quy ước chung
 * (handoff mục 8 "Cần thêm ở nền" — trước đây mỗi trang tự dùng `.neg/.pos` trong index.css).
 * `tone` mặc định suy từ dấu của `amount`; truyền `tone="default"` khi không muốn tô màu.
 */
export function Money({ children, amount, tone, sub, className }: {
  children: ReactNode
  /** Dùng để tự chọn màu; không dùng để định dạng (trang tự gọi `money()`). */
  amount?: number | null
  tone?: 'default' | 'positive' | 'negative'
  /** Dòng phụ nhỏ dưới số (ví dụ "phí $12.30"). */
  sub?: ReactNode
  className?: string
}) {
  const resolved = tone ?? (amount == null || amount === 0 ? 'default' : amount < 0 ? 'negative' : 'default')
  const cls = `ui-money${resolved === 'negative' ? ' ui-money--neg' : resolved === 'positive' ? ' ui-money--pos' : ''}${className ? ` ${className}` : ''}`
  return (
    <span className={cls}>
      {children}
      {sub ? <span className="ui-money__sub">{sub}</span> : null}
    </span>
  )
}
