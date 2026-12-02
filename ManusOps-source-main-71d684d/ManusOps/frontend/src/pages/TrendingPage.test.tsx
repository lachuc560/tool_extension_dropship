import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type {
  AgentOverview, ResearchKeyword, ResearchKeywordPage, ResearchOverview, TrendingItem, TrendingPage as TrendingPageData, ZikStatus,
} from '../lib/trending'
import { TrendingPage } from './TrendingPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error { status = 500; fieldErrors?: Record<string, string[]> },
  apiFetch: apiFetchMock,
}))

const base: TrendingItem = {
  id: 't1', supplier: 'AmazonUS', supplierItemId: 'B0009RF9PA', supplierUrl: 'https://www.amazon.com/dp/B0009RF9PA',
  supplierTitle: "Men's Rogaine Extra Strength 5% Minoxidil Topical Solution", supplierPrice: 29.97, supplierImageUrl: 'https://m.media-amazon.com/a.jpg',
  ebayItemId: '206296511063', ebayUrl: 'https://www.ebay.com/itm/206296511063', ebayTitle: 'Rogaine Men Hair Treatment Solution - 2 fl oz',
  ebayPrice: 39.99, ebayImageUrl: null, ebaySeller: null, sales: 42, salesWindowDays: 30, totalSold: null, competition: 10, profit: 4.12,
  roiPercent: 13.75, sellThroughPercent: 600, successRatePercent: 70, isFire: false, origin: 'ZikAutopilot', originRef: 194845,
  originName: 'ManusOps · ManusOps Amazon · 10/10', firstSeenAt: '2026-10-10T15:30:00Z', lastSeenAt: '2026-10-10T15:30:00Z', timesSeen: 1,
  status: 'New', statusChangedAt: null, sourceProductId: null,
  score: 74, previousSales: null, sales7d: null, rising: false, upc: null, researchKeywordId: null, originKeyword: null,
  proposedByAgent: null, proposalReason: null, evidenceJson: null, supplierFoundBy: null, supplierRating: null, supplierReviews: null, reviewedAt: null,
  supplierPrime: null, supplierInStock: null, supplierCheckedAt: null, supplierPriceAt: null, supplierPreviousPrice: null,
}
const trendingOnly: TrendingItem = {
  ...base, id: 't2', supplierItemId: 'B07DGP6T45', supplierUrl: 'https://www.amazon.com/dp/B07DGP6T45', supplierTitle: null, supplierPrice: null,
  ebayItemId: '389644974879', ebayTitle: 'U-POL Raptor Adhesion Promoter 1K Aerosol, 12oz, 2 Pack', ebayPrice: 51.99, ebaySeller: 'tcpglobal',
  sales: 1, salesWindowDays: null, totalSold: 3, competition: null, profit: 17.45, roiPercent: null, sellThroughPercent: null, isFire: true,
  origin: 'ZikTrending', originRef: null, originName: null, score: 41,
}
const keywordItem: TrendingItem = {
  ...base, id: 't3', supplier: 'Unknown', supplierItemId: null, supplierUrl: null, supplierTitle: null, supplierPrice: null, supplierImageUrl: null,
  ebayItemId: '123620860056', ebayUrl: 'https://www.ebay.com/itm/123620860056', ebayTitle: '16oz Double Wall Insulated Stainless Steel Vacuum Cup',
  ebayPrice: 11.95, sales: 406, salesWindowDays: null, profit: null, roiPercent: null, sellThroughPercent: null, origin: 'ZikKeyword', originRef: null,
  originName: null, originKeyword: 'insulated tumbler', researchKeywordId: 'k1', score: 88, rising: true, previousSales: 250,
}
const proposed: TrendingItem = {
  ...base, id: 't4', status: 'Proposed', origin: 'Agent', originRef: null, originName: null, proposedByAgent: 'Muse',
  proposalReason: 'Bán 273/90 ngày, Amazon $9.99 Prime, lãi ~$4.3', supplierFoundBy: 'Muse', score: 79,
}

