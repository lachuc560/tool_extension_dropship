import type { ReactNode } from 'react'
import { Icon, type IconName } from '../components/Icon'

/**
 * Banner thông báo trong trang (thay .banner, .notice): tone info/success/warning/critical,
 * có tiêu đề + nội dung + hành động; nút đóng tùy chọn.
 */

export type BannerTone = 'info' | 'success' | 'warning' | 'critical'

const ICONS: Record<BannerTone, IconName> = { info: 'info', success: 'check', warning: 'alert', critical: 'alert' }

export function Banner({ tone = 'info', title, children, action, onDismiss, className }: {
  tone?: BannerTone
  title?: ReactNode
  children?: ReactNode
  action?: ReactNode
  onDismiss?: () => void
  className?: string
}) {
  return (
    <div className={`ui-banner ui-banner--${tone}${className ? ` ${className}` : ''}`} role={tone === 'critical' ? 'alert' : 'status'}>
      <span className="ui-banner__icon" aria-hidden="true"><Icon name={ICONS[tone]} size={16} /></span>
      <div className="ui-banner__body">
        {title ? <strong className="ui-banner__title">{title}</strong> : null}
        {children ? <div className="ui-banner__text">{children}</div> : null}
        {action ? <div className="ui-banner__action">{action}</div> : null}
      </div>
      {onDismiss ? (
        <button type="button" className="tsw ui-banner__close" aria-label="Đóng thông báo" onClick={onDismiss}><Icon name="close" size={14} /></button>
      ) : null}
    </div>
  )
}
