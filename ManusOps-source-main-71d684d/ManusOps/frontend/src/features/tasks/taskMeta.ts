import type { WorkTask } from '../../types'

export const TASK_STATUSES: { id: WorkTask['status']; label: string; shortLabel: string }[] = [
  { id: 'Open', label: 'Chưa bắt đầu', shortLabel: 'Mới' },
  { id: 'InProgress', label: 'Đang xử lý', shortLabel: 'Đang làm' },
  { id: 'Waiting', label: 'Chờ phản hồi', shortLabel: 'Đang chờ' },
  { id: 'Done', label: 'Hoàn thành', shortLabel: 'Xong' },
]

export const TASK_DEPARTMENTS: { id: WorkTask['department']; label: string; description: string }[] = [
  { id: 'General', label: 'Công việc chung', description: 'Không thuộc quy trình chuyên biệt' },
  { id: 'Support', label: 'Support', description: 'Chăm sóc khách hàng và theo dõi phản hồi' },
  { id: 'Fulfillment', label: 'Fulfillment', description: 'Kiểm tra đơn với xưởng và xử lý sản xuất' },
  { id: 'Resources', label: 'Tài Nguyên', description: 'Kiểm tra tài khoản, giới hạn và lỗi eBay' },
]

export const TASK_PRIORITIES: { id: WorkTask['priority']; label: string }[] = [
  { id: 'Low', label: 'Thấp' },
  { id: 'Normal', label: 'Bình thường' },
  { id: 'High', label: 'Cao' },
  { id: 'Urgent', label: 'Khẩn cấp' },
]

export const TASK_TYPES: { id: WorkTask['type']; label: string; department: WorkTask['department']; description: string }[] = [
  { id: 'Manual', label: 'Công việc chung', department: 'General', description: 'Tạo việc nội bộ theo nhu cầu' },
  { id: 'OrderIssue', label: 'Vấn đề đơn hàng', department: 'Fulfillment', description: 'Support bàn giao để kiểm tra với xưởng' },
  { id: 'AccountIssue', label: 'Vấn đề tài khoản', department: 'Resources', description: 'Support bàn giao lỗi tài khoản eBay' },
]

export function statusLabel(status: WorkTask['status']): string {
  if (status === 'Cancelled') return 'Đã hủy'
  return TASK_STATUSES.find((item) => item.id === status)?.label ?? status
}

export function departmentLabel(department: WorkTask['department']): string {
  return TASK_DEPARTMENTS.find((item) => item.id === department)?.label ?? department
}

export function priorityLabel(priority: WorkTask['priority']): string {
  return TASK_PRIORITIES.find((item) => item.id === priority)?.label ?? priority
}

export function typeLabel(type: WorkTask['type']): string {
  return TASK_TYPES.find((item) => item.id === type)?.label ?? 'Công việc'
}

export function deadlineMeta(deadline?: string | null): { label: string; className: string; overdue: boolean } {
  if (!deadline) return { label: 'Không có hạn', className: 'task-deadline-neutral', overdue: false }
  const due = new Date(deadline)
  const diffHours = (due.getTime() - Date.now()) / 3_600_000
  if (diffHours < 0) {
    const value = Math.abs(diffHours) < 24 ? `${Math.max(1, Math.round(Math.abs(diffHours)))} giờ` : `${Math.ceil(Math.abs(diffHours) / 24)} ngày`
    return { label: `Trễ ${value}`, className: 'task-deadline-late', overdue: true }
  }
  if (diffHours < 24) return { label: `Còn ${Math.max(1, Math.round(diffHours))} giờ`, className: 'task-deadline-soon', overdue: false }
  if (diffHours < 24 * 7) return { label: `Còn ${Math.ceil(diffHours / 24)} ngày`, className: 'task-deadline-week', overdue: false }
  return {
    label: due.toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: due.getFullYear() !== new Date().getFullYear() ? 'numeric' : undefined }),
    className: 'task-deadline-neutral',
    overdue: false,
  }
}

export function taskEntityHref(task: WorkTask): string | null {
  if (!task.linkedEntityId) return null
  if (task.linkedEntityType === 'Order') return `/orders/${task.linkedEntityId}`
  if (task.linkedEntityType === 'Conversation') return `/inbox?conversation=${task.linkedEntityId}`
  if (task.linkedEntityType === 'EbayAccount') return `/stores?account=${task.linkedEntityId}`
  return null
}

export function toDateTimeLocal(value?: string | null): string {
  if (!value) return ''
  const date = new Date(value)
  const offset = date.getTimezoneOffset() * 60_000
  return new Date(date.getTime() - offset).toISOString().slice(0, 16)
}

export function isTaskClosed(task: WorkTask): boolean {
  return task.status === 'Done' || task.status === 'Cancelled'
}
