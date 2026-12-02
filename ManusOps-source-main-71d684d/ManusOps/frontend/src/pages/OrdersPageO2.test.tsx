import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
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
const deliverBy = new Date(now + 96 * HOUR).toISOString()

function order(partial: Partial<Order> & { id: string; ebayOrderId: string }): Order {
  return {
    teamId: 't1', ebayAccountId: 's1', storeName: 'Beach Auto Shop', buyerUsername: 'buyer_one', total: 40, currency: 'USD',
    paymentStatus: 'PAID', fulfillmentStatus: 'NOT_STARTED', orderDate: new Date(now - 30 * HOUR).toISOString(), pipelineStatus: 'Unprocessed',
    lines: [{ lineItemId: 'l1', title: 'Kệ sách 5 tầng', quantity: 1, price: 40, sku: 'SHELF-5' }],
    ...partial,
  }
}

const orders: Order[] = [
  order({ id: 'late', ebayOrderId: '21-001', shipByDate: new Date(now - 3 * HOUR).toISOString() }),
  order({
    id: 'sent', ebayOrderId: '21-15182-46780', fulfillmentStatus: 'FULFILLED', pipelineStatus: 'Shipped', deliverByDate: deliverBy,
    shipByDate: new Date(now - 20 * HOUR).toISOString(),
    lines: [{ lineItemId: 'l2', title: 'Mainstays 5-Shelf Bookcase', quantity: 1, price: 35.98, itemId: '800674885673', trackingNumber: '1ZA5909X0336300000', shippingCarrier: 'UPS' }],
  }),
  order({ id: 'gone', ebayOrderId: '21-003', cancelState: 'CANCELED' }),
]

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <MemoryRouter initialEntries={['/orders']}>
          <Routes><Route path="/orders" element={<OrdersPage />} /></Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  )
}

function rowOf(orderId: string): HTMLElement {
  return screen.getByText(orderId).closest('tr') as HTMLElement
}

