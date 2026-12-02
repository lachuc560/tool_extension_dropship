import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { EmptyState } from './EmptyState'
import { SkeletonRows, SkeletonValue } from './Skeleton'

describe('EmptyState', () => {
  it('có tiêu đề, mô tả, hành động và role=status', () => {
    render(<EmptyState title="Chưa có đơn hàng" description="Đơn sẽ về sau khi eBay đồng bộ." action={<button type="button">Đồng bộ</button>} />)
    const region = screen.getByRole('status')
    expect(region).toHaveTextContent('Chưa có đơn hàng')
    expect(region).toHaveTextContent('Đơn sẽ về sau khi eBay đồng bộ.')
    expect(screen.getByRole('button', { name: 'Đồng bộ' })).toBeInTheDocument()
  })
})

describe('Skeleton', () => {
  it('SkeletonRows báo đang tải cho screen reader và vẽ đúng số hàng', () => {
    render(<SkeletonRows rows={4} thumb label="Đang tải đơn hàng…" />)
    const status = screen.getByRole('status')
    expect(status).toHaveAttribute('aria-busy', 'true')
    expect(status).toHaveTextContent('Đang tải đơn hàng…')
    expect(status.querySelectorAll('.ui-skeleton-row')).toHaveLength(4)
    expect(status.querySelectorAll('.ui-skeleton--thumb')).toHaveLength(4)
  })

  it('SkeletonValue ẩn với screen reader', () => {
    const { container } = render(<SkeletonValue />)
    expect(container.firstChild).toHaveAttribute('aria-hidden', 'true')
  })
})
