import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useAuth } from '../../auth/AuthContext'
import { HttpError, apiFetch } from '../../api/client'
import { AppSelect } from '../../components/AppSelect'
import { Drawer } from '../../components/Drawer'
import { Icon } from '../../components/Icon'
import { useToast } from '../../components/Toast'
import type { Team, User, WorkTask } from '../../types'
import { TASK_DEPARTMENTS, TASK_PRIORITIES, TASK_TYPES, toDateTimeLocal, typeLabel } from './taskMeta'
import './tasks.css'

export type TaskComposerPreset = {
  teamId?: string
  type?: WorkTask['type']
  department?: WorkTask['department']
  priority?: WorkTask['priority']
  title?: string
  description?: string
  deadline?: string | null
  linkedEntityType?: string
  linkedEntityId?: string
  linkedEntityReference?: string
  lockWorkflow?: boolean
}

type TaskComposerProps = {
  open: boolean
  onClose: () => void
  preset?: TaskComposerPreset
  onCreated?: (task: WorkTask) => void
}

export function TaskComposer({ open, onClose, preset, onCreated }: TaskComposerProps) {
  if (!open) return null
  const resetKey = [
    preset?.teamId,
    preset?.type,
    preset?.department,
    preset?.priority,
    preset?.title,
    preset?.description,
    preset?.deadline,
    preset?.linkedEntityId,
  ].join('|')
  return <TaskComposerPanel key={resetKey} open onClose={onClose} preset={preset} onCreated={onCreated} />
}

