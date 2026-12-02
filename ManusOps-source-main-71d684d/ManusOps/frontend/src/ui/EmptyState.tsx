import type { ReactNode } from 'react'
import { Icon, type IconName } from '../components/Icon'

/** Trạng thái rỗng bắt buộc cho mỗi vùng dữ liệu (handoff mục 2.8): một kiểu cho cả app. */
export function EmptyState({ icon = 'inbox', title, description, action, compact = false }: {
  icon?: IconName
  title: ReactNode
  description?: ReactNode
  action?: ReactNode
  /** Vùng nhỏ (drawer, thẻ phụ): bớt chiều cao và cỡ biểu tượng. */
  compact?: boolean
}) {
  return (
    <div className={`ui-empty${compact ? ' ui-empty--compact' : ''}`} role="status">
      <span className="ui-empty__icon" aria-hidden="true"><Icon name={icon} size={20} /></span>
      <strong className="ui-empty__title">{title}</strong>
      {description ? <p className="ui-empty__text">{description}</p> : null}
      {action ? <div className="ui-empty__action">{action}</div> : null}
    </div>
  )
}
