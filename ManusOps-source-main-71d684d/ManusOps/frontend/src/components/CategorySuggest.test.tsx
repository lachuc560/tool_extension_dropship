import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { CategorySuggest } from './CategorySuggest'
import { ToastProvider } from './Toast'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({ HttpError: class HttpError extends Error {}, apiFetch: apiFetchMock }))

function renderSuggest(props: { accountId?: string; defaultQuery?: string; onPick: (id: string) => void }) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={queryClient}><ToastProvider><CategorySuggest {...props} /></ToastProvider></QueryClientProvider>)
}

describe('CategorySuggest', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockResolvedValue([
      { categoryId: '33559', name: 'Mirror Assemblies', path: 'eBay Motors > Parts & Accessories > Mirrors > Mirror Assemblies', leaf: true },
      { categoryId: '33637', name: 'Bumpers', path: 'eBay Motors > Parts & Accessories > Bumpers', leaf: true },
    ])
  })

  it('stays disabled until a store is chosen and the keyword has three characters', () => {
    renderSuggest({ accountId: undefined, defaultQuery: 'side mirror', onPick: vi.fn() })
    expect(screen.getByRole('button', { name: 'Gợi ý danh mục' })).toBeDisabled()
  })

  it('asks eBay through the store and hands back the picked leaf category id', async () => {
    const onPick = vi.fn()
    renderSuggest({ accountId: 'shop-1', defaultQuery: 'side mirror camry', onPick })
    fireEvent.click(screen.getByRole('button', { name: 'Gợi ý danh mục' }))
    await waitFor(() => expect(screen.getByText(/Mirror Assemblies/)).toBeVisible())
    expect(apiFetchMock).toHaveBeenCalledWith('/api/ebay-accounts/shop-1/category-suggestions?q=side%20mirror%20camry&marketplaceId=EBAY_US')
    fireEvent.click(screen.getByText(/Mirror Assemblies/))
    expect(onPick).toHaveBeenCalledWith('33559')
  })
})
