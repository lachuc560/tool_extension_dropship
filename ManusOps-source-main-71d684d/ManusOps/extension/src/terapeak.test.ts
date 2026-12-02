import { describe, expect, it, vi } from 'vitest'
import fixture from '../../tests/EbayManager.Api.Tests/Fixtures/Terapeak/unified-search.json'
import { TerapeakError, buildTerapeakRequest, parseTerapeakResponse } from './terapeak'
import { EMPTY_STATE, nextState, runTerapeakBatch, type WorkerDeps } from './terapeakWorker'

// Phản hồi thật của Seller Hub cho "packing cubes" (2026-10-11), rút gọn.
const packingCubes = JSON.stringify({
  data: {
    terapeakResearch: { summary: {
      soldPrice: { avgPrice: { amount: '24.85', currency: 'USD' }, percentage: '-17.5200' },
      priceRange: { minPrice: { amount: '0.94' }, maxPrice: { amount: '3520.00' } },
      avgShipping: { amount: '8.36' }, freeShippingPercent: '82.58', itemSoldCount: '27613',
      unsoldListingsCount: '41134', soldListingsCount: '6133', sellerCount: '4441', totalRevenue: { amount: '686069.84' },
    } },
    activeListingsResearch: { summary: { uniqueListingCount: '1000' } },
  },
})

describe('Terapeak', () => {
  it('builds a 90-day UnifiedSearch request for the keyword', () => {
    const body = buildTerapeakRequest('packing cubes', new Date('2026-10-11T08:00:00Z'))
    expect(body.query).toContain('UnifiedSearch')
    expect(body.variables.terapeakResearchInput).toMatchObject({
      title: 'packing cubes', marketplaceId: 'EBAY-US',
      dateTimeRange: { startDateTime: '2026-07-13T08:00:00.000Z', endDateTime: '2026-10-11T08:00:00.000Z' },
      checkoutStatus: ['COMPLETED'], refundStatus: ['NO_REFUND'],
    })
    expect(body.variables.activeResearchInput).toEqual({ title: 'packing cubes' })
  })

  it('sends the Seller Hub query verbatim (eBay answers 502 to any edited query text)', () => {
    const body = buildTerapeakRequest('x y', new Date())
    expect(body.query).toBe(fixture.request.query)
    expect(Object.keys(body.variables).sort()).toEqual(Object.keys(fixture.request.variables).sort())
  })

  it('maps the summary into the ManusOps result', () => {
    expect(parseTerapeakResponse(200, packingCubes)).toEqual({
      sold: 27613, soldListings: 6133, unsoldListings: 41134, sellers: 4441, averagePrice: 24.85, priceChangePercent: -17.52,
      averageShipping: 8.36, freeShippingPercent: 82.58, revenue: 686069.84, activeListings: 1000, listings: [],
    })
  })

  it('reads the 90-day best-selling listings table so the server can store them as trending products', () => {
    const result = parseTerapeakResponse(200, JSON.stringify(fixture.response))
    expect(result.listings).toEqual([
      { itemId: '306986684420', title: 'Stanley Halloween Web Glow H2.0 40oz Tumbler Limited Edition- New Fast Shipping',
        imageUrl: 'https://i.ebayimg.com/00/s/MTI4MFg5NzE=/z/xNoAAeSwkPxqJF90/$_1.JPG?set_id=8800005007', sold: 103, price: 47.99 },
      { itemId: '800563468867', title: 'Starbucks x Owala FreeSip Insulated Tumbler 2026 Limited Edition 24oz - Pink New',
        imageUrl: 'https://i.ebayimg.com/00/s/MTI4MFgxMjgw/z/2AMAAeSwqn9qjQLX/$_57.JPG?set_id=880000500F', sold: 78, price: 37.81 },
    ])
    expect(buildTerapeakRequest('x', new Date()).variables.terapeakListingInput).toEqual({ pagination: { limit: 50, offset: 0 } })
  })

  it('recognises signed-out and blocked responses', () => {
    expect(() => parseTerapeakResponse(200, '<!doctype html><title>Sign in or register | eBay</title>')).toThrow(TerapeakError)
    try { parseTerapeakResponse(200, '<html>Sign in</html>') } catch (error) { expect((error as TerapeakError).code).toBe('not_signed_in') }
    try { parseTerapeakResponse(429, '') } catch (error) { expect((error as TerapeakError).code).toBe('blocked') }
    try { parseTerapeakResponse(200, JSON.stringify({ errors: [{ message: 'boom' }] })) } catch (error) { expect((error as TerapeakError).code).toBe('bad_response') }
  })
})

