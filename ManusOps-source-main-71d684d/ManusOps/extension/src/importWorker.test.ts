import { describe, expect, it, vi } from 'vitest'
import type { ExtractedProduct } from './extract'
import { EMPTY_IMPORT, isHumanCheckUrl, isUsDelivery, nextImportState, runImportBatch, type ImportDeps } from './importWorker'

const product = (source: ExtractedProduct['source']) => ({ source, sourceProductId: 'B0IMPORT01', title: 'Poly mailers' } as unknown as ExtractedProduct)

function deps(tasks: unknown[], page: Awaited<ReturnType<ImportDeps['extractInTab']>>, importOk = true, completeStatus = 200) {
  const calls: { path: string; body: unknown }[] = []
  const d: ImportDeps = {
    sleep: vi.fn(async () => undefined),
    backend: vi.fn(async (path: string, body: unknown) => {
      calls.push({ path, body })
      if (path === '/api/agent/tasks/claim') return { ok: true, status: 200, data: tasks }
      // Đúng dạng ImportSourceProductResponse của máy chủ: sourceProductId = sản phẩm nguồn, productId = sản phẩm kho.
      if (path === '/api/source-products/import') return importOk ? { ok: true, status: 200, data: { result: 'created', sourceProductId: 's1', productId: 'p1' } } : { ok: false, status: 400, data: { message: 'Thiếu ảnh' } }
      if (path.endsWith('/complete') && completeStatus !== 200) return { ok: false, status: completeStatus, data: { message: 'Không thấy' } }
      return { ok: true, status: 200, data: null }
    }),
    extractInTab: vi.fn(async () => page),
  }
  return { d, calls }
}

const task = (id: string, url: string, supplier = 'Amazon') => ({ id, type: 'import', payload: { url, supplier } })

