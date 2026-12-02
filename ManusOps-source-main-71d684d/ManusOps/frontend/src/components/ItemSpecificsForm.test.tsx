import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ProductDetailPage } from '../pages/ProductDetailPage'
import { ToastProvider } from './Toast'

const { apiFetchMock, actor } = vi.hoisted(() => ({ apiFetchMock: vi.fn(), actor: { role: 'Employee' } }))
vi.mock('../api/client', () => ({ HttpError: class HttpError extends Error {}, apiFetch: apiFetchMock }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: actor.role, teamId: 't1' } }) }))

const meta = (name: string, extra = {}) => ({
  name, required: false, recommended: false, usage: 'OPTIONAL', mode: 'FREE_TEXT', cardinality: 'SINGLE',
  dataType: 'STRING', maxLength: 100, enabledForVariations: false, values: [], valuesTruncated: false, ...extra,
})
const bookAspects = [
  ...['Author', 'Book Title', 'Language', 'ISBN'].map((name) => meta(name, { required: true, usage: 'REQUIRED' })),
  meta('Format', { recommended: true, usage: 'RECOMMENDED', mode: 'SELECTION_ONLY', values: ['Hardcover', 'Paperback'] }),
  meta('Publication Year', { recommended: true, usage: 'RECOMMENDED', maxLength: 4 }),
  meta('Book Series', { recommended: true, usage: 'RECOMMENDED' }),
  meta('Genre', { cardinality: 'MULTI', values: ['Fantasy', 'Fiction'] }),
  meta('Publisher'),
]
const taxonomy = { aspects: bookAspects, categoryName: 'Books', categoryPath: 'Books & Magazines > Books', warnings: [] }
const walmartMap = {
  categoryId: '261186', marketplaceId: 'EBAY_US', aspects: bookAspects,
  mapped: [
    { aspectName: 'Author', value: 'Gregory Maguire', fromName: 'Brand', confidence: 1 },
    { aspectName: 'Format', value: 'Hardcover', fromName: 'Book format', confidence: 1 },
    { aspectName: 'Publication Year', value: '2024', fromName: 'Publication date', confidence: 1 },
    { aspectName: 'Book Series', value: 'Wicked Years', fromName: 'Series title', confidence: 1 },
  ],
  unmapped: [{ name: 'Assembled product weight', value: '0.65 oz', reason: 'Không có aspect tương ứng' }],
  dropped: [{ name: 'Recording time', value: '0 min', reason: 'Giá trị bằng 0' }],
  missingRequired: ['Book Title', 'Language', 'ISBN'], warnings: [], label: 'Đề xuất — chưa lưu',
}
const initialProduct = {
  id: 'p1', teamId: 't1', title: 'The Wicked Series Box Set', sku: 'WMT-5383863898', salePrice: 36.99,
  currency: 'USD', quantity: 1, status: 'Draft', images: [],
  categoryId: '261186', marketplaceId: 'EBAY_US',
  aspects: [] as { name: string; value: string; source: string; sortOrder: number }[],
  hasUserEdits: false, imageProcessingStatus: 'Pending', aiProcessingStatus: 'Pending', enrichmentStatus: 'Processing',
  aiSuggestedAspects: {}, aiWarnings: [], canCreateListing: false, updatedAt: '2026-09-14T00:00:00Z', tags: [],
}
let product = structuredClone(initialProduct)

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={['/dropship/products/p1']}>
    <Routes><Route path="/dropship/products/:id" element={<ProductDetailPage />} /></Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}