function TaskComposerPanel({ onClose, preset, onCreated }: TaskComposerProps) {
  const { user } = useAuth()
  const toast = useToast()
  const queryClient = useQueryClient()
  const titleRef = useRef<HTMLInputElement>(null)
  const initialType = preset?.type ?? 'Manual'
  const initialDepartment = preset?.department ?? TASK_TYPES.find((item) => item.id === initialType)?.department ?? 'General'
  const [teamId, setTeamId] = useState(preset?.teamId ?? user?.teamId ?? '')
  const [type, setType] = useState<WorkTask['type']>(initialType)
  const [department, setDepartment] = useState<WorkTask['department']>(initialDepartment)
  const [priority, setPriority] = useState<WorkTask['priority']>(preset?.priority ?? 'Normal')
  const [title, setTitle] = useState(preset?.title ?? '')
  const [description, setDescription] = useState(preset?.description ?? '')
  const [assigneeUserId, setAssigneeUserId] = useState('')
  const [deadline, setDeadline] = useState(toDateTimeLocal(preset?.deadline))
  const [inlineError, setInlineError] = useState('')
  const initial = { teamId: preset?.teamId ?? user?.teamId ?? '', type: initialType, department: initialDepartment, priority: preset?.priority ?? 'Normal', title: preset?.title ?? '', description: preset?.description ?? '', deadline: toDateTimeLocal(preset?.deadline) }
  const dirty = teamId !== initial.teamId || type !== initial.type || department !== initial.department || priority !== initial.priority
    || title !== initial.title || description !== initial.description || assigneeUserId !== '' || deadline !== initial.deadline

  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams') })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const soleTeamId = teams.data?.filter((team) => team.isActive).length === 1 ? teams.data.find((team) => team.isActive)?.id : undefined
  const effectiveTeamId = (user?.teamId ?? teamId) || soleTeamId
  const availableUsers = (users.data ?? []).filter((member) => member.isActive && (member.teamId === effectiveTeamId || member.role === 'SystemAdmin'))

  const createTask = useMutation({
    mutationFn: () => apiFetch<WorkTask>('/api/tasks', {
      method: 'POST',
      body: JSON.stringify({
        teamId: effectiveTeamId,
        type,
        department,
        priority,
        title,
        description,
        assigneeUserId: assigneeUserId || null,
        deadline: deadline ? new Date(deadline).toISOString() : null,
        linkedEntityType: preset?.linkedEntityType,
        linkedEntityId: preset?.linkedEntityId,
        linkedEntityReference: preset?.linkedEntityReference,
      }),
    }),
    onSuccess: async (task) => {
      toast.show('Đã tạo công việc và chuyển tới bộ phận nhận.')
      await queryClient.invalidateQueries({ queryKey: ['tasks'] })
      onCreated?.(task)
      onClose()
    },
    onError: (error) => {
      const message = error instanceof HttpError ? error.message : 'Chưa thể tạo công việc.'
      setInlineError(message)
      toast.show(message, 'error')
    },
  })

  const issueWorkflow = type === 'OrderIssue' || type === 'AccountIssue'
  const canSubmit = title.trim().length >= 3 && Boolean(effectiveTeamId) && (!issueWorkflow || description.trim().length >= 3)

  return (
    <Drawer
      open
      onClose={onClose}
      className="task-composer"
      kicker="Bàn giao nội bộ"
      title="Tạo công việc mới"
      description="Ghi đủ thông tin để bộ phận nhận có thể xử lý ngay."
      closeLabel="Đóng bảng tạo công việc"
      dirty={dirty}
      dirtyDescription="Công việc chưa được tạo. Đóng bây giờ sẽ mất nội dung đã nhập."
      busy={createTask.isPending}
      initialFocusRef={titleRef}
    >
      {({ requestClose }) => (
        <form className="task-form" onSubmit={(event) => { event.preventDefault(); setInlineError(''); createTask.mutate() }}>
          <fieldset className="task-workflow-fieldset" disabled={preset?.lockWorkflow}>
            <legend>Loại công việc</legend>
            <div className="task-workflow-options">
              {TASK_TYPES.map((item) => (
                <button
                  key={item.id}
                  type="button"
                  className={`task-workflow-option${type === item.id ? ' active' : ''}`}
                  aria-pressed={type === item.id}
                  onClick={() => { setType(item.id); setDepartment(item.department) }}
                >
                  <span className="task-workflow-icon"><Icon name={item.id === 'OrderIssue' ? 'orders' : item.id === 'AccountIssue' ? 'account' : 'check'} size={17} /></span>
                  <span><strong>{item.label}</strong><small>{item.description}</small></span>
                </button>
              ))}
            </div>
          </fieldset>

          {preset?.linkedEntityReference ? (
            <div className="task-source-callout">
              <Icon name={type === 'OrderIssue' ? 'orders' : 'mail'} size={16} />
              <span><small>Nguồn bàn giao</small><strong>{preset.linkedEntityReference}</strong></span>
            </div>
          ) : null}

          <label>Tiêu đề
            <input ref={titleRef} value={title} onChange={(event) => setTitle(event.target.value)} placeholder={type === 'OrderIssue' ? 'Ví dụ: Kiểm tra đơn chậm sản xuất' : type === 'AccountIssue' ? 'Ví dụ: Tài khoản bị giới hạn đăng bán' : 'Nội dung cần thực hiện'} maxLength={300} required />
          </label>

          <label>Nội dung bàn giao {issueWorkflow ? <span className="required-mark">Bắt buộc</span> : null}
            <textarea value={description} onChange={(event) => setDescription(event.target.value)} placeholder={type === 'OrderIssue' ? 'Mô tả vấn đề khách báo, tình trạng đơn và điều Fulfillment cần kiểm tra với xưởng.' : type === 'AccountIssue' ? 'Dán nội dung cảnh báo eBay, tài khoản liên quan và việc Tài Nguyên cần kiểm tra.' : 'Thêm bối cảnh, yêu cầu và kết quả mong đợi.'} maxLength={5000} required={issueWorkflow} />
            <small className="field-help">{description.length}/5000 ký tự</small>
          </label>

          <div className="task-form-grid">
            {!user?.teamId ? (
              <label>Không gian làm việc
                <AppSelect value={teamId || soleTeamId || ''} onChange={(event) => { setTeamId(event.target.value); setAssigneeUserId('') }} required>
                  <option value="">Chọn workspace</option>
                  {teams.data?.filter((team) => team.isActive).map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
                </AppSelect>
              </label>
            ) : null}
            <label>Bộ phận nhận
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
              <AppSelect value={assigneeUserId} onChange={(event) => setAssigneeUserId(event.target.value)} disabled={!effectiveTeamId}>
                <option value="">Đưa vào hàng chờ của bộ phận</option>
                {availableUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
              </AppSelect>
            </label>
            <label>Hạn xử lý
              <input type="datetime-local" value={deadline} onChange={(event) => setDeadline(event.target.value)} />
            </label>
          </div>

          {inlineError ? <div className="banner error" role="alert"><Icon name="alert" size={15} /> {inlineError}</div> : null}

          <div className="drawer-actions task-form-actions">
            <button type="button" className="btn secondary" onClick={requestClose}>Hủy</button>
            <button type="submit" className="btn accent" disabled={!canSubmit || createTask.isPending}>
              <Icon name="plus" size={15} /> {createTask.isPending ? 'Đang tạo...' : `Tạo ${typeLabel(type).toLowerCase()}`}
            </button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
