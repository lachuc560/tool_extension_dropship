import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { AnalyticsPage } from './AnalyticsPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))

vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))

const overview = {
  days: 7,
  currencies: ['USD'],
  mixedCurrencies: false,
  cards: { revenue: 140, netProfit: 85, orders: 2, netReceived: 120 },
  coverage: { orders: 2, withCogs: 1, withSettledFee: 2, cogsPct: 50, feePct: 100 },
  daily: [
    { date: '2026-09-04', orders: 1, revenue: 90, profit: 50 },
    { date: '2026-09-05', orders: 1, revenue: 50, profit: 35 },
  ],
}

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/analytics?days=7&shopId=shop-1']}>
        <AnalyticsPage />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('AnalyticsPage', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path === '/api/ebay-accounts') {
        return Promise.resolve([{ id: 'shop-1', storeName: 'Beach Auto Shop' }])
      }
      if (path.startsWith('/api/analytics/overview')) return Promise.resolve(overview)
      if (path.startsWith('/api/analytics/top-products')) {
        return Promise.resolve({
          days: 7,
          currencies: ['USD'],
          mixedCurrencies: false,
          items: [{ itemId: '123', imageUrl: null, title: 'Ốp gương', sku: 'MIRROR-1', orders: 2, revenue: 140, netReceived: 120 }],
        })
      }
      if (path.startsWith('/api/analytics/regions')) {
        return Promise.resolve({
          days: 7,
          currencies: ['USD'],
          mixedCurrencies: false,
          items: [{ stateCode: 'MN', stateName: 'Minnesota', orders: 2, revenue: 140 }],
        })
      }
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('shows only the approved tabs, four metrics and both existing chart components', async () => {
    renderPage()

    expect(await screen.findByRole('heading', { name: 'Phân tích' })).toBeVisible()
    expect(screen.getAllByRole('tab').map((tab) => tab.textContent)).toEqual([
      'Tổng quan',
      'Sản phẩm nổi bật',
      'Khu vực',
    ])
    await waitFor(() => expect(screen.getByRole('group', { name: 'Doanh thu' })).toHaveTextContent('$140.00'))
    expect(screen.getByRole('group', { name: 'Lợi nhuận ròng' })).toHaveTextContent('$85.00')
    expect(screen.getByRole('group', { name: 'Lợi nhuận ròng' })).toHaveTextContent('Phủ 50%')
    expect(screen.getByRole('group', { name: 'Đơn hàng' })).toHaveTextContent('2')
    expect(screen.getByRole('group', { name: 'Thực nhận' })).toHaveTextContent('$120.00')
    expect(screen.getByRole('img', { name: 'Doanh thu và lợi nhuận theo ngày' })).toBeVisible()
    expect(screen.getByRole('img', { name: /Đơn hàng theo ngày/ })).toBeVisible()
    expect(apiFetchMock).toHaveBeenCalledWith('/api/analytics/overview?days=7&shopId=shop-1')
  })

  it('loads each table only after its tab is selected', async () => {
    renderPage()
    await screen.findByRole('heading', { name: 'Phân tích' })

    fireEvent.click(screen.getByRole('tab', { name: 'Sản phẩm nổi bật' }))
    expect(await screen.findByText('Ốp gương')).toBeVisible()
    expect(apiFetchMock).toHaveBeenCalledWith('/api/analytics/top-products?days=7&shopId=shop-1')

    fireEvent.click(screen.getByRole('tab', { name: 'Khu vực' }))
    expect(await screen.findByText('Minnesota')).toBeVisible()
    expect(apiFetchMock).toHaveBeenCalledWith('/api/analytics/regions?days=7&shopId=shop-1')
  })
})