function savedBody() {
  const call = apiFetchMock.mock.calls.find(([path, init]) => path === '/api/products/p1' && init?.method === 'PUT')
  return call ? JSON.parse(String(call[1].body)) : undefined
}
async function saveDraft() {
  fireEvent.click(screen.getByRole('button', { name: 'Lưu thay đổi' }))
  await waitFor(() => expect(savedBody()).toBeDefined())
  return savedBody()
}
async function selectOption(label: string, value: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: label }))
  fireEvent.click(await screen.findByText(value, { selector: '.ant-select-item-option-content' }))
}
async function mapSource() {
  const button = await screen.findByRole('button', { name: 'Ghép tự động từ dữ liệu nguồn' })
  await waitFor(() => expect(button).toBeEnabled())
  fireEvent.click(button)
}
beforeEach(() => {
  actor.role = 'Employee'
  product = structuredClone(initialProduct)
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path.startsWith('/api/ebay/category-aspects?')) return Promise.resolve(taxonomy)
    if (path.startsWith('/api/ebay/category-suggestions?')) return Promise.resolve({ suggestions: [
      { categoryId: '9999', name: 'Books & Magazines', path: 'Books & Magazines', leaf: false },
      { categoryId: '1234', name: 'Fiction', path: 'Books & Magazines > Fiction', leaf: true },
    ] })
    if (path === '/api/products/p1/aspects/map') return Promise.resolve(walmartMap)
    if (path === '/api/products/p1/ai/aspects') return Promise.resolve({ suggestions: { Author: 'AI Author', ISBN: '9780063399785' }, missingRequiredAspects: [], warnings: [], label: 'Đề xuất — chưa lưu' })
    if (path === '/api/products/p1') {
      if (init?.method === 'PUT') {
        const body = JSON.parse(String(init.body))
        // E1 quyết định nguồn ở server: cặp mới thành user, cặp không đổi giữ nguồn đã lưu.
        const aspects = body.aspects.map((row: typeof product.aspects[number]) => ({
          ...row, source: product.aspects.find((old) => old.name === row.name && old.value === row.value)?.source ?? 'user',
        }))
        product = { ...product, ...body, aspects }
      }
      return Promise.resolve(product)
    }
    if (path === '/api/users' || path.startsWith('/api/products/tags')) return Promise.resolve([])
    throw new Error(`Unexpected API path: ${path}`)
  })
})

