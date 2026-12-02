import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { initials } from '../lib/format'
import type { Team, User } from '../types'
import { Badge, Card, CardHeader, DataTable, EmptyState, ErrorBanner, LinkButton, Page, PageHeader, SkeletonRows, type TableColumn } from '../ui'
import { MemberRoleCards, MemberRoleEditor } from './MemberRoles'
import { memberRoles } from './roleDefinitions'

export function StaffAccessPage() {
  const { user } = useAuth()
  const systemAdmin = user?.role === 'SystemAdmin'
  const manager = systemAdmin || (user?.role === 'TeamAdmin' && !!user.teamId)
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users'), enabled: manager })
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams'), enabled: manager })
  if (!manager) return <Page><EmptyState title="Trang này dành cho quản trị viên" /></Page>

  const rows = (users.data ?? []).filter(member => systemAdmin || (user?.teamId === member.teamId && member.role !== 'SystemAdmin'))
  const teamName = (member: User) => teams.data?.find(team => team.id === member.teamId)?.name
    ?? (member.role === 'SystemAdmin' ? 'Toàn hệ thống' : '—')
  const columns: TableColumn<User>[] = [
    { key: 'member', label: 'Thành viên', sort: member => member.displayName },
    { key: 'team', label: 'Team', sort: teamName },
    { key: 'role', label: 'Vai trò', sort: member => memberRoles[member.role].label },
    { key: 'status', label: 'Trạng thái', sort: member => member.isActive ? 1 : 0 },
  ]

  return <Page>
    <PageHeader title="Nhân sự & Phân quyền"
      breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Nhân sự & Phân quyền' }]}
      subtitle={systemAdmin ? 'Gán một vai trò cho từng thành viên trên toàn hệ thống.' : 'Gán một vai trò cho từng thành viên trong team của bạn.'} />
    <MemberRoleCards />
    <Card flush>
      <CardHeader icon="users" title="Nhân sự & vai trò" count={users.isSuccess ? rows.length : undefined}
        description="Chọn vai trò trên dòng của thành viên cần thay đổi. Thành viên đăng nhập lại để dùng quyền mới."
        actions={<LinkButton size="sm" to="/users">Quản lý thành viên</LinkButton>} />
      {users.isLoading && <SkeletonRows rows={4} label="Đang tải nhân sự…" />}
      {users.isError && <ErrorBanner message="Không thể tải danh sách nhân sự." onRetry={() => users.refetch()} />}
      {teams.isError && <ErrorBanner message="Không thể tải danh sách team." onRetry={() => teams.refetch()} />}
      {users.isSuccess && !rows.length && <EmptyState icon="users" title="Chưa có nhân sự trong phạm vi của bạn" />}
      {rows.length > 0 && <DataTable columns={columns} rows={rows} caption="Vai trò của từng thành viên" renderRow={member =>
        <tr key={member.id}>
          <td><div className="cell-user">
            <span className="avatar">{initials(member.displayName)}</span>
            <div><strong>{member.displayName}</strong><span className="cell-sub">{member.email}</span></div>
          </div></td>
          <td>{teamName(member)}</td>
          <td><MemberRoleEditor member={member} teams={teams.data ?? []} /></td>
          <td><Badge tone={member.isActive ? 'success' : 'default'}>{member.isActive ? 'Đang hoạt động' : 'Đã tắt'}</Badge></td>
        </tr>} />}
    </Card>
  </Page>
}
