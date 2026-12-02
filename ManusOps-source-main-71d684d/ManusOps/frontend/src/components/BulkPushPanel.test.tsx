import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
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
      const items = body.productIds.flatMap((productId: string) => body.targets.map((target: { ebayAccountId: string }) => ({ productId, ebayAccountId: target.ebayAccountId, outcome: 'Created', sku: productId, listingId: `draft-${productId}-${target.ebayAccountId}` })))
      return Promise.resolve({ created: items.length, skipped: 0, failed: 0, items })
    }
    throw new Error(`Unexpected API: ${path}`)
  })
})

it('shows shop metadata, defaults to my assignments and selects only filtered rows', async () => {
  mount()
  expect(screen.getByRole('table', { name: 'Chọn cửa hàng tạo bản nháp' })).toBeVisible()
  expect(screen.getByText('Viet Store')).toBeVisible()
  expect(screen.getByText('+1')).toBeVisible()
  expect(screen.getByRole('columnheader', { name: 'Listing đang có' })).toBeVisible()
  expect(screen.getByRole('columnheader', { name: 'Đơn 30 ngày' })).toBeVisible()
  expect(screen.queryByRole('checkbox', { name: 'Chọn Quà Tặng' })).not.toBeInTheDocument()
  expect(screen.queryByText('Shop Hết Hạn')).not.toBeInTheDocument()
  fireEvent.change(screen.getByRole('textbox', { name: 'Tìm cửa hàng' }), { target: { value: 'viet' } })
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả đang lọc' }))
  expect(screen.getByRole('checkbox', { name: 'Chọn Áo Việt' })).toBeChecked()
  fireEvent.change(screen.getByRole('textbox', { name: 'Tìm cửa hàng' }), { target: { value: '' } })
  expect(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' })).not.toBeChecked()
  await choose('Người phụ trách', 'Minh Tú')
  expect(screen.getByRole('checkbox', { name: 'Chọn Quà Tặng' })).toBeVisible()
  expect(screen.queryByRole('checkbox', { name: 'Chọn Đồ Nhà' })).not.toBeInTheDocument()
})

it('filters environment, inactive shops and teams only for SystemAdmin', async () => {
  auth.user.role = 'SystemAdmin'
  mount()
  await choose('Người phụ trách', 'Tất cả người phụ trách')
  await choose('Môi trường', 'Production')
  expect(screen.queryByRole('checkbox', { name: 'Chọn Áo Việt' })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Ẩn shop không Active' }))
  expect(screen.getByRole('checkbox', { name: 'Chọn Shop Hết Hạn' })).toBeVisible()
  await choose('Team', 'Team Hai')
  expect(screen.queryByRole('checkbox', { name: 'Chọn Quà Tặng' })).not.toBeInTheDocument()
})

it('persists location and three policies per shop and restores them next time', async () => {
  const view = mount()
  await selectOne()
  await choose('Vị trí kho', 'Kho Hai · Dallas, TX')
  await waitFor(() => expect(JSON.parse(storage.get('bulkpush.target.s1')!)).toMatchObject({ merchantLocationKey: 'loc2', itemLocation: 'Dallas, TX', fulfillmentPolicyId: 'ful1', paymentPolicyId: 'pay1', returnPolicyId: 'ret1' }))
  view.unmount()
  mount()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Áo Việt' }))
  expect(await screen.findByText('Kho Hai · Dallas, TX')).toBeVisible()
})

it('requires precheck, displays each pair, excludes duplicates from unchanged bulk payload and links selected shops', async () => {
  outcomes['p1/s1'] = 'Duplicate'
  mount()
  await selectOne()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' }))
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  await check()
  expect(await screen.findByText('Trùng SKU')).toBeVisible()
  const create = await screen.findByRole('button', { name: 'Tạo 3 bản nháp' })
  await waitFor(() => expect(create).toBeEnabled())
  fireEvent.click(create)
  await screen.findByRole('link', { name: 'Mở trang Listing' })
  const pairs = api.mock.calls.filter(([path]) => path === '/api/listings/bulk').flatMap(([, init]) => {
    const body = JSON.parse(init.body)
    return body.productIds.flatMap((p: string) => body.targets.map((t: { ebayAccountId: string }) => `${p}/${t.ebayAccountId}`))
  })
  expect(pairs.sort()).toEqual(['p1/s3', 'p2/s1', 'p2/s3'])
  expect(new URL(screen.getByRole('link', { name: 'Mở trang Listing' }).getAttribute('href')!, 'http://test').searchParams.get('shopId')).toBe('s1,s3')
  expect(screen.queryByRole('button', { name: /Publish|Đăng/ })).not.toBeInTheDocument()
})

it.each(['ProductNotReady', 'StoreNotActive', 'TeamMismatch'])('blocks creation on red outcome %s', async outcome => {
  outcomes['p1/s1'] = outcome
  mount()
  await selectOne()
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled())
  const row = screen.getByRole('checkbox', { name: 'Chọn Áo Việt' }).closest('tr')!
  await waitFor(() => expect(within(row).getByText(/Chưa sẵn sàng|Cửa hàng không hoạt động|Khác team/)).toBeVisible())
})

it('invalidates precheck when selection changes', async () => {
  mount()
  await selectOne()
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' }))
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
})

it('does not call precheck above the 500-pair limit', async () => {
  mount(Array.from({ length: 501 }, (_, i) => `p${i}`))
  await selectOne()
  expect(screen.getByRole('button', { name: 'Kiểm tra 501 × 1' })).toBeDisabled()
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
})

it('blocks incomplete precheck results instead of treating hidden or missing pairs as Ok', async () => {
  api.mockImplementation((path: string) => Promise.resolve(path.includes('listing-setup') ? setup : []))
  mount()
  await selectOne()
  await check()
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  expect(await screen.findByText(/không trả đủ/i)).toBeVisible()
})

it('discards a late check after a shop was deselected and selected again', async () => {
  let resolveCheck!: (items: unknown[]) => void
  api.mockImplementation((path: string) => path.includes('listing-setup') ? Promise.resolve(setup) : new Promise(resolve => { resolveCheck = resolve }))
  mount()
  await selectOne()
  await check()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Áo Việt' }))
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Áo Việt' }))
  resolveCheck(['p1', 'p2'].map(productId => ({ productId, ebayAccountId: 's1', outcome: 'Ok' })))
  await screen.findByRole('button', { name: 'Kiểm tra 2 × 1' })
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  expect(screen.queryByText('Sẵn sàng')).not.toBeInTheDocument()
})

it('keeps saved policies that are no longer available blocked even after an Ok precheck', async () => {
  storage.set('bulkpush.target.s1', JSON.stringify({ merchantLocationKey: 'loc1', itemLocation: 'Austin, TX', fulfillmentPolicyId: 'removed', paymentPolicyId: 'pay1', returnPolicyId: 'ret1' }))
  mount()
  await selectOne()
  await check()
  expect(await screen.findByText('2 cặp sẵn sàng; 0 cặp trùng sẽ tự bỏ qua.')).toBeVisible()
  expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeDisabled()
  expect(screen.getAllByText(/không còn dùng được: chính sách giao hàng/).length).toBeGreaterThan(0)
})

it('leaves all-duplicate batches disabled without sending a bulk request', async () => {
  outcomes = { 'p1/s1': 'Duplicate', 'p2/s1': 'Duplicate' }
  mount()
  await selectOne()
  await check()
  expect(await screen.findByText('0 cặp sẵn sàng; 2 cặp trùng sẽ tự bỏ qua.')).toBeVisible()
  expect(screen.getByRole('button', { name: 'Tạo 0 bản nháp' })).toBeDisabled()
  expect(api.mock.calls.some(([path]) => path === '/api/listings/bulk')).toBe(false)
})

it('retains confirmed created rows when a later bulk group loses its response, without retrying', async () => {
  const original = api.getMockImplementation()!
  let bulkCalls = 0
  api.mockImplementation((path: string, init?: RequestInit) => {
    if (path === '/api/listings/bulk' && ++bulkCalls === 2) return Promise.reject(new Error('Network failed'))
    return original(path, init)
  })
  outcomes['p1/s1'] = 'Duplicate'
  mount()
  await selectOne()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' }))
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 3 bản nháp' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Tạo 3 bản nháp' }))
  const table = await screen.findByRole('table', { name: 'Kết quả tạo listing nháp theo từng cặp sản phẩm × cửa hàng' })
  expect(within(table).getAllByText('Đã tạo bản nháp')).toHaveLength(1)
  expect(within(table).getAllByText('Lỗi')).toHaveLength(2)
  expect(within(table).getAllByText(/Chưa xác nhận được kết quả/)).toHaveLength(2)
  expect(bulkCalls).toBe(2)
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
})


