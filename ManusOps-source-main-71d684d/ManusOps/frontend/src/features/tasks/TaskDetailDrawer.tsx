import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../../api/client'
import { AppSelect } from '../../components/AppSelect'
import { Drawer } from '../../components/Drawer'
import { Icon } from '../../components/Icon'
import { useToast } from '../../components/Toast'
import type { User, WorkTask } from '../../types'
import {
  TASK_DEPARTMENTS,
  TASK_PRIORITIES,
  TASK_STATUSES,
  departmentLabel,
  priorityLabel,
  statusLabel,
  taskEntityHref,
  toDateTimeLocal,
  typeLabel,
} from './taskMeta'

type Props = {
  task: WorkTask | null
  onClose: () => void
}

export function TaskDetailDrawer({ task, onClose }: Props) {
  if (!task) return null
  return <TaskDetailPanel key={task.id} task={task} onClose={onClose} />
}

function TaskDetailPanel({ task, onClose }: { task: WorkTask; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<WorkTask['status']>(task.status)
  const [department, setDepartment] = useState<WorkTask['department']>(task.department)
  const [priority, setPriority] = useState<WorkTask['priority']>(task.priority)
  const [assigneeUserId, setAssigneeUserId] = useState(task.assigneeUserId ?? '')
  const [deadline, setDeadline] = useState(toDateTimeLocal(task.deadline))
  const [description, setDescription] = useState(task.description ?? '')
  const [resultNote, setResultNote] = useState(task.resultNote ?? '')
  const [inlineError, setInlineError] = useState('')
  const dirty = status !== task.status || department !== task.department || priority !== task.priority
    || assigneeUserId !== (task.assigneeUserId ?? '') || deadline !== toDateTimeLocal(task.deadline)
    || description !== (task.description ?? '') || resultNote !== (task.resultNote ?? '')

  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const availableUsers = (users.data ?? []).filter((member) => member.isActive && (member.teamId === task.teamId || member.role === 'SystemAdmin'))

  const updateTask = useMutation({
    mutationFn: () => apiFetch<WorkTask>(`/api/tasks/${task.id}`, {
      method: 'PUT',
      body: JSON.stringify({
        status,
        department,
        priority,
        assigneeUserId: assigneeUserId || undefined,
        clearAssignee: !assigneeUserId,
        deadline: deadline ? new Date(deadline).toISOString() : undefined,
        clearDeadline: !deadline,
        description,
        resultNote,
      }),
    }),
    onSuccess: async (updated) => {
      toast.show(updated.status === 'Done' ? 'Đã hoàn thành và trả kết quả cho Support.' : 'Đã cập nhật công việc.')
      await queryClient.invalidateQueries({ queryKey: ['tasks'] })
      onClose()
    },
    onError: (error) => {
      const message = error instanceof HttpError ? error.message : 'Chưa thể cập nhật công việc.'
      setInlineError(message)
      toast.show(message, 'error')
    },
  })

  const sourceHref = taskEntityHref(task)
  const needsResult = task.type === 'OrderIssue' || task.type === 'AccountIssue'

  return (
    <Drawer
      open
      onClose={onClose}
      className="task-detail-drawer"
      kicker={typeLabel(task.type)}
      title={task.title}
      description={`Tạo bởi ${task.createdByName ?? 'hệ thống'} · ${task.teamName ?? 'Workspace'}`}
      closeLabel="Đóng chi tiết công việc"
      dirty={dirty}
      busy={updateTask.isPending}
    >
      {({ requestClose }) => (
        <form className="task-form task-detail-form" onSubmit={(event) => { event.preventDefault(); setInlineError(''); updateTask.mutate() }}>
          <div className="task-detail-summary">
            <span><small>Trạng thái hiện tại</small><strong>{statusLabel(task.status)}</strong></span>
            <span><small>Bộ phận nhận</small><strong>{departmentLabel(task.department)}</strong></span>
            <span><small>Ưu tiên</small><strong>{priorityLabel(task.priority)}</strong></span>
          </div>

          {sourceHref && task.linkedEntityReference ? (
            <Link className="task-source-callout task-source-callout-link" to={sourceHref}>
              <Icon name={task.type === 'OrderIssue' ? 'orders' : 'mail'} size={16} />
              <span><small>Mở dữ liệu gốc</small><strong>{task.linkedEntityReference}</strong></span>
              <Icon name="arrow" size={14} />
            </Link>
          ) : null}

          <label>Nội dung bàn giao
            <textarea value={description} onChange={(event) => setDescription(event.target.value)} maxLength={5000} placeholder="Mô tả bối cảnh và yêu cầu cần xử lý." />
          </label>

          <div className="task-form-grid">
            <label>Trạng thái
              <AppSelect value={status} onChange={(event) => setStatus(event.target.value as WorkTask['status'])}>
                {TASK_STATUSES.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
                <option value="Cancelled">Đã hủy</option>
              </AppSelect>
            </label>
            <label>Bộ phận xử lý
              <AppSelect value={department} onChange={(event) => setDepartment(event.target.value as WorkTask['department'])}>
                {TASK_DEPARTMENTS.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
              </AppSelect>
            </label>
            <label>Mức ưu tiên
              <AppSelect value={priority} onChange={(event) => setPriority(event.target.value as WorkTask['priority'])}>
                {TASK_PRIORITIES.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
              </AppSelect>
            </label>
            <label>Người xử lý
              <AppSelect value={assigneeUserId} onChange={(event) => setAssigneeUserId(event.target.value)}>
                <option value="">Chưa phân công</option>
                {availableUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
              </AppSelect>
            </label>
            <label>Hạn xử lý
              <input type="datetime-local" value={deadline} onChange={(event) => setDeadline(event.target.value)} />
            </label>
          </div>

          {needsResult ? (
            <label className={`task-result-field${status === 'Done' ? ' required' : ''}`}>
              Kết quả trả cho Support {status === 'Done' ? <span className="required-mark">Bắt buộc</span> : null}
              <textarea value={resultNote} onChange={(event) => setResultNote(event.target.value)} maxLength={5000} required={status === 'Done'} placeholder={task.type === 'OrderIssue' ? 'Ghi kết quả xưởng phản hồi, phương án xử lý và thời gian dự kiến.' : 'Ghi nguyên nhân, cách xử lý và trạng thái tài khoản sau kiểm tra.'} />
              <small className="field-help">Support sẽ dùng nội dung này để phản hồi khách hoặc tiếp tục theo dõi.</small>
            </label>
          ) : null}

          {inlineError ? <div className="banner error" role="alert"><Icon name="alert" size={15} /> {inlineError}</div> : null}

          <div className="drawer-actions task-form-actions">
            <button type="button" className="btn secondary" onClick={requestClose}>Đóng</button>
            <button type="submit" className="btn accent" disabled={updateTask.isPending || (status === 'Done' && needsResult && resultNote.trim().length < 3)}>
              <Icon name="check" size={15} /> {updateTask.isPending ? 'Đang lưu...' : status === 'Done' ? 'Hoàn thành và trả kết quả' : 'Lưu thay đổi'}
            </button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
