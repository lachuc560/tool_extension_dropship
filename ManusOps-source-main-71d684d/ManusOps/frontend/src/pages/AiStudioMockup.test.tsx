import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type { AiStudioProduct, AiStudioRowPage } from '../lib/aiStudio'
import { blankDesign, type MockupTemplate } from '../lib/mockup'
import { AiStudioPage } from './AiStudioPage'

const { apiFetchMock, apiFetchBlobMock, exportStageMock } = vi.hoisted(() => ({
  apiFetchMock: vi.fn(),
  apiFetchBlobMock: vi.fn(),
  exportStageMock: vi.fn(),
}))
vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error { status = 500; fieldErrors?: Record<string, string[]> },
  apiFetch: apiFetchMock,
  apiFetchBlob: apiFetchBlobMock,
}))
// jsdom không có canvas: khung Konva thay bằng ô giả; xuất ảnh trả blob giả.
vi.mock('./MockupCanvas', () => ({
  MockupCanvas: ({ stageRef }: { stageRef?: { current: unknown } }) => {
    if (stageRef) stageRef.current = {}
    return <div data-testid="mockup-canvas" />
  },
}))
vi.mock('../lib/mockupRuntime', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../lib/mockupRuntime')>()),
  exportStage: exportStageMock,
  loadDesignFonts: vi.fn(async () => undefined),
  waitForStageImages: vi.fn(async () => undefined),
  useImage: (src: string | null | undefined) => (src ? ({ naturalWidth: 100, naturalHeight: 100 } as HTMLImageElement) : null),
}))
vi.mock('./MockupEditor', () => ({
  MockupEditor: ({ target, onClose }: { target: { name: string }; onClose: () => void }) => (
    <div role="dialog" aria-label="Sửa template mockup"><p>Trình sửa: {target.name}</p><button type="button" onClick={onClose}>Đóng trình sửa</button></div>
  ),
}))

// Lần đầu nạp trang AI Studio (nhiều module) chậm trên máy CI.
vi.setConfig({ testTimeout: 20_000 })

const rows: AiStudioRowPage = {
  items: [
    { id: 'p1', sku: 'AMZ-1', title: 'Acme Steel Widget', imageUrl: null, hasTitleOptions: false, hasDescriptionDraft: false, aiAppliedAt: null, updatedAt: '2026-10-22T00:00:00Z' },
    { id: 'p2', sku: 'AMZ-2', title: 'Desk Lamp', imageUrl: null, hasTitleOptions: false, hasDescriptionDraft: false, aiAppliedAt: null, updatedAt: '2026-10-22T00:00:00Z' },
  ],
  total: 2, page: 1, pageSize: 50,
}
const product = (withMockup = false): AiStudioProduct => ({
  id: 'p1', sku: 'AMZ-1', title: 'Acme Steel Widget', description: null, images: [], sourceTitle: null, sourceUrl: null, specs: [], hasUserEdits: false,
  aiAppliedAt: null, titles: null, descriptionDraft: null,
  photos: [
    ...(withMockup ? [{ id: 'm1', url: 'https://manusops.com/media/mockups/2026/10/a.jpg', processing: 'Mockup', sortOrder: 0 }] : []),
    { id: 'img1', url: 'https://m.media-amazon.com/a.jpg', processing: 'Pending', sortOrder: withMockup ? 1 : 0 },
    { id: 'img2', url: 'https://m.media-amazon.com/b.jpg', processing: 'Pending', sortOrder: withMockup ? 2 : 1 },
  ],
})
const template = (patch: Partial<MockupTemplate>): MockupTemplate => ({
  id: 't1', name: 'Trắng trơn', tags: null, design: blankDesign(), thumbnailUrl: '/media/templates/t1.jpg', isBuiltIn: true, isDefault: true,
  hasOverlay: false, usageCount: 3, canEdit: false, updatedAt: '2026-10-22T00:00:00Z', ...patch,
})
let templates: MockupTemplate[] = []
let withMockup = false

