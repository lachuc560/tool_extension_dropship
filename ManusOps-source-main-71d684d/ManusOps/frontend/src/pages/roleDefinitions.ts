import type { User, UserRole } from '../types'

export const memberRoles = {
  SystemAdmin: {
    label: 'Quản trị hệ thống',
    badge: 'CHỦ HỆ THỐNG',
    grants: ['Tạo team, quản lý thành viên và kết nối cửa hàng', 'Xem cả POD và Dropship', 'Truy cập mọi chức năng và dữ liệu của tất cả team', 'Quản lý API key của Extension'],
    restriction: '',
  },
  TeamAdmin: {
    label: 'Quản trị team',
    badge: 'QUẢN TRỊ',
    grants: ['Quản lý thành viên và cửa hàng trong team', 'Quản lý listing, crawl và đơn hàng của team'],
    restriction: 'Phạm vi giới hạn trong team của mình',
  },
  Employee: {
    label: 'Nhân viên',
    badge: 'NHÂN VIÊN',
    grants: ['Làm việc trên cửa hàng được giao và dữ liệu của mình', 'Crawl sản phẩm, tạo listing và trả lời người mua'],
    restriction: 'Không xem tài chính hoặc báo cáo',
  },
  Accountant: {
    label: 'Kế toán',
    badge: 'TÀI CHÍNH',
    grants: ['Xem tài chính của team và nhập giá vốn', 'Xem báo cáo, hiệu suất và đối soát (settlement)'],
    restriction: 'Không thao tác đơn hàng, chat hoặc listing',
  },
} satisfies Record<UserRole, { label: string; badge: string; grants: string[]; restriction: string }>

export const roleIds = Object.keys(memberRoles) as UserRole[]

export function canManageMember(actor: User | null, member: User) {
  if (!actor || actor.id === member.id) return false
  return actor.role === 'SystemAdmin' || (actor.role === 'TeamAdmin' && !!actor.teamId
    && actor.teamId === member.teamId && member.role !== 'SystemAdmin')
}

