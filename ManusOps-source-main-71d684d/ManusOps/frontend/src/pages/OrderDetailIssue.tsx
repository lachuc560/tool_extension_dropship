import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { Drawer } from '../components/Drawer'
import { useToast } from '../components/Toast'
import { TASK_PRIORITIES, toDateTimeLocal } from '../features/tasks/taskMeta'
import { formatDateTime } from '../lib/catalog'
import { marketplaceStatus } from '../lib/orders'
import type { Order, User, WorkTask } from '../types'
import { Button } from '../ui'

/**
 * Báo vấn đề đơn cho Fulfillment trong vài giây (OD.8, Minsu 2026-09-29: "không chọn được vấn đề, UI UX phức tạp, tốn thời gian").
 * Chọn một vấn đề → ghi chú nếu cần → Gửi. Tiêu đề, bối cảnh đơn, ưu tiên, hạn tự điền; đổi ở "Tùy chọn".
 * Hộp tạo việc chung (TaskComposer) vẫn dùng cho Tin nhắn / Công việc.
 */
export const ORDER_ISSUES: { id: string; label: string; priority: WorkTask['priority']; hours: number | null; hint: string }[] = [
  { id: 'late', label: 'Giao chậm / khách hỏi hàng', priority: 'High', hours: 24, hint: 'Khách hỏi khi nào nhận, kiểm tra với xưởng / NCC.' },
  { id: 'address', label: 'Khách đổi địa chỉ', priority: 'Urgent', hours: 4, hint: 'Ghi địa chỉ mới khách gửi.' },
  { id: 'cancel', label: 'Khách muốn hủy đơn', priority: 'Urgent', hours: 4, hint: 'Chặn gửi hàng nếu chưa gửi.' },
  { id: 'stock', label: 'Hết hàng / NCC hủy', priority: 'Urgent', hours: 4, hint: 'Tìm nguồn khác hoặc báo khách.' },
  { id: 'damaged', label: 'Hàng lỗi / sai hàng', priority: 'High', hours: 24, hint: 'Khách báo lỗi gì, có ảnh không.' },
  { id: 'return', label: 'Trả hàng / hoàn tiền', priority: 'High', hours: 24, hint: 'Lý do, khách muốn hoàn hay đổi.' },
  { id: 'other', label: 'Vấn đề khác', priority: 'Normal', hours: null, hint: 'Mô tả vấn đề để Fulfillment xử lý.' },
]

/** Bối cảnh đơn tự ghi kèm để người nhận không phải mở lại đơn. */
function orderContext(order: Order, now: number): string {
  const line = order.lines[0]
  const tracking = order.lines.find((l) => l.trackingNumber)
  return [
    line ? `Sản phẩm: ${line.quantity}x ${line.title}${order.lines.length > 1 ? ` (+${order.lines.length - 1})` : ''}` : null,
    `Tình trạng eBay: ${marketplaceStatus(order, now).label}`,
    order.shipByDate && !tracking ? `Hạn gửi: ${formatDateTime(order.shipByDate)}` : null,
    tracking ? `Vận đơn: ${tracking.trackingNumber}${tracking.shippingCarrier ? ` (${tracking.shippingCarrier})` : ''}` : null,
  ].filter(Boolean).join('\n')
}

function defaultDeadline(order: Order, hours: number | null, now: number): string {
  const shipBy = order.shipByDate ? new Date(order.shipByDate).getTime() : null
  const byIssue = hours == null ? null : now + hours * 3_600_000
  // Lấy mốc sớm hơn giữa hạn theo vấn đề và hạn gửi (nếu chưa quá).
  const candidates = [byIssue, shipBy && shipBy > now ? shipBy : null].filter((v): v is number => v != null)
  return candidates.length ? toDateTimeLocal(new Date(Math.min(...candidates)).toISOString()) : ''
}

