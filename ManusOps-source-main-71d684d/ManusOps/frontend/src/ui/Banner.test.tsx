import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { Banner } from './Banner'
import { ErrorBanner } from './ErrorBanner'

describe('Banner', () => {
  it('tone critical là role=alert; nút đóng gọi onDismiss', async () => {
    const onDismiss = vi.fn()
    render(<Banner tone="critical" title="Lỗi đồng bộ" onDismiss={onDismiss}>Thử lại sau.</Banner>)
    const banner = screen.getByRole('alert')
    expect(banner).toHaveClass('ui-banner--critical')
    expect(screen.getByText('Lỗi đồng bộ')).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: 'Đóng thông báo' }))
    expect(onDismiss).toHaveBeenCalled()
  })

  it('tone info là role=status', () => {
    render(<Banner>Đang chạy Sandbox.</Banner>)
    expect(screen.getByRole('status')).toHaveClass('ui-banner--info')
  })
})

describe('ErrorBanner', () => {
  it('có tiêu đề mặc định và nút Thử lại gọi onRetry', async () => {
    const onRetry = vi.fn()
    render(<ErrorBanner message="Không thể tải đơn hàng." onRetry={onRetry} />)
    expect(screen.getByText('Không tải được dữ liệu')).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: 'Thử lại' }))
    expect(onRetry).toHaveBeenCalled()
  })
})
