import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import { Button, LinkButton } from './Button'

describe('Button', () => {
  it('mặc định là nút phụ type=button, primary đổi lớp, sm đổi cỡ', () => {
    const { rerender } = render(<Button>Lưu</Button>)
    const button = screen.getByRole('button', { name: 'Lưu' })
    expect(button).toHaveAttribute('type', 'button')
    expect(button).toHaveClass('ui-btn', 'ui-btn--secondary', 'tsw')

    rerender(<Button variant="primary" size="sm" icon="plus">Thêm</Button>)
    const primary = screen.getByRole('button', { name: 'Thêm' })
    expect(primary).toHaveClass('ui-btn--primary', 'ui-btn--sm')
    expect(primary.querySelector('svg')).not.toBeNull()
  })

  it('loading thì khóa nút và báo aria-busy, không gọi onClick', async () => {
    const onClick = vi.fn()
    render(<Button loading onClick={onClick}>Đang lưu</Button>)
    const button = screen.getByRole('button', { name: 'Đang lưu' })
    expect(button).toBeDisabled()
    expect(button).toHaveAttribute('aria-busy', 'true')
    await userEvent.click(button)
    expect(onClick).not.toHaveBeenCalled()
  })

  it('LinkButton là <a> nội bộ cùng kiểu nút', () => {
    render(<MemoryRouter><LinkButton to="/orders" variant="plain">Mở đơn</LinkButton></MemoryRouter>)
    const link = screen.getByRole('link', { name: 'Mở đơn' })
    expect(link).toHaveAttribute('href', '/orders')
    expect(link).toHaveClass('ui-btn--plain')
  })

  it('nút tối cỡ lớn vẫn gửi click và khóa đúng khi disabled', async () => {
    const onClick = vi.fn()
    const { rerender } = render(<Button variant="dark" size="lg" onClick={onClick}>Xuất CSV</Button>)
    const button = screen.getByRole('button', { name: 'Xuất CSV' })
    expect(button).toHaveClass('ui-btn--dark', 'ui-btn--lg')
    await userEvent.click(button)
    expect(onClick).toHaveBeenCalledTimes(1)
    rerender(<Button variant="dark" size="lg" disabled onClick={onClick}>Xuất CSV</Button>)
    await userEvent.click(button)
    expect(onClick).toHaveBeenCalledTimes(1)
  })
})