it('does not revive old precheck when the product selection changes away and back', async () => {
  const view = mount()
  await selectOne()
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  view.rerenderProducts(['p2'])
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  view.rerenderProducts(['p1', 'p2'])
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
})

it('ignores a pending precheck after product selection changes away and back', async () => {
  let resolveCheck!: (items: unknown[]) => void
  api.mockImplementation((path: string) => path.includes('listing-setup') ? Promise.resolve(setup) : new Promise(resolve => { resolveCheck = resolve }))
  const view = mount()
  await selectOne()
  await check()
  view.rerenderProducts(['p2'])
  view.rerenderProducts(['p1', 'p2'])
  resolveCheck(['p1', 'p2'].map(productId => ({ productId, ebayAccountId: 's1', outcome: 'Ok' })))
  await screen.findByRole('button', { name: 'Kiểm tra 2 × 1' })
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
})

it('initializes policies for every filtered shop even beyond the current table page', async () => {
  mount(['p1'], Array.from({ length: 21 }, (_, index) => ({ ...shops[0], id: `many-${index}`, displayName: `Shop ${index + 1}` })))
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả đang lọc' }))
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 21 bản nháp' })).toBeEnabled())
})

it('shows missing aspects in eBay order and counts affected products once while keeping every warning pair in the draft payload', async () => {
  outcomes = { 'p1/s1': 'MissingAspects', 'p1/s3': 'MissingAspects', 'p2/s3': 'MissingAspects' }
  missingAspects = { 'p1/s1': ['Author', 'Book Title', 'Language', 'Format', 'Publisher'], 'p1/s3': ['Author'], 'p2/s3': ['Brand'] }
  mount()
  await selectOne()
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' }))
  await check()
  const badges = await screen.findAllByText('Thiếu thuộc tính')
  expect(badges).toHaveLength(3)
  for (const badge of badges) expect(badge).toHaveClass('warn')
  expect(badges[0]).toHaveAttribute('title', 'Author, Book Title, Language, Format, Publisher')
  expect(badges[1]).toHaveAttribute('title', 'Author')
  expect(screen.getByText('2 sản phẩm còn thiếu thuộc tính bắt buộc — sẽ không đăng được cho tới khi bổ sung')).toBeVisible()
  const create = screen.getByRole('button', { name: 'Tạo 4 bản nháp' })
  await waitFor(() => expect(create).toBeEnabled())
  fireEvent.click(create)
  await screen.findByRole('link', { name: 'Mở trang Listing' })
  const payload = JSON.parse(api.mock.calls.find(([path]) => path === '/api/listings/bulk')![1].body)
  expect(payload.productIds).toEqual(['p1', 'p2'])
  expect(payload.targets.map((target: { ebayAccountId: string }) => target.ebayAccountId)).toEqual(['s1', 's3'])
  expect(screen.queryByText(/sản phẩm còn thiếu thuộc tính bắt buộc/)).not.toBeInTheDocument()
})