describe('Tự nhập kho', () => {
  it('opens the supplier page, imports into the Dropship store and completes the task with the new product id', async () => {
    const { d, calls } = deps([task('t1', 'https://www.amazon.com/dp/B0IMPORT01')], { humanCheck: false, product: product('Amazon') })
    const result = await runImportBatch(d)
    expect(result).toEqual({ done: 1, failed: 0, stoppedBecause: null })
    expect(calls[0]).toEqual({ path: '/api/agent/tasks/claim', body: { types: ['import'], limit: 2 } })
    expect(calls[1].path).toBe('/api/source-products/import')
    expect(calls[1].body).toMatchObject({ source: 'Amazon', sourceProductId: 'B0IMPORT01', channel: 'Dropship' })
    expect(calls[2]).toEqual({ path: '/api/agent/tasks/t1/complete', body: { import: { sourceProductId: 's1', productId: 'p1' } } })
  })

  it('stops on a human check and gives every task back without spending an attempt', async () => {
    const { d, calls } = deps([task('t1', 'https://www.amazon.com/dp/A'), task('t2', 'https://www.walmart.com/ip/1', 'Walmart')], { humanCheck: true })
    const result = await runImportBatch(d)
    expect(result.stoppedBecause).toBe('human_check')
    expect(calls.map((c) => c.path)).toEqual(['/api/agent/tasks/claim', '/api/agent/tasks/t1/release', '/api/agent/tasks/t2/release'])
    const state = nextImportState(EMPTY_IMPORT, result, new Date('2026-10-11T12:00:00Z'))
    expect(state.pausedUntil).toBe('2026-10-11T12:30:00.000Z')
    expect(state.lastError).toContain('kiểm tra người thật')
    expect(state.enabled).toBe(true)
  })

  it('stops when Amazon delivers outside the US and asks for a US zip code', async () => {
    const { d, calls } = deps([task('t1', 'https://www.amazon.com/dp/A'), task('t2', 'https://www.amazon.com/dp/B')], { humanCheck: false, product: product('Amazon'), deliverTo: 'Vietnam' })
    const result = await runImportBatch(d)
    expect(result).toMatchObject({ done: 0, failed: 0, stoppedBecause: 'amazon_location', detail: 'Vietnam' })
    expect(calls.map((c) => c.path)).toEqual(['/api/agent/tasks/claim', '/api/agent/tasks/t1/release', '/api/agent/tasks/t2/release'])
    const state = nextImportState(EMPTY_IMPORT, result, new Date('2026-10-11T12:00:00Z'))
    expect(state.lastError).toContain('zipcode US (vd 10001)')
    expect(state.pausedUntil).toBe('2026-10-11T12:30:00.000Z')
  })

  it('imports normally when Amazon delivers to a US zip code', async () => {
    const { d } = deps([task('t1', 'https://www.amazon.com/dp/B0IMPORT01')], { humanCheck: false, product: product('Amazon'), deliverTo: 'New York 10001' })
    expect(await runImportBatch(d)).toEqual({ done: 1, failed: 0, stoppedBecause: null })
    expect(isUsDelivery('Deliver to Minsu - Austin 78701')).toBe(true)
    expect(isUsDelivery(undefined)).toBe(true)
    expect(isUsDelivery('Vietnam')).toBe(false)
  })

  it('refuses links outside Amazon / Walmart and pages of the wrong store', async () => {
    const { d, calls } = deps([task('t1', 'https://evil.example/dp/A'), task('t2', 'https://www.walmart.com/ip/9', 'Walmart')], { humanCheck: false, product: product('Amazon') })
    const result = await runImportBatch(d)
    expect(result).toMatchObject({ done: 0, failed: 2 })
    expect(d.extractInTab).toHaveBeenCalledTimes(1)
    expect(calls.filter((c) => c.path.endsWith('/fail')).map((c) => (c.body as { retryable: boolean }).retryable)).toEqual([false, false])
  })

  it('fails the task (retryable) when the server rejects the product', async () => {
    const { d, calls } = deps([task('t1', 'https://www.amazon.com/dp/A')], { humanCheck: false, product: product('Amazon') }, false)
    const result = await runImportBatch(d)
    expect(result).toMatchObject({ done: 0, failed: 1, stoppedBecause: null })
    expect(calls.at(-1)).toEqual({ path: '/api/agent/tasks/t1/fail', body: { error: 'Thiếu ảnh', retryable: true } })
  })

  it('never retries an import whose completion the server rejects (the product is already in the store)', async () => {
    const { d, calls } = deps([task('t1', 'https://www.amazon.com/dp/A')], { humanCheck: false, product: product('Amazon') }, true, 404)
    const result = await runImportBatch(d)
    expect(result).toMatchObject({ done: 0, failed: 1 })
    expect(calls.at(-1)).toEqual({ path: '/api/agent/tasks/t1/fail', body: { error: 'Không thấy', retryable: false } })
    const linked = deps([task('t2', 'https://www.amazon.com/dp/B')], { humanCheck: false, product: product('Amazon') }, true, 409)
    expect(await runImportBatch(linked.d)).toMatchObject({ done: 1, failed: 0 }) // máy chủ đã tự gắn và đóng việc
  })

  it('counts a page-level error as one attempt instead of releasing the queue', async () => {
    const { d, calls } = deps([task('t1', 'https://www.walmart.com/ip/1', 'Walmart')], { humanCheck: false, error: 'Cannot access contents of url' })
    expect(await runImportBatch(d)).toMatchObject({ failed: 1, stoppedBecause: null })
    expect(calls.at(-1)).toEqual({ path: '/api/agent/tasks/t1/fail', body: { error: 'Cannot access contents of url', retryable: true } })
  })

  it('recognises captcha / block URLs', () => {
    expect(isHumanCheckUrl('https://www.amazon.com/errors/validateCaptcha?amzn=1')).toBe(true)
    expect(isHumanCheckUrl('https://www.walmart.com/blocked?url=L2lw')).toBe(true)
    expect(isHumanCheckUrl('https://www.walmart.com/ip/Patio-Base/123456789')).toBe(false)
  })
})
