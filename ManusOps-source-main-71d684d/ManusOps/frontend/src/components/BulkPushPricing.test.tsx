import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, expect, it, vi } from 'vitest'
import { BulkPushPanel } from './BulkPushPanel'
import { ToastProvider } from './Toast'
import type { EbayAccount } from '../types'

const { api } = vi.hoisted(() => ({ api: vi.fn() }))
vi.mock('../api/client', () => ({ apiFetch: api, HttpError: class extends Error {} }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'Employee' } }) }))
const stores = ['Áo Việt', 'Quà Tặng'].map((name, i) => ({ id: `s${i + 1}`, teamId: 't1', displayName: name, environment: 'Sandbox', status: 'Active', accessTokenExpiresAt: '2026-09-20T00:00:00Z', assignedUsers: [{ id: 'u1', displayName: 'Mai Anh' }] })) as EbayAccount[]
const setup = { locations: [{ id: 'loc', name: 'Kho Mỹ', enabled: true }], fulfillmentPolicies: [{ id: 'ful', name: 'Giao hàng', enabled: true }], paymentPolicies: [{ id: 'pay', name: 'Thanh toán', enabled: true }], returnPolicies: [{ id: 'ret', name: 'Đổi trả', enabled: true }] }
let storage: Map<string, string>
let currency: string
let basePrice: number
function mount() {
  return render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}><ToastProvider><MemoryRouter>
    <BulkPushPanel productIds={['p1']} productData={{ p1: { salePrice: currency === 'USD' ? basePrice : 350000, currency, quantity: 3, title: 'Cotton shirt' } }} stores={stores} base="/dropship" onClose={() => {}} />
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}
function group(name = 'Áo Việt') { return within(screen.getByRole('group', { name: `Cấu hình ${name}` })) }
async function selectShops() {
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả đang lọc' }))
  await screen.findAllByText('Kho Mỹ')
}
async function mode(name: string, option: string) {
  const input = group(name).getByRole('combobox', { name: 'Chế độ giá' })
  fireEvent.mouseDown(input)
  for (let index = 0; index < ['Theo sản phẩm', 'Đặt giá', 'Tăng/giảm %', 'Cộng/trừ số tiền'].indexOf(option); index++)
    fireEvent.keyDown(input, { key: 'ArrowDown', keyCode: 40 })
  fireEvent.keyDown(input, { key: 'Enter', keyCode: 13 })
}
async function check() {
  fireEvent.click(screen.getByRole('button', { name: 'Kiểm tra 1 × 2' }))
  await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/precheck', expect.anything()))
}
beforeEach(() => {
  currency = 'USD'
  basePrice = 10
  storage = new Map()
  Object.defineProperty(window, 'localStorage', { configurable: true, value: { getItem: (key: string) => storage.get(key) ?? null, setItem: (key: string, value: string) => storage.set(key, value) } })
  api.mockReset()
  api.mockImplementation((path: string, init?: RequestInit) => {
    if (path.includes('/listing-setup')) return Promise.resolve(setup)
    if (path.includes('/category-suggestions')) return Promise.resolve([{ categoryId: '123', name: 'Áo cotton', path: 'Thời trang / Áo cotton' }])
    if (path === '/api/listings/precheck') return Promise.resolve(stores.map(store => ({ productId: 'p1', ebayAccountId: store.id, outcome: currency === 'USD' ? 'Ok' : 'CurrencyMismatch' })))
    if (path === '/api/listings/bulk') {
      const { targets } = JSON.parse(String(init?.body))
      const items = targets.map((target: { ebayAccountId: string; priceValue: number; quantity: number; categoryId: string }) => ({ productId: 'p1', ebayAccountId: target.ebayAccountId, sku: 'TEE-1', outcome: 'Created', price: target.priceValue, quantity: target.quantity, currency: 'USD', categoryId: target.categoryId }))
      return Promise.resolve({ items, created: items.length, skipped: 0, failed: 0 })
    }
    throw new Error(`Unexpected API: ${path}`)
  })
})

it.each([['Đặt giá', '12.995', '$13.00'], ['Đặt giá', '10.075', '$10.08'], ['Tăng/giảm %', '30', '$13.00'], ['Cộng/trừ số tiền', '-2', '$8.00']])('previews %s from the first product with two-decimal rounding', async (label, value, expected) => {
  mount()
  await selectShops()
  await mode('Áo Việt', label)
  fireEvent.change(group().getByRole('spinbutton', { name: 'Giá trị' }), { target: { value } })
  expect(group().getByText(`≈ ${expected} cho sản phẩm đầu tiên`)).toBeVisible()
})

it('persists pricing, quantity zero and category; applies only pricing fields to other selected shops', async () => {
  const view = mount()
  await selectShops()
  await mode('Áo Việt', 'Đặt giá')
  fireEvent.change(group().getByRole('spinbutton', { name: 'Giá trị' }), { target: { value: '24.99' } })
  fireEvent.change(group().getByRole('spinbutton', { name: 'Số lượng' }), { target: { value: '0' } })
  fireEvent.change(group().getByRole('textbox', { name: 'Danh mục eBay' }), { target: { value: 'SHOP' } })
  const before = JSON.parse(storage.get('bulkpush.target.s2')!)
  fireEvent.click(group().getByRole('button', { name: 'Áp dụng cho tất cả shop đang chọn' }))
  await waitFor(() => expect(JSON.parse(storage.get('bulkpush.target.s2')!)).toMatchObject({ ...before, priceMode: 'Set', priceValue: 24.99, quantity: 0, categoryId: 'SHOP' }))
  view.unmount()
  mount()
  await selectShops()
  expect(group().getByRole('spinbutton', { name: 'Giá trị' })).toHaveValue(24.99)
  expect(group().getByRole('spinbutton', { name: 'Số lượng' })).toHaveValue(0)
  expect(group('Quà Tặng').getByRole('textbox', { name: 'Danh mục eBay' })).toHaveValue('SHOP')
})

