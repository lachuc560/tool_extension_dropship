import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { AppSelect } from './AppSelect'

describe('AppSelect', () => {
  it('renders option labels and forwards the selected value with a native-compatible event', async () => {
    const onChange = vi.fn()

    render(
      <AppSelect aria-label="Nguồn sản phẩm" value="amazon" onChange={onChange}>
        <option value="amazon">Amazon</option>
        <option value="walmart">Walmart</option>
      </AppSelect>,
    )

    expect(screen.getByText('Amazon')).toBeVisible()

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Nguồn sản phẩm' }))
    fireEvent.click(await screen.findByText('Walmart'))

    expect(onChange).toHaveBeenCalledOnce()
    expect(onChange.mock.calls[0][0].target.value).toBe('walmart')
  })

  it('marks the requirement for assistive tech without blocking submit silently', () => {
    // Regression LOI-CAN-SUA-20260904.md L1: bản cũ render <input required> ẩn .sr-only nên trình duyệt
    // chặn submit còn onInvalid preventDefault nuốt cảnh báo — bấm nút không có phản hồi nào.
    const onSubmit = vi.fn((event: { preventDefault: () => void }) => event.preventDefault())

    const { container } = render(
      <form onSubmit={onSubmit}>
        <AppSelect aria-label="Cửa hàng" value="" required>
          <option value="">Chọn cửa hàng</option>
          <option value="shop-1">Cửa hàng 1</option>
        </AppSelect>
        <button type="submit">Gửi</button>
      </form>,
    )

    expect(screen.getByRole('combobox', { name: 'Cửa hàng' })).toHaveAttribute('aria-required', 'true')
    expect(container.querySelector('.app-select-required-proxy')).toBeNull()
    expect(container.querySelector('input[required]')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Gửi' }))
    expect(onSubmit).toHaveBeenCalledOnce()
  })
})