describe('E3 ItemSpecificsForm trong bản nháp sản phẩm', () => {
  it('hiện bốn ô bắt buộc theo thứ tự eBay, nhóm tuỳ chọn mặc định gập', async () => {
    renderPage()
    const required = await screen.findByRole('group', { name: 'Bắt buộc' })
    expect(within(required).getAllByRole('combobox').map((input) => input.getAttribute('aria-label'))).toEqual(['Author', 'Book Title', 'Language', 'ISBN'])
    expect(screen.getByText('Books & Magazines > Books')).toBeVisible()
    expect(screen.queryByRole('combobox', { name: 'Genre' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Hiện thêm 2 ô' })).toHaveAttribute('aria-expanded', 'false')
  })

  it('SELECTION_ONLY chỉ chọn giá trị có sẵn, FREE_TEXT lưu được giá trị lạ', async () => {
    renderPage()
    const format = await screen.findByRole('combobox', { name: 'Format' })
    fireEvent.change(format, { target: { value: 'Board book' } })
    fireEvent.keyDown(format, { key: 'Enter' })
    fireEvent.change(screen.getByRole('combobox', { name: 'Author' }), { target: { value: 'Tác giả mới' } })
    const body = await saveDraft()
    expect(body.aspects).toContainEqual(expect.objectContaining({ name: 'Author', value: 'Tác giả mới', source: 'user' }))
    expect(body.aspects.some((row: { name: string }) => row.name === 'Format')).toBe(false)
  })

  it('MULTI thêm hai chip, xoá một và lưu nhiều dòng cùng tên', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Hiện thêm 2 ô' }))
    const input = screen.getByRole('combobox', { name: 'Genre' })
    for (const value of ['Fantasy', 'Fiction']) {
      fireEvent.change(input, { target: { value } })
      fireEvent.keyDown(input, { key: 'Enter' })
    }
    expect(screen.getByRole('button', { name: 'Xoá Genre: Fantasy' })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Xoá Genre: Fiction' })).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Xoá Genre: Fantasy' }))
    expect((await saveDraft()).aspects.filter((row: { name: string }) => row.name === 'Genre')).toEqual([
      expect.objectContaining({ name: 'Genre', value: 'Fiction', source: 'user' }),
    ])
  })

  it('ghép fixture Walmart vào ô trống, gắn nguồn và tách thuộc tính chưa ghép/bị bỏ', async () => {
    product.aspects = [
      { name: 'Brand', value: 'Gregory Maguire', source: 'crawl', sortOrder: 0 },
      { name: 'Recording time', value: '0 min', source: 'crawl', sortOrder: 1 },
      { name: 'Assembled product weight', value: '0.65 oz', source: 'crawl', sortOrder: 2 },
    ]
    renderPage()
    await mapSource()
    expect(await screen.findByText('Đã ghép 4 · Chưa ghép 1 · Bỏ 1')).toBeVisible()
    expect(screen.getByRole('combobox', { name: 'Author' })).toHaveValue('Gregory Maguire')
    expect(screen.getByText('Hardcover')).toBeVisible()
    expect(screen.getByRole('combobox', { name: 'Publication Year' })).toHaveValue('2024')
    expect(screen.getByRole('combobox', { name: 'Book Series' })).toHaveValue('Wicked Years')
    expect(screen.getAllByText('Đã ghép')).toHaveLength(4)
    expect(screen.queryByText('Recording time')).not.toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Chưa ghép' })).getByText('Assembled product weight')).toBeVisible()
    expect(savedBody()).toBeUndefined()
    expect(screen.getByText('Có thay đổi chưa lưu')).toBeVisible()
    const body = await saveDraft()
    expect(body.aspects).toHaveLength(4)
    expect(body.aspects.every((row: { source: string }) => row.source === 'map')).toBe(true)
  })

  it('giữ ô đang sửa và ô người dùng vừa xoá khi kết quả ghép về muộn', async () => {
    let resolveMap!: (value: typeof walmartMap) => void
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.endsWith('/aspects/map')
      ? new Promise((resolve) => { resolveMap = resolve }) : original(path, init))
    renderPage()
    const author = await screen.findByRole('combobox', { name: 'Author' })
    fireEvent.click(screen.getByRole('button', { name: 'Ghép tự động từ dữ liệu nguồn' }))
    await waitFor(() => expect(resolveMap).toBeDefined())
    fireEvent.change(author, { target: { value: 'Tác giả do tôi sửa' } })
    const series = screen.getByRole('combobox', { name: 'Book Series' })
    fireEvent.change(series, { target: { value: 'Đang sửa' } })
    fireEvent.change(series, { target: { value: '' } })
    await act(async () => resolveMap(walmartMap))
    expect(author).toHaveValue('Tác giả do tôi sửa')
    expect(series).toHaveValue('')
  })

  it('cảnh báo thiếu bắt buộc nhưng vẫn cho lưu bản nháp', async () => {
    renderPage()
    expect(await screen.findByText(/eBay sẽ chặn khi đăng/)).toHaveTextContent('Author, Book Title, Language, ISBN')
    fireEvent.change(screen.getByRole('combobox', { name: 'Author' }), { target: { value: 'Gregory Maguire' } })
    expect(screen.getByText(/eBay sẽ chặn khi đăng/)).not.toHaveTextContent('Author,')
    await saveDraft()
  })

  it('văn bản giữ các cặp, nhiều dòng cùng tên và nguồn của giá trị không đổi', async () => {
    product.aspects = [
      { name: 'Author', value: 'Gregory Maguire', source: 'crawl', sortOrder: 0 },
      { name: 'Genre', value: 'Fantasy', source: 'map', sortOrder: 1 },
      { name: 'Genre', value: 'Fiction', source: 'ai', sortOrder: 2 },
    ]
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' }))
    const text = screen.getByRole('textbox', { name: 'Item specifics (Tên=Giá trị)' })
    expect(text).toHaveValue('Author=Gregory Maguire\nGenre=Fantasy\nGenre=Fiction')
    fireEvent.change(text, { target: { value: 'Author=Gregory Maguire\nGenre=Fantasy\nGenre=Fiction\nBook Title=Wicked=Years' } })
    const body = await saveDraft()
    expect(body.aspects).toContainEqual(expect.objectContaining({ name: 'Author', source: 'crawl' }))
    expect(body.aspects).toContainEqual(expect.objectContaining({ name: 'Book Title', value: 'Wicked=Years', source: 'user' }))
    expect(body.aspects.filter((row: { name: string }) => row.name === 'Genre')).toHaveLength(2)
  })

  it('không lưu giá trị SELECTION_ONLY ngoài danh sách từ chế độ văn bản', async () => {
    renderPage()
    await screen.findByRole('combobox', { name: 'Format' })
    fireEvent.click(screen.getByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' }))
    fireEvent.change(screen.getByRole('textbox', { name: 'Item specifics (Tên=Giá trị)' }), { target: { value: 'Format=Board book' } })
    expect(await screen.findByText(/Format:.*danh sách eBay/)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Lưu thay đổi' })).toBeDisabled()
    expect(savedBody()).toBeUndefined()
  })

  it('chưa có danh mục vẫn mở được văn bản nguồn, không dựng aspect giả', async () => {
    product.categoryId = ''
    product.aspects = [{ name: 'Brand', value: 'Gregory Maguire', source: 'crawl', sortOrder: 0 }]
    renderPage()
    expect(await screen.findByText('Chọn danh mục eBay để hiện đúng các ô thuộc tính')).toBeVisible()
    expect(screen.queryByRole('group', { name: 'Bắt buộc' })).not.toBeInTheDocument()
    expect(apiFetchMock.mock.calls.some(([path]) => path.startsWith('/api/ebay/category-aspects'))).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' }))
    expect(screen.getByRole('textbox', { name: 'Item specifics (Tên=Giá trị)' })).toHaveValue('Brand=Gregory Maguire')
  })

  it('metadata rỗng vẫn giữ trang và dữ liệu văn bản', async () => {
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.startsWith('/api/ebay/category-aspects')
      ? Promise.resolve({ ...taxonomy, aspects: [], warnings: ['Chưa lấy được aspect từ eBay.'] }) : original(path, init))
    renderPage()
    expect(await screen.findByText('Danh mục chưa có thuộc tính từ eBay')).toBeVisible()
    expect(screen.getByText('Chưa lấy được aspect từ eBay.')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' })).toBeVisible()
  })

  it('gợi ý danh mục theo tiêu đề dùng marketplace của sản phẩm, chỉ lưu khi bấm Lưu', async () => {
    product.categoryId = ''
    product.marketplaceId = 'EBAY_GB'
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Gợi ý danh mục theo tiêu đề' }))
    fireEvent.click(await screen.findByRole('button', { name: /Chọn danh mục 1234/ }))
    expect(savedBody()).toBeUndefined()
    expect(screen.getByText('Có thay đổi chưa lưu')).toBeVisible()
    expect(apiFetchMock.mock.calls.some(([path]) => {
      const url = new URL(path, 'http://localhost')
      return url.pathname === '/api/ebay/category-suggestions' && url.searchParams.get('marketplaceId') === 'EBAY_GB'
        && url.searchParams.get('q') === 'The Wicked Series Box Set'
    })).toBe(true)
    expect(await saveDraft()).toMatchObject({ categoryId: '1234', marketplaceId: 'EBAY_GB' })
  })

  it('đưa thuộc tính chưa ghép vào ô bằng thao tác xác nhận', async () => {
    renderPage()
    await mapSource()
    await screen.findByText('Assembled product weight')
    await selectOption('Đưa Assembled product weight vào ô', 'Publisher')
    expect(screen.queryByDisplayValue('0.65 oz')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Đưa vào ô' }))
    expect(screen.queryByRole('combobox', { name: 'Đưa Assembled product weight vào ô' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Hiện thêm 2 ô' }))
    expect(screen.getByRole('combobox', { name: 'Publisher' })).toHaveValue('0.65 oz')
  })

  it('AI dùng danh mục bản nháp, áp dụng chỉ vào ô trống với nguồn AI', async () => {
    product.aspects = [{ name: 'Author', value: 'Tôi đã nhập', source: 'user', sortOrder: 0 }]
    renderPage()
    await screen.findByRole('combobox', { name: 'Author' })
    fireEvent.click(screen.getByRole('button', { name: 'AI đề xuất item specifics' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Áp dụng thuộc tính AI vào biểu mẫu' }))
    expect(screen.getByRole('combobox', { name: 'Author' })).toHaveValue('Tôi đã nhập')
    expect(screen.getByRole('combobox', { name: 'ISBN' })).toHaveValue('9780063399785')
    expect(screen.getByText('AI đề xuất')).toBeVisible()
    expect(apiFetchMock).toHaveBeenCalledWith('/api/products/p1/ai/aspects', expect.objectContaining({ body: JSON.stringify({ marketplaceId: 'EBAY_US', categoryId: '261186' }) }))
    expect(savedBody()).toBeUndefined()
  })

  it('kế toán chỉ xem nhưng vẫn mở được nhóm tuỳ chọn và dạng văn bản', async () => {
    actor.role = 'Accountant'
    product.aspects = [{ name: 'Author', value: 'Gregory Maguire', source: 'crawl', sortOrder: 0 }]
    renderPage()
    expect(await screen.findByRole('combobox', { name: 'Author' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Lưu thay đổi' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Ghép tự động từ dữ liệu nguồn' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Hiện thêm 2 ô' }))
    expect(screen.getByRole('combobox', { name: 'Genre' })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' }))
    expect(screen.getByRole('textbox', { name: 'Item specifics (Tên=Giá trị)' })).toHaveAttribute('readonly')
  })

  it('metadata lỗi cho phép thử lại và giữ dữ liệu nguồn', async () => {
    product.aspects = [{ name: 'Author', value: 'Gregory Maguire', source: 'crawl', sortOrder: 0 }]
    const original = apiFetchMock.getMockImplementation()!
    let unavailable = true
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.startsWith('/api/ebay/category-aspects') && unavailable
      ? Promise.reject(new Error('Unavailable')) : original(path, init))
    renderPage()
    const error = await screen.findByText('Không tải được thuộc tính eBay. Dữ liệu sản phẩm vẫn được giữ.')
    expect(error).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Xem dạng văn bản (Tên=Giá trị)' }))
    expect(screen.getByRole('textbox', { name: 'Item specifics (Tên=Giá trị)' })).toHaveValue('Author=Gregory Maguire')
    unavailable = false
    fireEvent.click(screen.getByRole('button', { name: /Thử lại/ }))
    expect(await screen.findByRole('combobox', { name: 'Author' })).toHaveValue('Gregory Maguire')
  })

  it('endpoint E2 chưa sẵn sàng vẫn giữ giá trị và cho lưu bản nháp', async () => {
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.endsWith('/aspects/map')
      ? Promise.reject(new Error('404')) : original(path, init))
    renderPage()
    fireEvent.change(await screen.findByRole('combobox', { name: 'Author' }), { target: { value: 'Giữ tác giả' } })
    await mapSource()
    expect(await screen.findByText('Chưa ghép được dữ liệu nguồn. Dữ liệu đang sửa vẫn được giữ.')).toBeVisible()
    expect((await saveDraft()).aspects).toContainEqual(expect.objectContaining({ name: 'Author', value: 'Giữ tác giả' }))
  })

  it('bỏ qua thuộc tính chưa ghép không đưa giá trị nguồn vào bản nháp', async () => {
    renderPage()
    await mapSource()
    fireEvent.click(await screen.findByRole('button', { name: 'Bỏ qua' }))
    expect(screen.queryByRole('region', { name: 'Chưa ghép' })).not.toBeInTheDocument()
    expect((await saveDraft()).aspects.some((row: { value: string }) => row.value === '0.65 oz')).toBe(false)
  })

  it('đổi danh mục trong khi ghép không nhận kết quả của danh mục cũ', async () => {
    let resolveMap!: (value: typeof walmartMap) => void
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.endsWith('/aspects/map')
      ? new Promise((resolve) => { resolveMap = resolve }) : original(path, init))
    renderPage()
    await mapSource()
    await waitFor(() => expect(resolveMap).toBeDefined())
    fireEvent.click(screen.getByRole('button', { name: 'Đổi danh mục' }))
    fireEvent.change(screen.getByRole('textbox', { name: 'Mã danh mục eBay' }), { target: { value: '1234' } })
    fireEvent.click(screen.getByRole('button', { name: 'Dùng danh mục này' }))
    await screen.findByRole('combobox', { name: 'Author' })
    await act(async () => resolveMap(walmartMap))
    expect(screen.getByRole('combobox', { name: 'Author' })).toHaveValue('')
    expect(await saveDraft()).toMatchObject({ categoryId: '1234', aspects: [] })
  })

  it('không ép giá trị chưa ghép vào SELECTION_ONLY hoặc đè ô đã nhập', async () => {
    renderPage()
    await mapSource()
    await screen.findByText('Assembled product weight')
    await selectOption('Đưa Assembled product weight vào ô', 'Format')
    fireEvent.click(screen.getByRole('button', { name: 'Đưa vào ô' }))
    expect(screen.getByText(/Format:.*danh sách eBay/)).toBeVisible()
    await selectOption('Đưa Assembled product weight vào ô', 'Author')
    fireEvent.click(screen.getByRole('button', { name: 'Đưa vào ô' }))
    expect(screen.getByText(/Author đã có giá trị/)).toBeVisible()
    expect(screen.getByRole('combobox', { name: 'Author' })).toHaveValue('Gregory Maguire')
  })

  it('loại cặp crawl bị dropped dù tên là aspect thật, vẫn bảo vệ cặp user', async () => {
    product.aspects = [
      { name: 'Language', value: 'N', source: 'crawl', sortOrder: 0 },
      { name: 'Author', value: 'N', source: 'user', sortOrder: 1 },
    ]
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) => path.endsWith('/aspects/map')
      ? Promise.resolve({ ...walmartMap, dropped: [...walmartMap.dropped,
        { name: 'Language', value: 'N', reason: 'Giá trị không có thông tin' },
        { name: 'Author', value: 'N', reason: 'Giá trị không có thông tin' },
      ] }) : original(path, init))
    renderPage()
    await mapSource()
    await screen.findByText('Đã ghép 4 · Chưa ghép 1 · Bỏ 3')
    expect(screen.getByRole('combobox', { name: 'Language' })).toHaveValue('')
    expect(screen.getByRole('combobox', { name: 'Author' })).toHaveValue('N')
    expect(screen.getByText(/eBay sẽ chặn khi đăng/)).toHaveTextContent('Language')
  })
})
