import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { InboxPage } from './InboxPage'

const { apiFetchMock } = vi.hoisted(() => ({ apiFetchMock: vi.fn() }))
vi.mock('../api/client', () => ({
  HttpError: class HttpError extends Error {},
  apiFetch: apiFetchMock,
}))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 'u1', role: 'TeamAdmin', displayName: 'Minsu' } }) }))

const conversation = {
  id: 'c1', teamId: 't1', ebayAccountId: 's1', storeName: 'Cửa hàng một', buyerUsername: 'buyer_one',
  kind: 'Member', unread: true, lastMessageAt: '2026-09-25T08:00:00Z', state: 'Open',
  assigneeUserId: 'u1', assigneeName: 'Minsu', lastInboundAt: '2026-09-25T08:00:00Z',
  awaitingReply: true, replyDueAt: '2026-09-25T20:00:00Z', lastMessagePreview: 'Xin chào',
  itemTitle: 'Áo thun', orderId: 'o1', ebayOrderId: '12-001', messages: [
    { id: 'm1', direction: 'Inbound', body: 'Xin chào', sentAt: '2026-09-25T08:00:00Z', senderName: 'buyer_one', media: [] },
  ],
}

describe('InboxPage Aven', () => {
  beforeEach(() => {
    apiFetchMock.mockReset()
    apiFetchMock.mockImplementation((path: string) => {
      if (path === '/api/inbox') return Promise.resolve([conversation])
      if (path === '/api/inbox/c1') return Promise.resolve(conversation)
      if (path === '/api/inbox/c1/state') return Promise.resolve({ ...conversation, state: 'Done' })
      if (path === '/api/users' || path === '/api/macros' || path.startsWith('/api/orders?')) return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
  })

  it('giữ liên kết mở đơn và dùng API trạng thái hiện có cho Hoàn tất', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(
      <QueryClientProvider client={client}>
        <ToastProvider>
          <MemoryRouter initialEntries={['/inbox?conversation=c1']}><InboxPage /></MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    )

    expect(await screen.findByRole('link', { name: 'Mở đơn' })).toHaveAttribute('href', '/orders/o1')
    fireEvent.click(screen.getByRole('button', { name: 'Hoàn tất' }))
    await waitFor(() => expect(apiFetchMock).toHaveBeenCalledWith('/api/inbox/c1/state', {
      method: 'PUT', body: JSON.stringify({ state: 'Done' }),
    }))
  })
  it('luôn hiện mã listing + link eBay và không mượn sản phẩm của đơn khác khi chưa biết tên', async () => {
    const unknown = { ...conversation, itemId: '800674885673', itemTitle: null, itemImageUrl: null, orderId: null, ebayOrderId: null, orderMatchesItem: false }
    apiFetchMock.mockImplementation((path: string) => {
      if (path === '/api/inbox') return Promise.resolve([unknown])
      if (path === '/api/inbox/c1') return Promise.resolve(unknown)
      if (path.startsWith('/api/orders?')) return Promise.resolve([{ id: 'o9', ebayOrderId: '99-9', lines: [{ title: 'Sản phẩm của đơn khác', imageUrl: null }] }])
      if (path === '/api/users' || path === '/api/macros') return Promise.resolve([])
      throw new Error(`Unexpected API path: ${path}`)
    })
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(
      <QueryClientProvider client={client}>
        <ToastProvider>
          <MemoryRouter initialEntries={['/inbox?conversation=c1']}><InboxPage /></MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    )

    expect(await screen.findByRole('link', { name: /Xem trên eBay/ })).toHaveAttribute('href', 'https://www.ebay.com/itm/800674885673')
    expect(screen.getByText(/Chưa lấy được tên sản phẩm/)).toBeInTheDocument()
    expect(screen.queryByText('Sản phẩm của đơn khác')).not.toBeInTheDocument()
    expect(await screen.findByText(/Người mua chưa mua listing này/)).toBeInTheDocument()
  })
})
