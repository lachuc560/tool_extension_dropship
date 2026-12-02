import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, expect, it, vi } from 'vitest'
import { BulkPushPanel } from './BulkPushPanel'
import { ToastProvider } from './Toast'
import type { EbayAccount } from '../types'

const { api, auth } = vi.hoisted(() => ({ api: vi.fn(), auth: { user: { id: 'u1', role: 'Employee' } } }))
vi.mock('../api/client', () => ({ apiFetch: api, HttpError: class extends Error {} }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => auth }))
const people = [{ id: 'u1', displayName: 'Mai Anh' }, { id: 'u2', displayName: 'Minh Tú' }, { id: 'u3', displayName: 'Thu Hà' }]
const shops = [
  { id: 's1', teamId: 't1', teamName: 'Team Một', displayName: 'Áo Việt', storeName: 'Viet Store', username: 'viet', environment: 'Sandbox', assignedUsers: people, status: 'Active', listingCount: 12, orderCount30d: 7 },
  { id: 's2', teamId: 't1', teamName: 'Team Một', displayName: 'Quà Tặng', storeName: 'Gift Store', environment: 'Production', assignedUsers: [people[1]], status: 'Active', listingCount: 4, orderCount30d: 2 },
  { id: 's3', teamId: 't2', teamName: 'Team Hai', displayName: 'Đồ Nhà', environment: 'Sandbox', assignedUsers: [people[0]], status: 'Active' },
  { id: 's4', teamId: 't1', teamName: 'Team Một', displayName: 'Shop Hết Hạn', environment: 'Production', assignedUsers: [people[0]], status: 'Expired' },
].map(s => ({ ...s, accessTokenExpiresAt: '2026-09-20T00:00:00Z', connectedAt: '2026-09-01T00:00:00Z', ebayUserId: s.id })) as EbayAccount[]
const setup = {
  locations: [{ id: 'loc1', name: 'Kho Mỹ', detail: 'Austin, TX', enabled: true }, { id: 'loc2', name: 'Kho Hai', detail: 'Dallas, TX', enabled: true }],
  fulfillmentPolicies: [{ id: 'ful1', name: 'Giao tiêu chuẩn', enabled: true }],
  paymentPolicies: [{ id: 'pay1', name: 'Thanh toán ngay', enabled: true }],
  returnPolicies: [{ id: 'ret1', name: 'Đổi trả 30 ngày', enabled: true }],
}
let outcomes: Record<string, string>
let missingAspects: Record<string, string[]>
let warnings: Record<string, string[]>
let storage: Map<string, string>
function mount(productIds = ['p1', 'p2'], stores = shops) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  const panel = (ids: string[]) => <QueryClientProvider client={client}>
    <ToastProvider><MemoryRouter><BulkPushPanel productIds={ids} stores={stores} base="/dropship" onClose={() => {}} /></MemoryRouter></ToastProvider>
  </QueryClientProvider>
  const view = render(panel(productIds))
  return { ...view, rerenderProducts: (ids: string[]) => view.rerender(panel(ids)) }
}
async function choose(label: string, option: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: label }))
  fireEvent.click(await screen.findByText(option, { selector: '.ant-select-item-option-content' }))
}
async function selectOne() {
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Áo Việt' }))
  await screen.findByText('Kho Mỹ · Austin, TX')
}
async function check() {
  fireEvent.click(screen.getByRole('button', { name: /Kiểm tra \d+ × \d+/ }))
  await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/precheck', expect.anything()))
}
beforeEach(() => {
  auth.user.role = 'Employee'
  storage = new Map()
  Object.defineProperty(window, 'localStorage', { configurable: true, value: { getItem: (key: string) => storage.get(key) ?? null, setItem: (key: string, value: string) => storage.set(key, value) } })
  outcomes = {}
  missingAspects = {}
  warnings = {}
  api.mockReset()
  api.mockImplementation((path: string, init?: RequestInit) => {
    if (path.includes('/listing-setup')) return Promise.resolve(setup)
    if (path === '/api/listings/precheck') {
      const body = JSON.parse(String(init?.body))
      return Promise.resolve(body.productIds.flatMap((productId: string) => body.ebayAccountIds.map((ebayAccountId: string) => ({ productId, ebayAccountId, outcome: outcomes[`${productId}/${ebayAccountId}`] ?? 'Ok', missingAspects: missingAspects[`${productId}/${ebayAccountId}`] ?? [], warnings: warnings[`${productId}/${ebayAccountId}`] ?? [] }))))
    }
    if (path === '/api/listings/bulk') {
      const body = JSON.parse(String(init?.body))
      const items = body.productIds.flatMap((productId: string) => body.targets.map((target: { ebayAccountId: string }) => ({ productId, ebayAccountId: target.ebayAccountId, outcome: 'Created', variantTitle: 'Acme Kitchen Tool', variantSource: 'heuristic', variantWarning: 'Biến thể còn giống bản gốc 80%', sku: productId, listingId: `draft-${productId}-${target.ebayAccountId}` })))
      return Promise.resolve({ created: items.length, skipped: 0, failed: 0, items })
    }
    throw new Error(`Unexpected API: ${path}`)
  })
})

it('sends AI variant mode and displays variant warning in result', async () => {
  mount(['p1'])
  await choose('Biến thể nội dung', 'AI sinh tiêu đề + mô tả khác nhau cho từng cửa hàng')
  await selectOne()
  await check()
  const button = screen.getByRole('button', { name: 'Tạo 1 bản nháp' })
  await waitFor(() => expect(button).toBeEnabled())
  fireEvent.click(button)
  await screen.findByRole('link', { name: 'Mở trang Listing' })
  const payload = JSON.parse(String(api.mock.calls.find(([path]) => path === '/api/listings/bulk')?.[1]?.body))
  expect(payload.variantMode).toBe('ai')
  expect(await screen.findByRole('columnheader', { name: 'Tiêu đề biến thể' })).toBeVisible()
  expect(await screen.findByText('Acme Kitchen Tool')).toBeVisible()
  expect(screen.getByText('Biến thể còn giống bản gốc 80%')).toBeVisible()
  expect(screen.queryByRole('button', { name: /Publish|Đăng/ })).not.toBeInTheDocument()
})