export function OrderDetailIssue({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  if (!open) return null
  return <IssuePanel order={order} onClose={onClose} />
}

function IssuePanel({ order, onClose }: { order: Order; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const firstRef = useRef<HTMLButtonElement>(null)
  const [openedAt] = useState(() => Date.now())
  const [issueId, setIssueId] = useState('')
  const [note, setNote] = useState('')
  const [priority, setPriority] = useState<WorkTask['priority']>('Normal')
  const [deadline, setDeadline] = useState('')
  const [assigneeUserId, setAssigneeUserId] = useState('')
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const team = (users.data ?? []).filter((u) => u.isActive && (u.teamId === order.teamId || u.role === 'SystemAdmin'))
  const issue = ORDER_ISSUES.find((i) => i.id === issueId)
  const needsNote = issueId === 'other'
  const canSubmit = Boolean(issue) && (!needsNote || note.trim().length >= 3)

  function pick(id: string) {
    const next = ORDER_ISSUES.find((i) => i.id === id)!
    setIssueId(id)
    setPriority(next.priority)
    setDeadline(defaultDeadline(order, next.hours, openedAt))
  }

  const create = useMutation({
    mutationFn: () => apiFetch<WorkTask>('/api/tasks', {
      method: 'POST',
      body: JSON.stringify({
        teamId: order.teamId,
        type: 'OrderIssue',
        department: 'Fulfillment',
        priority,
        title: `${issue!.label} · đơn #${order.ebayOrderId}`,
        description: [note.trim(), orderContext(order, openedAt)].filter(Boolean).join('\n\n'),
        assigneeUserId: assigneeUserId || null,
        deadline: deadline ? new Date(deadline).toISOString() : null,
        linkedEntityType: 'Order',
        linkedEntityId: order.id,
        linkedEntityReference: `Đơn #${order.ebayOrderId} · ${order.storeName || 'eBay'}`,
      }),
    }),
    onSuccess: async () => {
      toast.show('Đã gửi Fulfillment.')
      await queryClient.invalidateQueries({ queryKey: ['tasks'] })
      onClose()
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Chưa gửi được, thử lại.', 'error'),
  })

  const deadlineText = deadline ? formatDateTime(new Date(deadline).toISOString()) : 'không đặt hạn'
  const priorityText = TASK_PRIORITIES.find((p) => p.id === priority)?.label ?? priority
  const assigneeText = team.find((u) => u.id === assigneeUserId)?.displayName ?? 'hàng chờ Fulfillment'

  return (
    <Drawer
      open
      onClose={onClose}
      className="od-issue"
      kicker={`Đơn #${order.ebayOrderId}`}
      title="Báo vấn đề cho Fulfillment"
      closeLabel="Đóng"
      dirty={Boolean(issueId) || note.trim().length > 0}
      dirtyDescription="Vấn đề chưa được gửi. Đóng bây giờ sẽ mất nội dung đã chọn."
      busy={create.isPending}
      initialFocusRef={firstRef}
    >
      {({ requestClose }) => (
        <form className="od-issue__form" onSubmit={(event) => { event.preventDefault(); if (canSubmit) create.mutate() }}>
          <fieldset className="od-issue__choices">
            <legend>Vấn đề là gì?</legend>
            {ORDER_ISSUES.map((item, index) => (
              <button key={item.id} ref={index === 0 ? firstRef : undefined} type="button" role="radio" aria-checked={issueId === item.id}
                className={`od-issue__choice${issueId === item.id ? ' is-on' : ''}`} onClick={() => pick(item.id)}>
                {item.label}
              </button>
            ))}
          </fieldset>

          <label className="od-issue__note">{needsNote ? 'Mô tả vấn đề' : 'Ghi chú (tùy chọn)'}
            <textarea value={note} onChange={(event) => setNote(event.target.value)} rows={3} maxLength={4000}
              placeholder={issue?.hint ?? 'Chọn vấn đề ở trên, ghi thêm nếu cần.'} />
            <small>Thông tin đơn (sản phẩm, tình trạng eBay, hạn gửi / vận đơn) tự gửi kèm.</small>
          </label>

          {issue ? (
            <details className="od-issue__more">
              <summary>Gửi <strong>{assigneeText}</strong> · ưu tiên <strong>{priorityText}</strong> · hạn <strong>{deadlineText}</strong> — đổi</summary>
              <div className="od-issue__grid">
                <label>Người xử lý
                  <AppSelect fullWidth value={assigneeUserId} onChange={(event) => setAssigneeUserId(event.target.value)}>
                    <option value="">Hàng chờ Fulfillment</option>
                    {team.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
                  </AppSelect>
                </label>
                <label>Mức ưu tiên
                  <AppSelect fullWidth value={priority} onChange={(event) => setPriority(event.target.value as WorkTask['priority'])}>
                    {TASK_PRIORITIES.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
                  </AppSelect>
                </label>
                <label>Hạn xử lý
                  <input type="datetime-local" value={deadline} onChange={(event) => setDeadline(event.target.value)} />
                </label>
              </div>
            </details>
          ) : null}

          <div className="drawer-actions od-issue__actions">
            <Button onClick={requestClose}>Hủy</Button>
            <Button type="submit" variant="primary" icon="arrow" disabled={!canSubmit} loading={create.isPending}>
              {issue ? 'Gửi Fulfillment' : 'Chọn vấn đề để gửi'}
            </Button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
