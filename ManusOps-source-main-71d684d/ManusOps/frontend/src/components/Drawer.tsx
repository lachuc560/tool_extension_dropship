import { useCallback, useEffect, useId, useRef, useState, type ReactNode, type RefObject } from 'react'
import { createPortal } from 'react-dom'
import { ConfirmDialog } from './ConfirmDialog'
import { Icon } from './Icon'
import { useFocusReturn } from './useFocusReturn'

/**
 * Drawer dùng chung (handoff UI/UX 5.7): panel trượt từ phải, backdrop, focus trap
 * (Tab/Shift+Tab ở trong panel), Escape đóng, focus vào heading khi mở, trả focus về
 * nút mở khi đóng, khóa cuộn nền. Prop `dirty` bật hỏi xác nhận khi đóng còn thay đổi chưa lưu.
 * CSS: `.drawer`, `.drawer-backdrop`, `.drawer-head`, `.drawer-actions` trong ui/ui.css.
 */

export type DrawerApi = {
  /** Đóng qua kiểm tra `dirty` (hỏi xác nhận nếu cần). Dùng cho nút Hủy/Đóng trong nội dung. */
  requestClose: () => void
  /** Đóng ngay, bỏ qua kiểm tra `dirty` (sau khi lưu thành công). */
  close: () => void
}

type DrawerProps = {
  open: boolean
  onClose: () => void
  title: ReactNode
  kicker?: ReactNode
  description?: ReactNode
  /** Nút phụ đặt trước nút Đóng ở header. */
  headActions?: ReactNode
  className?: string
  closeLabel?: string
  /** Có thay đổi chưa lưu: Escape/backdrop/nút Đóng sẽ hỏi xác nhận. */
  dirty?: boolean
  dirtyTitle?: string
  dirtyDescription?: string
  /** Đang lưu: không cho đóng bằng Escape/backdrop. */
  busy?: boolean
  /** Control nhận focus khi mở thay cho heading (ví dụ ô Tiêu đề của form tạo). */
  initialFocusRef?: RefObject<HTMLElement | null>
  children: ReactNode | ((api: DrawerApi) => ReactNode)
}

const FOCUSABLE = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
  '[contenteditable="true"]',
].join(',')

function focusableIn(root: HTMLElement): HTMLElement[] {
  return Array.from(root.querySelectorAll<HTMLElement>(FOCUSABLE)).filter(
    (el) => el.getClientRects().length > 0 && el.getAttribute('aria-hidden') !== 'true',
  )
}

let scrollLocks = 0
let bodyOverflow = ''
let bodyPaddingRight = ''

function lockBodyScroll() {
  if (scrollLocks++ > 0) return
  const gap = window.innerWidth - document.documentElement.clientWidth
  bodyOverflow = document.body.style.overflow
  bodyPaddingRight = document.body.style.paddingRight
  document.body.style.overflow = 'hidden'
  if (gap > 0) document.body.style.paddingRight = `${gap}px`
}

function unlockBodyScroll() {
  scrollLocks = Math.max(0, scrollLocks - 1)
  if (scrollLocks > 0) return
  document.body.style.overflow = bodyOverflow
  document.body.style.paddingRight = bodyPaddingRight
}

export function Drawer(props: DrawerProps) {
  if (!props.open) return null
  return <DrawerPanel {...props} />
}

function DrawerPanel({
  onClose,
  title,
  kicker,
  description,
  headActions,
  className,
  closeLabel = 'Đóng',
  dirty = false,
  dirtyTitle = 'Đóng và bỏ thay đổi?',
  dirtyDescription = 'Thay đổi chưa lưu sẽ mất. Bạn có thể quay lại panel để lưu trước.',
  busy = false,
  initialFocusRef,
  children,
}: DrawerProps) {
  const titleId = useId()
  const panelRef = useRef<HTMLElement>(null)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const [confirmOpen, setConfirmOpen] = useState(false)
  const confirmOpenRef = useRef(false)
  confirmOpenRef.current = confirmOpen
  const dirtyRef = useRef(dirty)
  dirtyRef.current = dirty
  const busyRef = useRef(busy)
  busyRef.current = busy
  useFocusReturn(true)

  const requestClose = useCallback(() => {
    if (busyRef.current) return
    if (dirtyRef.current) setConfirmOpen(true)
    else onClose()
  }, [onClose])

  useEffect(() => {
    lockBodyScroll()
    const timer = window.setTimeout(() => {
      const target = initialFocusRef?.current ?? headingRef.current
      target?.focus()
    }, 0)
    return () => {
      window.clearTimeout(timer)
      unlockBodyScroll()
    }
    // initialFocusRef chỉ dùng lúc mở
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      const panel = panelRef.current
      if (!panel || confirmOpenRef.current) return
      if (event.key === 'Escape') {
        if (busyRef.current) return
        // Để Ant Select tự đóng dropdown trước, Escape lần sau mới đóng drawer.
        if (panel.querySelector('.ant-select-open')) return
        event.preventDefault()
        requestClose()
        return
      }
      if (event.key !== 'Tab') return
      const items = focusableIn(panel)
      const active = document.activeElement as HTMLElement | null
      if (items.length === 0) {
        event.preventDefault()
        headingRef.current?.focus()
        return
      }
      const first = items[0]
      const last = items[items.length - 1]
      if (!active || !panel.contains(active)) {
        event.preventDefault()
        ;(event.shiftKey ? last : first).focus()
        return
      }
      if (event.shiftKey && (active === first || active === headingRef.current)) {
        event.preventDefault()
        last.focus()
      } else if (!event.shiftKey && active === last) {
        event.preventDefault()
        first.focus()
      }
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [requestClose])

  const api: DrawerApi = { requestClose, close: onClose }

  return createPortal(
    <>
      <button type="button" className="drawer-backdrop" tabIndex={-1} aria-label={closeLabel} onClick={requestClose} />
      <aside
        ref={panelRef}
        className={`drawer${className ? ` ${className}` : ''}`}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={busy || undefined}
      >
        <header className="drawer-head">
          <div className="drawer-head-copy">
            {kicker ? <span className="section-kicker">{kicker}</span> : null}
            <h2 id={titleId} ref={headingRef} tabIndex={-1}>{title}</h2>
            {description ? <p>{description}</p> : null}
          </div>
          <span className="drawer-head-actions">
            {headActions}
            <button type="button" className="icon-button" aria-label={closeLabel} onClick={requestClose}><Icon name="close" size={17} /></button>
          </span>
        </header>
        {typeof children === 'function' ? children(api) : children}
      </aside>
      <ConfirmDialog
        open={confirmOpen}
        title={dirtyTitle}
        description={dirtyDescription}
        confirmLabel="Bỏ thay đổi"
        danger
        onCancel={() => setConfirmOpen(false)}
        onConfirm={() => { setConfirmOpen(false); onClose() }}
      />
    </>,
    document.body,
  )
}
