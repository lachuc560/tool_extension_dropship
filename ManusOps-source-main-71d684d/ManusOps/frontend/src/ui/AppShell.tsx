import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { TopbarSlotContext, type TopbarSlot } from './TopbarSlotContext'

/** AppLayout giữ dữ liệu và điều hướng; AppShell chỉ quản lý bề mặt và vị trí tiêu đề. */
export function AppShell({ sidebar, sidebarOpen = false, sidebarCollapsed = false, onCloseSidebar, ribbon, header, leading, fallbackTitle, children }: {
  sidebar: ReactNode
  sidebarOpen?: boolean
  sidebarCollapsed?: boolean
  onCloseSidebar?: () => void
  ribbon?: ReactNode
  header: ReactNode
  leading?: ReactNode
  fallbackTitle?: ReactNode
  children: ReactNode
}) {
  const sidebarRef = useRef<HTMLElement>(null)
  const closeSidebarRef = useRef(onCloseSidebar)
  useLayoutEffect(() => { closeSidebarRef.current = onCloseSidebar }, [onCloseSidebar])
  const [slot, setSlot] = useState<TopbarSlot | null>(null)
  const [mobile, setMobile] = useState(() => typeof window.matchMedia === 'function' && window.matchMedia('(max-width: 899px)').matches)
  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return
    const query = window.matchMedia('(max-width: 899px)')
    const onChange = () => setMobile(query.matches)
    query.addEventListener('change', onChange)
    return () => query.removeEventListener('change', onChange)
  }, [])
  useLayoutEffect(() => {
    if (!mobile || !sidebarOpen) return
    const nav = sidebarRef.current
    const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null
    const controls = () => Array.from(nav?.querySelectorAll<HTMLElement>('a[href], button:not(:disabled), [tabindex="0"]') ?? []).filter(node => getComputedStyle(node).display !== 'none')
    controls()[0]?.focus()
    function onKey(event: KeyboardEvent) {
      if (event.key === 'Escape') { event.preventDefault(); closeSidebarRef.current?.(); return }
      if (event.key !== 'Tab') return
      const items = controls()
      const first = items[0], last = items[items.length - 1]
      if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last?.focus() }
      else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first?.focus() }
    }
    nav?.addEventListener('keydown', onKey)
    return () => {
      nav?.removeEventListener('keydown', onKey)
      // Chờ workspace bỏ inert trước khi trả focus về nút mở điều hướng.
      queueMicrotask(() => { if (previous?.isConnected) previous.focus() })
    }
  }, [mobile, sidebarOpen])
  return (
    <TopbarSlotContext.Provider value={setSlot}>
      <div className={`app${sidebarCollapsed ? ' app--collapsed' : ''}`}>
        <a className="app-skip" href="#app-main">Đến nội dung chính</a>
        {sidebarOpen && onCloseSidebar ? <button type="button" className="sidebar-backdrop" aria-label="Đóng điều hướng" onClick={onCloseSidebar} /> : null}
        <aside ref={sidebarRef} className={`nav${sidebarOpen ? ' open' : ''}${sidebarCollapsed ? ' is-collapsed' : ''}`} aria-label="Điều hướng chính" inert={mobile && !sidebarOpen}>{sidebar}</aside>
        <div className="workspace" inert={mobile && sidebarOpen}>
          <header className="topbar">
            <div className="topbar-context">
              {leading}
              <div className="topbar-heading">
                <div className="topbar-title-row">
                  <h1 className="topbar-title">{slot?.title ?? fallbackTitle}</h1>
                  {slot?.info}
                </div>
                {slot?.subtitle ? <div className="topbar-subtitle">{slot.subtitle}</div> : null}
              </div>
            </div>
            {ribbon}
            {header}
          </header>
          <main className="app-main" id="app-main" tabIndex={-1}>{children}</main>
        </div>
      </div>
    </TopbarSlotContext.Provider>
  )
}
