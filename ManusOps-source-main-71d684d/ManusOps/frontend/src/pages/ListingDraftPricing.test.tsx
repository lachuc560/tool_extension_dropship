import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { ListingsPage } from './ListingsPage'

const { api, HttpErrorMock } = vi.hoisted(() => ({
  api: vi.fn(),
  HttpErrorMock: class extends Error {
    fieldErrors?: Record<string, string[]>
    constructor(message: string, fieldErrors?: Record<string, string[]>) {
      super(message)
      this.fieldErrors = fieldErrors
    }
  },
}))

vi.mock('../api/client', () => ({ apiFetch: api, HttpError: HttpErrorMock }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'TeamAdmin', teamId: 't1' } }) }))
vi.mock('../lib/appConfig', () => ({ useAppConfig: () => ({ isProduction: false, loaded: true }) }))

const products = [
  { id: 'usd', teamId: 't1', sku: 'USD-1', title: 'Áo USD', salePrice: 18, currency: 'USD', quantity: 4 },
  { id: 'vnd', teamId: 't1', sku: 'VND-1', title: 'Áo VND', salePrice: 350000, currency: 'VND', quantity: 6 },
]
const setup = {
  marketplaceId: 'EBAY_US',
  locations: [{ id: 'loc', name: 'Kho Mỹ', detail: 'Austin, TX', enabled: true }],
  fulfillmentPolicies: [{ id: 'ful', name: 'Giao hàng', enabled: true }],
  paymentPolicies: [{ id: 'pay', name: 'Thanh toán', enabled: true }],
  returnPolicies: [{ id: 'ret', name: 'Đổi trả', enabled: true }],
}

function mount() {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <ToastProvider><MemoryRouter initialEntries={['/dropship/listings']}><Routes><Route path="/dropship/listings" element={<ListingsPage />} /></Routes></MemoryRouter></ToastProvider>
    </QueryClientProvider>,
  )
}

async function choose(label: string, option: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: label }))
  fireEvent.click(await screen.findByText(option, { selector: '.ant-select-item-option-content' }))
}

async function openForm(product = 'USD-1 · Áo USD') {
  mount()
  await screen.findByRole('button', { name: 'Tạo bản nháp' })
  fireEvent.click(screen.getByRole('button', { name: 'Tạo bản nháp' }))
  await choose('Sản phẩm', product)
  await choose('Cửa hàng eBay', 'Beach Shop')
  await screen.findByText('Kho Mỹ · Austin, TX')
  fireEvent.change(screen.getByRole('textbox', { name: 'ID danh mục (danh mục lá)' }), { target: { value: '123' } })
}

function submit() {
  fireEvent.click(screen.getByRole('button', { name: 'Tạo bản nháp' }))
}

