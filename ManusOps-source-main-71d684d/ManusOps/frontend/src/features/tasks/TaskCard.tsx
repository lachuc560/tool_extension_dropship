import { Link } from 'react-router-dom'
import { Icon } from '../../components/Icon'
import type { WorkTask } from '../../types'
import {
  deadlineMeta,
  departmentLabel,
  priorityLabel,
  taskEntityHref,
  typeLabel,
} from './taskMeta'

type TaskCardProps = {
  task: WorkTask
  variant?: 'card' | 'row'
  onOpen: (task: WorkTask) => void
}

function avatarText(name?: string | null): string {
  if (!name) return '?'
  return name.trim().split(/\s+/).slice(-2).map((part) => part[0]).join('').toUpperCase()
}

export function TaskCard({ task, variant = 'card', onOpen }: TaskCardProps) {
  const due = deadlineMeta(task.deadline)
  const href = taskEntityHref(task)

  return (
    <article className={`task-item task-item-${variant} priority-${task.priority.toLowerCase()}`}>
      <button type="button" className="task-item-main" onClick={() => onOpen(task)} aria-label={`Mở công việc: ${task.title}`}>
        <span className={`task-kind task-kind-${task.type.toLowerCase()}`}>
          <Icon name={task.type === 'OrderIssue' ? 'orders' : task.type === 'AccountIssue' ? 'account' : 'check'} size={15} />
        </span>
        <span className="task-item-copy">
          <span className="task-item-title">{task.title}</span>
          {variant === 'row' && task.description ? <span className="task-item-description">{task.description}</span> : null}
          <span className="task-item-meta">
            <span className={`task-deadline ${due.className}`}><Icon name="activity" size={12} />{due.label}</span>
            <span className={`task-priority task-priority-${task.priority.toLowerCase()}`}>{priorityLabel(task.priority)}</span>
            <span>{departmentLabel(task.department)}</span>
          </span>
        </span>
      </button>

      <footer className="task-item-footer">
        <span className="task-assignee" title={task.assigneeName ?? 'Chưa có người nhận'}>
          <span className="task-avatar">{avatarText(task.assigneeName)}</span>
          <span>{task.assigneeName ?? 'Chưa phân công'}</span>
        </span>
        {href && task.linkedEntityReference ? (
          <Link className="task-source-link" to={href} title={task.linkedEntityReference}>
            <Icon name="arrow" size={12} /> {task.linkedEntityReference}
          </Link>
        ) : <span className="task-type-label">{typeLabel(task.type)}</span>}
      </footer>
    </article>
  )
}
