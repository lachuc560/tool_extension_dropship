import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Badge, badgeToneFromLegacy } from './Badge'

describe('Badge', () => {
  it('mặc định xám, tone đổi lớp và chấm chỉ hiện khi bật', () => {
    const { rerender } = render(<Badge>Đã thanh toán</Badge>)
    const badge = screen.getByText('Đã thanh toán')
    expect(badge).toHaveClass('ui-badge')
    expect(badge.className).not.toContain('ui-badge--')
    expect(badge.querySelector('.ui-badge__dot')).toBeNull()

    rerender(<Badge tone="critical" dot>Quá hạn</Badge>)
    const critical = screen.getByText('Quá hạn')
    expect(critical).toHaveClass('ui-badge--critical')
    expect(critical.querySelector('.ui-badge__dot')).not.toBeNull()
  })

  it('ánh xạ lớp .pill cũ sang tone mới', () => {
    expect(badgeToneFromLegacy('ok')).toBe('success')
    expect(badgeToneFromLegacy('warn')).toBe('warning')
    expect(badgeToneFromLegacy('err')).toBe('critical')
    expect(badgeToneFromLegacy('info')).toBe('info')
    expect(badgeToneFromLegacy('mute')).toBe('default')
    expect(badgeToneFromLegacy('violet')).toBe('default')
  })
})