function deps(overrides: Partial<WorkerDeps> & { tasks?: unknown[]; ebay?: (body: unknown) => { status: number; text: string } }) {
  const calls: { path: string; body: unknown }[] = []
  const sleeps: number[] = []
  const d: WorkerDeps = {
    backendUrl: 'https://manusops.com',
    apiKey: 'emk_live_test',
    now: () => new Date('2026-10-11T08:00:00Z'),
    sleep: async (ms) => { sleeps.push(ms) },
    backend: async (path, body) => {
      calls.push({ path, body })
      if (path === '/api/agent/tasks/claim') return { ok: true, status: 200, data: overrides.tasks ?? [] }
      return { ok: true, status: 200, data: { done: true } }
    },
    runInEbayTab: async (body) => (overrides.ebay ?? (() => ({ status: 200, text: packingCubes })))(body),
    ...overrides,
  }
  return { d, calls, sleeps }
}

describe('Vòng tra Terapeak', () => {
  it('claims terapeak tasks, paces calls 10 seconds apart and completes them', async () => {
    const { d, calls, sleeps } = deps({ tasks: [{ id: 'a', type: 'terapeak', payload: { keyword: 'packing cubes' } }, { id: 'b', type: 'terapeak', payload: { keyword: 'insulated tumbler' } }] })
    const result = await runTerapeakBatch(d)
    expect(result).toEqual({ done: 2, failed: 0, stoppedBecause: null })
    expect(calls[0]).toEqual({ path: '/api/agent/tasks/claim', body: { types: ['terapeak'], limit: 3 } })
    expect(calls[1].path).toBe('/api/agent/tasks/a/complete')
    expect((calls[1].body as { terapeak: { sold: number } }).terapeak.sold).toBe(27613)
    expect(sleeps).toEqual([10_000])
  })

  it('stops and releases the remaining tasks without spending attempts when eBay is signed out, then turns itself off', async () => {
    const ebay = vi.fn(() => ({ status: 200, text: '<html>Sign in or register</html>' }))
    const { d, calls } = deps({ tasks: [{ id: 'a', payload: { keyword: 'x y' } }, { id: 'b', payload: { keyword: 'z w' } }], ebay })
    const result = await runTerapeakBatch(d)
    expect(result.stoppedBecause).toBe('not_signed_in')
    expect(ebay).toHaveBeenCalledTimes(1)
    expect(calls.filter((c) => c.path.endsWith('/release')).map((c) => c.path)).toEqual(['/api/agent/tasks/a/release', '/api/agent/tasks/b/release'])
    expect(calls.some((c) => c.path.endsWith('/fail'))).toBe(false)
    const state = nextState({ ...EMPTY_STATE, enabled: true, doneDay: '2026-10-11', doneToday: 4 }, result, new Date('2026-10-11T08:01:00Z'))
    expect(state.enabled).toBe(false)
    expect(state.lastError).toContain('đăng nhập lại')
    expect(state.doneToday).toBe(4)
  })

  it('backs off after a rate limit or a broken eBay tab instead of hammering every minute', async () => {
    const limited = await runTerapeakBatch(deps({ tasks: [{ id: 'a', payload: { keyword: 'x y' } }], ebay: () => ({ status: 429, text: '' }) }).d)
    const now = new Date('2026-10-11T08:00:00Z')
    const afterLimit = nextState({ ...EMPTY_STATE, enabled: true }, limited, now)
    expect(afterLimit.enabled).toBe(true)
    expect(afterLimit.pausedUntil).toBe('2026-10-11T08:15:00.000Z')

    const { d, calls } = deps({ tasks: [{ id: 'a', payload: { keyword: 'x y' } }], ebay: () => { throw new Error('Frame was removed') } })
    const broken = await runTerapeakBatch(d)
    expect(broken.stoppedBecause).toBe('tab_error')
    expect(calls.map((c) => c.path)).toContain('/api/agent/tasks/a/release')
    expect(nextState({ ...EMPTY_STATE, enabled: true }, broken, now).pausedUntil).toBe('2026-10-11T08:05:00.000Z')
    // Lượt thành công xóa lỗi và mốc nghỉ.
    expect(nextState({ ...afterLimit }, { done: 1, failed: 0, stoppedBecause: null }, now)).toMatchObject({ lastError: null, pausedUntil: null })
  })

  it('reports a bad API key without touching eBay', async () => {
    const runInEbayTab = vi.fn()
    const { d } = deps({ backend: async () => ({ ok: false, status: 403, data: { message: 'Khóa extension chỉ nhận việc terapeak.' } }), runInEbayTab })
    expect(await runTerapeakBatch(d)).toEqual({ done: 0, failed: 0, stoppedBecause: 'api_key' })
    expect(runInEbayTab).not.toHaveBeenCalled()
  })
})
