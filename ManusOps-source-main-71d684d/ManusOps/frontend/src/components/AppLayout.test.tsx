import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AppLayout } from './AppLayout'

const state = vi.hoisted(() => ({ role: 'SystemAdmin', isProduction: true, setWorkspace: vi.fn(), logout: vi.fn() }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'user-one', displayName: 'Người kiểm thử', email: 'qa@example.test', role: state.role }, logout: state.logout }) }))
vi.mock('../auth/WorkspaceContext', () => ({ useWorkspace: () => ({ workspace: 'ds', setWorkspace: state.setWorkspace }) }))
vi.mock('../realtime/useRealtime', () => ({ useRealtime: () => {} }))
vi.mock('../lib/appConfig', async (importOriginal) => ({ ...(await importOriginal<typeof import('../lib/appConfig')>()), useAppConfig: () => ({ loaded: true, isProduction: state.isProduction, env: state.isProduction ? 'Production' : 'Sandbox' }) }))
vi.mock('../api/client', () => ({ apiFetch: vi.fn(async (url: string) => {
  if (url.startsWith('/api/dashboard/summary')) return { unreadMessages: 3, pendingFulfillment: 4, failedListings: 1 }
  if (url === '/api/ebay-accounts') return [{ id: 'shop-one', displayName: 'Cửa hàng QA', storeName: 'QA', username: 'qa' }]
  if (url.startsWith('/api/alerts')) return { items: [], unreadCount: 2 }
  return []
}) }))

function LocationState() {
  const location = useLocation()
  return <output aria-label="Địa chỉ hiện tại">{location.pathname}{location.search}</output>
}

function renderLayout(path = '/orders') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={client}><MemoryRouter initialEntries={[path]}><Routes><Route element={<AppLayout />}><Route path="*" element={<LocationState />} /></Route></Routes></MemoryRouter></QueryClientProvider>)
}

const storageDescriptor = Object.getOwnPropertyDescriptor(globalThis, "localStorage")

beforeEach(() => {
  const values = new Map<string, string>()
  // Node có thể cung cấp localStorage không đầy đủ; fixture tách khỏi trạng thái máy chạy test.
  Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => { values.set(key, value) },
    clear: () => values.clear(),
  } })
  document.documentElement.removeAttribute('data-theme')
  state.role = 'SystemAdmin'
  state.isProduction = true
  vi.clearAllMocks()
})
afterEach(() => {
  vi.restoreAllMocks()
  if (storageDescriptor) Object.defineProperty(globalThis, 'localStorage', storageDescriptor)
  else Reflect.deleteProperty(globalThis, 'localStorage')
})

describe('AppLayout Aven', () => {
  it('giữ cảnh báo Production có nội dung đầy đủ và đưa hồ sơ lên thanh trên', async () => {
    renderLayout()
    const badge = screen.getByRole('status', { name: 'Môi trường Production. Dữ liệu, đơn hàng và số tiền là dữ liệu thật.' })
    expect(badge).toHaveTextContent('Production')
    expect(badge).toHaveAttribute('title', 'Môi trường Production. Dữ liệu, đơn hàng và số tiền là dữ liệu thật.')
    const sidebar = screen.getByRole('complementary', { name: 'Điều hướng chính' })
    expect(within(sidebar).queryByText('Người kiểm thử')).not.toBeInTheDocument()
    expect(within(sidebar).getByRole('link', { name: 'Cài đặt' })).toHaveAttribute('href', '/settings')
    fireEvent.click(screen.getByRole('button', { name: 'Mở menu tài khoản' }))
    expect(await screen.findByText('Người kiểm thử')).toBeVisible()
    fireEvent.click(screen.getByRole('menuitem', { name: 'Đăng xuất' }))
    expect(state.logout).toHaveBeenCalledOnce()
  })

  it('ghi và phục hồi trạng thái thu gọn mà vẫn giữ nhãn điều hướng', () => {
    const view = renderLayout()
    fireEvent.click(screen.getByRole('button', { name: 'Thu gọn điều hướng' }))
    expect(screen.getByRole('complementary', { name: 'Điều hướng chính' })).toHaveClass('is-collapsed')
    expect(localStorage.getItem('em.nav.collapsed')).toBe('true')
    expect(screen.getByRole('link', { name: /Đơn hàng/ })).toHaveAttribute('href', '/orders')
    view.unmount()
    renderLayout()
    expect(screen.getByRole('button', { name: 'Mở rộng điều hướng' })).toHaveAttribute('aria-expanded', 'false')
  })

  it('vẫn thu gọn được khi trình duyệt chặn lưu tùy chọn sidebar', () => {
    const originalGet = localStorage.getItem.bind(localStorage)
    const originalSet = localStorage.setItem.bind(localStorage)
    vi.spyOn(localStorage, 'getItem').mockImplementation(function (this: Storage, key) {
      if (key === 'em.nav.collapsed') throw new Error('Storage blocked')
      return originalGet(key)
    })
    vi.spyOn(localStorage, 'setItem').mockImplementation(function (this: Storage, key, value) {
      if (key === 'em.nav.collapsed') throw new Error('Storage blocked')
      return originalSet(key, value)
    })
    renderLayout()
    fireEvent.click(screen.getByRole('button', { name: 'Thu gọn điều hướng' }))
    expect(screen.getByRole('button', { name: 'Mở rộng điều hướng' })).toBeInTheDocument()
  })

  it('Tabs đổi kho giữ đúng trang tương ứng', () => {
    renderLayout('/dropship/products')
    fireEvent.click(screen.getByRole('tab', { name: 'POD' }))
    expect(state.setWorkspace).toHaveBeenCalledWith('pod')
    expect(screen.getByLabelText('Địa chỉ hiện tại')).toHaveTextContent('/pod/products')
  })

  it('chọn cửa hàng qua popover giữ các query khác', async () => {
    renderLayout('/orders?days=7&userId=u1')
    fireEvent.click(screen.getByRole('button', { name: 'Phạm vi cửa hàng: Tất cả cửa hàng' }))
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Phạm vi cửa hàng' }))
    fireEvent.click(await screen.findByText('Cửa hàng QA'))
    await waitFor(() => expect(screen.getByLabelText('Địa chỉ hiện tại')).toHaveTextContent('/orders?days=7&userId=u1&shopId=shop-one'))
    expect(screen.queryByRole('combobox', { name: 'Phạm vi cửa hàng' })).not.toBeInTheDocument()
  })

  it('không mở rộng quyền điều hướng của Employee', () => {
    state.role = 'Employee'
    state.isProduction = false
    renderLayout()
    const sidebar = screen.getByRole('complementary', { name: 'Điều hướng chính' })
    expect(within(sidebar).queryByRole('link', { name: 'Tài chính' })).not.toBeInTheDocument()
    expect(within(sidebar).queryByRole('link', { name: 'Phân tích' })).not.toBeInTheDocument()
    expect(within(sidebar).queryByRole('link', { name: 'Team' })).not.toBeInTheDocument()
    expect(screen.getByRole('status', { name: /Môi trường Sandbox/ })).toHaveTextContent('Sandbox')
  })
})
