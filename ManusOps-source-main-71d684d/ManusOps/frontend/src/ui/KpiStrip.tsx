import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { Icon, type IconName } from '../components/Icon'

/**
 * Dải KPI dùng chung một bề mặt để số liệu đọc liên tục.
 * Trạng thái chỉ nằm ở chấm cạnh nhãn, giữ số trung tính theo kit Aven.
 */

export type KpiItem = {
  key?: string
  label: ReactNode
  value: ReactNode
  helper?: ReactNode
  tone?: 'default' | 'success' | 'warning' | 'critical'
  icon?: IconName
  iconTone?: 'dark' | 'green' | 'sage'
  /** Bấm ô để mở danh sách tương ứng. */
  to?: string
  /** Badge nhỏ cạnh nhãn (ví dụ "Phủ 72%"). */
  badge?: ReactNode
  /**
   * Tên ô cho trình đọc màn hình và cho test (`getByRole('group', { name })`).
   * Bỏ trống thì lấy `label` khi label là chuỗi.
   */
  ariaLabel?: string
}

export function KpiStrip({ items, ariaLabel = 'Số liệu tổng quan', className }: {
  items: KpiItem[]
  ariaLabel?: string
  className?: string
}) {
  return (
    <div className={`ui-kpi-strip${className ? ` ${className}` : ''}`} role="group" aria-label={ariaLabel} style={{ '--kpi-count': items.length } as React.CSSProperties}>
      {items.map((item, index) => {
        const body = (
          <>
            {item.icon ? <span className={`ui-kpi__icon ui-icon-chip ui-icon-chip--${item.iconTone ?? 'dark'}`} aria-hidden="true"><Icon name={item.icon} size={20} /></span> : null}
            <span className="ui-kpi__copy">
              <span className="ui-kpi__label">
                {item.tone === 'warning' || item.tone === 'critical' ? <span className="ui-kpi__dot" aria-hidden="true" /> : null}
                <span className="ui-kpi__label-text">{item.label}</span>
                {item.badge ? <span className="ui-kpi__badge">{item.badge}</span> : null}
              </span>
              <span className="ui-kpi__value">{item.value}</span>
              {item.helper ? <span className="ui-kpi__helper">{item.helper}</span> : null}
            </span>
          </>
        )
        const cls = `ui-kpi${item.tone && item.tone !== 'default' ? ` ui-kpi--${item.tone}` : ''}`
        // Mỗi ô là một nhóm có tên: trình đọc màn hình đọc "Doanh thu, nhóm" trước khi đọc số.
        const name = item.ariaLabel ?? (typeof item.label === 'string' ? item.label : undefined)
        return item.to
          ? <Link key={item.key ?? index} to={item.to} className={`${cls} ui-kpi--link`} aria-label={name}>{body}</Link>
          : <div key={item.key ?? index} className={cls} role="group" aria-label={name}>{body}</div>
      })}
    </div>
  )
}
