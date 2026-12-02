import { useEffect, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Icon } from './Icon'
import { useFocusReturn } from './useFocusReturn'

/**
 * FilterChip - chip lọc mở popover để chọn nhiều giá trị.
 * Popover portal ra body + position fixed (cùng lý do RowMenu: thoát overflow của
 * panel và transform của animation .enter). Đóng khi click ra ngoài / Escape / cuộn.
 * Dùng class "tsw" để né catch-all button trong index.css.
 */

export type FilterOption = { id: string; label: ReactNode }

const POP_WIDTH = 240

export function FilterChip({ label, options, selected, onChange, gear = false }: {
  label: string
  options: FilterOption[]
  selected: string[]
  onChange: (next: string[]) => void
  /** true = nút Columns (ẩn/hiện cột): luôn dùng nền mặc định và icon. */
  gear?: boolean
}) {
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null)
  const wrapRef = useRef<HTMLSpanElement>(null)
  const popRef = useRef<HTMLDivElement>(null)

  useFocusReturn(pos !== null)

  useEffect(() => {
    if (!pos) return
    // Popover portal ra body nên Tab không tự vào; đưa focus vào lựa chọn đầu tiên khi mở.
    popRef.current?.querySelector<HTMLInputElement>('input')?.focus()
    function close() { setPos(null) }
    function onDown(event: MouseEvent) {
      const target = event.target as Node
      if (wrapRef.current?.contains(target) || popRef.current?.contains(target)) return
      close()
    }
    function onKey(event: KeyboardEvent) {
      if (event.key === 'Escape') close()
    }
    function onScroll(event: Event) {
      // Cuộn bên trong popover thì không đóng
      if (popRef.current && event.target instanceof Node && popRef.current.contains(event.target)) return
      close()
    }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    window.addEventListener('scroll', onScroll, true)
    window.addEventListener('resize', close)
    return () => {
      document.removeEventListener('mousedown', onDown)
      document.removeEventListener('keydown', onKey)
      window.removeEventListener('scroll', onScroll, true)
      window.removeEventListener('resize', close)
    }
  }, [pos])

  function toggleOpen(event: React.MouseEvent<HTMLButtonElement>) {
    if (pos) {
      setPos(null)
      return
    }
    const rect = event.currentTarget.getBoundingClientRect()
    setPos({ top: rect.bottom + 4, left: Math.max(8, Math.min(rect.left, window.innerWidth - POP_WIDTH - 8)) })
  }

  function toggleOption(id: string) {
    onChange(selected.includes(id) ? selected.filter((v) => v !== id) : [...selected, id])
  }

  const active = selected.length > 0

  return (
    <span className="fchip-wrap" ref={wrapRef}>
      <button type="button" className={`tsw fchip${active && !gear ? ' on' : ''}`} onClick={toggleOpen} aria-label={active && !gear ? `${label}: ${selected.length}` : label} aria-expanded={Boolean(pos)}>
        {gear ? <Icon name="settings" size={13} /> : !active ? <Icon name="plus" size={12} /> : null}
        {label}
        {active && !gear ? <span className="fchip-count" aria-hidden="true">{selected.length}</span> : null}
        <Icon name="chevronDown" size={12} />
      </button>
      {pos ? createPortal(
        <div className="fchip-pop" ref={popRef} style={{ top: pos.top, left: pos.left, width: POP_WIDTH }} role="group" aria-label={label}>
          <div className="fchip-list">
            {options.map((option) => (
              <label key={option.id} className="check-row">
                <input type="checkbox" checked={selected.includes(option.id)} onChange={() => toggleOption(option.id)} />
                <span className="fchip-opt">{option.label}</span>
              </label>
            ))}
          </div>
          {!gear && active ? (
            <div className="fchip-foot">
              <button type="button" className="tsw tlink" onClick={() => onChange([])}>Xóa bộ lọc</button>
            </div>
          ) : null}
        </div>,
        document.body,
      ) : null}
    </span>
  )
}