it('shows NoCategory as a light red warning and allows all no-category pairs to become drafts', async () => {
  outcomes = { 'p1/s1': 'NoCategory', 'p2/s1': 'NoCategory' }
  mount()
  await selectOne()
  await check()
  const badges = await screen.findAllByText('Chưa có danh mục')
  expect(badges).toHaveLength(2)
  for (const badge of badges) expect(badge).toHaveClass('category-warn')
  expect(screen.queryByText(/cặp lỗi đỏ/)).not.toBeInTheDocument()
  const create = screen.getByRole('button', { name: 'Tạo 2 bản nháp' })
  await waitFor(() => expect(create).toBeEnabled())
  fireEvent.click(create)
  const table = await screen.findByRole('table', { name: 'Kết quả tạo listing nháp theo từng cặp sản phẩm × cửa hàng' })
  expect(within(table).getAllByText('Đã tạo bản nháp')).toHaveLength(2)
})

it.each([
  { outcome: 'Ok', label: 'Cần kiểm tra thuộc tính', color: 'warn', warning: 'Không tải được thuộc tính từ eBay. Vui lòng kiểm tra lại sau.' },
  { outcome: 'NoCategory', label: 'Chưa có danh mục', color: 'category-warn', warning: 'Danh mục không hợp lệ hoặc không còn được hỗ trợ.' },
  { outcome: 'MissingAspects', label: 'Thiếu thuộc tính', color: 'warn', warning: 'Đang dùng dữ liệu thuộc tính đã lưu vì chưa kết nối được eBay.' },
])('preserves taxonomy warnings for $outcome without preventing draft creation', async ({ outcome, label, color, warning }) => {
  outcomes['p1/s1'] = outcome
  warnings['p1/s1'] = [warning]
  if (outcome === 'MissingAspects') missingAspects['p1/s1'] = ['Author', 'Language']
  mount(['p1'])
  await selectOne()
  await check()
  const badge = await screen.findByText(label)
  expect(badge).toHaveClass(color)
  expect(badge).toHaveAttribute('title', outcome === 'MissingAspects' ? `Author, Language\n${warning}` : warning)
  expect(screen.queryByText('Sẵn sàng')).not.toBeInTheDocument()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 1 bản nháp' })).toBeEnabled())
})