function page(items: TrendingItem[], counts: Partial<TrendingPageData['counts']> = {}): TrendingPageData {
  return { items, total: items.length, page: 1, pageSize: 50, counts: { new: items.length, shortlisted: 1, imported: 0, dismissed: 0, proposed: 0, ...counts }, suppliers: [{ supplier: 'AmazonUS', count: items.length }] }
}

function status(overrides: Partial<ZikStatus> = {}): ZikStatus {
  return {
    configured: true, connected: true, loginError: null, loginBlocked: false, lastLoginAt: '2026-10-10T15:00:00Z', sessionYieldUntil: null, sessionTakenAt: null,
    lastSyncAt: '2026-10-10T15:30:00Z', lastSyncError: null, lastSyncErrorCode: null, lastSyncStats: { created: 24, updated: 0, skipped: 0, scansPulled: 2 },
    scansLeft: 9, scanLimit: 10, limitsCheckedAt: '2026-10-10T15:30:00Z',
    settings: { enabled: true, everyDays: 3, reserve: 3, filters: { name: 'ManusOps Amazon', saleRange: 30, priceFrom: 15, priceTo: 200, salesFrom: 10, competitionFrom: 3, numberOfProducts: 100 } },
    lastAutoScanAt: null, nextAutoScanAt: '2026-10-11T02:30:00Z', recentScans: [], canManage: true, canEditSettings: true, canReview: true,
    ...overrides,
  }
}

const tumbler: ResearchKeyword = {
  id: 'k1', keyword: 'insulated tumbler', source: 'ZikNiche', sourceDetail: 'Ngách ZIK đang nóng', reason: null, status: 'Active', priority: 3,
  nextRunAt: '2026-10-13T08:00:00Z', lastRunAt: '2026-10-11T08:00:00Z', runCount: 3, lastError: null,
  zikSales: 1516, zikPreviousSales: 1100, zikListingsWithSales: 58, zikListingsReturned: 73, zikTotalListings: 115414, zikAveragePrice: 23.87,
  zikSellers: 50, zikAmazonDropshipListings: 4, terapeakAt: '2026-10-11T07:00:00Z', terapeakSold: 38042, terapeakPreviousSold: null,
  terapeakSellThroughPercent: 22.37, terapeakSellers: 16729, terapeakAveragePrice: 31.72, terapeakPriceChangePercent: 0.86, terapeakRevenue: 1206523.08,
  terapeakActiveListings: 1000, score: 73, previousScore: 70, heat: 'Hot', hotSince: '2026-10-09T08:00:00Z', rising: true, createdAt: '2026-10-08T08:00:00Z', createdByAgent: null,
}
const pumpkin: ResearchKeyword = { ...tumbler, id: 'k2', keyword: 'pumpkin lights', source: 'ZikEvent', sourceDetail: 'Halloween (31/10)', terapeakSold: null, terapeakAt: null, zikSales: 640, zikPreviousSales: null, score: 71, rising: false }

