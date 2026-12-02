import { useEffect, useMemo, useRef, useState, type CSSProperties, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Link, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { canOpenPage } from '../auth/pageAccess'
import { useWorkspace } from '../auth/WorkspaceContext'
import { envRibbon, useAppConfig } from '../lib/appConfig'
import { initials, timeAgo } from '../lib/format'
import { getTheme, toggleTheme } from '../lib/theme'
import { useRealtime } from '../realtime/useRealtime'
import type { DashboardSummary, EbayAccount, InAppAlertList, User, WorkTask } from '../types'
import { AppSelect } from './AppSelect'
import { CommandPalette } from './CommandPalette'
import { Drawer } from './Drawer'
import { Icon, type IconName } from './Icon'
import { AppShell } from '../ui/AppShell'
import { Tabs } from '../ui/Tabs'
import { useFocusReturn } from './useFocusReturn'
import './AppLayout.css'

function roleLabel(role: string): string {
  if (role === 'SystemAdmin') return 'Quản trị hệ thống'
  if (role === 'TeamAdmin') return 'Quản trị team'
  if (role === 'Accountant') return 'Kế toán'
  return 'Nhân viên vận hành'
}

const NAV_COLLAPSED_KEY = 'em.nav.collapsed'

function readNavCollapsed(): boolean {
  try { return localStorage.getItem(NAV_COLLAPSED_KEY) === 'true' } catch { return false }
}

function avatarStyle(id: string): CSSProperties {
  // Hash ổn định giữ cùng màu cho người dùng khi đổi trang hoặc tải lại.
  let hash = 0
  for (const char of id) hash = ((hash * 31) + char.charCodeAt(0)) >>> 0
  const tone = hash % 12 + 1
  return { background: `var(--av-${tone})`, color: `var(--av-${tone}-fg)` }
}

function NavigationGroup({ label, children }: { label: string; children: ReactNode }) {
  return (
    <section className="nav-group" aria-label={label}>
      <h2 className="nav-kicker">{label}</h2>
      <div className="nav-group-items">{children}</div>
    </section>
  )
}

function NavigationItem({
  to,
  icon,
  label,
  count,
  onClick,
  end = false,
  collapsed = false,
}: {
  to: string
  icon: IconName
  label: string
  count?: number
  onClick: () => void
  end?: boolean
  collapsed?: boolean
}) {
  const [tooltipTop, setTooltipTop] = useState<number | null>(null)
  const { user } = useAuth()
  useEffect(() => {
    if (tooltipTop === null) return
    const close = () => setTooltipTop(null)
    window.addEventListener('scroll', close, true)
    window.addEventListener('resize', close)
    return () => {
      window.removeEventListener('scroll', close, true)
      window.removeEventListener('resize', close)
    }
  }, [tooltipTop])
  function showTooltip(node: HTMLElement) {
    if (!collapsed || window.innerWidth < 900) return
    const rect = node.getBoundingClientRect()
    setTooltipTop(rect.top + rect.height / 2)
  }
  if (!canOpenPage(user?.role, to)) return null
  return (
    <NavLink to={to} end={end} className={({ isActive }) => `nav-item${isActive ? ' active' : ''}`} onClick={() => { setTooltipTop(null); onClick() }} onMouseEnter={(event) => showTooltip(event.currentTarget)} onMouseLeave={() => setTooltipTop(null)} onFocus={(event) => showTooltip(event.currentTarget)} onBlur={() => setTooltipTop(null)}>
      <span className="n-icon"><Icon name={icon} size={18} /></span>
      <span className="nav-item-label">{label}</span>
      {count && count > 0 ? <span className="n-count" aria-label={`${count} mục cần xử lý`}>{count}</span> : null}
      {tooltipTop !== null && collapsed ? createPortal(<span className="nav-tooltip" style={{ top: tooltipTop }} aria-hidden="true">{label}</span>, document.body) : null}
    </NavLink>
  )
}

export function AppLayout() {
  const { user, logout } = useAuth()
  const { workspace, setWorkspace } = useWorkspace()
  const location = useLocation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const [menuOpen, setMenuOpen] = useState(false)
  const [navCollapsed, setNavCollapsed] = useState(readNavCollapsed)
  const [storeOpen, setStoreOpen] = useState(false)
  const storeRef = useRef<HTMLDivElement>(null)
  useFocusReturn(storeOpen)
  const [paletteOpen, setPaletteOpen] = useState(false)
  const [alertsOpen, setAlertsOpen] = useState(false)
  const [accountOpen, setAccountOpen] = useState(false)
  const [theme, setTheme] = useState(getTheme)
  const appConfig = useAppConfig()
  useRealtime()

  useEffect(() => {
    try { localStorage.setItem(NAV_COLLAPSED_KEY, String(navCollapsed)) } catch { /* Vẫn thu gọn được khi trình duyệt chặn lưu tùy chọn. */ }
  }, [navCollapsed])

  useEffect(() => {
    if (!storeOpen) return
    function closeOutside(event: MouseEvent) {
      const target = event.target as Element | null
      if (storeRef.current?.contains(target) || target?.closest('.ant-select-dropdown')) return
      setStoreOpen(false)
    }
    document.addEventListener('mousedown', closeOutside)
    return () => document.removeEventListener('mousedown', closeOutside)
  }, [storeOpen])

  const shopId = params.get('shopId') ?? ''
  const days = params.get('days') ?? '30'
  const userId = params.get('userId') ?? ''
  const base = workspace === 'pod' ? '/pod' : '/dropship'

  const dashboard = useQuery({
    queryKey: ['dashboard', days, shopId, userId],
    queryFn: () => {
      const query = new URLSearchParams({ days })
      if (shopId) query.set('shopId', shopId)
      if (userId) query.set('userId', userId)
      return apiFetch<DashboardSummary>(`/api/dashboard/summary?${query}`)
    },
  })
  const stores = useQuery({
    queryKey: ['ebay-accounts'],
    queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts'),
  })
  const users = useQuery({
    queryKey: ['users'],
    queryFn: () => apiFetch<User[]>('/api/users'),
  })
  const myTasks = useQuery({
    queryKey: ['tasks', 'mine'],
    queryFn: () => apiFetch<WorkTask[]>('/api/tasks?mine=true'),
  })
  const notifications = useQuery({
    queryKey: ['alerts', 'header'],
    queryFn: () => apiFetch<InAppAlertList>('/api/alerts?take=20'),
    refetchInterval: 30_000,
  })
  const markAlertRead = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/alerts/${id}/read`, { method: 'PUT' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['alerts'] }),
  })
  const markAllAlertsRead = useMutation({
    mutationFn: () => apiFetch<{ count: number }>('/api/alerts/read-all', { method: 'PUT' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['alerts'] }),
  })

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
        event.preventDefault()
        setPaletteOpen(true)
      }
      if (event.key === 'Escape') {
        setPaletteOpen(false)
        setAccountOpen(false)
        setMenuOpen(false)
        setStoreOpen(false)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  function closeMenu() {
    setMenuOpen(false)
  }

  function switchWorkspace(next: 'pod' | 'ds') {
    closeMenu()
    if (next === workspace) return
    setWorkspace(next)
    const nextBase = next === 'pod' ? '/pod' : '/dropship'
    if (location.pathname.startsWith(base)) {
      const segment = location.pathname.slice(base.length).split('/').filter(Boolean)[0] ?? ''
      const target = segment
      navigate(`${nextBase}${target ? `/${target}` : ''}`)
    }
  }

  function patchQuery(next: Record<string, string>) {
    const query = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value) query.set(key, value)
      else query.delete(key)
    }
    setParams(query, { replace: true })
  }

  const pageIdentity = useMemo(() => {
    const path = location.pathname
    // Nhóm khớp với sidebar: Tổng quan · Kinh doanh · Vận hành · Tài chính & Phân tích · Cài đặt
    if (path.startsWith(`${base}/source`)) return ['Kinh doanh', 'Nguồn sản phẩm']
    if (path.startsWith(`${base}/products`)) return ['Kinh doanh', 'Sản phẩm']
    if (path.startsWith(`${base}/listings`)) return ['Kinh doanh', 'Listing']
    if (path.startsWith(`${base}/templates`)) return ['Kinh doanh', 'Mẫu listing']
    if (path.startsWith(`${base}/crawler`)) return ['Kinh doanh', 'Thu thập sản phẩm']
    if (path.startsWith(`${base}/ai`)) return ['Kinh doanh', 'AI Studio']
    if (path.startsWith('/orders')) return ['Vận hành', 'Đơn hàng']
    if (path.startsWith('/inbox')) return ['Vận hành', 'Tin nhắn']
    if (path.startsWith('/my-work')) return ['Tổng quan', 'Công việc']
    if (path.startsWith('/finance')) return ['Tài chính & Phân tích', 'Tài chính']
    if (path.startsWith('/analytics')) return ['Tài chính & Phân tích', 'Phân tích']
    if (path.startsWith('/account-health')) return ['Tài chính & Phân tích', 'Sức khỏe tài khoản']
    if (path.startsWith('/users')) return ['Cài đặt', 'Thành viên']
    if (path.startsWith('/staff-access')) return ['Cài đặt', 'Nhân sự & Phân quyền']
    if (path.startsWith('/teams')) return ['Cài đặt', 'Team']
    if (path.startsWith('/settings/notifications')) return ['Cài đặt', 'Cảnh báo']
    if (path.startsWith('/audit-logs')) return ['Cài đặt', 'Nhật ký hệ thống']
    if (path.startsWith('/settings')) return ['Cài đặt', 'Cài đặt chung']
    if (path.startsWith('/ebay-accounts')) return ['Cài đặt', 'Cửa hàng']
    return ['Tổng quan', workspace === 'pod' ? 'Kho POD' : 'Kho Dropship']
  }, [location.pathname, base, workspace])

  const unread = dashboard.data?.unreadMessages ?? 0
  const pendingOrders = dashboard.data?.pendingFulfillment ?? 0
  const failedListings = dashboard.data?.failedListings ?? 0
  const alerts = notifications.data?.items ?? []
  const unreadAlerts = notifications.data?.unreadCount ?? 0
  const openTaskCount = myTasks.data?.filter((task) => task.status !== 'Done' && task.status !== 'Cancelled').length

  const activeStore = stores.data?.find((store) => store.id === shopId)
  const storeLabel = activeStore ? activeStore.displayName || activeStore.storeName || activeStore.username : 'Tất cả cửa hàng'
  const storeSelect = (
    <AppSelect value={shopId} onChange={(event) => { patchQuery({ shopId: event.target.value }); setStoreOpen(false) }} aria-label="Phạm vi cửa hàng">
      <option value="">Tất cả cửa hàng</option>
      {stores.data?.map((store) => <option key={store.id} value={store.id}>{store.displayName || store.storeName || store.username}</option>)}
    </AppSelect>
  )

  // AppShell lo khung và tiêu đề trang; AppLayout giữ nguyên dữ liệu và thao tác điều hướng.
  const sidebar = (
    <>
        <div className="nav-brand">
          <Link to={base} className="brand-inline" onClick={closeMenu} aria-label="Tổng quan Manus Hub">
            <span className="brand-mark" aria-hidden="true">M</span>
            <span className="brand-copy"><strong>Manus Hub</strong></span>
          </Link>
          <button type="button" className="icon-button collapse-menu" aria-label={navCollapsed ? 'Mở rộng điều hướng' : 'Thu gọn điều hướng'} aria-expanded={!navCollapsed} onClick={() => setNavCollapsed((value) => !value)}>
            <Icon name={navCollapsed ? 'next' : 'previous'} size={18} />
          </button>
          <button type="button" className="icon-button close-menu" aria-label="Đóng điều hướng" onClick={closeMenu}>
            <Icon name="close" size={18} />
          </button>
        </div>

        <Tabs variant="segmented" className="workspace-switcher" ariaLabel="Không gian làm việc đang chọn" items={[{ id: 'pod', label: 'POD' }, { id: 'ds', label: 'Dropship' }]} value={workspace} onChange={switchWorkspace} />

        <div className="nav-scroll">
          <NavigationGroup label="Tổng quan">
            <NavigationItem collapsed={navCollapsed} to={base} end icon="dashboard" label="Tổng quan" onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to="/my-work" icon="check" label="Công việc" count={openTaskCount} onClick={closeMenu} />
          </NavigationGroup>

          <NavigationGroup label="Kinh doanh">
            <NavigationItem collapsed={navCollapsed} to={`${base}/source-products`} icon="source" label="Nguồn sản phẩm" onClick={closeMenu} />
            {workspace === 'ds' && user?.role !== 'Accountant' ? <NavigationItem collapsed={navCollapsed} to="/dropship/trending" icon="zap" label="Sản phẩm trending" onClick={closeMenu} /> : null}
            <NavigationItem collapsed={navCollapsed} to={`${base}/products`} icon="product" label="Sản phẩm" onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to={`${base}/listings`} icon="listing" label="Listing" count={failedListings} onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to={`${base}/templates`} icon="palette" label="Mẫu listing" onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to={`${base}/crawler`} icon="scan" label="Thu thập sản phẩm" onClick={closeMenu} />
            {workspace === 'ds' && user?.role !== 'Accountant' ? <NavigationItem collapsed={navCollapsed} to="/dropship/csv" icon="note" label="Xuất CSV eBay" onClick={closeMenu} /> : null}
            <NavigationItem collapsed={navCollapsed} to={`${base}/ai`} icon="sparkles" label="AI Studio" onClick={closeMenu} />
          </NavigationGroup>

          <NavigationGroup label="Vận hành">
            <NavigationItem collapsed={navCollapsed} to="/orders" icon="orders" label="Đơn hàng" count={pendingOrders} onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to="/inbox" icon="chat" label="Tin nhắn" count={unread} onClick={closeMenu} />
          </NavigationGroup>

          <NavigationGroup label="Tài chính & Phân tích">
            {user?.role !== 'Employee' ? <NavigationItem collapsed={navCollapsed} to="/finance" icon="finance" label="Tài chính" onClick={closeMenu} /> : null}
            {user?.role !== 'Employee' ? <NavigationItem collapsed={navCollapsed} to="/analytics" icon="dashboard" label="Phân tích" onClick={closeMenu} /> : null}
            <NavigationItem collapsed={navCollapsed} to="/account-health" icon="activity" label="Sức khỏe tài khoản" onClick={closeMenu} />
          </NavigationGroup>

          <NavigationGroup label="Cài đặt">
            <NavigationItem collapsed={navCollapsed} to="/ebay-accounts" icon="store" label="Cửa hàng" onClick={closeMenu} />
            <NavigationItem collapsed={navCollapsed} to="/users" icon="users" label="Thành viên" onClick={closeMenu} />
            {user?.role === 'SystemAdmin' ? <NavigationItem collapsed={navCollapsed} to="/teams" icon="team" label="Team" onClick={closeMenu} /> : null}
            {(user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin') ? <NavigationItem collapsed={navCollapsed} to="/settings/notifications" icon="broadcast" label="Cảnh báo" onClick={closeMenu} /> : null}
            {(user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin') ? <NavigationItem collapsed={navCollapsed} to="/audit-logs" icon="note" label="Nhật ký hệ thống" onClick={closeMenu} /> : null}
          </NavigationGroup>
        </div>

        <div className="nav-foot">
          <NavigationItem collapsed={navCollapsed} to="/settings" end icon="settings" label="Cài đặt" onClick={closeMenu} />
        </div>
    </>
  )

  const leading = (
    <button type="button" className="icon-button menu-button" aria-label="Mở điều hướng" aria-expanded={menuOpen} onClick={() => setMenuOpen(true)}>
      <Icon name="menu" size={19} />
    </button>
  )

  const header = (
    <div className="top-right">
      <div className={`environment-badge${appConfig.isProduction ? ' is-production' : ''}`} role="status" title={envRibbon(appConfig.isProduction, appConfig.loaded)} aria-label={envRibbon(appConfig.isProduction, appConfig.loaded)}>
        <span className="environment-mark" aria-hidden="true" />
        <span>{appConfig.loaded ? appConfig.isProduction ? 'Production' : 'Sandbox' : '…'}</span>
      </div>
      <div className="top-store" ref={storeRef}>
        <button type="button" className="tsw ui-btn ui-btn--secondary top-store-button" aria-label={`Phạm vi cửa hàng: ${storeLabel}`} aria-expanded={storeOpen} onClick={() => setStoreOpen((value) => !value)}>
          <Icon name="store" size={16} /><span>{storeLabel}</span><Icon name="chevronDown" size={12} />
        </button>
        {storeOpen ? <div className="top-store-popover"><label><span>Phạm vi cửa hàng</span>{storeSelect}</label></div> : null}
      </div>
      <button type="button" className="gsearch" onClick={() => setPaletteOpen(true)} aria-label="Mở tìm kiếm toàn cục">
        <Icon name="search" size={16} />
        <span>Tìm đơn, listing, khách hàng</span>
        <span className="kbd" aria-hidden="true">⌘K</span>
      </button>
      <button type="button" className="icon-button notification-button" onClick={() => setAlertsOpen((value) => !value)} aria-label={`Thông báo${unreadAlerts ? `, ${unreadAlerts} mục chưa đọc` : ''}`} aria-expanded={alertsOpen}>
        <Icon name="bell" size={17} />
        {unreadAlerts > 0 ? <span className="notification-dot" aria-hidden="true" /> : null}
      </button>
      <button type="button" className="icon-button theme-button" onClick={() => setTheme(toggleTheme())} aria-label={theme === 'dark' ? 'Chuyển sang giao diện sáng' : 'Chuyển sang giao diện tối'}>
        <Icon name={theme === 'dark' ? 'sun' : 'moon'} size={17} />
      </button>
      <div className="user-chip">
        <button type="button" className="tsw avatar-me" style={avatarStyle(user?.id ?? '')} onClick={() => setAccountOpen((value) => !value)} aria-label="Mở menu tài khoản" aria-expanded={accountOpen}>
          {initials(user?.displayName)}
        </button>
        {accountOpen ? (
          <div className="account-menu" role="menu">
            <div className="account-summary">
              <strong>{user?.displayName}</strong>
              <span>{user?.email}</span>
              <small>{roleLabel(user?.role ?? '')}</small>
            </div>
            <label className="account-store-filter"><span>Phạm vi cửa hàng</span>{storeSelect}</label>
            <button type="button" className="account-alert-action" role="menuitem" onClick={() => { setAlertsOpen(true); setAccountOpen(false) }}>Thông báo{unreadAlerts ? ` (${unreadAlerts})` : ''}</button>
            <button type="button" className="account-theme-action" role="menuitem" onClick={() => { setTheme(toggleTheme()); setAccountOpen(false) }}>{theme === 'dark' ? 'Giao diện sáng' : 'Giao diện tối'}</button>
            <Link to="/settings" role="menuitem" onClick={() => setAccountOpen(false)}>Cài đặt</Link>
            <Link to="/users" role="menuitem" onClick={() => setAccountOpen(false)}>Thành viên</Link>
            <button type="button" role="menuitem" onClick={logout}>Đăng xuất</button>
          </div>
        ) : null}
      </div>
    </div>
  )

  return (
    <>
      <AppShell sidebar={sidebar} sidebarOpen={menuOpen} sidebarCollapsed={navCollapsed} onCloseSidebar={closeMenu} fallbackTitle={pageIdentity[1]} leading={leading} header={header}>
        <Outlet context={{ days, shopId, userId, users: users.data ?? [], patchQuery }} />
      </AppShell>

        <Drawer
          open={alertsOpen}
          onClose={() => setAlertsOpen(false)}
          className="alert-drawer"
          title="Thông báo"
          description={unreadAlerts > 0 ? `${unreadAlerts} mục chưa đọc trên website.` : 'Bạn đã xem tất cả thông báo.'}
          closeLabel="Đóng thông báo"
          headActions={unreadAlerts > 0 ? <button type="button" className="btn sm ghost" disabled={markAllAlertsRead.isPending} onClick={() => markAllAlertsRead.mutate()}>Đọc tất cả</button> : null}
        >
          {alerts.length === 0 ? (
            <div className="empty">
              <Icon name="check" size={24} />
              <strong>Chưa có thông báo</strong>
              <p>Cảnh báo vận hành mới sẽ xuất hiện tại đây.</p>
            </div>
          ) : (
            <ul className="alert-list">
              {alerts.map((alert) => (
                <li key={alert.id} className={alert.isRead ? 'is-read' : 'is-unread'}>
                  <button type="button" onClick={() => { if (!alert.isRead) markAlertRead.mutate(alert.id); if (alert.href) navigate(alert.href); setAlertsOpen(false) }}>
                    <span className="alert-icon"><Icon name="alert" size={16} /></span>
                    <span><strong>{alert.title}</strong><small>{alert.eventLabel} · {timeAgo(alert.at)}</small></span>
                    <Icon name="arrow" size={14} />
                  </button>
                </li>
              ))}
            </ul>
          )}
        </Drawer>

      {paletteOpen ? <CommandPalette open onClose={() => setPaletteOpen(false)} /> : null}
    </>
  )
}
