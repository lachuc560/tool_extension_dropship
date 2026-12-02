import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { KpiStrip } from './KpiStrip'

describe('KpiStrip', () => {
  it('hiện nhãn, số, dòng phụ; ô có `to` là link; tone chỉ đổi lớp', () => {
    render(
      <MemoryRouter>
        <KpiStrip
          ariaLabel="Số liệu đơn hàng"
          items={[
            { label: 'Tổng đơn', value: 128, helper: '30 ngày' },
            { label: 'Quá hạn', value: 4, tone: 'critical', to: '/orders?tab=overdue' },
          ]}
        />
      </MemoryRouter>,
    )
    const group = screen.getByRole('group', { name: 'Số liệu đơn hàng' })
    expect(group.style.getPropertyValue('--kpi-count')).toBe('2')
    expect(screen.getByText('128')).toBeVisible()
    expect(screen.getByText('30 ngày')).toBeVisible()
    const link = screen.getByRole('link', { name: /Quá hạn/ })
    expect(link).toHaveAttribute('href', '/orders?tab=overdue')
    expect(link).toHaveClass('ui-kpi--critical')
  })

  it('mỗi ô là một nhóm có tên riêng và hiện badge cạnh nhãn', () => {
    render(
      <MemoryRouter>
        <KpiStrip
          ariaLabel="Số liệu tài chính"
          items={[
            { label: 'Doanh thu', value: '$1,240.00' },
            { label: 'Lợi nhuận ròng', value: '$310.00', badge: <span>Phủ 72%</span> },
            { label: <b>Đơn hàng</b>, value: 12, ariaLabel: 'Đơn hàng' },
          ]}
        />
      </MemoryRouter>,
    )
    // Trình đọc màn hình gọi tên từng ô, không chỉ tên cả dải.
    expect(screen.getByRole('group', { name: 'Doanh thu' })).toHaveTextContent('$1,240.00')
    expect(screen.getByRole('group', { name: 'Lợi nhuận ròng' })).toHaveTextContent('Phủ 72%')
    expect(screen.getByRole('group', { name: 'Đơn hàng' })).toHaveTextContent('12')
    expect(screen.getByRole('group', { name: 'Số liệu tài chính' })).toBeInTheDocument()
  })

  it('icon và chấm cảnh báo không đổi tên ô hay nội dung số liệu', () => {
    render(<KpiStrip items={[
      { label: 'Quá hạn', value: 4, icon: 'orders', tone: 'critical' },
      { label: 'Cần theo dõi', value: 2, icon: 'activity', iconTone: 'sage', tone: 'warning' },
      { label: 'Đã xong', value: 12, tone: 'success' },
    ]} />)
    const overdue = screen.getByRole('group', { name: 'Quá hạn' })
    expect(overdue).toHaveTextContent('4')
    expect(overdue.querySelector('.ui-kpi__icon')).toHaveClass('ui-icon-chip--dark')
    expect(overdue.querySelector('.ui-kpi__dot')).toHaveAttribute('aria-hidden', 'true')
    expect(screen.getByRole('group', { name: 'Cần theo dõi' }).querySelector('.ui-kpi__icon')).toHaveClass('ui-icon-chip--sage')
    expect(screen.getByRole('group', { name: 'Đã xong' }).querySelector('.ui-kpi__dot')).toBeNull()
  })
})
