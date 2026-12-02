import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { BulkBar } from './BulkBar'

describe('BulkBar', () => {
  it('không hiện khi chưa chọn gì', () => {
    const { container } = render(<BulkBar count={0} onClear={() => {}} />)
    expect(container).toBeEmptyDOMElement()
  })

  it('hiện số đã chọn kèm danh từ, thao tác con và nút Bỏ chọn', async () => {
    const onClear = vi.fn()
    render(<BulkBar count={3} noun="đơn" onClear={onClear}><button type="button">Giao việc</button></BulkBar>)
    expect(screen.getByRole('region', { name: 'Thao tác hàng loạt' })).toHaveTextContent('Đã chọn 3 đơn')
    expect(screen.getByRole('button', { name: 'Giao việc' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Bỏ chọn' }))
    expect(onClear).toHaveBeenCalled()
  })
})
