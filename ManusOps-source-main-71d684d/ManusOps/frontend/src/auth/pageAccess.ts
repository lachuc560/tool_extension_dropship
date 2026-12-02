import type { UserRole } from '../types'

const home: Record<UserRole, string> = {
  SystemAdmin: '/dropship',
  TeamAdmin: '/ebay-accounts',
  Employee: '/my-work',
  Accountant: '/finance',
}

export function roleHome(role: UserRole): string {
  return home[role]
}

export function canOpenPage(role: UserRole | undefined, url: string): boolean {
  if (!role || !Object.hasOwn(home, role)) return false
  let path: string
  try {
    path = decodeURIComponent(url.split(/[?#]/)[0]).toLowerCase().replace(/\/+$/, '')
  } catch {
    return false
  }
  if (role === 'SystemAdmin' || path === '') return true
  path = path.replace(/^\/pod\//, '/dropship/')
  const matches = (prefix: string) => path === prefix || path.startsWith(prefix + '/')
  if (['/teams', '/dropship/trending'].some(matches)) return false
  if (['/staff-access', '/audit-logs', '/settings/notifications'].some(matches)) return role === 'TeamAdmin'
  if (['/users', '/analytics', '/reports', '/finance'].some(matches)) return role !== 'Employee'
  if (['/dropship/crawler', '/dropship/csv', '/dropship/csv-studio', '/dropship/ai', '/settings/ai', '/settings/crawlbot'].some(matches))
    return role !== 'Accountant'
  return true
}
