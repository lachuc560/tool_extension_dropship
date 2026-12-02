import { useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { TaskCard } from '../features/tasks/TaskCard'
import { TaskComposer } from '../features/tasks/TaskComposer'
import { TaskDetailDrawer } from '../features/tasks/TaskDetailDrawer'
import {
  TASK_DEPARTMENTS,
  TASK_PRIORITIES,
  TASK_STATUSES,
  deadlineMeta,
  isTaskClosed,
} from '../features/tasks/taskMeta'
import type { WorkTask } from '../types'
import '../features/tasks/tasks.css'
import './MyWorkPage.css'
import { Button, Card, EmptyState, ErrorBanner, Filters, KpiStrip, Page, PageHeader, SkeletonRows, Tabs } from '../ui'

type ViewMode = 'list' | 'board'
type Scope = 'all' | 'mine' | 'created' | 'unassigned'

const SCOPE_OPTIONS: { id: Scope; label: string }[] = [
  { id: 'all', label: 'Toàn bộ team' },
  { id: 'mine', label: 'Của tôi' },
  { id: 'created', label: 'Tôi đã giao' },
  { id: 'unassigned', label: 'Chưa phân công' },
]

export function MyWorkPage() {
  const { user } = useAuth()
  const [view, setView] = useState<ViewMode>('board')
  const [scope, setScope] = useState<Scope>('all')
  const [department, setDepartment] = useState('all')
  const [priority, setPriority] = useState('all')
  const [search, setSearch] = useState('')
  const [composerOpen, setComposerOpen] = useState(false)
  const [selectedTask, setSelectedTask] = useState<WorkTask | null>(null)

  const tasks = useQuery({
    queryKey: ['tasks', 'workspace'],
    queryFn: () => apiFetch<WorkTask[]>('/api/tasks'),
  })

  const filteredTasks = useMemo(() => {
    const needle = search.trim().toLocaleLowerCase('vi')
    return (tasks.data ?? []).filter((task) => {
      if (scope === 'mine' && task.assigneeUserId !== user?.id) return false
      if (scope === 'created' && task.createdByUserId !== user?.id) return false
      if (scope === 'unassigned' && task.assigneeUserId) return false
      if (department !== 'all' && task.department !== department) return false
      if (priority !== 'all' && task.priority !== priority) return false
      if (needle && ![task.title, task.description, task.linkedEntityReference, task.assigneeName]
        .some((value) => value?.toLocaleLowerCase('vi').includes(needle))) return false
      return true
    })
  }, [department, priority, scope, search, tasks.data, user?.id])

  const summary = useMemo(() => {
    const rows = tasks.data ?? []
    return {
      active: rows.filter((task) => !isTaskClosed(task)).length,
      overdue: rows.filter((task) => !isTaskClosed(task) && deadlineMeta(task.deadline).overdue).length,
      unassigned: rows.filter((task) => !isTaskClosed(task) && !task.assigneeUserId).length,
      done: rows.filter((task) => task.status === 'Done').length,
    }
  }, [tasks.data])

  return (
    <Page className="task-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Công việc' }]}
        title="Công việc"
        subtitle="Theo dõi bàn giao, người xử lý và kết quả giữa các nhóm hỗ trợ khách, xử lý đơn và tài nguyên."
        secondaryActions={
          <Tabs variant="segmented" className="task-view-tabs" ariaLabel="Chế độ xem" value={view} onChange={setView} items={[{ id: 'list', label: 'Danh sách', icon: 'menu' }, { id: 'board', label: 'Kanban', icon: 'dashboard' }]} />
        }
        primaryAction={<Button variant="primary" icon="plus" onClick={() => setComposerOpen(true)}>Tạo công việc</Button>}
      />

      <KpiStrip items={[
        { key: 'active', label: 'Đang mở', value: summary.active, icon: 'activity', iconTone: 'dark' },
        { key: 'overdue', label: 'Đã quá hạn', value: summary.overdue, tone: summary.overdue > 0 ? 'critical' : 'default', icon: 'clock', iconTone: 'sage' },
        { key: 'unassigned', label: 'Chưa phân công', value: summary.unassigned, tone: summary.unassigned > 0 ? 'warning' : 'default', icon: 'users', iconTone: 'dark' },
        { key: 'done', label: 'Đã hoàn thành', value: summary.done, tone: 'success', icon: 'check', iconTone: 'dark' },
      ]} />

      <Card className="task-workflow-strip">
        <div className="task-workflow-title">
          <span className="ui-icon-chip ui-icon-chip--sage" aria-hidden="true"><Icon name="activity" size={20} /></span>
          <div>
            <span className="section-kicker">Luồng phối hợp chuẩn</span>
            <h2 id="workflow-title">Bàn giao đúng người, nhận lại đúng kết quả</h2>
          </div>
        </div>
        <div className="task-flow-list">
          <div className="task-flow order-flow">
            <span className="task-flow-number">1</span>
            <span><small>Support ghi vấn đề đơn</small><strong>Support</strong></span><Icon name="arrow" size={14} />
            <span><small>Kiểm tra với xưởng</small><strong>Fulfillment</strong></span><Icon name="arrow" size={14} />
            <span><small>Gửi kết quả xử lý</small><strong>Support phản hồi khách</strong></span>
          </div>
          <div className="task-flow account-flow">
            <span className="task-flow-number">2</span>
            <span><small>Support nhận cảnh báo eBay</small><strong>Support</strong></span><Icon name="arrow" size={14} />
            <span><small>Kiểm tra lỗi tài khoản</small><strong>Tài Nguyên</strong></span><Icon name="arrow" size={14} />
            <span><small>Gửi nguyên nhân và cách xử lý</small><strong>Support theo dõi</strong></span>
          </div>
        </div>
      </Card>

      <Filters
        search={{ value: search, onChange: setSearch, placeholder: 'Tìm tiêu đề, đơn hàng hoặc người xử lý', label: 'Tìm công việc' }}
        trailing={<span>{filteredTasks.length} công việc</span>}
      >
        <Tabs variant="scope" className="task-scope" ariaLabel="Phạm vi" value={scope} onChange={setScope} items={SCOPE_OPTIONS} />
        <label className="task-filter-select"><span className="sr-only">Bộ phận</span><AppSelect compact value={department} onChange={(event) => setDepartment(event.target.value)}><option value="all">Tất cả bộ phận</option>{TASK_DEPARTMENTS.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}</AppSelect></label>
        <label className="task-filter-select"><span className="sr-only">Mức ưu tiên</span><AppSelect compact value={priority} onChange={(event) => setPriority(event.target.value)}><option value="all">Tất cả ưu tiên</option>{TASK_PRIORITIES.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}</AppSelect></label>
      </Filters>

      {tasks.isLoading ? <Card><SkeletonRows rows={6} thumb label="Đang tải công việc…" /></Card> : null}
      {tasks.isError ? <ErrorBanner message="Không thể tải danh sách công việc. Hãy thử tải lại trang." onRetry={() => tasks.refetch()} /> : null}
      {!tasks.isLoading && !tasks.isError && filteredTasks.length === 0 ? (
        <EmptyState
          icon="check"
          title="Không có công việc phù hợp"
          description="Thay đổi bộ lọc hoặc tạo một công việc bàn giao mới."
          action={<Button variant="secondary" icon="plus" onClick={() => setComposerOpen(true)}>Tạo công việc</Button>}
        />
      ) : null}

      {!tasks.isLoading && filteredTasks.length > 0 && view === 'board' ? (
        <div className="task-board">
          {TASK_STATUSES.map((column) => {
            const rows = filteredTasks.filter((task) => task.status === column.id)
            return (
              <section key={column.id} className={`task-column task-column-${column.id.toLowerCase()}`} aria-labelledby={`task-column-${column.id}`}>
                <header><span className="task-column-dot" /><h2 id={`task-column-${column.id}`}>{column.label}</h2><span>{rows.length}</span></header>
                <div className="task-column-list">
                  {rows.map((task) => <TaskCard key={task.id} task={task} onOpen={setSelectedTask} />)}
                  {rows.length === 0 ? <p className="task-column-empty">Chưa có công việc</p> : null}
                </div>
              </section>
            )
          })}
        </div>
      ) : null}

      {!tasks.isLoading && filteredTasks.length > 0 && view === 'list' ? (
        <section className="task-list-view" aria-label="Danh sách công việc">
          <header><span>Công việc</span><span>Hạn · ưu tiên · bộ phận</span><span>Người xử lý và nguồn</span></header>
          <div>{filteredTasks.map((task) => <TaskCard key={task.id} task={task} variant="row" onOpen={setSelectedTask} />)}</div>
        </section>
      ) : null}

      <TaskComposer open={composerOpen} onClose={() => setComposerOpen(false)} />
      <TaskDetailDrawer task={selectedTask} onClose={() => setSelectedTask(null)} />
    </Page>
  )
}
