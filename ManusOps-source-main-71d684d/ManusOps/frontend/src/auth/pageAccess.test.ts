import { describe, expect, it } from 'vitest'
import type { UserRole } from '../types'
import { canOpenPage, roleHome } from './pageAccess'

describe('Trang mặc định theo vai trò', () => {
  it.each<[UserRole, string]>([
    ['SystemAdmin', '/dropship'], ['TeamAdmin', '/ebay-accounts'],
    ['Employee', '/my-work'], ['Accountant', '/finance'],
  ])('%s vào %s ngay khi đăng nhập', (role, expected) => {
    expect(roleHome(role)).toBe(expected)
    expect(canOpenPage(role, expected)).toBe(true)
  })

  it.each(['/users', '/teams/', '/FINANCE/PNL', '/%66inance', '/reports/revenue', '/staff-access', '/audit-logs', '/settings/notifications', '/analytics'])('nhân viên bị chặn ở %s', path => {
    expect(canOpenPage('Employee', path)).toBe(false)
    expect(canOpenPage('SystemAdmin', path)).toBe(true)
  })

  it('phân biệt trang quản trị, nghiệp vụ và tài chính', () => {
    expect(canOpenPage('TeamAdmin', '/staff-access')).toBe(true)
    expect(canOpenPage('TeamAdmin', '/teams')).toBe(false)
    expect(canOpenPage('Employee', '/pod/listings/123')).toBe(true)
    expect(canOpenPage('Accountant', '/users')).toBe(true)
    expect(canOpenPage('Accountant', '/pod/crawler')).toBe(false)
    expect(canOpenPage('Accountant', '/dropship/csv')).toBe(false)
    expect(canOpenPage('Accountant', '/staff-access')).toBe(false)
    expect(canOpenPage(undefined, '/orders')).toBe(false)
  })
})
