import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type { Order } from '../types'
import { OrdersPage } from './OrdersPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))

vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'TeamAdmin', teamId: 't1', displayName: 'Minsu' } }) }))

const HOUR = 3_600_000
const now = Date.now()

function order(partial: Partial<Order> & { id: string; ebayOrderId: string }): Order {
  return {
    teamId: 't1',
    ebayAccountId: 's1',
    storeName: 'Beach Auto Shop',
    buyerUsername: 'buyer_one',
    total: 40,
    currency: 'USD',
    paymentStatus: 'PAID',
    fulfillmentStatus: 'NOT_STARTED',
    orderDate: new Date(now - 30 * HOUR).toISOString(),
    pipelineStatus: 'Unprocessed',
    lines: [{ lineItemId: 'l1', title: 'Gương chiếu hậu', quantity: 1, price: 40, sku: 'MIR-1' }],
    ...partial,
  }
}

const orders: Order[] = [
  order({ id: 'o1', ebayOrderId: '12-001', shipByDate: new Date(now - 6 * HOUR).toISOString(), adState: 'Yes', money: { totalSellerReceives: 40, buyerPaid: 40, sellingFee: 5, adFee: 1.25, feeSource: 'Settled', net: 33.75, netSource: 'Settled', productionCostSource: 'None' } }),
  order({ id: 'o2', ebayOrderId: '12-002', shipByDate: new Date(now + 60 * HOUR).toISOString(), pipelineStatus: 'SentToSupplier', total: 55, adState: 'No', money: { totalSellerReceives: 55, buyerPaid: 55, sellingFee: 6.8, adFee: 0, feeSource: 'Estimated', net: 48.2, netSource: 'Estimated', productionCostSource: 'None' }, settlement: { refundAmount: 0, refundFeeCredit: 0, saleNet: 48.2, saleFee: 6.8, payoutStatus: 'SUCCEEDED', currency: 'USD' } }),
  order({ id: 'o3', ebayOrderId: '12-003', fulfillmentStatus: 'FULFILLED', pipelineStatus: 'Shipped', total: 25, adState: 'Unknown', money: { totalSellerReceives: 25, buyerPaid: 25, feeSource: 'None', netSource: 'None', productionCostSource: 'None' }, lines: [{ lineItemId: 'l3', title: 'Đèn pha', quantity: 2, price: 12.5, trackingNumber: '9400111', shippingCarrier: 'USPS' }] }),
]

function renderPage(initial = '/orders') {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <MemoryRouter initialEntries={[initial]}>
          <Routes><Route path="/orders" element={<OrdersPage />} /><Route path="/orders/:id" element={<div>Đã mở chi tiết đơn</div>} /></Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  )
}

describe('OrdersPage (P1, bộ nền Shopify)', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve(orders)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([{ id: 'u1', displayName: 'Minsu', isActive: true }])
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('hiện tab có số đếm, badge trạng thái và vạch quá hạn cho đúng dòng', async () => {
    renderPage()
    expect(await screen.findByRole('tab', { name: /Tất cả\s*3/ })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: /Quá hạn\s*1/ })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: /Đã gửi\s*1/ })).toBeInTheDocument()

    const overdueRow = screen.getByRole('link', { name: '12-001' }).closest('tr')
    expect(overdueRow).toHaveClass('orders-row--overdue')
    expect(screen.getByRole('link', { name: '12-002' }).closest('tr')).not.toHaveClass('orders-row--overdue')
    expect(screen.getByText('Đã về tài khoản')).toBeInTheDocument()
    expect(screen.getByText('Chưa kéo đơn', { selector: '.ui-badge' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '9400111' })).toHaveAttribute('href', expect.stringContaining('usps.com'))
  })

  it('tìm không ra thì hiện trạng thái rỗng và nút Xóa bộ lọc đưa bảng trở lại', async () => {
    renderPage('/orders?search=khong-co-don-nao')
    expect(await screen.findByText('Không có đơn nào khớp bộ lọc')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Xóa bộ lọc' }))
    await waitFor(() => expect(screen.getByRole('link', { name: '12-001' })).toBeInTheDocument())
  })

  it('API lỗi thì hiện banner lỗi có nút Thử lại', async () => {
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.reject(new Error('Máy chủ 500'))
      return Promise.resolve([])
    })
    renderPage()
    expect(await screen.findByRole('alert')).toHaveTextContent('Không tải được đơn hàng')
    expect(screen.getByRole('button', { name: 'Thử lại' })).toBeInTheDocument()
  })

  it('tick chọn đơn thì thanh hàng loạt hiện đúng số đơn', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Chọn 12-001' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn 12-002' }))
    expect(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).toHaveTextContent('Đã chọn 2 đơn')
    fireEvent.click(screen.getByRole('button', { name: 'Bỏ chọn' }))
    expect(screen.queryByRole('region', { name: 'Thao tác hàng loạt' })).not.toBeInTheDocument()
  })

  it('mã đơn điều hướng, còn nút icon sao chép gọi clipboard', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined)
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } })
    renderPage()
    const link = await screen.findByRole('link', { name: '12-001' })
    expect(link).toHaveAttribute('href', '/orders/o1')
    fireEvent.click(link.closest('tr')!.querySelector('button[aria-label="Sao chép mã đơn"]')!)
    expect(writeText).toHaveBeenCalledWith('12-001')
    fireEvent.click(link)
    expect(screen.getByText('Đã mở chi tiết đơn')).toBeInTheDocument()
  })

  it('Quảng cáo chỉ hiện cho Yes; Estimated có tạm tính; thiếu phí hiện lời chờ', async () => {
    renderPage()
    const yes = (await screen.findByRole('link', { name: '12-001' })).closest('tr')!
    const no = screen.getByRole('link', { name: '12-002' }).closest('tr')!
    const unknown = screen.getByRole('link', { name: '12-003' }).closest('tr')!
    expect(yes).toHaveTextContent('Quảng cáo')
    expect(no).not.toHaveTextContent('Quảng cáo')
    expect(unknown).not.toHaveTextContent('Quảng cáo')
    expect(no).toHaveTextContent('tạm tính')
    expect(unknown).toHaveTextContent('Chờ eBay tính phí')
  })
})
