import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Card, CardHeader, CardSection } from './Card'

describe('CardHeader', () => {
  it('chip biểu tượng là trang trí, giữ tiêu đề, mô tả và hành động đọc được', () => {
    const { container, rerender } = render(
      <Card><CardHeader title="Đơn hàng" count={6} description="Cần xử lý" icon="orders" iconTone="green" actions={<button>Xuất CSV</button>} /><CardSection>Nội dung</CardSection></Card>,
    )
    expect(screen.getByRole('heading', { name: 'Đơn hàng6' })).toBeVisible()
    expect(screen.getByText('Cần xử lý')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Xuất CSV' })).toBeVisible()
    const chip = container.querySelector('.ui-card__icon')
    expect(chip).toHaveAttribute('aria-hidden', 'true')
    expect(chip).toHaveClass('ui-icon-chip--green')
    expect(chip?.querySelector('svg')).not.toBeNull()

    rerender(<CardHeader title="Đơn hàng" />)
    expect(container.querySelector('.ui-card__icon')).toBeNull()
    expect(screen.getByRole('heading', { name: 'Đơn hàng' })).toBeVisible()
  })
})
