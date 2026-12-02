import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { ListingsPage } from './ListingsPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))

vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'TeamAdmin', teamId: 't1' } }) }))
vi.mock('../lib/appConfig', () => ({ useAppConfig: () => ({ isProduction: false, loaded: true }) }))

const listings = [
  { id: 'l1', teamId: 't1', productId: 'p1', ebayAccountId: 's1', storeName: 'Beach Auto Shop', productTitle: 'Gương chiếu hậu', sku: 'MIR-1', quantity: 1, price: 45, currency: 'USD', status: 'Draft', updatedAt: '2026-09-05T00:00:00Z', createdAt: '2026-09-05T00:00:00Z' },
  { id: 'l2', teamId: 't1', productId: 'p2', ebayAccountId: 's1', storeName: 'Beach Auto Shop', productTitle: 'Đèn pha', sku: 'HL-2', quantity: 1, price: 120, currency: 'USD', status: 'Published', ebayListingId: '1234567890', updatedAt: '2026-09-05T00:00:00Z', createdAt: '2026-09-05T00:00:00Z' },
  { id: 'l3', teamId: 't1', productId: 'p3', ebayAccountId: 's1', storeName: 'Beach Auto Shop', productTitle: 'Cản trước', sku: 'BMP-3', quantity: 1, price: 210, currency: 'USD', status: 'Failed', lastError: 'Thiếu category', updatedAt: '2026-09-05T00:00:00Z', createdAt: '2026-09-05T00:00:00Z' },
]

const products = [
  { id: 'p1', teamId: 't1', sku: 'MIR-1', title: 'Gương chiếu hậu', categoryId: '33559', salePrice: 45, currency: 'USD', quantity: 5, status: 'Ready', images: [], aspects: [], updatedAt: '2026-09-05T00:00:00Z' },
  { id: 'p3', teamId: 't1', sku: 'BMP-3', title: 'Cản trước', categoryId: '260965', salePrice: 210, currency: 'USD', quantity: 2, status: 'Ready', images: [], aspects: [], updatedAt: '2026-09-05T00:00:00Z' },
]

function renderPage(initialEntry = '/dropship/listings') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <MemoryRouter initialEntries={[initialEntry]}>
          <Routes><Route path="/dropship/listings" element={<ListingsPage />} /></Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  )
}

describe('ListingsPage bulk review', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
      if (path.startsWith('/api/listings/check')) {
        const ids = JSON.parse(String(init?.body)).listingIds as string[]
        return Promise.resolve({ ready: 1, notReady: ids.length - 1, items: ids.map((id) => id === 'l1'
          ? { listingId: id, sku: 'MIR-1', status: 'Draft', ready: true, errors: {} }
          : { listingId: id, sku: 'BMP-3', status: 'Failed', ready: false, errors: { categoryId: ['Category bắt buộc.'] } }) })
      }
      if (path.startsWith('/api/listings/bulk-publish')) {
        return Promise.resolve({ queued: 1, failed: 1, skipped: 0, items: [
          { listingId: 'l1', sku: 'MIR-1', outcome: 'Queued', errors: {} },
          { listingId: 'l3', sku: 'BMP-3', outcome: 'Error', message: 'Chưa đủ điều kiện đăng.', errors: { categoryId: ['Category bắt buộc.'] } },
        ] })
      }
      if (path.startsWith('/api/listings/bulk-delete')) {
        const ids = JSON.parse(String(init?.body)).listingIds as string[]
        return Promise.resolve({ deleted: ids.length, skipped: 0 })
      }
      if (init?.method === 'DELETE' && path.startsWith('/api/listings/')) {
        return Promise.resolve(undefined)
      }
      if (path.startsWith('/api/listings')) return Promise.resolve(listings)
      if (path.startsWith('/api/products')) return Promise.resolve(products)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('selects only draft and failed listings, checks them and shows what is missing', async () => {
    renderPage()
    await screen.findByText('Gương chiếu hậu')

    // Đã đăng không tick được; chọn tất cả chỉ lấy 2 listing nháp/lỗi.
    expect(screen.getByRole('checkbox', { name: 'Chọn HL-2' })).toBeDisabled()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả listing đăng được' }))
    expect(screen.getByText('Đã chọn 2 listing')).toBeVisible()

    fireEvent.click(screen.getByRole('button', { name: 'Kiểm tra 2' }))
    await waitFor(() => expect(screen.getByText('Sẵn sàng')).toBeVisible())
    expect(screen.getByText(/Thiếu: Danh mục: Category bắt buộc\./)).toBeVisible()
    expect(apiFetchMock).toHaveBeenCalledWith('/api/listings/check', expect.objectContaining({ body: JSON.stringify({ listingIds: ['l1', 'l3'] }) }))
  })

  it('publishes the selection only after confirmation and reports per-listing outcome', async () => {
    renderPage()
    await screen.findByText('Gương chiếu hậu')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn MIR-1' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn BMP-3' }))
    fireEvent.click(screen.getByRole('button', { name: 'Đăng 2 lên eBay' }))
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/listings/bulk-publish', expect.anything())

    fireEvent.click(screen.getByRole('button', { name: 'Đăng lên eBay' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/listings/bulk-publish', expect.objectContaining({ body: JSON.stringify({ listingIds: ['l1', 'l3'] }) })))
    await waitFor(() => expect(screen.getByText('Đã vào hàng đợi')).toBeVisible())
    expect(screen.getByText(/Thiếu: Danh mục/)).toBeVisible()
  })

  it('deletes a single draft after confirmation and hides delete on published rows', async () => {
    renderPage()
    await screen.findByText('Gương chiếu hậu')

    expect(screen.getByRole('button', { name: 'Xóa MIR-1' })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Xóa BMP-3' })).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Xóa HL-2' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Xóa MIR-1' }))
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/listings/l1', expect.objectContaining({ method: 'DELETE' }))

    fireEvent.click(screen.getByRole('button', { name: 'Xóa bản nháp' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/listings/l1', expect.objectContaining({ method: 'DELETE' })))
  })

  it('bulk deletes selected drafts and failed listings after confirmation', async () => {
    renderPage()
    await screen.findByText('Gương chiếu hậu')

    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả listing đăng được' }))
    fireEvent.click(screen.getByRole('button', { name: 'Xóa 2' }))
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/listings/bulk-delete', expect.anything())

    fireEvent.click(screen.getByRole('button', { name: 'Xóa đã chọn' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/listings/bulk-delete', expect.objectContaining({
      method: 'POST',
      body: JSON.stringify({ listingIds: ['l1', 'l3'] }),
    })))
  })

  it('auto-fills categoryId from query productId and updates when selecting another product', async () => {
    renderPage('/dropship/listings?productId=p1')
    const categoryInput = await screen.findByLabelText('ID danh mục (danh mục lá)') as HTMLInputElement
    await waitFor(() => expect(categoryInput.value).toBe('33559'))

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Sản phẩm' }))
    fireEvent.click(await screen.findByText('BMP-3 · Cản trước'))
    await waitFor(() => expect(categoryInput.value).toBe('260965'))

    fireEvent.change(categoryInput, { target: { value: '99999' } })
    expect(categoryInput.value).toBe('99999')
  })
})
