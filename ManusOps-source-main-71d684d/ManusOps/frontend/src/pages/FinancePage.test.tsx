import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { PnlReport } from '../types'
import { PnlPage } from './FinancePage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))

vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))

vi.mock('../auth/AuthContext', () => ({
  useAuth: () => ({ user: { role: 'SystemAdmin' } }),
}))

const totals = {
  orders: 1,
  revenue: 100,
  cogs: 0,
  settledFees: 15,
  shippingCost: 0,
  storeCharges: -2,
  netProfit: 83,
  marginPct: 83,
}

const baseReport: Omit<PnlReport, 'rows'> = {
  coverage: { orders: 1, withCogs: 1, withSettledFee: 1, cogsPct: 100, feePct: 100 },
  totals,
  currencies: ['USD'],
  mixedCurrencies: false,
}

const shopReport: PnlReport = {
  ...baseReport,
  rows: [{
    key: 'shop-1',
    label: 'Sandbox Store',
    unassigned: false,
    orders: 1,
    revenue: 100,
    settledFees: 15,
    cogs: 0,
    shippingCost: 0,
    storeCharges: -2,
    netProfit: 83,
    marginPct: 83,
  }],
}

const channelReport: PnlReport = {
  ...baseReport,
  rows: [
    {
      key: 'Dropship',
      label: 'Dropship',
      unassigned: false,
      orders: 1,
      revenue: 100,
      settledFees: 15,
      cogs: 0,
      shippingCost: 0,
      storeCharges: 0,
      netProfit: 85,
      marginPct: 85,
    },
    {
      key: 'store-charges',
      label: 'Chi phí cửa hàng',
      unassigned: false,
      orders: 0,
      revenue: 0,
      settledFees: 0,
      cogs: 0,
      shippingCost: 0,
      storeCharges: -2,
      netProfit: -2,
      marginPct: null,
    },
  ],
}

const assigneeReport: PnlReport = {
  ...baseReport,
  totals: { ...totals, storeCharges: 0, netProfit: 85, marginPct: 85 },
  rows: [{
    key: 'none',
    label: 'Chưa gán',
    unassigned: true,
    orders: 1,
    revenue: 100,
    settledFees: 15,
    cogs: 0,
    shippingCost: 0,
    storeCharges: 0,
    netProfit: 85,
    marginPct: 85,
  }],
}

function renderPnlPage(route = '/finance/pnl') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <PnlPage />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('PnlPage store charges', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path === '/api/ebay-accounts') return Promise.resolve([])
      if (path.includes('groupBy=channel')) return Promise.resolve(channelReport)
      if (path.includes('groupBy=assignee') || path.includes('groupBy=creator')) return Promise.resolve(assigneeReport)
      return Promise.resolve(shopReport)
    })
  })

  it('shows matching card and total-row profit, and renders channel charges as an unassigned cost row', async () => {
    renderPnlPage()

    const card = (await screen.findByText('Lợi nhuận ròng')).closest<HTMLElement>('[role="group"]')!
    expect(await within(card).findByText('$83.00')).toBeVisible()
    const shopAll = screen.getByRole('row', { name: /Tất cả/ })
    expect(within(shopAll).getByText('$83.00')).toBeVisible()

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Nhóm theo' }))
    fireEvent.click(await screen.findByText('Kênh'))

    const tooltip = 'Phí eBay thu ở cấp cửa hàng, không thuộc kênh nào'
    const channelChargeRow = (await screen.findByTitle(tooltip)).closest<HTMLTableRowElement>('tr')!
    expect(channelChargeRow).toHaveClass('pnl-store-charge-row')
    const cells = within(channelChargeRow).getAllByRole('cell')
    expect(cells).toHaveLength(9)
    for (const index of [1, 2, 3, 4, 5, 8]) expect(cells[index]).toBeEmptyDOMElement()
    expect(cells[6]).toHaveTextContent('-$2.00')
    expect(cells[7]).toHaveTextContent('-$2.00')

    const channelAll = screen.getByRole('row', { name: /Tất cả/ })
    expect(within(channelAll).getByText('-$2.00')).toBeVisible()
    expect(within(channelAll).getByText('$83.00')).toBeVisible()
    expect(within(card).getByText('$83.00')).toBeVisible()

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Nhóm theo' }))
    fireEvent.click(await screen.findByText('Người phụ trách đơn'))
    expect(await screen.findByTitle('Phí cửa hàng không phân bổ cho từng người nên không được trừ ở chế độ này')).toBeVisible()

    // Nhóm theo người làm listing: cũng không trừ phí cửa hàng, và gọi đúng tham số creator
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Nhóm theo' }))
    fireEvent.click(await screen.findByText('Người làm listing'))
    expect(await screen.findByRole('heading', { name: 'Lãi/lỗ theo người làm listing' })).toBeVisible()
    expect(apiFetchMock.mock.calls.some(([path]) => String(path).includes('groupBy=creator'))).toBe(true)
  })

  it('giữ bộ lọc trong liên kết bốn tab dạng gạt', async () => {
    renderPnlPage('/finance/pnl?days=7&shopId=shop-1')
    expect(await screen.findByRole('heading', { name: 'Tài chính' })).toBeVisible()
    expect(screen.getAllByRole('tab')).toHaveLength(4)
    expect(screen.getByRole('tablist', { name: 'Mục tài chính' })).toHaveClass('ui-tabs--segmented')
    expect(screen.getByRole('tab', { name: 'Giá vốn' })).toHaveAttribute('href', '/finance/cogs?days=7&shopId=shop-1')
  })
})