function overview(overrides: Partial<ResearchOverview> = {}): ResearchOverview {
  return {
    engine: { configured: true, enabled: true, intervalSeconds: 20, dailyCap: 3000, callsToday: 412, lastCallAt: '2026-10-11T08:00:00Z', pausedUntil: null, yieldUntil: null, lastError: null, sourcesRefreshedAt: null, catalogHarvestedAt: null, dueKeywords: 37, dueSellers: 2 },
    catalog: { explorerEnabled: true, explorerError: null, sweepRunning: true, sweepFinishedAt: null, categoryIndex: 3, categoryCount: 22, currentCategory: 'Toys & Hobbies',
      callsToday: 640, explorerPagesToday: 31, explorerItemsToday: 1840, amazonCheckedToday: 290, amazonFoundToday: 212, amazonQueue: 3400, pricesUpdatedToday: 120, priceQueue: 45,
      dailyCap: 30000, ratePerMinute: 24, rateMax: 40, rateCooldownUntil: null, walmartFoundToday: 18, walmartQueue: 57 },
    kpis: { keywords: 820, hotKeywords: 54, newHotThisWeek: 12, scannedToday: 412, products: 2310, productsThisWeek: 640, sellers: 31, terapeakToday: 18, tasksQueued: 25, proposalsWaiting: 3 },
    topKeywords: [tumbler, pumpkin],
    topProducts: [keywordItem, base],
    risingKeywords: [tumbler],
    risingProducts: [keywordItem],
    events: [{ name: 'Halloween', date: '2026-10-31', keywords: 11, hotKeywords: 1, top: [pumpkin] }],
    topSellers: [],
    days: Array.from({ length: 30 }, (_, i) => ({ day: `2026-09-${String(12 + i).padStart(2, '0')}`.replace('2026-09-31', '2026-10-01'), keywordRuns: i, sellerRuns: 1, terapeakRuns: 0, itemsCreated: 2, hotKeywords: 10 + i })),
    canReview: true,
    canManage: true,
    ...overrides,
  }
}

let zik: ZikStatus
let list: TrendingPageData | Error
let research: ResearchOverview

function renderPage(url = '/dropship/trending') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter initialEntries={[url]}>
    <Routes><Route path="/dropship/trending" element={<TrendingPage />} /></Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

beforeEach(() => {
  zik = status()
  list = page([base, trendingOnly])
  research = overview()
  apiFetchMock.mockReset()
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) => {
    if (path === '/api/trending/zik') return Promise.resolve(zik)
    if (path.startsWith('/api/trending?')) return list instanceof Error ? Promise.reject(list) : Promise.resolve(list)
    if (path === '/api/trending/research/overview') return Promise.resolve(research)
    if (path.startsWith('/api/trending/research/keywords?')) {
      const result: ResearchKeywordPage = { items: [tumbler, pumpkin], total: 2, page: 1, pageSize: 50, counts: { hot: 2, warm: 5, cold: 9, new: 3, paused: 0, rejected: 0, proposed: 0 } }
      return Promise.resolve(result)
    }
    if (path === '/api/trending/research/keywords' && init?.method === 'POST') return Promise.resolve({ added: 2, existing: 1, invalid: 0, bumped: 1, ids: [] })
    if (path === '/api/trending/research/keywords/status') return Promise.resolve({ updated: 2, skipped: 0 })
    if (path === '/api/trending/research/keywords/k1') {
      return Promise.resolve({ keyword: tumbler, runs: [{ ranAt: '2026-10-11T08:00:00Z', source: 'Terapeak', sales: 38042, listingsWithSales: null, listingsReturned: null, totalListings: 1000, sellers: 16729, averagePrice: 31.72, sellThroughPercent: 22.37, revenue: null, score: 73, itemsSaved: 0, reportedBy: 'Muse' }], topItems: [keywordItem], openTask: null })
    }
    if (path === '/api/trending/agents') {
      const agents: AgentOverview = { keys: [], terapeakQueued: 25, amazonQueued: 4, leased: 0, doneToday: 0, failedToday: 0, recentTasks: [], guideUrl: 'https://manusops.com/api/agent/guide' }
      return Promise.resolve(agents)
    }
    if (path === '/api/trending/agents' && init?.method === 'POST') return Promise.resolve({ id: 'a1', name: 'Muse', keyPrefix: 'emk_live_abcd', apiKey: 'emk_live_secretvalue', createdAt: '2026-10-11T08:00:00Z' })
    if (path.startsWith('/api/trending/t') && init?.method === 'PATCH') return Promise.resolve({ ...base, status: JSON.parse(String(init.body)).status })
    if (path === '/api/trending/status') return Promise.resolve({ updated: 2, skipped: 0 })
    if (path === '/api/trending/review') return Promise.resolve({ updated: 1, skipped: 0 })
    if (path === '/api/trending/t3/find-supplier') return Promise.resolve({ queued: true })
    if (path === '/api/trending/zik/scan') return Promise.resolve({ name: 'ManusOps · ManusOps Amazon · 11/10', scansLeft: 8 })
    if (path === '/api/trending/zik/sync') return Promise.resolve({ queued: true })
    if (path === '/api/trending/zik/reconnect') return Promise.resolve({ connected: true })
    throw new Error(`Unexpected API path: ${path}`)
  })
  // POST /api/trending/agents trùng đường GET ở trên — tách theo method.
  const original = apiFetchMock.getMockImplementation()!
  apiFetchMock.mockImplementation((path: string, init?: RequestInit) =>
    path === '/api/trending/agents' && init?.method === 'POST'
      ? Promise.resolve({ id: 'a1', name: 'Muse', keyPrefix: 'emk_live_abcd', apiKey: 'emk_live_secretvalue', createdAt: '2026-10-11T08:00:00Z' })
      : original(path, init))
})