describe('ListingsPage draft pricing', () => {
  beforeEach(() => {
    api.mockReset()
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path.startsWith('/api/listings') && !init?.method) return Promise.resolve([])
      if (path.startsWith('/api/products')) return Promise.resolve(products)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 'shop', storeName: 'Beach Shop' }])
      if (path.includes('/listing-setup')) return Promise.resolve(setup)
      if (path.includes('/category-suggestions')) return Promise.resolve([])
      if (path === '/api/listings' && init?.method === 'POST') return Promise.resolve({ id: 'draft' })
      throw new Error(`Unexpected API: ${path}`)
    })
  })

  it('uses product defaults when USD price and quantity are blank', async () => {
    await openForm()
    submit()
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings', expect.objectContaining({
      body: expect.stringContaining('"price":null'),
    })))
    const call = api.mock.calls.find(([path, init]) => path === '/api/listings' && init?.method === 'POST')
    expect(JSON.parse(String(call?.[1]?.body))).toEqual(expect.objectContaining({ price: null, quantity: null }))
  })

  it('keeps a USD cents value valid for native form submission', async () => {
    await openForm()
    const price = screen.getByRole('spinbutton', { name: 'Giá bán USD' })
    fireEvent.change(price, { target: { value: '24.99' } })
    // JSDOM chưa tính stepMismatch như trình duyệt thật, nên khóa cả thuộc tính tạo ra validity đúng.
    expect(price).toHaveAttribute('step', 'any')
    expect(price.closest('form')).toBeValid()
  })

  it('requires a USD override for a non-USD product and submits the entered override', async () => {
    await openForm('VND-1 · Áo VND')
    expect(screen.getByText('Giá vốn đang là VND, nhập giá bán USD')).toBeVisible()
    expect(screen.getByRole('spinbutton', { name: 'Giá bán USD' })).toHaveAttribute('aria-required', 'true')
    expect(screen.getByRole('spinbutton', { name: 'Giá bán USD' })).not.toHaveAttribute('required')
    submit()
    expect(await screen.findByText('Giá bán USD là bắt buộc khi giá vốn là VND.')).toBeVisible()
    expect(api).not.toHaveBeenCalledWith('/api/listings', expect.objectContaining({ method: 'POST' }))

    fireEvent.change(screen.getByRole('spinbutton', { name: 'Giá bán USD' }), { target: { value: '24.99' } })
    submit()
    await waitFor(() => {
      const call = api.mock.calls.find(([path, init]) => path === '/api/listings' && init?.method === 'POST')
      expect(JSON.parse(String(call?.[1]?.body))).toEqual(expect.objectContaining({ price: 24.99 }))
    })
  })

  it('preserves quantity zero in the request', async () => {
    await openForm()
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Số lượng' }), { target: { value: '0' } })
    submit()
    await waitFor(() => {
      const call = api.mock.calls.find(([path, init]) => path === '/api/listings' && init?.method === 'POST')
      expect(JSON.parse(String(call?.[1]?.body))).toEqual(expect.objectContaining({ quantity: 0 }))
    })
  })

  it('rejects a fractional quantity before sending the request', async () => {
    await openForm()
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Số lượng' }), { target: { value: '1.5' } })
    submit()
    expect(await screen.findByText('Số lượng phải là số nguyên từ 0 đến 2147483647.')).toBeVisible()
    expect(api).not.toHaveBeenCalledWith('/api/listings', expect.objectContaining({ method: 'POST' }))
  })

  it('renders a server price error under the input and retains the draft value', async () => {
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path.startsWith('/api/listings') && !init?.method) return Promise.resolve([])
      if (path.startsWith('/api/products')) return Promise.resolve(products)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 'shop', storeName: 'Beach Shop' }])
      if (path.includes('/listing-setup')) return Promise.resolve(setup)
      if (path.includes('/category-suggestions')) return Promise.resolve([])
      if (path === '/api/listings' && init?.method === 'POST') return Promise.reject(new HttpErrorMock('Dữ liệu chưa hợp lệ.', { price: ['Giá phải lớn hơn 0.'] }))
      throw new Error(`Unexpected API: ${path}`)
    })
    await openForm()
    const price = screen.getByRole('spinbutton', { name: 'Giá bán USD' })
    fireEvent.change(price, { target: { value: '24.99' } })
    submit()
    expect(await screen.findByText('Giá phải lớn hơn 0.')).toBeVisible()
    expect(price).toHaveValue(24.99)
    expect(price).toHaveAttribute('aria-invalid', 'true')
    expect(price).toHaveAccessibleDescription('Giá phải lớn hơn 0.')
  })

  it('clears typed overrides and stale price errors when switching products', async () => {
    await openForm('VND-1 · Áo VND')
    const price = screen.getByRole('spinbutton', { name: 'Giá bán USD' })
    const quantity = screen.getByRole('spinbutton', { name: 'Số lượng' })
    fireEvent.change(price, { target: { value: '-1' } })
    fireEvent.change(quantity, { target: { value: '3' } })
    submit()
    expect(await screen.findByText('Giá bán USD phải là số lớn hơn 0.')).toBeVisible()

    await choose('Sản phẩm', 'USD-1 · Áo USD')
    expect(price).toHaveValue(null)
    expect(quantity).toHaveValue(null)
    expect(screen.queryByText('Giá bán USD phải là số lớn hơn 0.')).not.toBeInTheDocument()
  })
})