function renderPage(url: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={[url]}>
    <Routes><Route path="/dropship/ai" element={<AiStudioPage />} /></Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

beforeAll(() => {
  URL.createObjectURL = vi.fn(() => 'blob:cutout')
  URL.revokeObjectURL = vi.fn()
})

beforeEach(() => {
  withMockup = false
  templates = [template({}), template({ id: 't2', name: 'Shop badge', isBuiltIn: false, isDefault: false, hasOverlay: true, canEdit: true, thumbnailUrl: null })]
  exportStageMock.mockReset()
  exportStageMock.mockResolvedValue(new Blob(['jpeg'], { type: 'image/jpeg' }))
  apiFetchBlobMock.mockReset()
  apiFetchBlobMock.mockResolvedValue({ blob: new Blob(['png']), headers: new Headers({ 'X-White-Background': '0' }) })
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path.startsWith('/api/ai-studio/products?')) return Promise.resolve(rows)
    if (path === '/api/ai-studio/products/p1') return Promise.resolve(product(withMockup))
    if (path === '/api/ai-studio/products/p2') return Promise.resolve({ ...product(false), id: 'p2', sku: 'AMZ-2', title: 'Desk Lamp', photos: [] })
    if (path === '/api/mockup/templates') return Promise.resolve(templates)
    if (path === '/api/mockup/assets' && init?.method === 'POST') return Promise.resolve({ id: 'a1', name: 'canva-frame', url: '/media/assets/a1.png', width: 1600, height: 1600, createdAt: '' })
    if (path === '/api/mockup/assets') return Promise.resolve([])
    if (path === '/api/mockup/templates/t1/duplicate') return Promise.resolve(template({ id: 't3', name: 'Trắng trơn (bản sao)', isBuiltIn: false, isDefault: false, canEdit: true }))
    if (path === '/api/ai-studio/products/p1/mockup' && init?.method === 'POST') return Promise.resolve({ imageId: 'm1', url: 'https://manusops.com/media/mockups/x.jpg', images: [] })
    if (path === '/api/ai-studio/products/p1/mockup' && init?.method === 'DELETE') return Promise.resolve([])
    throw new Error(`Unexpected API path: ${path}`)
  })
})