describe('Nên bán ngay', () => {
  it('ranks keywords and products with the numbers a seller needs', async () => {
    renderPage()
    const keywords = (await screen.findByText('Keyword nên list ngay')).closest('section, .ui-card, div')!
    expect(keywords).toBeTruthy()
    const row = screen.getAllByRole('button', { name: 'insulated tumbler' })[0].closest('tr')!
    expect(within(row).getByText('73')).toBeVisible()
    expect(within(row).getByText('38.042')).toBeVisible()
    expect(within(row).getByText('22%')).toBeVisible()
    expect(within(row).getByText('$31.72')).toBeVisible()
    expect(within(row).getByText('16.729')).toBeVisible()
    // Sản phẩm nên bán: lý do ngắn + chưa có nguồn.
    expect(screen.getByText(/Bán 406 · Đang lên/)).toBeVisible()
    expect(screen.getAllByText(/chưa có nguồn/).length).toBeGreaterThan(0)
    // Mùa vụ: Halloween với keyword nóng.
    expect(screen.getByText('Halloween')).toBeVisible()
    expect(screen.getByRole('group', { name: 'Keyword nóng' })).toHaveTextContent('54')
    // Máy chủ đang làm: Explorer theo danh mục + tìm nguồn Amazon.
    expect(screen.getByText('Đang quét bước 4/22: Toys & Hobbies')).toBeVisible()
    expect(screen.getByText(/\+1\.840 sản phẩm mới hôm nay/)).toBeVisible()
    expect(screen.getByText('Tìm thấy 230/290 sản phẩm hôm nay (Amazon 212 · Walmart 18)')).toBeVisible()
    expect(screen.getByText(/còn 3\.400 chờ Amazon · 57 chờ Walmart/)).toBeVisible()
    // Tốc độ ZIK của các luồng song song.
    expect(screen.getByText('24/40 lệnh/phút')).toBeVisible()
    expect(screen.getByText(/kéo kho 640\/30\.000 lệnh hôm nay/)).toBeVisible()
    expect(screen.getByText('120 sản phẩm có giá mới hôm nay')).toBeVisible()
  })

  it('opens the keyword history and jumps to its products', async () => {
    renderPage()
    fireEvent.click((await screen.findAllByRole('button', { name: 'insulated tumbler' }))[0])
    expect(await screen.findByText('Chi tiết keyword')).toBeVisible()
    expect(await screen.findByText('Terapeak (Muse)')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Xem sản phẩm' }))
    expect(await screen.findByRole('button', { name: 'Bỏ lọc keyword' })).toHaveTextContent('Keyword: insulated tumbler')
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith(expect.stringContaining('keywordId=k1')))
  })

  it('explains the empty pool and points to adding keywords', async () => {
    research = overview({ kpis: { ...overview().kpis, keywords: 0, products: 0, hotKeywords: 0 }, topKeywords: [], topProducts: [] })
    renderPage()
    expect(await screen.findByText('Kho nghiên cứu đang trống')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Thêm keyword' })).toBeVisible()
  })
})

describe('Sản phẩm', () => {
  it('shows supplier → eBay prices, score, profit and the Amazon link', async () => {
    renderPage('/dropship/trending?view=products')
    const row = (await screen.findByText(/Men's Rogaine Extra Strength/)).closest('tr')!
    expect(within(row).getByText('$29.97', { exact: false })).toBeVisible()
    expect(within(row).getByText('$39.99')).toBeVisible()
    expect(within(row).getByText('$4.12')).toBeVisible()
    expect(within(row).getByText('ROI 14%')).toBeVisible()
    expect(within(row).getByText('74')).toBeVisible()
    expect(within(row).getByTitle('Autopilot · ManusOps Amazon · 10/10')).toBeVisible()
    expect(within(row).getByRole('link', { name: 'Mở Amazon' })).toHaveAttribute('href', 'https://www.amazon.com/dp/B0009RF9PA')
    const other = screen.getByText(/U-POL Raptor/).closest('tr')!
    expect(within(other).getByText('tổng 3')).toBeVisible()
    expect(within(other).getByText('Hot')).toBeVisible()
  })

  it('marks ZIK-found Amazon sources with Prime / out of stock and labels Explorer and 48-hour rows', async () => {
    const explorerRow: TrendingItem = { ...base, id: 't7', origin: 'ZikExplorer', originRef: null, originName: null, supplierFoundBy: 'ZIK', supplierPrime: true, supplierInStock: false,
      supplierTitle: 'Solar Street Light 3 Modes', supplierCheckedAt: '2026-10-11T10:00:00Z', supplierPriceAt: '2026-10-11T10:00:00Z', supplierPreviousPrice: 28.47 }
    const bestRow: TrendingItem = { ...base, id: 't8', origin: 'ZikBestSelling', originRef: null, originName: null, supplier: 'Unknown', supplierItemId: null, supplierUrl: null,
      supplierTitle: null, supplierPrice: null, ebayTitle: 'Kirkland Minoxidil 5% Extra Strength', sales: 602, salesWindowDays: 2, supplierCheckedAt: '2026-10-11T10:00:00Z' }
    list = page([explorerRow, bestRow])
    renderPage('/dropship/trending?view=products')
    const row = (await screen.findByText('Solar Street Light 3 Modes')).closest('tr')!
    expect(within(row).getByText('Amazon hết hàng')).toBeVisible()
    expect(within(row).getByText('Prime')).toBeVisible()
    expect(within(row).getByText(/ASIN B0009RF9PA \(ZIK tìm\)/)).toBeVisible()
    expect(within(row).getByText('Product Explorer')).toBeVisible()
    expect(within(row).getByText(/↑ \$1\.50 · giá lúc 11\/10/)).toBeVisible()
    const best = screen.getByText('Kirkland Minoxidil 5% Extra Strength').closest('tr')!
    expect(within(best).getByText('/ 48 giờ', { exact: false })).toBeVisible()
    expect(within(best).getByText(/ZIK chưa thấy hàng Amazon \/ Walmart/)).toBeVisible()
    expect(within(best).getByText('Bán chạy 48h')).toBeVisible()
  })

  it('shows that a shortlisted row waits for the Chrome extension to import it', async () => {
    list = page([{ ...base, id: 't9', status: 'Shortlisted', importQueued: true, supplierTitle: 'Patio Umbrella Base', supplier: 'Walmart', supplierItemId: '123456789', supplierUrl: 'https://www.walmart.com/ip/123456789' }])
    renderPage('/dropship/trending?view=products&status=Shortlisted')
    const row = (await screen.findByText('Patio Umbrella Base')).closest('tr')!
    expect(within(row).getByText('Chờ nhập kho')).toBeVisible()
    expect(within(row).getByRole('link', { name: 'Mở Walmart' })).toHaveAttribute('href', 'https://www.walmart.com/ip/123456789')
  })

  it('offers an Amazon search and an agent lookup for rows without a supplier', async () => {
    list = page([keywordItem])
    renderPage('/dropship/trending?view=products')
    const row = (await screen.findByText(/Insulated Stainless Steel Vacuum Cup/)).closest('tr')!
    expect(within(row).getByText('Chưa có nguồn')).toBeVisible()
    expect(within(row).getByText('Đang lên')).toBeVisible()
    expect(within(row).getByRole('link', { name: 'Tìm Amazon' })).toHaveAttribute('href', expect.stringContaining('amazon.com/s?k='))
    fireEvent.click(within(row).getByRole('button', { name: /Tra cứu/ }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Nhờ trợ lý AI tìm nguồn Amazon' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/t3/find-supplier', { method: 'POST' }))
  })

  it('lets a reviewer approve agent proposals and shows others that they wait', async () => {
    list = page([proposed], { proposed: 1 })
    renderPage('/dropship/trending?view=products&status=Proposed')
    const row = (await screen.findByText(/Muse: Bán 273\/90 ngày/)).closest('tr')!
    fireEvent.click(within(row).getByRole('button', { name: 'Duyệt' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/review', expect.objectContaining({ body: JSON.stringify({ ids: ['t4'], approve: true }) })))
  })

  it('shows a waiting badge instead of approve for staff without the review right', async () => {
    zik = status({ canManage: false, canEditSettings: false, canReview: false })
    list = page([proposed], { proposed: 1 })
    renderPage('/dropship/trending?view=products&status=Proposed')
    const row = (await screen.findByText(/Muse: Bán 273\/90 ngày/)).closest('tr')!
    expect(within(row).getByText('Chờ duyệt')).toBeVisible()
    expect(within(row).queryByRole('button', { name: 'Duyệt' })).not.toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: /Trợ lý AI/ })).not.toBeInTheDocument()
  })

  it('clears the keyword filter from the URL and drops a row from the selection once it changes status', async () => {
    renderPage('/dropship/trending?view=products&keyword=k1&keywordName=insulated%20tumbler')
    fireEvent.click(await screen.findByRole('button', { name: 'Bỏ lọc keyword' }))
    await waitFor(() => expect(apiFetchMock.mock.calls.some(([path]) => String(path).startsWith('/api/trending?') && !String(path).includes('keywordId'))).toBe(true))
    expect(screen.queryByRole('button', { name: 'Bỏ lọc keyword' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả trên trang' }))
    expect(within(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).getByText(/2/)).toBeVisible()
    const row = screen.getByText(/Men's Rogaine Extra Strength/).closest('tr')!
    fireEvent.click(within(row).getByRole('button', { name: 'Chọn' }))
    await waitFor(() => expect(within(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).getByText(/1/)).toBeVisible())
  })

  it('moves rows to Đã chọn / Bỏ qua and keeps an error state with retry', async () => {
    renderPage('/dropship/trending?view=products')
    const row = (await screen.findByText(/Men's Rogaine Extra Strength/)).closest('tr')!
    fireEvent.click(within(row).getByRole('button', { name: 'Chọn' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/t1', expect.objectContaining({ method: 'PATCH', body: JSON.stringify({ status: 'Shortlisted' }) })))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn tất cả trên trang' }))
    fireEvent.click(within(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).getByRole('button', { name: 'Bỏ qua' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/status', expect.objectContaining({ body: JSON.stringify({ ids: ['t1', 't2'], status: 'Dismissed' }) })))
  })

  it('keeps an error state with retry when the list fails', async () => {
    list = new Error('boom')
    renderPage('/dropship/trending?view=products')
    expect(await screen.findByText(/Không tải được danh sách/)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Thử lại' })).toBeVisible()
  })
})

describe('ZIK, Keyword, AI agent', () => {
  it('asks before spending a ZIK scan', async () => {
    renderPage()
    await screen.findByText('Keyword nên list ngay')
    fireEvent.click(screen.getByRole('button', { name: 'Quét Autopilot' }))
    const dialog = await screen.findByRole('alertdialog')
    expect(within(dialog).getByText(/còn 9\/10/)).toBeVisible()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Quét' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/zik/scan', { method: 'POST' }))
  })

  it('explains how to connect ZIK and shows a login problem with reconnect', async () => {
    zik = status({ configured: false, connected: false })
    const { unmount } = renderPage()
    expect(await screen.findByText('Chưa kết nối ZIK')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Quét Autopilot' })).toBeDisabled()
    unmount()
    zik = status({ connected: false, loginBlocked: true, loginError: 'ZIK từ chối đăng nhập.' })
    renderPage()
    expect(await screen.findByText('ZIK chưa nhận đăng nhập')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Thử kết nối lại' })).toBeVisible()
  })

  it('shows that the server yields ZIK to the browser and lets an admin take it back', async () => {
    zik = status({ sessionYieldUntil: '2026-10-11T13:30:00Z', sessionTakenAt: '2026-10-11T10:30:00Z', lastSyncError: 'cũ', lastSyncErrorCode: 'http_error' })
    research = overview({ engine: { ...overview().engine, yieldUntil: '2026-10-11T13:30:00Z' } })
    renderPage('/dropship/trending?view=keywords')
    expect(await screen.findByText(/ZIK đang dùng trên trình duyệt — máy chủ nhường phiên tới/)).toBeVisible()
    expect(screen.queryByText('Lần đồng bộ gần nhất bị lỗi')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Đồng bộ ZIK' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Quét Autopilot' })).toBeDisabled()
    expect(await screen.findByText(/Nhường phiên ZIK tới/)).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Lấy lại phiên ngay' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/zik/reconnect', { method: 'POST' }))
    expect(await screen.findByText('Đã đăng nhập lại ZIK, đang đồng bộ.')).toBeVisible()
  })

  it('tells the admin when ZIK asked the server to slow down', async () => {
    research = overview({ catalog: { ...overview().catalog, ratePerMinute: 12, rateCooldownUntil: '2099-01-01T00:00:00Z' } })
    renderPage()
    expect(await screen.findByText(/ZIK báo gọi quá nhanh — nghỉ tới .*, đã giảm còn 12 lệnh\/phút/)).toBeVisible()
  })

  it('adds keywords in bulk and pauses selected keywords', async () => {
    renderPage('/dropship/trending?view=keywords')
    expect(await screen.findByText('Kho keyword')).toBeVisible()
    fireEvent.click(screen.getAllByRole('button', { name: 'Thêm keyword' })[0])
    fireEvent.change(await screen.findByRole('textbox', { name: /Keyword \(mỗi dòng/ }), { target: { value: 'packing cubes\nsunset lamp' } })
    fireEvent.click(screen.getByRole('button', { name: 'Thêm 2' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/research/keywords', expect.objectContaining({ method: 'POST', body: JSON.stringify({ text: 'packing cubes\nsunset lamp' }) })))

    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn tất cả keyword trên trang' }))
    fireEvent.click(within(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).getByRole('button', { name: 'Tạm dừng' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/trending/research/keywords/status', expect.objectContaining({ body: JSON.stringify({ ids: ['k1', 'k2'], status: 'Paused' }) })))
  })

  it('creates an agent key and shows it only once', async () => {
    renderPage('/dropship/trending?view=agents')
    fireEvent.change(await screen.findByRole('textbox', { name: 'Tên agent' }), { target: { value: 'Muse' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tạo khóa' }))
    expect(await screen.findByText('emk_live_secretvalue')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Đã lưu, ẩn khóa' }))
    expect(screen.queryByText('emk_live_secretvalue')).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Mở hướng dẫn cho agent' })).toHaveAttribute('href', 'https://manusops.com/api/agent/guide')
  })
})
