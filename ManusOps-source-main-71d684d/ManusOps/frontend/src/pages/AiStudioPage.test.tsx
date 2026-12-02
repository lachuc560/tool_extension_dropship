import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type { AiDescriptionDraft, AiStudioProduct, AiStudioRowPage, AiStudioSettings, AiTitles } from '../lib/aiStudio'
import { AiStudioPage } from './AiStudioPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error { status = 500; fieldErrors?: Record<string, string[]> },
  apiFetch: apiFetchMock,
}))

const rows: AiStudioRowPage = {
  items: [
    { id: 'p1', sku: 'AMZ-B0WIDGET', title: 'Acme Steel Widget', imageUrl: 'https://example.com/w.jpg', hasTitleOptions: false, hasDescriptionDraft: false, aiAppliedAt: null, updatedAt: '2026-10-11T08:00:00Z' },
    { id: 'p2', sku: 'AMZ-B0LAMP', title: 'Desk Lamp', imageUrl: null, hasTitleOptions: true, hasDescriptionDraft: false, aiAppliedAt: '2026-10-11T09:00:00Z', updatedAt: '2026-10-11T09:00:00Z' },
  ],
  total: 2, page: 1, pageSize: 50,
}
const product: AiStudioProduct = {
  id: 'p1', sku: 'AMZ-B0WIDGET', title: 'Acme Steel Widget', description: '<p>Old</p>', images: ['https://example.com/w.jpg'], sourceTitle: 'Acme Widget (Amazon)',
  sourceUrl: 'https://www.amazon.com/dp/B0WIDGET', specs: [{ name: 'Brand', value: 'Acme' }], hasUserEdits: false, aiAppliedAt: null, titles: null, descriptionDraft: null,
}
const titles: AiTitles = {
  options: [
    { title: 'Acme Steel Widget Kitchen Organizer Rust Resistant', length: 50, angle: 'keywords', keywordsUsed: ['steel widget'], keywordsMissing: [] },
    { title: 'Steel Widget for Daily Kitchen Use', length: 34, angle: 'use', keywordsUsed: ['steel widget'], keywordsMissing: ['kitchen organizer'] },
    { title: 'Acme Widget 8 Inch Stainless Steel', length: 34, angle: 'specs', keywordsUsed: [], keywordsMissing: ['steel widget'] },
  ],
  keywords: [{ keyword: 'steel widget', score: 80, heat: 'Hot' }], warnings: [], provider: 'DeepSeek', model: 'deepseek-chat', at: '2026-10-11T10:00:00Z',
}
const draft: AiDescriptionDraft = {
  intro: 'A sturdy widget for busy kitchens.', features: ['Durable: steel body', 'Easy care: wipe clean'], package: ['1 x Widget'],
  specs: [{ name: 'Brand', value: 'Acme' }], html: '<p>A sturdy widget</p>', warnings: [], provider: 'DeepSeek', model: 'deepseek-chat', at: '2026-10-11T10:00:00Z',
}
const settings: AiStudioSettings = {
  provider: 'DeepSeek', model: null, effectiveModel: 'deepseek-chat', dailyLimit: 500, usedToday: 12, canManage: true,
  providers: [
    { id: 'DeepSeek', label: 'DeepSeek', hasKey: false, defaultModel: 'deepseek-chat', keyCommand: './scripts/set-ai-key.sh deepseek', keySource: null, keySavedAt: null, canSaveKey: true },
    { id: 'OpenAI', label: 'OpenAI', hasKey: true, defaultModel: 'gpt-4o-mini', keyCommand: './scripts/set-ai-key.sh openai', keySource: 'env', keySavedAt: null, canSaveKey: true },
    { id: 'Custom', label: 'Tùy chỉnh', hasKey: false, defaultModel: 'gpt-4o-mini', keyCommand: 'AI_API_KEY', keySource: null, keySavedAt: null, canSaveKey: false },
  ],
}

let list: AiStudioRowPage | Error = rows
let latestBatch: unknown = null
let keyResult: unknown = null
let titleResult: AiTitles | Error = titles

function renderPage(url = '/dropship/ai') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={[url]}>
    <Routes><Route path="/dropship/ai" element={<AiStudioPage />} /></Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

