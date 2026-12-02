import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { AppShell } from './AppShell'
import { Page, PageHeader } from './Page'
import { MemoryRouter } from 'react-router-dom'

describe('AppShell', () => {
  it('dựng sidebar, dải môi trường, header và nội dung; mở sidebar thì có backdrop đóng được', async () => {
    const onClose = vi.fn()
    render(
      <AppShell sidebar={<nav>Menu</nav>} sidebarOpen onCloseSidebar={onClose} ribbon={<div role="status">Sandbox</div>} header={<span>Đơn hàng</span>}>
        <p>Nội dung</p>
      </AppShell>,
    )
    expect(screen.getByRole('complementary', { name: 'Điều hướng chính' })).toHaveClass('open')
    expect(screen.getByRole('status')).toHaveTextContent('Sandbox')
    expect(screen.getByRole('banner')).toHaveTextContent('Đơn hàng')
    expect(screen.getByRole('main')).toHaveTextContent('Nội dung')
    await userEvent.click(screen.getByRole('button', { name: 'Đóng điều hướng' }))
    expect(onClose).toHaveBeenCalled()
  })

  it('đóng sidebar thì không có backdrop', () => {
    render(<AppShell sidebar={<nav>Menu</nav>} header={<span>H</span>}><p>N</p></AppShell>)
    expect(screen.queryByRole('button', { name: 'Đóng điều hướng' })).toBeNull()
  })
})

it('đưa h1/phụ đề/hướng dẫn lên thanh trên nhưng giữ hành động và link quay lại trong nội dung', () => {
  render(<MemoryRouter><AppShell sidebar={<nav>Menu</nav>} header={<button>Hồ sơ</button>} fallbackTitle="Dự phòng"><Page><PageHeader title="Chi tiết đơn" subtitle="Đơn số 123" info={<button>Hướng dẫn</button>} breadcrumbs={[{ label: 'Đơn hàng', to: '/orders' }, { label: 'Chi tiết' }]} primaryAction={<button>Lưu thay đổi</button>} /></Page></AppShell></MemoryRouter>)
  expect(within(screen.getByRole('banner')).getByRole('heading', { name: 'Chi tiết đơn', level: 1 })).toBeInTheDocument()
  expect(within(screen.getByRole('banner')).getByText('Đơn số 123')).toBeInTheDocument()
  expect(within(screen.getByRole('banner')).getByRole('button', { name: 'Hướng dẫn' })).toBeInTheDocument()
  expect(within(screen.getByRole('main')).getByRole('button', { name: 'Lưu thay đổi' })).toBeInTheDocument()
  expect(within(screen.getByRole('main')).getByRole('link', { name: /Đơn hàng/ })).toHaveAttribute('href', '/orders')
  expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)
})

it('dọn tiêu đề khi unmount và cập nhật slot khi đổi trang', () => {
  const layout = (title?: string) => <MemoryRouter><AppShell sidebar="Menu" header="Công cụ" fallbackTitle="Trang dự phòng">{title ? <PageHeader title={title} /> : <p>Trang không dùng header</p>}</AppShell></MemoryRouter>
  const { rerender } = render(layout('Đơn hàng'))
  expect(screen.getByRole('heading', { name: 'Đơn hàng', level: 1 })).toBeInTheDocument()
  rerender(layout('Sản phẩm'))
  expect(screen.queryByRole('heading', { name: 'Đơn hàng' })).not.toBeInTheDocument()
  expect(screen.getByRole('heading', { name: 'Sản phẩm', level: 1 })).toBeInTheDocument()
  rerender(layout())
  expect(screen.getByRole('heading', { name: 'Trang dự phòng', level: 1 })).toBeInTheDocument()
})

it('thu gọn sidebar vẫn giữ nội dung và link bỏ qua điều hướng', () => {
  render(<AppShell sidebar={<nav>Menu</nav>} sidebarCollapsed header="Công cụ"><p>Nội dung</p></AppShell>)
  expect(screen.getByRole('complementary')).toHaveClass('is-collapsed')
  expect(screen.getByRole('link', { name: 'Đến nội dung chính' })).toHaveAttribute('href', '#app-main')
  expect(screen.getByRole('main')).toHaveAttribute('id', 'app-main')
})


it.each([
  [{ label: 'Tổng quan', to: '/' }, { label: 'Đơn hàng' }],
  [{ label: 'Tổng quan', to: '/pod' }, { label: 'POD' }, { label: 'Sản phẩm' }],
  [{ label: 'Kho POD' }, { label: 'Tổng quan' }],
])('không hiện nút quay lại ở danh sách dù có nhiều crumb (%j)', (...breadcrumbs) => {
  render(<MemoryRouter><AppShell sidebar="Menu" header="Công cụ"><PageHeader title="Danh sách" breadcrumbs={breadcrumbs} primaryAction={<button>Thêm</button>} /></AppShell></MemoryRouter>)
  expect(within(screen.getByRole('main')).queryByRole('link')).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Thêm' })).toBeInTheDocument()
})
