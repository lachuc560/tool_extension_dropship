import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { InfoPanel } from '../components/InfoPanel'
import { initials, timeAgo } from '../lib/format'
import type { AuditLogPage } from '../types'
import type { Team, User } from '../types'
import { Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, Filters, Page, PageHeader, SkeletonRows, type TableColumn } from '../ui'
import './AuditLogsPage.css'

const entityLabels: Record<string, string> = {
  EbayAccount: 'Cửa hàng',
  EbayOrder: 'Đơn hàng',
  Listing: 'Listing',
  Product: 'Sản phẩm',
  Conversation: 'Hội thoại',
  WorkTask: 'Công việc',
  AlertRule: 'Quy tắc cảnh báo',
  CogsEntry: 'Giá vốn',
  SettlementTransaction: 'Settlement',
  User: 'Thành viên',
  Team: 'Team',
}

function absoluteTime(value: string): string {
  return new Intl.DateTimeFormat('vi-VN', {
    dateStyle: 'short',
    timeStyle: 'medium',
    timeZone: 'Asia/Ho_Chi_Minh',
  }).format(new Date(value))
}

type AuditRow = AuditLogPage['items'][number]

export function AuditLogsPage() {
  const { user } = useAuth()
  const [params, setParams] = useSearchParams()
  const search = params.get('q') ?? ''
  const entityType = params.get('entityType') ?? ''
  const userId = params.get('userId') ?? ''
  const teamId = user?.role === 'SystemAdmin' ? params.get('teamId') ?? '' : user?.teamId ?? ''

  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams'), enabled: user?.role === 'SystemAdmin' })
  const queryString = useMemo(() => {
    const query = new URLSearchParams({ pageSize: '200' })
    if (search.trim()) query.set('entityId', search.trim())
    if (entityType) query.set('entityType', entityType)
    if (userId) query.set('userId', userId)
    if (teamId) query.set('teamId', teamId)
    return query.toString()
  }, [search, entityType, userId, teamId])
  const logs = useQuery({
    queryKey: ['audit-logs', queryString],
    queryFn: () => apiFetch<AuditLogPage>(`/api/audit-logs?${queryString}`),
  })
  const rows = logs.data?.items ?? []

  function patch(next: Record<string, string>) {
    const updated = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value) updated.set(key, value)
      else updated.delete(key)
    }
    setParams(updated, { replace: true })
  }

  const columns: TableColumn<AuditRow>[] = [
    { key: 'time', label: 'Thời gian', sort: (row) => new Date(row.createdAt).getTime() },
    { key: 'actor', label: 'Người thực hiện', sort: (row) => row.actorName },
    { key: 'action', label: 'Hành động', sort: (row) => row.actionLabel },
    { key: 'entity', label: 'Đối tượng', sort: (row) => entityLabels[row.entityType] ?? row.entityType },
    { key: 'detail', label: 'Chi tiết' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Nhật ký hệ thống' }]}
        title="Nhật ký hệ thống"
        info={<InfoPanel title="Nhật ký dùng để làm gì?" sections={[
          { h: 'Truy vết thao tác', p: 'Xem ai đã đổi trạng thái đơn, sửa listing, phân công cửa hàng hoặc thay đổi quy tắc.' },
          { h: 'Phạm vi dữ liệu', p: 'Quản trị team chỉ thấy thao tác của team mình; quản trị hệ thống có thể chọn từng team.' },
          { h: 'Không thể chỉnh sửa', p: 'Nhật ký là dữ liệu chỉ đọc, phục vụ kiểm tra và đối chiếu nội bộ.' },
        ]} />}
        subtitle="Theo dõi người thực hiện, hành động, đối tượng và thời điểm của các thay đổi quan trọng."
      />

      <Card flush>
        <CardHeader icon="activity" iconTone="sage" title="Lịch sử thao tác" count={logs.data?.total ?? 0} />
        <Filters
          search={{ value: search, onChange: (value) => patch({ q: value }), placeholder: 'Tìm mã đối tượng…', label: 'Tìm nhật ký' }}
          trailing={<Button icon="refresh" onClick={() => logs.refetch()}>Làm mới</Button>}
        >
          {user?.role === 'SystemAdmin' ? (
            <label className="audit-filter-select">Team
              <AppSelect value={teamId} onChange={(event) => patch({ teamId: event.target.value })}>
                <option value="">Tất cả team</option>
                {teams.data?.map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
              </AppSelect>
            </label>
          ) : null}
          <label className="audit-filter-select">Người thực hiện
            <AppSelect value={userId} onChange={(event) => patch({ userId: event.target.value })}>
              <option value="">Tất cả thành viên</option>
              {users.data?.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
            </AppSelect>
          </label>
          <label className="audit-filter-select">Đối tượng
            <AppSelect value={entityType} onChange={(event) => patch({ entityType: event.target.value })}>
              <option value="">Tất cả đối tượng</option>
              {Object.entries(entityLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
            </AppSelect>
          </label>
        </Filters>

        {logs.isLoading ? <SkeletonRows rows={6} label="Đang tải nhật ký…" /> : null}
        {logs.isError ? <ErrorBanner message="Không tải được nhật ký." onRetry={() => logs.refetch()} /> : null}
        {!logs.isLoading && !logs.isError && rows.length === 0 ? (
          <EmptyState icon="activity" title="Không có bản ghi phù hợp" description="Thử bỏ bớt bộ lọc hoặc kiểm tra lại mã đối tượng." />
        ) : null}
        {rows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={rows}
            defaultPageSize={50}
            caption="Nhật ký hệ thống"
            renderRow={(row) => (
              <tr key={row.id}>
                <td><strong title={absoluteTime(row.createdAt)}>{timeAgo(row.createdAt)}</strong><span className="cell-sub">{absoluteTime(row.createdAt)}</span></td>
                <td><span className="cell-user"><span className="avatar-sm">{initials(row.actorName)}</span><strong>{row.actorName}</strong></span></td>
                <td><strong>{row.actionLabel}</strong><code className="audit-code">{row.action}</code></td>
                <td>{row.targetUrl ? <Link className="tlink" to={row.targetUrl}>{entityLabels[row.entityType] ?? row.entityType}</Link> : <strong>{entityLabels[row.entityType] ?? row.entityType}</strong>}<code className="audit-code">{row.entityId ?? '·'}</code></td>
                <td>{row.metadataJson ? <details className="audit-details"><summary>Xem thay đổi</summary><pre>{row.metadataJson}</pre></details> : <span className="dot-empty">·</span>}</td>
              </tr>
            )}
          />
        ) : null}
      </Card>
    </Page>
  )
}
