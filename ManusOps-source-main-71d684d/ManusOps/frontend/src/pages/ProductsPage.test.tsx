import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { ProductsPage } from './ProductsPage'
import { ProductDetailPage } from './ProductDetailPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({ HttpError: class HttpError extends Error {}, apiFetch: apiFetchMock }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'Employee', teamId: 't1' } }) }))
vi.mock('../lib/appConfig', () => ({ useAppConfig: () => ({ isProduction: false, loaded: true }) }))

const product = {
  id: 'p1', teamId: 't1', title: 'Áo cotton', sku: 'TEE-1', salePrice: 20, currency: 'USD', quantity: 1,
  status: 'Draft', images: [{ id: 'im1', url: 'https://example.com/tee.jpg', sortOrder: 0 }], aspects: [],
  hasUserEdits: false, imageProcessingStatus: 'Pending', aiProcessingStatus: 'Pending', enrichmentStatus: 'Processing',
  aiSuggestedAspects: {}, aiWarnings: [], canCreateListing: false, updatedAt: '2026-09-06T00:00:00Z',
  assigneeUserId: 'u1', assigneeName: 'Mai Anh', tags: ['Áo Tết', 'Quà', 'Cotton', 'Hè'],
}
const users = [
  { id: 'u1', teamId: 't1', displayName: 'Mai Anh', isActive: true },
  { id: 'u2', teamId: 't1', displayName: 'Minh Tú', isActive: true },
  { id: 'u3', teamId: 't1', displayName: 'Đã khóa', isActive: false },
  { id: 'foreign', teamId: 't2', displayName: 'Team khác', isActive: true },
]
function Location() { return <output data-testid="location">{useLocation().search}</output> }
function renderPage(path = '/dropship/products') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={[path]}>
    <Location /><Routes>
      <Route path="/dropship/products" element={<ProductsPage />} />
      <Route path="/dropship/products/:id" element={<ProductDetailPage />} />
    </Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

beforeEach(() => {
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path.startsWith('/api/products/bulk/jobs?')) return Promise.resolve([])
    if (path.startsWith('/api/products/bulk/')) return Promise.resolve({ changed: 1, skipped: 0, failed: 0, applied: true, items: [] })
    if (path.startsWith('/api/products/tags')) return Promise.resolve([{ tag: 'Áo Tết', count: 1 }, { tag: 'a,b', count: 1 }, { tag: 'Quà', count: 1 }])
    if (path === '/api/products/p1') return Promise.resolve(init?.method === 'PUT' ? { ...product, ...JSON.parse(String(init.body)) } : product)
    if (path.startsWith('/api/products')) return Promise.resolve({ items: [product], total: 75, page: 1, pageSize: 50 })
    if (path === '/api/users') return Promise.resolve(users)
    if (path === '/api/ebay-accounts' || path.includes('variants')) return Promise.resolve([])
    throw new Error(`Unexpected API path: ${path}`)
  })
})

