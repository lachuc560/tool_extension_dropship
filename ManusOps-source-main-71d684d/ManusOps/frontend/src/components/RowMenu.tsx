import { useEffect, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Icon } from './Icon'
import { useFocusReturn } from './useFocusReturn'

/**
 * RowMenu - menu hành động cho từng dòng bảng.
 * Popover định vị `fixed` + portal ra document.body: vừa không bị .tbl-wrap
 * (overflow) cắt, vừa không bị animation `.enter` (transform) của panel
 * biến thành containing block làm lệch vị trí. Đóng khi click ra ngoài,
 * Escape, hoặc cuộn trang.
 */

export type RowMenuItem = {
  label: ReactNode
  onClick: () => void
  danger?: boolean
}

export function RowMenu({ items, ariaLabel = 'Hành động' }: { items: RowMenuItem[]; ariaLabel?: string }) {
  const [pos, setPos] = useState<{ top: number; right: number } | null>(null)
  const wrapRef = useRef<HTMLSpanElement>(null)
  const popRef = useRef<HTMLDivElement>(null)

  useFocusReturn(pos !== null)

  useEffect(() => {
    if (!pos) return
    // Bàn phím: đưa focus vào mục đầu tiên khi menu mở, Escape đóng và trả focus về nút.
    popRef.current?.querySelector<HTMLButtonElement>('button')?.focus()
    function close() { setPos(null) }
    function onDown(event: MouseEvent) {
      const target = event.target as Node
      if (wrapRef.current?.contains(target) || popRef.current?.contains(target)) return
      close()
    }
    function onKey(event: KeyboardEvent) {
      if (event.key === 'Escape') close()
    }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    window.addEventListener('scroll', close, true)
    window.addEventListener('resize', close)
    return () => {
      document.removeEventListener('mousedown', onDown)
      document.removeEventListener('keydown', onKey)
      window.removeEventListener('scroll', close, true)
      window.removeEventListener('resize', close)
    }
  }, [pos])

  function toggle(event: React.MouseEvent<HTMLButtonElement>) {
    if (pos) {
      setPos(null)
      return
    }
    const rect = event.currentTarget.getBoundingClientRect()
    setPos({ top: rect.bottom + 4, right: Math.max(8, window.innerWidth - rect.right) })
  }

  return (
    <span className="rowmenu" ref={wrapRef}>
      <button type="button" className="icon-btn" aria-label={ariaLabel} aria-expanded={Boolean(pos)} onClick={toggle}><Icon name="more" size={17} /></button>
      {pos ? createPortal(
        <div className="rowmenu-pop" ref={popRef} style={{ top: pos.top, right: pos.right }} role="menu">
          {items.map((item, index) => (
            <button
              key={index}
              type="button"
              role="menuitem"
              className={`tsw${item.danger ? ' danger' : ''}`}
              onClick={() => { setPos(null); item.onClick() }}
            >
              {item.label}
            </button>
          ))}
        </div>,
        document.body,
      ) : null}
    </span>
  )
}
