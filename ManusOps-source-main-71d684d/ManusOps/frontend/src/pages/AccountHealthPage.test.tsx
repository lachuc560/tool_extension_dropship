import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { AccountHealthPage } from './AccountHealthPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({ apiFetch: apiFetchMock }))

const report = {
  total: 1, healthy: 0, warning: 1, critical: 0, tokenExpiring30Days: 1, staleSync: 0,
  holdsByCurrency: [{ currency: 'USD', amount: 18 }], generatedAt: '2026-09-25T08:00:00Z',
  accounts: [{
    id: 's1', teamId: 't1', storeName: 'Cửa hàng một', status: 'Active', riskLevel: 'Warning',
    reasons: ['Refresh token sắp hết hạn'], accessTokenExpiresAt: '2026-09-26T08:00:00Z',
    refreshTokenExpiresAt: '2026-10-01T08:00:00Z', lastSyncedAt: '2026-09-25T08:00:00Z',
    onHoldFunds: 18, fundsCurrency: 'USD', holdOrders: 1, orders30Days: 12,
  }],
}

describe('AccountHealthPage Aven', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockResolvedValue(report)
  })

  it('giữ badge rủi ro và nút kiểm tra lại trên thẻ cửa hàng', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(
      <QueryClientProvider client={client}>
        <MemoryRouter><AccountHealthPage /></MemoryRouter>
      </QueryClientProvider>,
    )
    expect(await screen.findByText('Cửa hàng một')).toBeVisible()
    expect(screen.getByText('Cần theo dõi', { selector: '.ui-badge' })).toBeVisible()
    expect(screen.getByRole('group', { name: 'Tổng cửa hàng' })).toHaveTextContent('1')
    expect(screen.getByRole('button', { name: 'Kiểm tra lại' })).toHaveClass('ui-btn--primary')
    fireEvent.click(screen.getByRole('button', { name: 'Kiểm tra lại' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledTimes(2))
  })
})