it('uses the selected shop for category suggestions and saves the picked category', async () => {
  mount()
  await selectShops()
  fireEvent.change(group('Quà Tặng').getByRole('textbox', { name: 'Từ khóa gợi ý danh mục' }), { target: { value: 'shirt' } })
  fireEvent.click(group('Quà Tặng').getByRole('button', { name: 'Gợi ý danh mục' }))
  fireEvent.click((await screen.findByText('Thời trang / Áo cotton')).closest('button')!)
  expect(api).toHaveBeenCalledWith('/api/ebay-accounts/s2/category-suggestions?q=shirt&marketplaceId=EBAY_US')
  expect(group('Quà Tặng').getByRole('textbox', { name: 'Danh mục eBay' })).toHaveValue('123')
})

it('sends distinct shop prices and quantities and displays returned money, quantity and category', async () => {
  mount()
  await selectShops()
  for (const [name, price, quantity, category] of [['Áo Việt', '15', '0', '111'], ['Quà Tặng', '22', '4', '222']]) {
    await mode(name, 'Đặt giá')
    fireEvent.change(group(name).getByRole('spinbutton', { name: 'Giá trị' }), { target: { value: price } })
    fireEvent.change(group(name).getByRole('spinbutton', { name: 'Số lượng' }), { target: { value: quantity } })
    fireEvent.change(group(name).getByRole('textbox', { name: 'Danh mục eBay' }), { target: { value: category } })
  }
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Tạo 2 bản nháp' }))
  const table = within(await screen.findByRole('table', { name: 'Kết quả tạo listing nháp theo từng cặp sản phẩm × cửa hàng' }))
  expect(table.getByRole('columnheader', { name: 'Giá' })).toBeVisible()
  expect(table.getByRole('columnheader', { name: 'SL' })).toBeVisible()
  expect(table.getByRole('columnheader', { name: 'Danh mục' })).toBeVisible()
  expect(table.getByText('$15.00')).toBeVisible()
  expect(table.getByText('$22.00')).toBeVisible()
  expect(table.getByText('0')).toBeVisible()
  expect(table.getByText('111')).toBeVisible()
  expect(table.getByText('222')).toBeVisible()
})

it('shows VND as yellow and allows Set to resolve it without another precheck', async () => {
  currency = 'VND'
  mount()
  await selectShops()
  await check()
  await waitFor(() => expect(screen.getAllByText('Cần giá USD').length).toBe(2))
  for (const badge of screen.getAllByText('Cần giá USD')) expect(badge).toHaveClass('warn')
  expect(screen.queryByText(/≈ \$350,000/)).not.toBeInTheDocument()
  await mode('Áo Việt', 'Đặt giá')
  fireEvent.change(group().getByRole('spinbutton', { name: 'Giá trị' }), { target: { value: '24.99' } })
  expect(group().getByText('≈ $24.99 cho sản phẩm đầu tiên')).toBeVisible()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 1 bản nháp' })).toBeEnabled())
  expect(api.mock.calls.filter(([path]) => path === '/api/listings/precheck')).toHaveLength(1)
})


it('blocks quantities above the API integer limit before sending the batch', async () => {
  mount()
  await selectShops()
  await check()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  fireEvent.change(group().getByRole('spinbutton', { name: 'Số lượng' }), { target: { value: '2147483648' } })
  expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeDisabled()
})


it.each([[10.02, 25, '$12.53'], [10.03, 50, '$15.05']])('previews decimal percentage without binary rounding drift (%s × %s%%)', async (base, percent, expected) => {
  basePrice = base
  mount()
  await selectShops()
  await mode('Áo Việt', 'Tăng/giảm %')
  fireEvent.change(group().getByRole('spinbutton', { name: 'Giá trị' }), { target: { value: String(percent) } })
  expect(group().getByText(`≈ ${expected} cho sản phẩm đầu tiên`)).toBeVisible()
})

it('blocks values beyond decimal capacity before sending while keeping the unused Product value out of the payload', async () => {
  mount()
  await selectShops()
  await mode('Áo Việt', 'Đặt giá')
  fireEvent.change(group().getByRole('spinbutton', { name: 'Giá trị' }), { target: { value: '1e30' } })
  await check()
  await waitFor(() => expect(screen.getAllByText('Sẵn sàng')).toHaveLength(2))
  const precheckBody = JSON.parse(api.mock.calls.find(([path]) => path === '/api/listings/precheck')![1].body)
  expect(precheckBody.targets).toEqual(stores.map(store => ({ ebayAccountId: store.id, categoryId: '' })))
  expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeDisabled()
  const input = group().getByRole('combobox', { name: 'Chế độ giá' })
  fireEvent.mouseDown(input)
  fireEvent.click(await screen.findByText('Theo sản phẩm', { selector: '.ant-select-item-option-content' }))
  expect(group().getByRole('spinbutton', { name: 'Giá trị' })).toBeDisabled()
  await waitFor(() => expect(screen.getByRole('button', { name: 'Tạo 2 bản nháp' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Tạo 2 bản nháp' }))
  await waitFor(() => expect(api.mock.calls.some(([path]) => path === '/api/listings/bulk')).toBe(true))
  const request = JSON.parse(api.mock.calls.find(([path]) => path === '/api/listings/bulk')![1].body)
  expect(request.targets[0].priceValue).toBeNull()
})