describe('L1 phân loại sản phẩm', () => {
  it('renders assignee and at most three tags, filters users in the team and requests AND tags with URL state', async () => {
    renderPage()
    await screen.findByText('Áo cotton')
    expect(screen.getByRole('columnheader', { name: 'Phụ trách' })).toBeVisible()
    expect(screen.getByRole('columnheader', { name: 'Tag' })).toBeVisible()
    expect(screen.getByText('Mai Anh')).toBeVisible()
    expect(screen.getByText('+1')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Người phụ trách' }))
    const assignees = screen.getByRole('group', { name: 'Người phụ trách' })
    expect(within(assignees).getByText('Minh Tú')).toBeVisible()
    expect(within(assignees).queryByText('Team khác')).not.toBeInTheDocument()
    expect(within(assignees).queryByText('Đã khóa')).not.toBeInTheDocument()
    fireEvent.click(within(assignees).getByRole('checkbox', { name: 'Tôi' }))
    fireEvent.keyDown(document, { key: 'Escape' })
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }))
    const tags = screen.getByRole('group', { name: 'Tag' })
    fireEvent.click(within(tags).getByRole('checkbox', { name: /Áo Tết/ }))
    await waitFor(() => expect(screen.getByTestId('location').textContent).toContain('tag='))
    fireEvent.click(within(tags).getByRole('checkbox', { name: /a,b/ }))
    await waitFor(() => expect(apiFetchMock.mock.calls.some(([path]) => {
      const params = new URL(path, 'https://example.test').searchParams
      return params.get('assignee') === 'me' && params.getAll('tag').join('|') === 'Áo Tết|a,b'
    })).toBe(true))
    expect(new URLSearchParams(screen.getByTestId('location').textContent!).getAll('tag')).toEqual(['Áo Tết', 'a,b'])
  })

  it('restores filters from URL and leaves search matching tags to the server', async () => {
    renderPage('/dropship/products?tag=Qu%C3%A0&assignee=none&q=Qu%C3%A0')
    await screen.findByText('Áo cotton')
    await waitFor(() => expect(apiFetchMock.mock.calls.some(([path]) => {
      const q = new URL(path, 'https://example.test').searchParams
      return q.get('search') === 'Quà' && q.get('assignee') === 'none' && q.get('tag') === 'Quà'
    })).toBe(true))
    expect(screen.getByRole('button', { name: 'Tag: 1' })).toBeVisible()
  })

  it('assigns selected products only after clicking apply', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn TEE-1' }))
    fireEvent.click(screen.getByRole('button', { name: 'Giao người' }))
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Giao người phụ trách' }))
    fireEvent.click(await screen.findByText('Minh Tú'))
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/products/bulk/assign', expect.anything())
    fireEvent.click(screen.getByRole('button', { name: 'Áp dụng cho 1 sản phẩm' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/products/bulk/assign', expect.objectContaining({ body: JSON.stringify({ productIds: ['p1'], assigneeUserId: 'u2' }) })))
  })

  it('adds tags with Enter and removes them in bulk using explicit buttons', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn TEE-1' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gắn tag' }))
    const input = screen.getByRole('combobox', { name: 'Tag hàng loạt' })
    fireEvent.change(input, { target: { value: '  Quà  tặng ' } })
    fireEvent.keyDown(input, { key: 'Enter' })
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/products/bulk/tags', expect.anything())
    fireEvent.click(screen.getByRole('button', { name: 'Gắn tag cho 1 sản phẩm' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/products/bulk/tags', expect.objectContaining({ body: JSON.stringify({ productIds: ['p1'], add: ['Quà tặng'], remove: [] }) })))
    fireEvent.click(screen.getByRole('button', { name: 'Gỡ tag' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/products/bulk/tags', expect.objectContaining({ body: JSON.stringify({ productIds: ['p1'], add: [], remove: ['Quà tặng'] }) })))
  })

  it('edits classification in the detail form and saves only with the existing save button', async () => {
    renderPage('/dropship/products/p1')
    await screen.findByText('Phân loại')
    fireEvent.click(screen.getByRole('button', { name: 'Gỡ tag Áo Tết' }))
    const input = screen.getByRole('combobox', { name: 'Thêm tag' })
    fireEvent.change(input, { target: { value: 'Mới' } })
    fireEvent.keyDown(input, { key: 'Enter' })
    expect(apiFetchMock).not.toHaveBeenCalledWith('/api/products/p1', expect.objectContaining({ method: 'PUT' }))
    fireEvent.click(screen.getByRole('button', { name: 'Lưu thay đổi' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/products/p1', expect.objectContaining({ method: 'PUT' })))
    const call = apiFetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')!
    expect(JSON.parse(call[1].body)).toMatchObject({ assigneeUserId: null, tags: ['Quà', 'Cotton', 'Hè', 'Mới'] })
  })
  it('clears the selection when a filter changes so hidden products are not assigned', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn TEE-1' }))
    expect(screen.getByText('Đã chọn 1 sản phẩm')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Người phụ trách' }))
    fireEvent.click(within(screen.getByRole('group', { name: 'Người phụ trách' })).getByRole('checkbox', { name: 'Chưa giao' }))
    await waitFor(() => expect(screen.queryByText('Đã chọn 1 sản phẩm')).not.toBeInTheDocument())
  })

})

it('uses server page from URL and resets page after changing status tab', async () => {
  renderPage('/dropship/products?page=2&pageSize=50')
  await screen.findByText('Áo cotton')
  expect(apiFetchMock.mock.calls.some(([path]) => new URL(path, 'https://local').searchParams.get('page') === '2')).toBe(true)
  fireEvent.click(screen.getByRole('tab', { name: /Sẵn sàng/ }))
  await waitFor(() => expect(apiFetchMock.mock.calls.some(([path]) => {
    const q = new URL(path, 'https://local').searchParams
    return q.get('page') === '1' && q.get('status') === 'Ready'
  })).toBe(true))
})

it('queues selected rows for category suggestions and displays progress and manual results', async () => {
  const original = apiFetchMock.getMockImplementation()!
  let reads = 0
  const job = { jobId: 'bulk1', kind: 'SuggestCategory', status: 'Running', total: 2, processed: 0, changed: 0, skipped: 0, failed: 0, needsManual: 0, requestedByName: 'Mai Anh', createdAt: '2026-09-14', items: [] }
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path === '/api/products/bulk/suggest-category') return Promise.resolve({ ...job, status: 'Queued' })
    if (path === '/api/products/bulk/jobs/bulk1') return Promise.resolve(++reads === 1 ? job : {
      ...job, status: 'Done', processed: 2, changed: 1, needsManual: 1,
      items: [{ productId: 'p2', sku: 'TEE-2', outcome: 'NeedsManual', message: '9999 · Danh mục cha (cha)' }],
    })
    if (path.startsWith('/api/products?')) return Promise.resolve({ items: [product, { ...product, id: 'p2', sku: 'TEE-2', title: 'Áo thứ hai' }], total: 2, page: 1, pageSize: 50 })
    return original(path, init)
  })
  renderPage()
  fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn TEE-1' }))
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn TEE-2' }))
  fireEvent.click(screen.getByRole('button', { name: 'Gợi ý danh mục' }))
  expect(screen.getByText(/Chỉ tự chọn khi gợi ý rõ ràng/)).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: 'Bắt đầu xử lý 2 sản phẩm' }))
  await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/products/bulk/suggest-category', expect.objectContaining({ method: 'POST', body: JSON.stringify({ productIds: ['p1', 'p2'], marketplaceId: 'EBAY_US' }) })))
  expect(await screen.findByRole('progressbar')).toHaveAttribute('value', '0')
  expect(await screen.findByText('Cần chọn tay', {}, { timeout: 4000 })).toBeVisible()
  expect(screen.getByRole('link', { name: 'Mở sản phẩm' })).toHaveAttribute('href', '/dropship/products/p2')
})

