import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { MemberRoleCards, MemberRoleEditor } from './MemberRoles'
import { canManageMember, memberRoles, roleIds } from './roleDefinitions'
import { InfoPanel } from '../components/InfoPanel'
import { useToast } from '../components/Toast'
import { initials, money, timeAgo } from '../lib/format'
import type { EbayAccount, StaffPerformance, StaffPerformanceReport, Team, User, UserRole } from '../types'
import { Badge, Button, Card, CardHeader, DataTable, EmptyState, ErrorBanner, Page, PageHeader, SkeletonRows, Tabs, type BadgeTone, type TableColumn, type TabItem } from '../ui'
import './UsersPage.css'

type SettingsTab = 'users' | 'teams' | 'notifications' | 'settings'

function statusTone(active: boolean): BadgeTone {
  return active ? 'success' : 'default'
}

export function UsersPage() {
  const { user } = useAuth()
  const toast = useToast()
  const queryClient = useQueryClient()
  const canCreate = user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin'
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams') })
  const staff = useQuery({
    queryKey: ['staff-performance'],
    queryFn: () => apiFetch<StaffPerformanceReport>('/api/analytics/staff?days=30'),
    enabled: user?.role !== 'Employee',
  })
  // UI-10: đếm shop được gán per thành viên (từ assignments trong /api/ebay-accounts)
  const accounts = useQuery({ queryKey: ['ebay-accounts'], queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts') })
  const shopCountByUser = new Map<string, number>()
  for (const account of accounts.data ?? []) {
    for (const member of account.assignedUsers) {
      shopCountByUser.set(member.id, (shopCountByUser.get(member.id) ?? 0) + 1)
    }
  }
  const updateUser = useMutation({
    mutationFn: ({ id, patch }: { id: string; patch: Record<string, unknown> }) =>
      apiFetch<User>(`/api/users/${id}`, { method: 'PUT', body: JSON.stringify(patch) }),
    onSuccess: async (row) => {
      toast.show(`Đã cập nhật ${row.displayName}.`)
      await queryClient.invalidateQueries({ queryKey: ['users'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật thành viên.', 'error'),
  })
  const [email, setEmail] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [password, setPassword] = useState('')
  const [role, setRole] = useState<UserRole>('Employee')
  const [teamId, setTeamId] = useState(user?.teamId ?? '')
  const [showCreate, setShowCreate] = useState(false)

  const effectiveTeam = user?.role === 'TeamAdmin' ? user.teamId : teamId
  const createUser = useMutation({
    mutationFn: () => apiFetch<User>('/api/users', {
      method: 'POST',
      body: JSON.stringify({
        email,
        displayName,
        password,
        role,
        teamId: role === 'SystemAdmin' ? null : effectiveTeam || null,
      }),
    }),
    onSuccess: async () => {
      setEmail('')
      setDisplayName('')
      setPassword('')
      setShowCreate(false)
      toast.show('Đã tạo thành viên.')
      await queryClient.invalidateQueries({ queryKey: ['users'] })
      await queryClient.invalidateQueries({ queryKey: ['teams'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể tạo thành viên.', 'error')
    },
  })

  const rows = users.data ?? []
  const teamName = (id: string | null) => teams.data?.find((team) => team.id === id)?.name ?? null

  const tabs: TabItem<SettingsTab>[] = [
    { id: 'users', label: 'Thành viên', to: '/users' },
    ...(canCreate ? [{ id: 'teams' as const, label: 'Team', to: '/teams' }] : []),
    ...(canCreate ? [{ id: 'notifications' as const, label: 'Cảnh báo', to: '/settings/notifications' }] : []),
    { id: 'settings', label: 'Cài đặt chung', to: '/settings' },
  ]

  const columns: TableColumn<User>[] = [
    { key: 'name', label: 'Thành viên', sort: (m) => m.displayName },
    { key: 'role', label: 'Vai trò', sort: (m) => memberRoles[m.role].label },
    { key: 'team', label: 'Team', sort: (m) => teamName(m.teamId) ?? '' },
    { key: 'shops', label: 'Cửa hàng được giao', align: 'right', sort: (m) => shopCountByUser.get(m.id) ?? 0 },
    { key: 'active', label: 'Trạng thái', sort: (m) => (m.isActive ? 'Đang hoạt động' : 'Đã tắt') },
    { key: 'seen', label: 'Đăng nhập gần nhất', sort: (m) => m.lastLoginAt ?? null },
    { key: 'actions', label: '' },
  ]

  const staffColumns: TableColumn<StaffPerformance>[] = [
    { key: 'name', label: 'Thành viên', sort: (r) => r.name },
    { key: 'listings', label: 'Listing đã tạo', align: 'right', sort: (r) => r.listingsCreated },
    { key: 'listingOrders', label: 'Đơn từ listing của mình', align: 'right', sort: (r) => r.listingOrders },
    { key: 'listingRevenue', label: 'Doanh thu listing của mình', align: 'right', sort: (r) => r.listingRevenue },
    { key: 'assigned', label: 'Đơn được giao', align: 'right', sort: (r) => r.ordersAssigned },
    { key: 'shipped', label: 'Đã gửi', align: 'right', sort: (r) => r.ordersShipped },
    { key: 'process', label: 'Xử lý TB (giờ)', align: 'right', sort: (r) => r.avgProcessHours ?? null },
    { key: 'chats', label: 'Tin đã trả lời', align: 'right', sort: (r) => r.chatsReplied },
    { key: 'reply', label: 'Phản hồi TB (giờ)', align: 'right', sort: (r) => r.avgReplyHours ?? null },
    { key: 'revenue', label: 'Doanh thu cửa hàng được giao', align: 'right', sort: (r) => r.revenueManaged },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Thành viên' }]}
        title="Thành viên"
        info={<InfoPanel title="Hướng dẫn phân quyền" sections={[
          { h: 'Bốn vai trò', p: 'Quản trị hệ thống xem toàn bộ dữ liệu. Quản trị team quản lý thành viên và cửa hàng trong team. Nhân viên chỉ làm việc trên cửa hàng được giao và không xem tài chính. Kế toán xem toàn team, nhập giá vốn nhưng không thao tác đơn hàng hoặc tin nhắn.' },
          { h: 'Quyền được kiểm soát thật', p: 'Máy chủ kiểm tra quyền ở từng API, không chỉ ẩn nút trên giao diện.' },
          { h: 'Hiệu suất 30 ngày', p: 'Bảng hiệu suất dùng số liệu thực về đơn được giao, đơn đã gửi, tin nhắn phản hồi và thời gian phản hồi. Số cửa hàng được tính theo phân công thực tế.' },
          { h: 'Ghi công theo người làm listing', p: 'Đơn được tính cho người tạo listing, nối qua mã item eBay hoặc SKU, không theo cửa hàng được giao. Đơn của listing đăng ngoài app không có người làm nên được đếm riêng.' },
        ]} />}
        subtitle={user?.role === 'SystemAdmin' ? 'Quản lý thành viên và xem hiệu suất của tất cả team.' : 'Thành viên và hiệu suất trong team của bạn.'}
        primaryAction={canCreate ? (
          <Button variant="primary" icon="plus" onClick={() => setShowCreate((value) => !value)}>
            {showCreate ? 'Đóng biểu mẫu' : 'Tạo thành viên'}
          </Button>
        ) : null}
      />
      <Tabs items={tabs} value="users" onChange={() => {}} ariaLabel="Chuyển mục cài đặt" variant="segmented" className="settings-subnav" />

      <MemberRoleCards />

      {canCreate && showCreate ? (
        <Card>
          <CardHeader icon="users" title="Tạo thành viên" description="Mật khẩu phải có ít nhất 10 ký tự và không hiển thị lại sau khi tạo." />
          <form className="users-create-form" onSubmit={(event: FormEvent) => { event.preventDefault(); createUser.mutate() }}>
            <label>Tên hiển thị<input value={displayName} onChange={(event) => setDisplayName(event.target.value)} required /></label>
            <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
            <label>Mật khẩu<input type="password" value={password} onChange={(event) => setPassword(event.target.value)} minLength={10} required /></label>
            <label>Vai trò
              <AppSelect value={role} onChange={(event) => setRole(event.target.value as UserRole)}>
                {roleIds.filter(id => id !== 'SystemAdmin' || user?.role === 'SystemAdmin')
                  .map(id => <option key={id} value={id}>{memberRoles[id].label}</option>)}
              </AppSelect>
            </label>
            {role !== 'SystemAdmin' ? (
              <label>Team
                <AppSelect value={effectiveTeam} onChange={(event) => setTeamId(event.target.value)} disabled={user?.role === 'TeamAdmin'} required>
                  <option value="">Chọn team</option>
                  {teams.data?.filter(team => team.isActive).map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
                </AppSelect>
              </label>
            ) : null}
            <div className="users-create-form__submit"><Button type="submit" variant="secondary" disabled={createUser.isPending || (role !== 'SystemAdmin' && !effectiveTeam)}>{createUser.isPending ? 'Đang tạo…' : 'Tạo thành viên'}</Button></div>
          </form>
        </Card>
      ) : null}

      <Card flush>
        <CardHeader icon="users" title="Thành viên trong phạm vi" count={rows.length} />
        {users.isLoading ? <SkeletonRows rows={5} label="Đang tải thành viên…" /> : null}
        {users.isError ? <ErrorBanner message="Không thể tải thành viên." onRetry={() => users.refetch()} /> : null}
        {!users.isLoading && !users.isError && rows.length === 0 ? <EmptyState icon="users" title="Chưa có thành viên trong phạm vi của bạn" /> : null}
        {rows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={rows}
            caption="Thành viên trong phạm vi"
            renderRow={(member) => (
              <tr key={member.id}>
                <td>
                  <div className="cell-user">
                    <span className="avatar">{initials(member.displayName)}</span>
                    <div>
                      <strong>{member.displayName}</strong>
                      <span className="cell-sub">{member.email}</span>
                    </div>
                  </div>
                </td>
                <td><MemberRoleEditor member={member} teams={teams.data ?? []} /></td>
                <td>{teamName(member.teamId) ?? <span className="dot-empty">·</span>}</td>
                <td className="align-r tnum">{(shopCountByUser.get(member.id) ?? 0) > 0 ? shopCountByUser.get(member.id) : <span className="dot-empty">·</span>}</td>
                <td><Badge tone={statusTone(member.isActive)}>{member.isActive ? 'Đang hoạt động' : 'Đã tắt'}</Badge></td>
                <td><span className="cell-sub">{member.lastLoginAt ? timeAgo(member.lastLoginAt) : 'Chưa đăng nhập'}</span></td>
                <td className="table-actions">
                  {canManageMember(user, member) ? (
                      <Button
                        variant="plain"
                        disabled={updateUser.isPending}
                        onClick={() => updateUser.mutate({ id: member.id, patch: { isActive: !member.isActive } })}
                      >
                        {member.isActive ? 'Tạm ngưng' : 'Kích hoạt'}
                      </Button>
                  ) : null}
                </td>
              </tr>
            )}
          />
        ) : null}
      </Card>

      {user?.role !== 'Employee' ? (
        <Card flush>
          <CardHeader icon="activity" iconTone="sage" title="Hiệu suất nhân viên" description="30 ngày · đơn tính cho người làm listing; dữ liệu từ nhật ký, tin nhắn và đơn hàng" />
          {staff.isLoading ? <SkeletonRows rows={4} label="Đang tính hiệu suất…" /> : null}
          {staff.isError ? <ErrorBanner message="Không thể tải dữ liệu hiệu suất." onRetry={() => staff.refetch()} /> : null}
          {staff.data && staff.data.unattributedOrders > 0 ? (
            <p className="staff-coverage" role="note">
              {staff.data.unattributedOrders}/{staff.data.orders} đơn ({money(staff.data.unattributedRevenue)}) chưa rõ người làm: listing đăng ngoài app hoặc chưa nối được mã item / SKU.
            </p>
          ) : null}
          {staff.data && staff.data.rows.length > 0 ? (
            <DataTable
              columns={staffColumns}
              rows={staff.data.rows}
              caption="Hiệu suất nhân viên 30 ngày"
              renderRow={(row) => (
                <tr key={row.userId}>
                  <td>
                    <div className="cell-user">
                      <span className="avatar">{initials(row.name)}</span>
                      <div><strong>{row.name}</strong><span className="cell-sub">{memberRoles[row.role as UserRole]?.label ?? row.role}</span></div>
                    </div>
                  </td>
                  <td className="mono align-r">{row.listingsCreated}</td>
                  <td className="mono align-r">{row.listingOrders}</td>
                  <td className="align-r">{money(row.listingRevenue)}</td>
                  <td className="mono align-r">{row.ordersAssigned}</td>
                  <td className="mono align-r">{row.ordersShipped}</td>
                  <td className="mono align-r">{row.avgProcessHours != null ? `${row.avgProcessHours}h` : '·'}</td>
                  <td className="mono align-r">{row.chatsReplied}</td>
                  <td className="mono align-r">{row.avgReplyHours != null ? `${row.avgReplyHours}h` : '·'}</td>
                  <td className="align-r">{money(row.revenueManaged)}</td>
                </tr>
              )}
            />
          ) : null}
          {staff.data && staff.data.rows.length === 0 ? <EmptyState icon="activity" title="Chưa có dữ liệu hiệu suất trong 30 ngày qua" /> : null}
        </Card>
      ) : null}
    </Page>
  )
}
