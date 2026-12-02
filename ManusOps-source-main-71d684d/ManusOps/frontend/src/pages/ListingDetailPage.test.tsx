import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { ListingDetailPage } from './ListingDetailPage'
const { api, auth } = vi.hoisted(() => ({ api: vi.fn(), auth: { role: 'TeamAdmin' } }))
vi.mock('../api/client', () => ({ apiFetch: api, HttpError: class extends Error {} }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: auth }) }))
vi.mock('../lib/appConfig', () => ({ useAppConfig: () => ({ isProduction: false }) }))
const row = { id: 'listing', productId: 'product', sku: 'SKU-1', productTitle: 'Original title', title: 'Own title', description: 'Own description', effectiveTitle: 'Own title', effectiveDescription: 'Own description', imageOrder: ['i1', 'i2'], effectiveImageUrls: ['https://example.com/1.jpg', 'https://example.com/2.jpg'], titleDiffPercent: 50, descriptionDiffPercent: 40, status: 'Draft', logs: [], currency: 'USD', price: 20, quantity: 2 }
function mount(status = 'Draft', includeFirstImage = true) {
 api.mockImplementation((path: string, init?: RequestInit) => {
  if (path === '/api/products/product') return Promise.resolve({ title: 'Original title', description: 'Original description', images: [{ id: 'i1', url: 'https://example.com/1.jpg', sortOrder: 0 }, { id: 'i2', url: 'https://example.com/2.jpg', sortOrder: 1 }].filter(image => includeFirstImage || image.id !== 'i1') })
  if (path.endsWith('/ai/variant')) return Promise.resolve({ title: 'Proposed title', description: 'Proposed description', source: 'heuristic', warnings: ['Review facts'], titleDiffPercent: 60, descriptionDiffPercent: 55, label: 'Đề xuất — chưa lưu' })
  if (path === '/api/listings/listing' || init?.method === 'PUT') return Promise.resolve({ ...row, status })
  return Promise.reject(new Error(path))
 })
 return render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><ToastProvider><MemoryRouter initialEntries={['/dropship/listings/listing']}><Routes><Route path="/dropship/listings/:id" element={<ListingDetailPage />} /></Routes></MemoryRouter></ToastProvider></QueryClientProvider>)
}
beforeEach(() => { api.mockReset(); auth.role = 'TeamAdmin' })
it('proposes without saving then applies and saves content with image order', async () => {
 mount()
 expect(await screen.findByText('Khác 50% so với bản gốc')).toBeVisible()
 fireEvent.click(screen.getByRole('button', { name: 'AI sinh biến thể' }))
 expect(await screen.findByText('Đề xuất — chưa lưu')).toBeVisible()
 expect(api.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false)
 fireEvent.click(screen.getByRole('button', { name: 'Dùng bản này' }))
 fireEvent.click(screen.getAllByRole('button', { name: 'Đặt làm ảnh chính' })[1])
 fireEvent.click(screen.getByRole('button', { name: 'Lưu nội dung' }))
 await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/listing/content', expect.objectContaining({ method: 'PUT', body: JSON.stringify({ title: 'Proposed title', description: 'Proposed description', imageOrder: ['i2', 'i1'] }) })))
})
it('published listing is read only', async () => {
 mount('Published')
 expect(await screen.findByText('Sửa nội dung sau khi đăng sẽ có ở đợt Revise')).toBeVisible()
 expect(screen.queryByRole('button', { name: 'Lưu nội dung' })).not.toBeInTheDocument()
})
it('accountant only views content', async () => {
 auth.role = 'Accountant'; mount()
 await screen.findByText('Nội dung riêng cho cửa hàng này')
 expect(screen.queryByRole('button', { name: 'Lưu nội dung' })).not.toBeInTheDocument()
})

it('restores product defaults only after explicit save', async () => {
 mount()
 await screen.findByRole('button', { name: 'Dùng lại nội dung sản phẩm' })
 fireEvent.click(screen.getByRole('button', { name: 'Dùng lại nội dung sản phẩm' }))
 expect(api.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false)
 fireEvent.click(screen.getByRole('button', { name: 'Lưu nội dung' }))
 await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/listing/content', expect.objectContaining({ method: 'PUT', body: JSON.stringify({ title: '', description: '', imageOrder: [] }) })))
})
it('omits an unchecked image and uses arrow ordering', async () => {
 mount()
 await screen.findByRole('button', { name: 'Đưa ảnh 1 xuống' })
 fireEvent.click(screen.getByRole('button', { name: 'Đưa ảnh 1 xuống' }))
 fireEvent.click(screen.getAllByRole('checkbox', { name: 'Gửi lên eBay' })[1])
 fireEvent.click(screen.getByRole('button', { name: 'Lưu nội dung' }))
 await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/listing/content', expect.objectContaining({ body: JSON.stringify({ title: 'Own title', description: 'Own description', imageOrder: ['i2'] }) })))
})

it('drops deleted image IDs from the editable image order', async () => {
 mount('Draft', false)
 await screen.findByRole('checkbox', { name: 'Gửi lên eBay' })
 fireEvent.click(screen.getByRole('button', { name: 'Lưu nội dung' }))
 await waitFor(() => expect(api).toHaveBeenCalledWith('/api/listings/listing/content', expect.objectContaining({ body: JSON.stringify({ title: 'Own title', description: 'Own description', imageOrder: ['i2'] }) })))
})

it('asks for confirmation before publishing a draft', async () => {
 mount()
 await screen.findByRole('button', { name: 'Đăng lên eBay' })
 fireEvent.click(screen.getByRole('button', { name: 'Đăng lên eBay' }))
 expect(screen.getByRole('alertdialog', { name: 'Đăng listing lên eBay?' })).toBeVisible()
 expect(api.mock.calls.some(([path, init]) => path === '/api/listings/listing/publish' && init?.method === 'POST')).toBe(false)
 fireEvent.click(screen.getByRole('button', { name: 'Hủy' }))
 expect(api.mock.calls.some(([path, init]) => path === '/api/listings/listing/publish' && init?.method === 'POST')).toBe(false)
})