describe('AI Studio — Ảnh main', () => {
  it('builds the main photo from the chosen source image and template and uploads a 1600×1600 JPEG', async () => {
    renderPage('/dropship/ai?tab=mockup')
    fireEvent.click(await screen.findByRole('button', { name: /Acme Steel Widget/ }))
    expect(await screen.findByRole('img', { name: 'Ảnh gốc 1' })).toBeVisible()
    await waitFor(() => expect(apiFetchBlobMock).toHaveBeenCalledWith('/api/ai-studio/products/p1/images/img1/cutout'))
    // Ảnh gốc không phải nền trắng → nhắc.
    expect(await screen.findByText('Ảnh gốc không phải nền trắng')).toBeVisible()
    fireEvent.click(screen.getByRole('radio', { name: 'Ảnh gốc 2' }))
    await waitFor(() => expect(apiFetchBlobMock).toHaveBeenCalledWith('/api/ai-studio/products/p1/images/img2/cutout'))
    fireEvent.click(screen.getByRole('radio', { name: /Shop badge/ }))
    expect(screen.getByText(/Template có chữ \/ hình trên ảnh/)).toBeVisible()
    expect(await screen.findByTestId('mockup-canvas')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Dùng làm ảnh chính' }))

    await waitFor(() => expect(exportStageMock).toHaveBeenCalledWith(expect.anything(), 480, { pixels: 1600, mime: 'image/jpeg', quality: 0.92 }))
    const call = apiFetchMock.mock.calls.find(([path, init]) => path === '/api/ai-studio/products/p1/mockup' && init?.method === 'POST')!
    const form = call[1].body as FormData
    expect([form.get('templateId'), form.get('sourceImageId')]).toEqual(['t2', 'img2'])
    expect(form.get('file')).toBeInstanceOf(Blob)
    expect(await screen.findByText(/Đã đặt ảnh mockup làm ảnh chính/)).toBeVisible()
  })

  it('shows the current mockup and lets the user put the original back', async () => {
    withMockup = true
    renderPage('/dropship/ai?tab=mockup')
    fireEvent.click(await screen.findByRole('button', { name: /Acme Steel Widget/ }))
    expect(await screen.findByRole('img', { name: 'Ảnh chính hiện tại' })).toBeVisible()
    expect(screen.queryByRole('img', { name: 'Ảnh gốc 3' })).not.toBeInTheDocument() // mockup không nằm trong danh sách ảnh gốc
    fireEvent.click(screen.getByRole('button', { name: 'Bỏ mockup' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/ai-studio/products/p1/mockup', { method: 'DELETE' }))
  })
})

describe('AI Studio — Thư viện template', () => {
  it('lists shared templates; a built-in template is duplicated before editing', async () => {
    renderPage('/dropship/ai?tab=library')
    const card = (await screen.findByText('Trắng trơn')).closest('li')!
    expect(within(card).getByText('Mặc định')).toBeVisible()
    expect(within(card).getByText('Có sẵn')).toBeVisible()
    expect(within(card).queryByRole('button', { name: 'Sửa' })).not.toBeInTheDocument()
    const own = screen.getByText('Shop badge', { selector: 'strong' }).closest('li')!
    expect(within(own).getByText('Có chữ trên ảnh')).toBeVisible()
    expect(within(own).getByRole('button', { name: 'Sửa' })).toBeVisible()

    fireEvent.click(within(card).getByRole('button', { name: 'Nhân bản để sửa' }))
    expect(await screen.findByText('Trình sửa: Trắng trơn (bản sao)', {}, { timeout: 5000 })).toBeVisible()
  })

  it('turns a PNG exported from Canva into a new template', async () => {
    renderPage('/dropship/ai?tab=library')
    const input = await screen.findByLabelText('Tải PNG từ Canva thành template')
    fireEvent.change(input, { target: { files: [new File(['png'], 'canva-frame.png', { type: 'image/png' })] } })
    expect(await screen.findByText('Trình sửa: canva-frame', {}, { timeout: 5000 })).toBeVisible()
    const call = apiFetchMock.mock.calls.find(([path, init]) => path === '/api/mockup/assets' && init?.method === 'POST')!
    expect((call[1].body as FormData).get('file')).toBeInstanceOf(File)
  })

  it('shows empty and error states', async () => {
    templates = []
    const { unmount } = renderPage('/dropship/ai?tab=library')
    expect(await screen.findByText('Chưa có template')).toBeVisible()
    expect(screen.getByText('Chưa có ảnh')).toBeVisible()
    unmount()
    apiFetchMock.mockImplementation((path: string) => (path === '/api/mockup/templates' ? Promise.reject(new Error('boom')) : Promise.resolve([])))
    renderPage('/dropship/ai?tab=library')
    expect(await screen.findByText('Không tải được thư viện template.')).toBeVisible()
  })
})

describe('AI Studio — Ảnh main hàng loạt', () => {
  it('builds main photos one product at a time and reports products without a source photo', async () => {
    renderPage('/dropship/ai?tab=mockup')
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn Acme Steel Widget để làm hàng loạt' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Desk Lamp để làm hàng loạt' }))
    const bar = screen.getByRole('region', { name: 'Dựng ảnh main hàng loạt' })
    await waitFor(() => expect(within(bar).getByRole('combobox', { name: 'Template cho dựng hàng loạt' })).toHaveValue('t1'))
    fireEvent.change(within(bar).getByRole('combobox', { name: 'Template cho dựng hàng loạt' }), { target: { value: 't2' } })
    fireEvent.click(within(bar).getByRole('button', { name: 'Dựng ảnh main cho 2 sản phẩm' }))

    expect(await screen.findByText(/AMZ-1 · Acme Steel Widget/)).toBeVisible()
    await waitFor(() => expect(screen.getByText(/2\/2 xong|1\/2 xong/)).toBeVisible())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Đóng' })).toBeVisible())
    const uploads = apiFetchMock.mock.calls.filter(([path, init]) => path === '/api/ai-studio/products/p1/mockup' && init?.method === 'POST')
    expect(uploads).toHaveLength(1)
    expect((uploads[0][1].body as FormData).get('templateId')).toBe('t2')
    expect(screen.getByText(/AMZ-2 · Desk Lamp/).closest('li')).toHaveTextContent('bỏ qua: Chưa có ảnh gốc.')
  })
})