it.each(['ProductNotReady', 'StoreNotActive', 'TeamMismatch'])('keeps %s blocking even alongside missing-aspect warnings', async outcome => {
  outcomes = { 'p1/s1': 'MissingAspects', 'p2/s1': outcome }
  missingAspects['p1/s1'] = ['Author']
  mount()
  await selectOne()
  await check()
  expect(await screen.findByText('Thiếu thuộc tính')).toHaveAttribute('title', 'Author')
  expect(screen.getByRole('button', { name: 'Tạo 1 bản nháp' })).toBeDisabled()
  expect(screen.getByText(/Có 1 cặp lỗi đỏ/)).toBeVisible()
})

it('sends matching category inputs to precheck and bulk without unrelated target fields in precheck', async () => {
  mount()
  await selectOne()
  fireEvent.change(screen.getByRole('textbox', { name: /Danh mục eBay dùng chung/ }), { target: { value: 'COMMON' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Danh mục eBay' }), { target: { value: 'SHOP' } })
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  const precheckBody = JSON.parse(api.mock.calls.find(([path]) => path === '/api/listings/precheck')![1].body)
  expect(precheckBody).toEqual({ productIds: ['p1', 'p2'], ebayAccountIds: ['s1'], categoryId: 'COMMON', marketplaceId: 'EBAY_US', targets: [{ ebayAccountId: 's1', categoryId: 'SHOP' }] })
  fireEvent.click(screen.getByRole('button', { name: 'Tạo 2 bản nháp' }))
  await screen.findByRole('link', { name: 'Mở trang Listing' })
  const bulkBody = JSON.parse(api.mock.calls.find(([path]) => path === '/api/listings/bulk')![1].body)
  expect(precheckBody.targets).toEqual(bulkBody.targets.map((target: { ebayAccountId: string; categoryId: string }) => ({ ebayAccountId: target.ebayAccountId, categoryId: target.categoryId })))
  expect(precheckBody.categoryId).toBe(bulkBody.categoryId)
  expect(precheckBody.marketplaceId).toBe(bulkBody.marketplaceId)
})

it.each(['common', 'shop', 'apply-all'])('invalidates aspect results when the %s category changes and uses the new category on the next check', async change => {
  outcomes['p1/s1'] = 'MissingAspects'
  missingAspects['p1/s1'] = ['Author']
  mount()
  await selectOne()
  const firstShop = within(screen.getByRole('group', { name: 'Cấu hình Áo Việt' }))
  if (change === 'apply-all') {
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Đồ Nhà' }))
    fireEvent.change(firstShop.getByRole('textbox', { name: 'Danh mục eBay' }), { target: { value: 'NEW' } })
  }
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeEnabled())
  if (change === 'common') fireEvent.change(screen.getByRole('textbox', { name: /Danh mục eBay dùng chung/ }), { target: { value: 'NEW' } })
  else if (change === 'shop') fireEvent.change(firstShop.getByRole('textbox', { name: 'Danh mục eBay' }), { target: { value: 'NEW' } })
  else fireEvent.click(firstShop.getByRole('button', { name: 'Áp dụng cho tất cả shop đang chọn' }))
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  expect(screen.queryByText('Thiếu thuộc tính')).not.toBeInTheDocument()
  expect(screen.queryByText(/sản phẩm còn thiếu thuộc tính bắt buộc/)).not.toBeInTheDocument()
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeEnabled())
  const request = JSON.parse(api.mock.calls.filter(([path]) => path === '/api/listings/precheck').at(-1)![1].body)
  if (change === 'common') expect(request.categoryId).toBe('NEW')
  else expect(request.targets.every((target: { categoryId: string }) => target.categoryId === 'NEW')).toBe(true)
})

it.each(['common', 'shop'])('discards a late precheck after the %s category changes away and back', async change => {
  let resolveCheck!: (items: unknown[]) => void
  api.mockImplementation((path: string) => path.includes('listing-setup') ? Promise.resolve(setup) : new Promise(resolve => { resolveCheck = resolve }))
  mount()
  await selectOne()
  await check()
  const category = screen.getByRole('textbox', { name: change === 'common' ? /Danh mục eBay dùng chung/ : 'Danh mục eBay' })
  fireEvent.change(category, { target: { value: 'NEW' } })
  fireEvent.change(category, { target: { value: '' } })
  resolveCheck(['p1', 'p2'].map(productId => ({ productId, ebayAccountId: 's1', outcome: 'Ok', missingAspects: [] })))
  await screen.findByRole('button', { name: 'Kiểm tra 2 × 1' })
  expect(screen.getByRole('button', { name: /Tạo .* bản nháp/ })).toBeDisabled()
  expect(screen.queryByText('Sẵn sàng')).not.toBeInTheDocument()
})
