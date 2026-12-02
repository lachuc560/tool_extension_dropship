import type { ReactNode } from 'react'
import { Icon, type IconName } from '../components/Icon'

/**
 * Thẻ Aven dùng bóng xếp lớp thay viền để phân tách bề mặt trên nền giấy.
 * `flush` bỏ padding để bảng/tab dán sát mép thẻ. CardSection ngăn cách bằng viền nhạt 1px.
 */

export function Card({ children, flush = false, className, tone }: {
  children: ReactNode
  flush?: boolean
  className?: string
  /** 'subdued' = nền xám nhạt (khối phụ trong trang). */
  tone?: 'subdued'
}) {
  return (
    <div className={`ui-card${flush ? ' ui-card--flush' : ''}${tone === 'subdued' ? ' ui-card--subdued' : ''}${className ? ` ${className}` : ''}`}>
      {children}
    </div>
  )
}

export function CardHeader({ title, count, description, actions, icon, iconTone = 'dark', stackDescription = false, children }: {
  title: ReactNode
  /** Số đếm nhỏ cạnh tiêu đề. */
  count?: number | string
  description?: ReactNode
  actions?: ReactNode
  /** Biểu tượng trang trí giúp nhận diện thẻ, không thay tên tiêu đề. */
  icon?: IconName
  iconTone?: 'dark' | 'green' | 'sage' | 'light'
  /**
   * Mô tả nằm hẳn dưới hàng tiêu đề + hành động. Dùng khi hai thẻ đứng cạnh nhau và mô tả dài
   * ngắn khác nhau làm header cao lệch.
   */
  stackDescription?: boolean
  /** Hàng tab đặt dưới tiêu đề (dùng <Tabs>). */
  children?: ReactNode
}) {
  const desc = description ? <p className="ui-card__description">{description}</p> : null
  return (
    <div className={`ui-card__header${stackDescription ? ' ui-card__header--stacked' : ''}`}>
      <div className="ui-card__header-row">
        {icon ? <span className={`ui-card__icon ui-icon-chip ui-icon-chip--${iconTone}`} aria-hidden="true"><Icon name={icon} size={20} /></span> : null}
        <div className="ui-card__header-copy">
          <h2 className="ui-card__title">{title}{count !== undefined ? <span className="ui-card__count">{count}</span> : null}</h2>
          {stackDescription ? null : desc}
        </div>
        {actions ? <div className="ui-card__actions">{actions}</div> : null}
      </div>
      {stackDescription ? desc : null}
      {children}
    </div>
  )
}

export function CardSection({ children, flush = false, className }: {
  children: ReactNode
  flush?: boolean
  className?: string
}) {
  return <div className={`ui-card__section${flush ? ' ui-card__section--flush' : ''}${className ? ` ${className}` : ''}`}>{children}</div>
}
