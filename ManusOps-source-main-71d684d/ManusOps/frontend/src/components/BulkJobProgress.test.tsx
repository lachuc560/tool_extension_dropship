import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, expect, it, vi } from 'vitest'
import { BulkJobProgress } from './BulkJobProgress'
const { fetchMock } = vi.hoisted(() => ({ fetchMock: vi.fn() }))
vi.mock('../api/client', () => ({ apiFetch: fetchMock }))
afterEach(() => { vi.useRealTimers(); fetchMock.mockReset() })
it('polls running jobs every two seconds and stops after Done', async () => {
  vi.useFakeTimers()
  const data = { jobId: 'j1', kind: 'MapAspects', total: 2, processed: 2, changed: 1, skipped: 0, failed: 0, needsManual: 1, requestedByName: 'Mai', createdAt: '2026-09-14', items: [{ productId: 'p1', sku: 'SKU1', outcome: 'NeedsManual', message: 'Chọn danh mục' }] }
  fetchMock.mockResolvedValueOnce({ ...data, status: 'Running', processed: 0, items: [] }).mockResolvedValue({ ...data, status: 'Done' })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={client}><MemoryRouter><BulkJobProgress jobId="j1" base="/dropship" /></MemoryRouter></QueryClientProvider>)
  await act(async () => { await vi.advanceTimersByTimeAsync(100) })
  expect(fetchMock).toHaveBeenCalledTimes(1)
  await act(async () => { await vi.advanceTimersByTimeAsync(2100) })
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(screen.getByRole('link', { name: 'Mở sản phẩm' })).toHaveAttribute('href', '/dropship/products/p1')
  expect(screen.getByRole('progressbar')).toHaveAttribute('value', '2')
  await act(async () => { await vi.advanceTimersByTimeAsync(6000) })
  expect(fetchMock).toHaveBeenCalledTimes(2)
})