describe('OrdersPage O2 — gọn, không lặp', () => {
  beforeEach(() => {
    // Node có thể cung cấp localStorage không đầy đủ — dựng kho trong bộ nhớ như AppLayout.test.
    const storage = new Map<string, string>()
    Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: {
      getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => { storage.set(key, String(value)) },
      removeItem: (key: string) => { storage.delete(key) },
      clear: () => storage.clear(),
    } })
    // Bộ cột cũ (khóa v8) còn bật Mã đơn + Tổng cộng: phải bị bỏ qua sau O2.
    localStorage.setItem('em.orders.columns.v8', JSON.stringify(['soldAt', 'funds', 'internal', 'shipBy', 'orderId', 'total']))
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve(orders)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('bộ cột mặc định mới: có Tình trạng, không còn Mã đơn / Tổng / Vận đơn / Hạn gửi', async () => {
    renderPage()
    await screen.findByText('21-15182-46780')
    const headers = screen.getAllByRole('columnheader').map((th) => th.textContent?.trim())
    expect(headers).toContain('Tình trạng')
    for (const gone of ['Mã đơn', 'Tổng bạn nhận', 'Vận đơn', 'Hạn gửi', 'Trạng thái']) expect(headers).not.toContain(gone)
  })

  it('đơn đã gửi: "Đã gửi" + ngày giao dự kiến + vận đơn cùng ở ô Tình trạng, ô Xử lý trống, mã đơn đúng 1 lần', async () => {
    renderPage()
    await screen.findByText('21-15182-46780')
    const row = rowOf('21-15182-46780')
    expect(within(row).getAllByText('Đã gửi')).toHaveLength(1)
    expect(within(row).getByText(`Giao dự kiến ${new Date(deliverBy).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })}`)).toBeInTheDocument()
    expect(within(row).queryByText('Đã gửi hàng')).not.toBeInTheDocument()
    const track = within(row).getByRole('link', { name: /1ZA5909X0336300000/ })
    // Vận đơn nằm cùng ô với "Đã gửi" (Tình trạng), không ở ô Xử lý (O2.11).
    const statusCell = within(row).getByText('Đã gửi').closest('td')!
    expect(statusCell).toContainElement(track)
    const headers = screen.getAllByRole('columnheader').map((th) => th.textContent?.trim() ?? '')
    const internalCell = row.querySelectorAll('td')[headers.findIndex((h) => h.startsWith('Xử lý'))]
    expect(internalCell?.textContent?.trim()).toBe('')
    expect(within(row).getAllByText('21-15182-46780')).toHaveLength(1)
  })

  it('đơn quá hạn: viên Quá hạn ở cột Tình trạng; đơn hủy không có nút xử lý', async () => {
    renderPage()
    await screen.findByText('21-001')
    expect(within(rowOf('21-001')).getByText('Quá hạn 3 giờ')).toBeInTheDocument()
    const cancelled = rowOf('21-003')
    expect(within(cancelled).getByText('Đã hủy')).toBeInTheDocument()
    expect(within(cancelled).queryByRole('button', { name: 'Đã kéo đơn' })).not.toBeInTheDocument()
  })
  it('Xem nhanh: chưa có phí thì chỉ báo "Chờ eBay tính phí" một lần, không có dòng phí trống', async () => {
    renderPage()
    await screen.findByText('21-001')
    fireEvent.click(within(rowOf('21-001')).getByRole('button', { name: /Thao tác cho đơn/ }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Xem nhanh' }))
    const drawer = await screen.findByRole('dialog')
    expect(within(drawer).getAllByText(/Chờ eBay tính phí/)).toHaveLength(1)
    expect(within(drawer).queryByText('Phí bán eBay')).not.toBeInTheDocument()
  })
  it('người mua: chỉ tên + "ZIP Thành phố, Bang", không hiện username (cả dòng phụ lẫn cột Người mua)', async () => {
    const buyer = order({ id: 'b1', ebayOrderId: '21-777', buyerName: 'Ed Austin', buyerUsername: 'epop1000', shipToPostalCode: '92656-1219', shipToCity: 'Aliso Viejo', shipToState: 'CA' })
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve([buyer])
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
    localStorage.setItem('em.orders.columns.v9', JSON.stringify(['soldAt', 'funds', 'internal', 'buyer']))
    renderPage()
    await screen.findByText('21-777')
    const row = rowOf('21-777')
    expect(within(row).getAllByText(/Ed Austin/).length).toBeGreaterThan(0)
    expect(within(row).getAllByText(/92656-1219 Aliso Viejo, CA/).length).toBeGreaterThan(0)
    expect(row.textContent).not.toContain('epop1000')
  })

  it('người mua thiếu tên: dùng username làm tên, thiếu thành phố thì chỉ ZIP', async () => {
    const buyer = order({ id: 'b2', ebayOrderId: '21-778', buyerName: null, buyerUsername: 'epop1000', shipToPostalCode: '92656' })
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve([buyer])
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
    renderPage()
    await screen.findByText('21-778')
    const row = rowOf('21-778')
    expect(within(row).getAllByText(/epop1000 · 92656/).length).toBeGreaterThan(0)
  })

  it('phí quảng cáo: có số thì in, đơn QC chưa đối chiếu ghi "Chờ eBay", đơn thường trống — không còn "Không có" / "Chưa rõ"', async () => {
    const money = { totalSellerReceives: 32.98, buyerPaid: 32.98, feeSource: 'Settled', netSource: 'Settled', productionCostSource: 'None' } as const
    const rows = [
      order({ id: 'ad1', ebayOrderId: '21-901', adState: 'Yes', money: { ...money, sellingFee: 5.88, adFee: 1.25, net: 25.85 } }),
      order({ id: 'ad2', ebayOrderId: '21-902', adState: 'Yes', money: { ...money, sellingFee: 5.88, adFee: null, net: 27.1 } }),
      order({ id: 'org', ebayOrderId: '21-903', adState: 'No', money: { ...money, sellingFee: 5.88, adFee: null, net: 27.1 } }),
    ]
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve(rows)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
    localStorage.setItem('em.orders.columns.v9', JSON.stringify(['soldAt', 'ads']))
    renderPage()
    await screen.findByText('21-901')
    expect(rowOf('21-901')).toHaveTextContent('−$1.25')
    expect(rowOf('21-902')).toHaveTextContent('Chờ eBay')
    for (const id of ['21-901', '21-902', '21-903']) {
      expect(rowOf(id).textContent).not.toMatch(/Không có|Chưa rõ/)
    }
    expect(rowOf('21-903').textContent).not.toContain('Chờ eBay')
  })

  it('Thực nhận: số đen (không xanh theo Tiền về), dòng phụ là phép trừ; đơn hoàn tiền ghi số đã hoàn', async () => {
    const money = { totalSellerReceives: 32.98, buyerPaid: 32.98, feeSource: 'Settled', netSource: 'Settled', productionCostSource: 'None' } as const
    const rows = [
      order({ id: 'paid', ebayOrderId: '21-911', adState: 'Yes', money: { ...money, sellingFee: 5.88, adFee: 1.81, net: 25.29 }, settlement: { refundAmount: 0, refundFeeCredit: 0, payoutStatus: 'SUCCEEDED', currency: 'USD' } }),
      order({ id: 'ref', ebayOrderId: '21-912', money: { ...money, totalSellerReceives: 35.98, sellingFee: 6.19, adFee: 0.03, refundBySeller: 29.77, net: -0.01 }, settlement: { refundAmount: -29.77, refundFeeCredit: 6.21, currency: 'USD' } }),
    ]
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve(rows)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
    renderPage()
    await screen.findByText('21-911')
    const paidNet = within(rowOf('21-911')).getByText('$25.29')
    expect(paidNet).not.toHaveClass('pos')
    expect(rowOf('21-911')).toHaveTextContent('$32.98 − $5.88 phí − $1.81 QC')
    expect(rowOf('21-911').textContent).not.toMatch(/tổng/)
    expect(rowOf('21-912')).toHaveTextContent('đã hoàn $35.98')
    expect(within(rowOf('21-912')).getByText('−$0.01')).toHaveClass('neg')
  })
})
