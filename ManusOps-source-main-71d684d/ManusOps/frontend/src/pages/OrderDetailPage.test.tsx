import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type { Order } from '../types'
import { OrderDetailPage } from './OrderDetailPage'

const { apiFetchMock, auth } = vi.hoisted(() => ({ apiFetchMock: vi.fn(), auth: { role: 'TeamAdmin' } }))

vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: auth.role, teamId: 't1', displayName: 'Minsu' } }) }))

const HOUR = 3_600_000
const now = Date.now()

const order: Order = {
  id: 'o1',
  teamId: 't1',
  ebayAccountId: 's1',
  storeName: 'Beach Auto Shop',
  ebayOrderId: '12-001',
  buyerUsername: 'buyer_one',
  buyerName: 'John Doe',
  buyerCheckoutNote: 'Giao trước cửa, đừng bấm chuông.',
  shipToPostalCode: '90210',
  total: 25.88,
  currency: 'USD',
  paymentStatus: 'PAID',
  fulfillmentStatus: 'NOT_STARTED',
  orderDate: new Date(now - 30 * HOUR).toISOString(),
  shipByDate: new Date(now + 10 * HOUR).toISOString(),
  pipelineStatus: 'SentToSupplier',
  salesRecordReference: '1243',
  adState: 'No',
  finance: { itemSubtotal: 21.99, shippingPaidByBuyer: 4.99, discount: 1.1, taxCollected: 1.57, totalReceived: 25.88, marketplaceFee: 4.64, marketplaceFeeSource: 'Settled', productionCost: 0, productionCostSource: 'Actual', currency: 'USD' },
  money: { totalSellerReceives: 25.88, buyerPaid: 27.45, tax: 1.57, sellingFee: 4.64, adFee: 0, feeSource: 'Settled', net: 21.24, netSource: 'Settled', productionCost: 0, productionCostSource: 'Actual', profit: 21.24, margin: 82.1 },
  settlement: { refundAmount: 0, refundFeeCredit: 0, saleNet: 21.24, saleFee: 4.64, adFee: 0, payoutStatus: 'SUCCEEDED', payoutExternalId: 'PO-1', currency: 'USD' },
  lines: [{ lineItemId: 'l1', title: 'Gương chiếu hậu', quantity: 1, price: 21.99, sku: 'MIR-1', itemId: '1234', variationSummary: 'Size: 2XL · Color: Black' }],
}
let currentOrder = order

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <MemoryRouter initialEntries={['/orders/o1']}>
          <Routes><Route path="/orders/:id" element={<OrderDetailPage />} /></Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  )
}

