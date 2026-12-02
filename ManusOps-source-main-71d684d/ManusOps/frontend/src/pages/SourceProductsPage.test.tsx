import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { SourceProductsPage } from './SourceProductsPage'
import { SourceProductDetailPage } from './SourceProductDetailPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({ HttpError: class HttpError extends Error {}, apiFetch: apiFetchMock }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'Employee', teamId: 't1' } }) }))

const mine = {
  id: 's1', source: 'Walmart', sourceProductId: '5383863898', sourceUrl: 'https://www.walmart.com/ip/x/5383863898',
  title: 'The Wicked Series Box Set', price: 31.81, currency: 'USD', images: ['https://i5.walmartimages.com/a.jpeg'],
  itemSpecifics: { 'Book format': 'Hardcover', Publisher: 'HarperCollins Publishers' },
  createdAt: '2026-09-14T08:41:11Z', updatedAt: '2026-09-14T08:41:11Z', productId: 'p1',
  importedByUserId: 'u1', importedByName: 'Mai Anh', channel: 'Dropship', podKind: 'None',
}
const colleague = {
  ...mine, id: 's2', sourceProductId: '17296107899', title: 'Crescent City Paperback Box Set', price: 36.99,
  itemSpecifics: {}, importedByUserId: 'u2', importedByName: 'Minh Tú', productId: null,
}

function renderPage(path = '/dropship/source-products') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={[path]}>
    <Routes>
      <Route path="/dropship/source-products" element={<SourceProductsPage />} />
      <Route path="/dropship/source-products/:id" element={<SourceProductDetailPage />} />
    </Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

beforeEach(() => {
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string) => {
    if (path === '/api/source-products/s1') return Promise.resolve(mine)
    if (path === '/api/source-products/s2') return Promise.resolve(colleague)
    if (path.startsWith('/api/source-products')) return Promise.resolve({ items: [mine, colleague], total: 2, page: 1, pageSize: 50 })
    throw new Error(`Unexpected API path: ${path}`)
  })
})

describe('Nguồn đã crawl theo người nhập', () => {
  it('shows the importer column and filters to my own snapshots', async () => {
    renderPage()
    await screen.findByText('The Wicked Series Box Set')
    expect(screen.getByRole('columnheader', { name: 'Người nhập' })).toBeVisible()
    expect(screen.getByText('Mai Anh')).toBeVisible()
    expect(screen.getByText('Minh Tú')).toBeVisible()

    // Tiêu đề cột cũng là nút sắp xếp cùng tên; chip lọc nằm ngoài bảng.
    fireEvent.click(screen.getAllByRole('button', { name: 'Người nhập' }).find((button) => !button.closest('th'))!)
    const importers = screen.getByRole('group', { name: 'Người nhập' })
    // "Tôi" thay cho tên của người đang đăng nhập, người khác hiện theo tên.
    expect(within(importers).getByRole('checkbox', { name: 'Tôi' })).toBeVisible()
    expect(within(importers).queryByRole('checkbox', { name: 'Mai Anh' })).not.toBeInTheDocument()
    fireEvent.click(within(importers).getByRole('checkbox', { name: 'Tôi' }))
    expect(screen.getByText('The Wicked Series Box Set')).toBeVisible()
    expect(screen.queryByText('Crescent City Paperback Box Set')).not.toBeInTheDocument()
  })

  it('lists crawled item specifics and the importer on the snapshot detail page', async () => {
    renderPage('/dropship/source-products/s1')
    await screen.findByRole('heading', { name: 'Thuộc tính đã crawl' })
    expect(screen.getByText('Book format')).toBeVisible()
    expect(screen.getByText('HarperCollins Publishers')).toBeVisible()
    expect(screen.getByText('Mai Anh')).toBeVisible()
  })

  it('explains an empty item specifics block instead of hiding it', async () => {
    renderPage('/dropship/source-products/s2')
    await screen.findByRole('heading', { name: 'Thuộc tính đã crawl' })
    expect(screen.getByText(/Extension không lấy được thuộc tính/)).toBeVisible()
  })
})

it.each([
  ['2.5', '25.5', '2', '25'],
  ['Infinity', 'NaN', '1', '50'],
])('normalizes source URL page=%s and pageSize=%s to integers', async (rawPage, rawSize, page, size) => {
  renderPage(`/dropship/source-products?page=${rawPage}&pageSize=${rawSize}`)
  await screen.findByText('The Wicked Series Box Set')
  const queries = apiFetchMock.mock.calls.filter(([path]) => path.startsWith('/api/source-products?'))
  expect(queries.length).toBeGreaterThan(0)
  for (const [path] of queries) {
    const q = new URL(path, 'https://local').searchParams
    expect(q.get('page')).toBe(page)
    expect(q.get('pageSize')).toBe(size)
  }
})
