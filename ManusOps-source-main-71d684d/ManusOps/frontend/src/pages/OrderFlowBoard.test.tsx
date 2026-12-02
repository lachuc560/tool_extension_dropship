import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { PIPELINE_STATUSES } from '../lib/orders'
import type { Order } from '../types'
import { OrderFlowBoard } from './OrderFlowBoard'
import { OrdersPage } from './OrdersPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))

vi.mock('../api/client', () => ({ HttpError: class HttpError extends Error {}, apiFetch: apiFetchMock }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'TeamAdmin', teamId: 't1', displayName: 'Minsu' } }) }))

const now = new Date('2026-09-25T08:00:00.000Z').getTime()

function order(id: string, pipelineStatus: Order['pipelineStatus'], extra: Partial<Order> = {}): Order {
  return {
    id, teamId: 't1', ebayAccountId: 's1', storeName: 'Beach Auto Shop', ebayOrderId: `12-${id}`,
    buyerName: `Khách ${id}`, buyerUsername: `buyer_${id}`, total: 40, currency: 'USD',
    paymentStatus: 'PAID', fulfillmentStatus: 'NOT_STARTED', orderDate: '2026-09-24T08:00:00.000Z',
    shipByDate: '2026-09-25T20:00:00.000Z', pipelineStatus,
    lines: [{ lineItemId: `line-${id}`, title: `Áo thun ${id}`, quantity: 1, price: 40, sku: `SKU-${id}` }],
    ...extra,
  }
}

const fixture = [
  order('new', 'Unprocessed', { adState: 'Yes' }),
  order('pull', 'SentToSupplier'),
  order('production', 'InProduction'),
  order('queued', 'Queued'),
  order('shipped', 'Shipped', { fulfillmentStatus: 'FULFILLED' }),
  order('done', 'Completed'),
  order('failed', 'Failed'),
  order('cancelled', 'Cancelled'),
  order('refunded', 'Unprocessed', { paymentStatus: 'FULLY_REFUNDED' }),
]

function Location() {
  const location = useLocation()
  return <output data-testid="location">{location.pathname}{location.search}</output>
}

function renderBoard(orders = fixture, matchingIds = new Set(orders.map((item) => item.id)), isFiltering = false) {
  const onOpen = vi.fn()
  const onShowTable = vi.fn()
  render(<MemoryRouter><OrderFlowBoard orders={orders} matchingIds={matchingIds} isFiltering={isFiltering} now={now} onOpen={onOpen} onShowTable={onShowTable} /></MemoryRouter>)
  return { onOpen, onShowTable }
}

function renderPage(initial: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={queryClient}><ToastProvider><MemoryRouter initialEntries={[initial]}>
    <Location />
    <Routes><Route path="/orders" element={<OrdersPage />} /><Route path="/orders/:id" element={<div>Chi tiết đơn</div>} /></Routes>
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

describe('OrderFlowBoard (G3)', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path.startsWith('/api/orders')) return Promise.resolve(fixture)
      if (path === '/api/ebay-accounts') return Promise.resolve([{ id: 's1', storeName: 'Beach Auto Shop' }])
      if (path === '/api/users') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('vẽ cột theo thứ tự các bước xử lý, đúng số, không có cột Đã hủy và loại đơn hủy/hoàn khỏi thẻ', () => {
    renderBoard()
    const columns = screen.getAllByRole('region').filter((region) => region.classList.contains('order-flow__column'))
    expect(columns.map((column) => column.querySelector('h3')?.textContent)).toEqual(['Chưa kéo đơn', 'Đã nhận, chờ kéo', 'Đã kéo đơn', 'Đang sản xuất', 'Đã gửi hàng', 'Hoàn tất', 'Thất bại'])
    expect(columns.map((column) => column.querySelector('.order-flow__count')?.textContent)).toEqual(['1', '1', '1', '1', '1', '1', '1'])
    expect(PIPELINE_STATUSES.filter((status) => status.id !== 'Cancelled')).toHaveLength(columns.length)
    expect(screen.queryByRole('button', { name: 'Xem nhanh đơn 12-cancelled' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Xem nhanh đơn 12-refunded' })).not.toBeInTheDocument()
    expect(screen.getByText('2 đơn hủy/hoàn — xem ở Bảng')).toBeInTheDocument()
  })

  it('bấm thẻ mở Xem nhanh, mã đơn mở chi tiết và Quảng cáo chỉ hiện cho Yes', () => {
    const { onOpen } = renderBoard()
    fireEvent.click(screen.getByRole('button', { name: 'Xem nhanh đơn 12-new' }))
    expect(onOpen).toHaveBeenCalledWith(fixture[0])
    expect(screen.getByRole('link', { name: 'Mở đơn 12-new' })).toHaveAttribute('href', '/orders/new')
    expect(within(screen.getByRole('button', { name: 'Xem nhanh đơn 12-new' }).closest('article')!).getByText('Quảng cáo')).toBeInTheDocument()
    expect(screen.getAllByText('Quảng cáo')).toHaveLength(1)
  })

  it('bộ lọc làm mờ đúng thẻ và giới hạn 50 thẻ trong mỗi cột', () => {
    const many = Array.from({ length: 51 }, (_, index) => order(`bulk-${index}`, 'Unprocessed'))
    const { onShowTable } = renderBoard(many, new Set(['bulk-0']), true)
    expect(screen.getAllByRole('button', { name: /Xem nhanh đơn 12-bulk-/ })).toHaveLength(50)
    expect(screen.getByText('Đang làm nổi 1/51')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Xem nhanh đơn 12-bulk-0' }).closest('.order-flow__card')).not.toHaveClass('order-flow__card--dim')
    expect(screen.getByRole('button', { name: 'Xem nhanh đơn 12-bulk-1' }).closest('.order-flow__card')).toHaveClass('order-flow__card--dim')
    fireEvent.click(screen.getByRole('button', { name: /Xem thêm ở Bảng/ }))
    expect(onShowTable).toHaveBeenCalledOnce()
  })

  it('trang Đơn hàng giữ ?view=board khi tải từ URL, đổi chế độ vẫn giữ bộ lọc và dùng Drawer O1', async () => {
    renderPage('/orders?view=board&tab=overdue&search=12-new')
    expect(await screen.findByRole('button', { name: 'Xem nhanh đơn 12-new' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Luồng' })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByTestId('location')).toHaveTextContent('view=board')
    fireEvent.click(screen.getByRole('button', { name: 'Xem nhanh đơn 12-new' }))
    expect(screen.getByText('Tiền đơn')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /#12-new/ })).toHaveAttribute('href', '/orders/new')
    fireEvent.click(screen.getByRole('tab', { name: 'Bảng' }))
    expect(screen.getByTestId('location')).not.toHaveTextContent('view=board')
    expect(screen.getByTestId('location')).toHaveTextContent('tab=overdue')
    expect(screen.getByTestId('location')).toHaveTextContent('search=12-new')
    fireEvent.click(screen.getByRole('tab', { name: 'Luồng' }))
    expect(screen.getByTestId('location')).toHaveTextContent('view=board')
  })
})
