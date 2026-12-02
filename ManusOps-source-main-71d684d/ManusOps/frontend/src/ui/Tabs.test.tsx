import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import { Tabs } from './Tabs'

describe('Tabs', () => {
  it('đánh dấu tab đang chọn, badge số theo tone, tab 0 làm mờ và gọi onChange', async () => {
    const onChange = vi.fn()
    render(
      <Tabs
        ariaLabel="Lọc đơn"
        value="all"
        onChange={onChange}
        items={[
          { id: 'overdue', label: 'Quá hạn', count: 3, tone: 'critical' },
          { id: 'done', label: 'Đã xong', count: 0 },
          { id: 'all', label: 'Tất cả', count: 12 },
        ]}
      />,
    )
    expect(screen.getByRole('tablist', { name: 'Lọc đơn' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: /Tất cả/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: /Quá hạn/ }).querySelector('.ui-tab__count')).toHaveClass('ui-tab__count--critical')
    expect(screen.getByRole('tab', { name: /Đã xong/ })).toHaveClass('ui-tab--zero')

    await userEvent.click(screen.getByRole('tab', { name: /Quá hạn/ }))
    expect(onChange).toHaveBeenCalledWith('overdue')
  })

  it('tab có `to` render thành liên kết giữ nguyên vai trò tab', () => {
    const onChange = vi.fn()
    render(
      <MemoryRouter>
        <Tabs
          ariaLabel="Mục tài chính"
          value="pnl"
          onChange={onChange}
          items={[
            { id: 'settlements', label: 'Settlement', to: '/finance?days=30' },
            { id: 'pnl', label: 'Báo cáo lãi/lỗ', to: '/finance/pnl?days=30' },
          ]}
        />
      </MemoryRouter>,
    )
    const tabs = screen.getAllByRole('tab')
    expect(tabs).toHaveLength(2)
    expect(tabs[0].tagName).toBe('A')
    expect(tabs[0]).toHaveAttribute('href', '/finance?days=30')
    expect(tabs[1]).toHaveAttribute('aria-selected', 'true')
  })

  it.each(['chips', 'segmented', 'scope'] as const)('biến thể %s giữ chọn tab, liên kết và callback', async (variant) => {
    const onChange = vi.fn()
    render(<MemoryRouter><Tabs variant={variant} ariaLabel="Phạm vi" value="pod" onChange={onChange} items={[
      { id: 'pod', label: 'POD', to: '/products?scope=pod', count: 0, tone: 'warning' },
      { id: 'dropship', label: 'Dropship', to: '/products?scope=dropship', count: 3, tone: 'critical' },
    ]} /></MemoryRouter>)
    expect(screen.getByRole('tablist', { name: 'Phạm vi' })).toHaveClass(`ui-tabs--${variant}`)
    expect(screen.getByRole('tab', { name: /POD/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: /POD/ }).querySelector('.ui-tab__count')).not.toHaveClass('ui-tab__count--warning')
    const target = screen.getByRole('tab', { name: /Dropship/ })
    expect(target).toHaveAttribute('href', '/products?scope=dropship')
    await userEvent.click(target)
    expect(onChange).toHaveBeenCalledWith('dropship')
  })
})