beforeEach(() => {
  list = rows
  titleResult = titles
  keyResult = null
  latestBatch = null
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path.startsWith('/api/ai-studio/products?')) return list instanceof Error ? Promise.reject(list) : Promise.resolve(list)
    if (path === '/api/ai-studio/batches/latest') return Promise.resolve(latestBatch)
    if (path === '/api/ai-studio/batches' && init?.method === 'POST') {
      const body = JSON.parse(String(init.body)) as { productIds: string[] }
      return Promise.resolve({ id: 'b1', status: 'Queued', total: body.productIds.length, done: 0, failed: 0, titles: true, descriptions: true, createdAt: '', finishedAt: null,
        items: body.productIds.map((productId) => ({ productId, title: '', status: 'Queued', error: null })) })
    }
    if (path === '/api/ai-studio/products/p2') return Promise.resolve({ ...product, id: 'p2', sku: 'AMZ-B0LAMP', title: 'Desk Lamp', titles: { ...titles, options: [{ ...titles.options[1] }] }, descriptionDraft: null })
    if (path === '/api/ai-studio/apply-bulk') return Promise.resolve({ applied: 1, errors: [] })
    if (path === '/api/ai-studio/products/p1') return Promise.resolve(product)
    if (path === '/api/ai-studio/products/p1/titles') return titleResult instanceof Error ? Promise.reject(titleResult) : Promise.resolve(titleResult)
    if (path === '/api/ai-studio/products/p1/description') return Promise.resolve(draft)
    if (path === '/api/ai-studio/products/p1/apply') return Promise.resolve({ ...product, ...JSON.parse(String(init?.body)), aiAppliedAt: '2026-10-11T10:05:00Z' })
    if (path === '/api/ai-studio/settings/keys/deepseek' && init?.method === 'PUT') {
      if (keyResult instanceof Error) return Promise.reject(keyResult)
      const providers = settings.providers.map((p) => (p.id === 'DeepSeek' ? { ...p, hasKey: true, keySource: 'app' as const, keySavedAt: '2026-10-22T04:00:00Z' } : p))
      return Promise.resolve({ settings: { ...settings, providers }, check: 'valid' })
    }
    if (path === '/api/ai-studio/settings' && init?.method === 'PUT') return Promise.resolve({ ...settings, ...JSON.parse(String(init.body)) })
    if (path === '/api/ai-studio/settings') return Promise.resolve(settings)
    throw new Error(`Unexpected API path: ${path}`)
  })
})

