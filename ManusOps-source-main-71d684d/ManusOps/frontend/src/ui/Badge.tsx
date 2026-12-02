/* oxlint-disable react/only-export-components */
import type { ReactNode } from 'react'

/**
 * Badge trạng thái (thay mọi biến thể .pill): mặc định xám nhạt; success xanh lá, warning cam,
 * critical đỏ, info xanh dương, attention dùng chung màu warning. Chữ 11px/400, có chấm nhỏ tùy chọn.
 */

export type BadgeTone = 'default' | 'success' | 'warning' | 'critical' | 'info' | 'attention'

/** Ánh xạ lớp .pill cũ (ok/warn/err/info/att/mute/violet/plain) sang tone mới — dùng khi chuyển trang. */
export function badgeToneFromLegacy(cls: string): BadgeTone {
  if (cls === 'ok' || cls === 'yes') return 'success'
  if (cls === 'warn') return 'warning'
  if (cls === 'err' || cls === 'no') return 'critical'
  if (cls === 'info' || cls === 'pulse') return 'info'
  if (cls === 'att') return 'attention'
  return 'default'
}

export function Badge({ tone = 'default', dot = false, children, title, className }: {
  tone?: BadgeTone
  dot?: boolean
  children: ReactNode
  title?: string
  className?: string
}) {
  return (
    <span className={`ui-badge${tone !== 'default' ? ` ui-badge--${tone}` : ''}${className ? ` ${className}` : ''}`} title={title}>
      {dot ? <span className="ui-badge__dot" aria-hidden="true" /> : null}
      {children}
    </span>
  )
}
