import type { AnchorHTMLAttributes, ButtonHTMLAttributes, ReactNode } from 'react'
import { Link, type LinkProps } from 'react-router-dom'
import { Icon, type IconName } from '../components/Icon'

/**
 * Nút (thay mọi biến thể .btn): primary sage, dark charcoal, secondary trắng viền,
 * plain chữ link, critical trắng chữ đỏ (chỉ trong hộp xác nhận). Cỡ md 32 / sm 28 / lg 38px.
 * Lớp `tsw` để né rule catch-all `button:where(...)` cũ trong index.css cho tới P8.
 */

export type ButtonVariant = 'primary' | 'dark' | 'secondary' | 'plain' | 'critical'
export type ButtonSize = 'md' | 'sm' | 'lg'

type Common = {
  variant?: ButtonVariant
  size?: ButtonSize
  icon?: IconName
  /** Chỉ có biểu tượng, không chữ (cần aria-label). */
  iconOnly?: boolean
  fullWidth?: boolean
  children?: ReactNode
  className?: string
}

function classes({ variant = 'secondary', size = 'md', iconOnly, fullWidth, className, loading }: Common & { loading?: boolean }): string {
  return [
    'tsw ui-btn',
    `ui-btn--${variant}`,
    size !== 'md' ? `ui-btn--${size}` : '',
    iconOnly ? 'ui-btn--icon' : '',
    fullWidth ? 'ui-btn--full' : '',
    loading ? 'is-loading' : '',
    className ?? '',
  ].filter(Boolean).join(' ')
}

export function Button({ variant, size, icon, iconOnly, fullWidth, loading = false, disabled, children, className, type = 'button', ...rest }: Common & { loading?: boolean } & Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'className' | 'children'>) {
  return (
    <button type={type} className={classes({ variant, size, iconOnly, fullWidth, className, loading })} disabled={disabled || loading} aria-busy={loading || undefined} {...rest}>
      {icon ? <Icon name={icon} size={size === 'sm' ? 14 : 16} /> : null}
      {iconOnly ? null : <span className="ui-btn__label">{children}</span>}
    </button>
  )
}

/** Cùng kiểu nút nhưng là <Link> nội bộ (mở trang khác). */
export function LinkButton({ variant, size, icon, iconOnly, fullWidth, children, className, ...rest }: Common & Omit<LinkProps, 'className' | 'children'>) {
  return (
    <Link className={classes({ variant, size, iconOnly, fullWidth, className })} {...rest}>
      {icon ? <Icon name={icon} size={size === 'sm' ? 14 : 16} /> : null}
      {iconOnly ? null : <span className="ui-btn__label">{children}</span>}
    </Link>
  )
}

/** Cùng kiểu nút nhưng là <a> ra ngoài (mở tab mới). */
export function AnchorButton({ variant, size, icon, iconOnly, fullWidth, children, className, ...rest }: Common & Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'className' | 'children'>) {
  return (
    <a className={classes({ variant, size, iconOnly, fullWidth, className })} {...rest}>
      {icon ? <Icon name={icon} size={size === 'sm' ? 14 : 16} /> : null}
      {iconOnly ? null : <span className="ui-btn__label">{children}</span>}
    </a>
  )
}