describe('AI Studio', () => {
  it('writes three titles, lets the user edit one and saves only the chosen title', async () => {
    renderPage()
    expect(await screen.findByText('Desk Lamp')).toBeVisible()
    expect(within(screen.getByRole('button', { name: /Desk Lamp/ })).getByText('Đã dùng AI')).toBeVisible()
    expect(screen.getByText('Chọn một sản phẩm')).toBeVisible()

    fireEvent.click(screen.getByRole('button', { name: /Acme Steel Widget/ }))
    expect(await screen.findByRole('heading', { name: 'Acme Steel Widget' })).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'AI viết 3 title' }))

    const second = await screen.findByRole('textbox', { name: 'Title phương án 2' })
    expect(screen.getByText('thiếu: kitchen organizer')).toBeVisible()
    fireEvent.change(second, { target: { value: 'Steel Widget for Daily Kitchen Use and Storage' } })
    expect(screen.getByText('46/80')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Dùng title này' }))

    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/products/p1/apply', {
      method: 'POST', body: JSON.stringify({ title: 'Steel Widget for Daily Kitchen Use and Storage' }),
    }))
    expect(await screen.findByText('Đã lưu title vào sản phẩm.')).toBeVisible()
  })

  it('blocks a title over 80 characters', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: /Acme Steel Widget/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'AI viết 3 title' }))
    const first = await screen.findByRole('textbox', { name: 'Title phương án 1' })
    fireEvent.change(first, { target: { value: 'x'.repeat(81) } })
    expect(screen.getByText('81/80')).toHaveClass('is-over')
    expect(screen.getByRole('button', { name: 'Dùng title này' })).toBeDisabled()
  })

  it('shows the server message when the AI key is missing', async () => {
    titleResult = new Error('Chưa có khóa DeepSeek trên máy chủ — trên máy Mac chạy ./scripts/set-ai-key.sh deepseek (khóa không dán vào chat).')
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: /Acme Steel Widget/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'AI viết 3 title' }))
    expect(await screen.findByText(/set-ai-key\.sh deepseek/)).toBeVisible()
  })

  it('writes a description, previews the edits and saves the structured parts', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: /Acme Steel Widget/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'AI viết mô tả' }))
    const features = await screen.findByRole('textbox', { name: 'Tính năng (mỗi dòng một ý)' })
    fireEvent.change(features, { target: { value: 'Durable: steel body\n\nFits drawers: 8 inch' } })
    const preview = screen.getByLabelText('Xem trước mô tả')
    expect(within(preview).getByText('Fits drawers: 8 inch')).toBeVisible()
    expect(within(preview).getByText('Acme')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Dùng mô tả này' }))

    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/products/p1/apply', {
      method: 'POST',
      body: JSON.stringify({ description: { intro: 'A sturdy widget for busy kitchens.', features: ['Durable: steel body', 'Fits drawers: 8 inch'], package: ['1 x Widget'] } }),
    }))
  })

  it('shows empty and error states for the product list', async () => {
    list = { items: [], total: 0, page: 1, pageSize: 50 }
    const { unmount } = renderPage()
    expect(await screen.findByText('Chưa có sản phẩm Dropship')).toBeVisible()
    unmount()
    list = new Error('boom')
    renderPage()
    expect(await screen.findByText('Không tải được danh sách sản phẩm.')).toBeVisible()
  })

  it('lets the admin pick the provider and explains how to add a missing key', async () => {
    renderPage('/dropship/ai?tab=settings')
    expect(await screen.findByText(/Chưa có khóa DeepSeek: dán khóa ở ô "Khóa API"/)).toBeVisible()
    expect(screen.getByText(/đã dùng 12\/500 lệnh/)).toBeVisible()
    fireEvent.click(screen.getByRole('radio', { name: /OpenAI/ }))
    expect(screen.queryByText(/Chưa có khóa DeepSeek/)).not.toBeInTheDocument()
    fireEvent.change(screen.getByRole('spinbutton', { name: /Tối đa lệnh AI Studio mỗi ngày/ }), { target: { value: '300' } })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu cài đặt' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/settings', {
      method: 'PUT', body: JSON.stringify({ provider: 'OpenAI', model: null, dailyLimit: 300 }),
    }))
    expect(await screen.findByText('Đã lưu cài đặt AI.')).toBeVisible()
  })

  it('lets the admin paste a key that is checked by the server and never shown again', async () => {
    renderPage('/dropship/ai?tab=settings')
    const input = await screen.findByLabelText('DeepSeek')
    expect(input).toHaveAttribute('type', 'password')
    expect(screen.queryByLabelText('Tùy chỉnh')).not.toBeInTheDocument() // dịch vụ tùy chỉnh dùng .env
    fireEvent.change(input, { target: { value: 'sk-test0123456789abcdef' } })
    fireEvent.click(screen.getAllByRole('button', { name: 'Lưu khóa' })[0])
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/settings/keys/deepseek', {
      method: 'PUT', body: JSON.stringify({ apiKey: 'sk-test0123456789abcdef' }),
    }))
    expect(await screen.findByText('Đã lưu khóa DeepSeek — DeepSeek xác nhận khóa dùng được.')).toBeVisible()
    expect(screen.getByLabelText('DeepSeek')).toHaveValue('')
    expect(screen.getAllByText('Đã có khóa (dán trong app)').length).toBeGreaterThan(0)
    expect(screen.getByRole('button', { name: 'Xóa khóa' })).toBeVisible()
  })

  it('shows why the server refused a key', async () => {
    keyResult = Object.assign(new Error('DeepSeek từ chối khóa này.'), { fieldErrors: { apiKey: ['DeepSeek báo khóa không hợp lệ.'] } })
    renderPage('/dropship/ai?tab=settings')
    fireEvent.change(await screen.findByLabelText('DeepSeek'), { target: { value: 'sk-wrong0123456789abcdef' } })
    fireEvent.click(screen.getAllByRole('button', { name: 'Lưu khóa' })[0])
    expect(await screen.findByRole('alert')).toHaveTextContent('DeepSeek từ chối khóa này.')
  })

  it('starts a background batch for ticked products and applies only the rows kept in the review', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn Acme Steel Widget để làm hàng loạt' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Desk Lamp để làm hàng loạt' }))
    const bar = screen.getByRole('region', { name: 'AI viết hàng loạt' })
    fireEvent.click(within(bar).getByRole('button', { name: 'AI viết cho 2 sản phẩm' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/batches', {
      method: 'POST', body: JSON.stringify({ productIds: ['p1', 'p2'], titles: true, descriptions: true }),
    }))
    expect(await screen.findByText(/Đã xếp lô 2 sản phẩm/)).toBeVisible()
    expect(screen.getByText(/Đang chờ · 0\/2 sản phẩm/)).toBeVisible()

  })

  it('reviews a finished batch and applies only the rows kept', async () => {
    latestBatch = { id: 'b1', status: 'Done', total: 2, done: 2, failed: 0, titles: true, descriptions: true, createdAt: '', finishedAt: '',
      items: [{ productId: 'p1', title: 'Acme Steel Widget', status: 'Done', error: null }, { productId: 'p2', title: 'Desk Lamp', status: 'Done', error: null }] }
    const original = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: RequestInit) =>
      path === '/api/ai-studio/products/p1' ? Promise.resolve({ ...product, titles, descriptionDraft: draft }) : original(path, init))
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Duyệt & dùng (2)' }))
    const lamp = await screen.findByRole('checkbox', { name: 'Dùng đề xuất cho AMZ-B0LAMP' })
    expect(screen.getByRole('textbox', { name: 'Title mới cho AMZ-B0WIDGET' })).toHaveValue('Acme Steel Widget Kitchen Organizer Rust Resistant')
    fireEvent.click(lamp)
    fireEvent.click(screen.getByRole('button', { name: 'Dùng tất cả đã chọn' }))

    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/apply-bulk', {
      method: 'POST', body: JSON.stringify({ items: [{ productId: 'p1', title: 'Acme Steel Widget Kitchen Organizer Rust Resistant', description: true }] }),
    }))
  })
})
