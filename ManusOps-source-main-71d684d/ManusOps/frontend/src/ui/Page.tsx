import { useContext, useLayoutEffect, type ReactNode } from 'react'
import { TopbarSlotContext } from './TopbarSlotContext'
import { Link } from 'react-router-dom'

/**
 * Tiêu đề đăng ký lên thanh trên khi có AppShell; trang độc lập vẫn giữ h1 tại chỗ.
 * Hành động ở lại nội dung để thanh trên không chật khi có bộ lọc cửa hàng.
 */

export type Crumb = { label: ReactNode; to?: string }

export function Page({ children, width = 'default', className }: {
  children: ReactNode
  /** Giữ API cũ; mọi trang co giãn trong giới hạn nội dung 1600px. */
  width?: 'default' | 'full'
  className?: string
}) {
  return <section className={`ui-page${width === 'full' ? ' ui-page--full' : ''}${className ? ` ${className}` : ''}`}>{children}</section>
}

export function PageHeader({ breadcrumbs, title, subtitle, info, meta, primaryAction, secondaryActions, children }: {
  breadcrumbs?: Crumb[]
  title: ReactNode
  /** Phụ đề ngắn dưới tiêu đề; để trống nếu tiêu đề đã đủ rõ. */
  subtitle?: ReactNode
  /** Nút (i) hướng dẫn đặt cạnh tiêu đề. */
  info?: ReactNode
  /** Số liệu nội tuyến cạnh tiêu đề (ví dụ: "24 đơn · $1,240"). */
  meta?: ReactNode
  /** Mỗi trang một nút chính (variant primary), ở góc phải. */
  primaryAction?: ReactNode
  secondaryActions?: ReactNode
  children?: ReactNode
}) {
  const registerTopbar = useContext(TopbarSlotContext)
  useLayoutEffect(() => {
    if (!registerTopbar) return
    registerTopbar({ title, subtitle, info })
    // Dọn slot khi đổi route để trang không có PageHeader nhận đúng tên nav dự phòng.
    return () => registerTopbar(null)
  }, [registerTopbar, title, subtitle, info])
  if (registerTopbar) {
    const candidate = breadcrumbs && breadcrumbs.length >= 2 ? breadcrumbs[breadcrumbs.length - 2] : undefined
    // Danh sách cũng có nhiều crumb; chỉ chi tiết mới có cha là liên kết tới một danh sách.
    const parent = candidate?.to && !['/', '/pod', '/dropship'].includes(candidate.to.split('?')[0]) ? candidate : undefined
    if (!parent && !meta && !primaryAction && !secondaryActions && !children) return null
    return (
      <div className="ui-page-header ui-page-header--slotted">
        <div className="ui-page-header__row">
          {parent ? (parent.to ? <Link className="ui-btn ui-btn--plain ui-page-back" to={parent.to}><span aria-hidden="true">←</span>{parent.label}</Link> : <span className="ui-page-back">← {parent.label}</span>) : null}
          {meta ? <span className="ui-page-header__meta">{meta}</span> : null}
          {primaryAction || secondaryActions ? <div className="ui-page-header__actions">{secondaryActions}{primaryAction}</div> : null}
        </div>
        {children}
      </div>
    )
  }
  return (
    <header className="ui-page-header">
      {breadcrumbs && breadcrumbs.length > 0 ? (
        <nav className="ui-breadcrumb" aria-label="Điều hướng">
          {breadcrumbs.map((crumb, index) => {
            const last = index === breadcrumbs.length - 1
            return (
              <span key={index} className="ui-breadcrumb__item">
                {crumb.to && !last ? <Link to={crumb.to}>{crumb.label}</Link> : <span aria-current={last ? 'page' : undefined}>{crumb.label}</span>}
                {!last ? <span className="ui-breadcrumb__sep" aria-hidden="true">/</span> : null}
              </span>
            )
          })}
        </nav>
      ) : null}
      <div className="ui-page-header__row">
        <div className="ui-page-header__copy">
          <h1 className="ui-page-header__title">
            <span>{title}</span>
            {info}
            {meta ? <span className="ui-page-header__meta">{meta}</span> : null}
          </h1>
          {subtitle ? <p className="ui-page-header__subtitle">{subtitle}</p> : null}
        </div>
        {primaryAction || secondaryActions ? (
          <div className="ui-page-header__actions">
            {secondaryActions}
            {primaryAction}
          </div>
        ) : null}
      </div>
      {children}
    </header>
  )
}