describe('OrderDetailPage (P1, bộ nền Shopify)', () => {
  beforeEach(() => {
    currentOrder = order
    auth.role = 'TeamAdmin'
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path === '/api/orders/o1') return Promise.resolve(currentOrder)
      if (path === '/api/orders/o1/timeline') return Promise.resolve([
        { action: 'order.pipeline', actorName: 'Minsu', metadataJson: JSON.stringify({ from: 'Unprocessed', to: 'SentToSupplier', note: 'NCC #A1' }), createdAt: new Date(now - HOUR).toISOString() },
        { action: 'order.pipeline', actorName: null, metadataJson: JSON.stringify({ from: 'SentToSupplier', to: 'Shipped', by: 'sync', reason: 'eBay orderFulfillmentStatus=FULFILLED' }), createdAt: new Date(now - HOUR / 2).toISOString() },
      ])
      if (path === '/api/users') return Promise.resolve([{ id: 'u1', displayName: 'Minsu', isActive: true }])
      if (path === '/api/tasks') return Promise.resolve([])
      if (path === '/api/orders/o1/ship-to') return Promise.resolve({ fullName: 'John Doe', addressLine1: '1 Main St', addressLine2: 'Apt 4', city: 'Beverly Hills', stateOrProvince: 'CA', postalCode: '90210', countryCode: 'US', shippingServiceCode: 'USPSGroundAdvantage' })
      if (path === '/api/orders/o1/pipeline') return Promise.resolve({ ...order, pipelineStatus: 'InProduction' })
      if (path === '/api/orders/o1/conversation') return Promise.resolve({ conversationId: 'c1', buyerUsername: 'buyer_one', listingId: '1234' })
      if (path === '/api/inbox/c1') return Promise.resolve({ id: 'c1', buyerUsername: 'buyer_one', messages: [{ id: 'm1', direction: 'Inbound', body: 'Where is my mirror?', sentAt: new Date(now - 2 * HOUR).toISOString(), media: [] }] })
      if (path === '/api/macros') return Promise.resolve([{ id: 'k1', teamId: 't1', name: 'Đã gửi hàng', body: 'Hi {buyer_name}, order {order_id} shipped.', updatedAt: '' }])
      if (path === '/api/inbox/c1/reply') return Promise.resolve({ id: 'c1', messages: [] })
      if (path === '/api/orders/o1/message') return Promise.resolve({ conversationId: null, buyerUsername: 'buyer_one' })
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('hiện công thức tiền ví dụ 1, nguồn tự nhiên, biến thể và thông tin eBay', async () => {
    renderPage()
    expect(await screen.findByRole('heading', { level: 1, name: /#12-001/ })).toBeInTheDocument()
    expect(screen.getAllByText('Đã về tài khoản').length).toBeGreaterThan(0)
    expect(screen.getByText('Giao trước cửa, đừng bấm chuông.')).toBeInTheDocument()
    expect(screen.getByText('Tổng bạn nhận').parentElement).toHaveTextContent('$25.88')
    expect(screen.getByText('Người mua đã trả').parentElement).toHaveTextContent('$27.45')
    expect(screen.getByText('Phí bán hàng eBay', { exact: false }).parentElement).toHaveTextContent('−$4.64')
    expect(screen.getByText('Thực nhận').parentElement).toHaveTextContent('$21.24')
    expect(screen.getByText('Lợi nhuận ước tính').parentElement).toHaveTextContent('$21.24')
    expect(screen.getByText('Biên lợi nhuận').parentElement).toHaveTextContent('82.1%')
    expect(screen.getByText('Size: 2XL · Color: Black')).toBeInTheDocument()
    expect(screen.getByText(/Sales record #1243/)).toBeInTheDocument()
    expect(screen.getByText('Tổng tiền hàng').parentElement).toHaveTextContent('$21.99')
    expect(screen.getByRole('button', { name: 'Báo vấn đề' })).toBeInTheDocument()
    // OD.6: lịch sử đọc được, bỏ dòng đồng bộ tự sinh, không JSON thô; không còn thẻ Task trống.
    expect(await screen.findByText('Chưa kéo đơn → Đã kéo đơn · NCC #A1')).toBeInTheDocument()
    expect(screen.queryByText(/orderFulfillmentStatus|"from"/)).not.toBeInTheDocument()
    expect(screen.queryByText(/Đã kéo đơn → Đã gửi hàng/)).not.toBeInTheDocument()
    expect(screen.queryByText('Task liên quan')).not.toBeInTheDocument()
  })

  it('ví dụ 2 hiển thị quảng cáo, phí riêng, giữ tiền và lợi nhuận', async () => {
    currentOrder = { ...order, adState: 'Yes', paymentHoldReason: 'NEW_SELLER', paymentHoldAmount: 19.99, paymentHoldExpectedRelease: '2026-10-01T12:00:00Z', money: { ...order.money!, sellingFee: 4.64, adFee: 1.25, net: 19.99, profit: 19.99, margin: 77.2 }, settlement: { ...order.settlement!, saleFee: 5.89, adFee: 1.25, saleNet: 19.99, payoutStatus: 'PENDING' } }
    renderPage()
    expect(await screen.findByRole('heading', { level: 1, name: /#12-001/ })).toBeInTheDocument()
    expect(screen.getByText('Quảng cáo')).toBeInTheDocument()
    expect(screen.getByText('Phí quảng cáo').parentElement).toHaveTextContent('−$1.25')
    expect(screen.getByText('Thực nhận').parentElement).toHaveTextContent('$19.99')
    expect(screen.getByText('Biên lợi nhuận').parentElement).toHaveTextContent('77.2%')
    // Giữ đúng bằng thực nhận → không in thêm dòng số tiền giữ; ngày nhả nằm trên badge, không còn mã lý do.
    expect(screen.getByText(/eBay đang giữ · nhả 1\/10\/2026/)).toBeInTheDocument()
    expect(screen.queryByText(/NEW_SELLER/)).not.toBeInTheDocument()
  })

  it('Employee không thấy số tiền ở sản phẩm, giữ tiền hay tài chính', async () => {
    auth.role = 'Employee'
    currentOrder = { ...order, paymentHoldReason: 'NEW_SELLER', paymentHoldAmount: 21.24 }
    renderPage()
    expect(await screen.findByRole('heading', { level: 1, name: /#12-001/ })).toBeInTheDocument()
    expect(screen.queryByText('Tài chính')).not.toBeInTheDocument()
    expect(screen.queryByText('eBay đang giữ')).not.toBeInTheDocument()
    expect(screen.queryByText(/\$\d/)).not.toBeInTheDocument()
  })

  it('API lỗi thì hiện banner lỗi có nút Thử lại', async () => {
    apiFetchMock.mockImplementation((path: string) => path === '/api/orders/o1' ? Promise.reject(new Error('404')) : Promise.resolve([]))
    renderPage()
    expect(await screen.findByRole('alert')).toHaveTextContent('Không tải được đơn hàng')
    expect(screen.getByRole('button', { name: 'Thử lại' })).toBeInTheDocument()
  })

  it('nút chuyển bước dùng cùng API cập nhật quy trình và ghi chú', async () => {
    renderPage()
    const advance = await screen.findByRole('button', { name: 'Đang sản xuất' })
    fireEvent.change(screen.getByLabelText('Ghi chú kèm lần chuyển bước'), { target: { value: 'Đóng gói cẩn thận' } })
    fireEvent.click(advance)
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/orders/o1/pipeline', {
      method: 'PUT', body: JSON.stringify({ status: 'InProduction', note: 'Đóng gói cẩn thận' }),
    }))
  })
  it('O2/OD: không lặp mã đơn, chưa có lịch sử + task thì không có thẻ trống, giá vốn 0 không có dấu trừ, không chú thích tạm tính khi đã đối chiếu', async () => {
    const base = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: unknown) => path === '/api/orders/o1/timeline' ? Promise.resolve([]) : base(path, init))
    renderPage()
    expect(await screen.findByRole('heading', { level: 1, name: /#12-001/ })).toBeInTheDocument()
    expect(screen.queryByText('Mã đơn', { selector: 'dt' })).not.toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Lịch sử xử lý' })).not.toBeInTheDocument()
    expect(screen.queryByText('Task liên quan')).not.toBeInTheDocument()
    expect(screen.getByText('Chi phí sản xuất', { exact: false }).closest('.od-pay__row, div')).not.toHaveTextContent('−$0.00')
    expect(screen.queryByText(/Số tạm tính có thể thay đổi/)).not.toBeInTheDocument()
  })

  it('OD.3: chưa nhập giá vốn ghi rõ, có số tạm tính thì mới hiện chú thích', async () => {
    currentOrder = { ...order, money: { ...order.money!, productionCost: null, productionCostSource: 'None', profit: null, margin: null, feeSource: 'Estimated', netSource: 'Estimated' } }
    renderPage()
    expect(await screen.findByText('Lợi nhuận: chưa nhập giá vốn.')).toBeInTheDocument()
    expect(screen.queryByText('Chi phí sản xuất', { exact: false })).not.toBeInTheDocument()
    expect(screen.getByText(/Số tạm tính có thể thay đổi/)).toBeInTheDocument()
  })
  it('chưa có phí lẫn thực nhận: một dòng chờ, không in các dòng phí "Chưa có"', async () => {
    currentOrder = { ...order, money: { ...order.money!, sellingFee: null, adFee: null, net: null, feeSource: 'None', netSource: 'None', profit: null, margin: null } }
    renderPage()
    expect(await screen.findByText('chờ eBay tính')).toBeInTheDocument()
    expect(screen.queryByText('Phí bán hàng eBay', { exact: false })).not.toBeInTheDocument()
    expect(screen.getByText('Lợi nhuận: chờ eBay tính phí.')).toBeInTheDocument()
  })

  it('OD.4–OD.5: không còn thẻ Thông tin từ eBay, người mua = tên + địa chỉ đầy đủ, giao hàng theo giai đoạn, mỗi số một lần', async () => {
    currentOrder = { ...order, pipelineStatus: 'Unprocessed', deliverByDate: new Date(now + 200 * HOUR).toISOString(), paymentHoldReason: 'New_Seller_Ext_graduation', paymentHoldAmount: 21.24,
      finance: { ...order.finance!, shippingPaidByBuyer: 0, discount: 0 }, money: { ...order.money!, buyerPaid: 25.88, tax: 0, adFee: 0 }, settlement: null }
    renderPage()
    expect(await screen.findByText('1 Main St')).toBeInTheDocument()
    expect(screen.getByText('Apt 4')).toBeInTheDocument()
    expect(screen.getByText('Beverly Hills, CA 90210')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Sao chép tên và địa chỉ' })).toBeInTheDocument()
    expect(screen.queryByText('buyer_one')).not.toBeInTheDocument()
    expect(screen.queryByText('Thông tin từ eBay')).not.toBeInTheDocument()
    expect(screen.queryByText(/New_Seller_Ext_graduation/)).not.toBeInTheDocument()
    expect(screen.queryByText('Số phiếu bán hàng')).not.toBeInTheDocument()
    expect(screen.queryByText(/eBay chưa trả/)).not.toBeInTheDocument()
    expect(screen.getByText('Dịch vụ người mua chọn').parentElement).toHaveTextContent('USPS Ground Advantage')
    // Chưa gửi: không có thẻ/ dòng Vận đơn trống, hạn gửi chỉ ở bước "Gửi trước".
    expect(screen.queryByText('Vận đơn')).not.toBeInTheDocument()
    expect(screen.getByText('Gửi trước')).toBeInTheDocument()
    expect(screen.queryByText(/Gửi hàng trước/)).not.toBeInTheDocument()
    // Không ship, không giảm giá, không thuế: chỉ còn Tổng bạn nhận; không "Không có", không "Chưa vào đợt nào", không "Chưa kéo".
    expect(screen.queryByText('Tổng tiền hàng')).not.toBeInTheDocument()
    expect(screen.queryByText('Người mua đã trả', { exact: false })).not.toBeInTheDocument()
    expect(screen.queryByText('Phí quảng cáo')).not.toBeInTheDocument()
    expect(screen.queryByText('Đợt thanh toán')).not.toBeInTheDocument()
    expect(screen.queryByText('Kéo đơn', { selector: 'dt' })).not.toBeInTheDocument()
  })

  it('OD.5: eBay không trả địa chỉ thì còn tên + ZIP đã lưu và nút Thử lại', async () => {
    const base = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: unknown) => path === '/api/orders/o1/ship-to' ? Promise.reject(new Error('502')) : base(path, init))
    renderPage()
    expect(await screen.findByText(/Chưa đọc được địa chỉ đầy đủ/)).toBeInTheDocument()
    expect(screen.getByText('John Doe')).toBeInTheDocument()
    expect(screen.getByText('90210')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Thử lại' })).toBeInTheDocument()
  })

  it('đã gửi: hiện vận đơn một lần ở Giao hàng, không lặp dưới sản phẩm', async () => {
    currentOrder = { ...order, fulfillmentStatus: 'FULFILLED', pipelineStatus: 'Shipped', deliverByDate: new Date(now + 48 * HOUR).toISOString(), lines: [{ ...order.lines[0], trackingNumber: '9400111', shippingCarrier: 'USPS' }] }
    renderPage()
    expect(await screen.findByText('Giao dự kiến')).toBeInTheDocument()
    expect(screen.getAllByText('9400111')).toHaveLength(1)
    expect(within(screen.getByRole('list', { name: 'Tiến trình đơn' })).getByText('Đã gửi')).toBeInTheDocument()
  })

  it('OD.6: thanh bước bấm được thay ô chọn; bước đang ở không bấm; không lặp nhãn quy trình và nút chuyển bước ở đầu trang', async () => {
    renderPage()
    const flow = await screen.findByRole('list', { name: 'Quy trình nội bộ' })
    expect(within(flow).getByText('Đã kéo')).toHaveAttribute('aria-current', 'step')
    expect(within(flow).queryByRole('button', { name: 'Chuyển sang Đã kéo đơn' })).not.toBeInTheDocument()
    fireEvent.click(within(flow).getByRole('button', { name: 'Chuyển sang Hoàn tất' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/orders/o1/pipeline', { method: 'PUT', body: JSON.stringify({ status: 'Completed' }) }))
    expect(screen.queryByRole('button', { name: /Chuyển bước/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Quy trình nội bộ' })).not.toBeInTheDocument()
  })

  it('OD.8: Báo vấn đề — chọn một vấn đề là gửi được, tự ghi tiêu đề + bối cảnh đơn + ưu tiên; "Vấn đề khác" mới bắt mô tả', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Báo vấn đề' }))
    const send = await screen.findByRole('button', { name: 'Chọn vấn đề để gửi' })
    expect(send).toBeDisabled()
    fireEvent.click(screen.getByRole('radio', { name: 'Vấn đề khác' }))
    expect(screen.getByRole('button', { name: 'Gửi Fulfillment' })).toBeDisabled()
    fireEvent.click(screen.getByRole('radio', { name: 'Khách đổi địa chỉ' }))
    fireEvent.change(screen.getByPlaceholderText('Ghi địa chỉ mới khách gửi.'), { target: { value: '12 Oak St, Irvine CA' } })
    fireEvent.click(screen.getByRole('button', { name: 'Gửi Fulfillment' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/tasks', expect.objectContaining({ method: 'POST' })))
    const call = apiFetchMock.mock.calls.find(([path, init]) => path === '/api/tasks' && (init as RequestInit | undefined)?.method === 'POST')!
    const body = JSON.parse((call[1] as RequestInit).body as string)
    expect(body).toMatchObject({ type: 'OrderIssue', department: 'Fulfillment', priority: 'Urgent', title: 'Khách đổi địa chỉ · đơn #12-001', linkedEntityType: 'Order', linkedEntityId: 'o1' })
    expect(body.description).toContain('12 Oak St, Irvine CA')
    expect(body.description).toContain('Sản phẩm: 1x Gương chiếu hậu')
    expect(body.deadline).toBeTruthy()
  })

  it('OD.9: Nhắn người mua mở bảng ngay trên đơn — thấy tin gần nhất, chèn mẫu điền sẵn, gửi vào đúng hội thoại', async () => {
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Nhắn người mua' }))
    expect(await screen.findByText('Where is my mirror?')).toBeInTheDocument()
    fireEvent.click(await screen.findByRole('button', { name: 'Đã gửi hàng' }))
    expect(screen.getByLabelText('Nội dung tin nhắn')).toHaveValue('Hi John, order 12-001 shipped.')
    fireEvent.click(screen.getByRole('button', { name: 'Gửi' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/inbox/c1/reply', { method: 'POST', body: JSON.stringify({ body: 'Hi John, order 12-001 shipped.' }) }))
  })

  it('OD.9: chưa có hội thoại thì tin đầu gửi qua đơn (mở hội thoại mới)', async () => {
    const base = apiFetchMock.getMockImplementation()!
    apiFetchMock.mockImplementation((path: string, init?: unknown) => path === '/api/orders/o1/conversation' ? Promise.resolve({ conversationId: null, buyerUsername: 'buyer_one', listingId: '1234' }) : base(path, init))
    renderPage()
    fireEvent.click(await screen.findByRole('button', { name: 'Nhắn người mua' }))
    expect(await screen.findByText(/Chưa nhắn với người mua này/)).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Nội dung tin nhắn'), { target: { value: 'Hello John' } })
    fireEvent.click(screen.getByRole('button', { name: 'Gửi' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/orders/o1/message', { method: 'POST', body: JSON.stringify({ body: 'Hello John' }) }))
  })
})
