import { fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { ToastProvider, useToast } from './Toast'

function ToastActions() {
  const toast = useToast()
  return <><button onClick={() => toast.show('Đã lưu')}>Lưu</button><button onClick={() => toast.show('Lưu thất bại', 'error')}>Báo lỗi</button></>
}

describe('Toast', () => {
  it('giữ thông báo trạng thái và chỉ đóng thông báo được chọn', () => {
    render(<ToastProvider><ToastActions /></ToastProvider>)
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    fireEvent.click(screen.getByRole('button', { name: 'Báo lỗi' }))
    expect(screen.getByRole('status')).toHaveTextContent('Đã lưu')
    const error = screen.getByRole('alert')
    expect(error).toHaveTextContent('Lưu thất bại')
    fireEvent.click(within(error).getByRole('button', { name: 'Đóng thông báo' }))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Đã lưu')
  })
})
