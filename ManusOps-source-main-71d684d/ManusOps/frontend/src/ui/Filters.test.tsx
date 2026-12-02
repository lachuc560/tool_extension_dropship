import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { Filters } from './Filters'

describe('Filters', () => {
  it('ô tìm gõ được, nút Lưu bộ lọc và khe phải hiện đúng', async () => {
    const onChange = vi.fn()
    const onSave = vi.fn()
    render(
      <Filters search={{ value: '', onChange, placeholder: 'Tìm mã đơn', label: 'Tìm đơn hàng' }} onSave={onSave} trailing={<span>12 kết quả</span>}>
        <span data-testid="chip">+ Cửa hàng</span>
      </Filters>,
    )
    const input = screen.getByRole('searchbox', { name: 'Tìm đơn hàng' })
    expect(input).toHaveAttribute('placeholder', 'Tìm mã đơn')
    await userEvent.type(input, 'a')
    expect(onChange).toHaveBeenCalledWith('a')
    expect(screen.getByTestId('chip')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Lưu bộ lọc' }))
    expect(onSave).toHaveBeenCalled()
    expect(screen.getByText('12 kết quả').closest('.ui-filters__trailing')).not.toBeNull()
  })
})
