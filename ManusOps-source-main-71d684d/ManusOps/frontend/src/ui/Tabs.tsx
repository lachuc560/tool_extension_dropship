import { Link } from 'react-router-dom'
import { Icon, type IconName } from '../components/Icon'

/**
 * Tab dùng chung cho bộ lọc, màn con và phạm vi; giữ vai trò tab và liên kết
 * để đổi cách trình bày không làm thay đổi điều hướng hay quyền truy cập.
 */

export type TabsVariant = 'chips' | 'segmented' | 'scope'

export type TabItem<Id extends string = string> = {
  id: Id
  label: string
  count?: number | null
  tone?: 'default' | 'success' | 'warning' | 'critical' | 'info'
  icon?: IconName
  /**
   * Tab điều hướng theo route: render <Link role="tab"> để mở tab mới / copy link được,
   * thay vì nút gọi navigate. Nhớ mang theo query đang lọc.
   */
  to?: string
}

export function Tabs<Id extends string>({ items, value, onChange, ariaLabel, variant = 'chips', className }: {
  items: TabItem<Id>[]
  value: Id
  onChange: (id: Id) => void
  ariaLabel: string
  variant?: TabsVariant
  className?: string
}) {
  return (
    <div className={`ui-tabs ui-tabs--${variant}${className ? ` ${className}` : ''}`} role="tablist" aria-label={ariaLabel}>
      {items.map((item) => {
        const selected = item.id === value
        const zero = item.count === 0
        const cls = `tsw ui-tab${selected ? ' on' : ''}${zero && !selected ? ' ui-tab--zero' : ''}`
        const body = (
          <>
            {item.icon ? <Icon name={item.icon} size={13} /> : null}
            <span>{item.label}</span>
            {item.count !== undefined ? (
              <span className={`ui-tab__count${item.tone && item.tone !== 'default' && item.count != null && item.count > 0 ? ` ui-tab__count--${item.tone}` : ''}`}>{item.count ?? '…'}</span>
            ) : null}
          </>
        )
        return item.to
          ? <Link key={item.id} to={item.to} role="tab" aria-selected={selected} className={cls} onClick={() => onChange(item.id)}>{body}</Link>
          : (
            <button key={item.id} type="button" role="tab" aria-selected={selected} className={cls} onClick={() => onChange(item.id)}>
              {body}
            </button>
          )
      })}
    </div>
  )
}