it.each([
  ['1.5', '25.5', '1', '25'],
  ['Infinity', 'Infinity', '1', '50'],
  ['NaN', '-7', '1', '10'],
  ['2147483648', '999.5', '2147483647', '200'],
])('normalizes URL page=%s and pageSize=%s to bounded integers', async (rawPage, rawSize, page, size) => {
  renderPage(`/dropship/products?page=${rawPage}&pageSize=${rawSize}`)
  await screen.findByText('Áo cotton')
  const queries = apiFetchMock.mock.calls.filter(([path]) => path.startsWith('/api/products?'))
  expect(queries.length).toBeGreaterThan(0)
  for (const [path] of queries) {
    const q = new URL(path, 'https://local').searchParams
    expect(q.get('page')).toBe(page)
    expect(q.get('pageSize')).toBe(size)
  }
})

it('renders clean domain link for Website source and syncs crawled products from Extension', async () => {
  const original = apiFetchMock.getMockImplementation()!
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path === '/api/csv-studio/sync-dropship' && init?.method === 'POST') {
      return Promise.resolve({ synced: 2, created: 2, updated: 0, skipped: 0 })
    }
    if (path.startsWith('/api/products?')) {
      return Promise.resolve({
        items: [{
          ...product,
          source: 'Website',
          sourceUrl: 'https://www.sohohome.com/us/products/jago-square-cushion',
          categoryId: '20563',
          enrichmentStatus: 'NeedsReview',
        }],
        total: 1,
        page: 1,
        pageSize: 50,
      })
    }
    return original(path, init)
  })
  renderPage()
  expect(await screen.findByRole('link', { name: 'sohohome.com' })).toHaveAttribute('href', 'https://www.sohohome.com/us/products/jago-square-cushion')
  expect(screen.getByText('#20563')).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: 'Đồng bộ từ Extension' }))
  await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/csv-studio/sync-dropship', expect.objectContaining({ method: 'POST' })))
})
