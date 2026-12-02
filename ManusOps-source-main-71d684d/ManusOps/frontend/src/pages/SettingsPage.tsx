import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useAppConfig } from '../lib/appConfig'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { useToast } from '../components/Toast'
import { HttpError, apiFetch, storeSession } from '../api/client'
import type { LoginResponse } from '../types'
import { timeAgo } from '../lib/format'
import type { ApiKey, Team, User } from '../types'
import { Badge, Banner, Button, Card, CardHeader, EmptyState, ErrorBanner, LinkButton, Page, PageHeader, SkeletonRows, Tabs, type TabItem } from '../ui'
import './SettingsPage.css'

type SettingsTab = 'users' | 'teams' | 'notifications' | 'settings'

export function SettingsPage() {
  const cfg = useAppConfig()
  const { user } = useAuth()
  const canManage = user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin'
  const canManageKeys = user?.role === 'SystemAdmin'
  const canViewFinance = user?.role !== 'Employee'
  const toast = useToast()
  const queryClient = useQueryClient()
  const [teamId, setTeamId] = useState(user?.teamId ?? '')
  const [createdKey, setCreatedKey] = useState('')
  const [ownerUserId, setOwnerUserId] = useState('')
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const changePassword = useMutation({
    mutationFn: () => apiFetch<LoginResponse>('/api/auth/change-password', {
      method: 'POST',
      body: JSON.stringify({ currentPassword, newPassword }),
    }),
    onSuccess: (result) => {
      // Token cũ đã bị vô hiệu; giữ phiên hiện tại bằng token mới.
      storeSession(result)
      setCurrentPassword(''); setNewPassword(''); setConfirmPassword('')
      toast.show('Đã đổi mật khẩu. Các phiên đăng nhập khác đã bị đăng xuất.')
    },
    onError: (error) => toast.show(error instanceof HttpError ? (error.fieldErrors ? Object.values(error.fieldErrors).flat().join(' ') : error.message) : 'Không đổi được mật khẩu.', 'error'),
  })
  const keys = useQuery({ queryKey: ['api-keys'], queryFn: () => apiFetch<ApiKey[]>('/api/api-keys'), enabled: canManageKeys })
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams'), enabled: canManageKeys })
  const members = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users'), enabled: canManageKeys })
  const createKey = useMutation({
    mutationFn: () => apiFetch<ApiKey>('/api/api-keys', {
      method: 'POST',
      body: JSON.stringify({ teamId, ownerUserId, name: 'Chrome extension' }),
    }),
    onSuccess: async (result) => {
      setCreatedKey(result.apiKey ?? '')
      toast.show('Đã tạo API key. Hãy sao chép ngay vì khóa đầy đủ sẽ không hiện lại.')
      await queryClient.invalidateQueries({ queryKey: ['api-keys'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể tạo API key.', 'error'),
  })
  const revoke = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/api-keys/${id}/revoke`, { method: 'POST' }),
    onSuccess: async () => {
      toast.show('Đã thu hồi API key.')
      await queryClient.invalidateQueries({ queryKey: ['api-keys'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể thu hồi API key.', 'error'),
  })

  const tabs: TabItem<SettingsTab>[] = [
    ...(canViewFinance ? [{ id: 'users' as const, label: user?.role === 'Accountant' ? 'Hiệu suất' : 'Thành viên', to: '/users' }] : []),
    ...(user?.role === 'SystemAdmin' ? [{ id: 'teams' as const, label: 'Team', to: '/teams' }] : []),
    ...(canManage ? [{ id: 'notifications' as const, label: 'Cảnh báo', to: '/settings/notifications' }] : []),
    { id: 'settings', label: 'Cài đặt chung', to: '/settings' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Cài đặt' }]}
        title="Cài đặt"
        subtitle="Quản lý tài khoản, môi trường eBay và khóa truy cập Chrome extension."
      />
      <Tabs items={tabs} value="settings" onChange={() => {}} ariaLabel="Chuyển mục cài đặt" variant="segmented" className="settings-subnav" />

      <div className="settings-grid">
        <Card className="settings-card">
          <span className="ui-icon-chip ui-icon-chip--dark" aria-hidden="true"><Icon name="account" size={20} /></span>
          <div className="settings-card__body">
            <span className="settings-card__kicker">Tài khoản</span>
            <h2>{user?.displayName}</h2>
            <p>{user?.email}</p>
            <Badge>{user?.role}</Badge>
          </div>
        </Card>
        <Card className="settings-card">
          <span className="ui-icon-chip ui-icon-chip--sage" aria-hidden="true"><Icon name="store" size={20} /></span>
          <div className="settings-card__body">
            <span className="settings-card__kicker">Môi trường</span>
            <h2>eBay {cfg.env}</h2>
            <p>{cfg.isProduction ? (canViewFinance ? 'Dữ liệu Production thật, bao gồm đơn hàng và dòng tiền.' : 'Dữ liệu Production thật.') : 'Chỉ vận hành trên Sandbox.'} Người dùng luôn là người bấm đăng listing.</p>
            <LinkButton variant="plain" icon="arrow" to="/ebay-accounts">Quản lý cửa hàng</LinkButton>
          </div>
        </Card>
        <Card className="settings-card">
          <span className="ui-icon-chip ui-icon-chip--dark" aria-hidden="true"><Icon name="source" size={20} /></span>
          <div className="settings-card__body">
            <span className="settings-card__kicker">Nguồn hàng</span>
            <h2>Chrome extension</h2>
            <p>{canManageKeys ? 'Cấp khóa cho tài khoản sẽ nhập sản phẩm.' : 'Dữ liệu nhập từ Extension được gắn với người sở hữu khóa.'}</p>
            <LinkButton variant="plain" icon="arrow" to="/dropship/source-products">Nguồn Dropship</LinkButton>
          </div>
        </Card>
        <Card className="settings-card">
          <span className="ui-icon-chip ui-icon-chip--sage" aria-hidden="true"><Icon name="users" size={20} /></span>
          <div className="settings-card__body">
            <span className="settings-card__kicker">Quyền truy cập</span>
            <h2>Thành viên và team</h2>
            <p>Kiểm tra thành viên, vai trò và phạm vi cửa hàng được giao.</p>
            <div className="inline-links">{canManage && <Link to="/staff-access">Nhân sự &amp; Phân quyền</Link>}{canManageKeys && <Link to="/teams">Team</Link>}</div>
          </div>
        </Card>
      </div>

      {canManageKeys && <Card>
        <CardHeader icon="source" title="API key cho Chrome Extension" count={keys.data?.length} description="Chọn người sở hữu khóa. Sản phẩm nhập bằng khóa thuộc về tài khoản đó." />
        {createdKey ? (
          <Banner tone="success" title="Khóa mới — hãy sao chép ngay" className="settings-key-banner" action={
            <div className="settings-key-banner__actions">
              <Button onClick={() => { void navigator.clipboard.writeText(createdKey); toast.show('Đã sao chép API key.') }}>Sao chép</Button>
              <Button variant="plain" onClick={() => setCreatedKey('')}>Ẩn khóa</Button>
            </div>
          }>
            <code>{createdKey}</code>
          </Banner>
        ) : null}
          <div className="settings-key-form">
              <label>Team
                <AppSelect value={teamId} onChange={(event) => { setTeamId(event.target.value); setOwnerUserId(''); setCreatedKey('') }}>
                  <option value="">Chọn team</option>
                  {teams.data?.filter(team => team.isActive).map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
                </AppSelect>
              </label>
            <label>Người sở hữu khóa
              <AppSelect disabled={!teamId} value={ownerUserId} onChange={event => { setOwnerUserId(event.target.value); setCreatedKey('') }}>
                <option value="">Chọn tài khoản</option>
                <option value={user.id}>{user.displayName} (tôi)</option>
                {members.data?.filter(member => member.teamId === teamId && member.isActive && (member.role === 'TeamAdmin' || member.role === 'Employee')).map(member => <option key={member.id} value={member.id}>{member.displayName} · {member.email}</option>)}
              </AppSelect>
            </label>
            <Button variant="dark" disabled={createKey.isPending || !teamId || !ownerUserId} onClick={() => createKey.mutate()}>
              {createKey.isPending ? 'Đang tạo…' : 'Tạo API key'}
            </Button>
          </div>
        {keys.isLoading ? <SkeletonRows rows={3} label="Đang tải API key…" /> : null}
        {!keys.isLoading && keys.isError ? <ErrorBanner message="Không tải được API key." onRetry={() => keys.refetch()} /> : null}
        {!keys.isLoading && !keys.isError && (keys.data?.length ?? 0) === 0 ? (
          <EmptyState icon="source" title="Chưa có khóa cho extension" description="Tạo một khóa rồi dán vào cửa sổ Chrome extension." />
        ) : null}
        {(keys.data?.length ?? 0) > 0 ? (
          <ul className="settings-key-list">
            {keys.data?.map((key) => (
              <li key={key.id} className="settings-key-row">
                <div>
                  <strong>{key.name}</strong>
                  <p className="muted">{key.keyPrefix}… · {key.teamName || 'Team'} · {key.ownerName ? `của ${key.ownerName}` : 'chưa rõ chủ khóa'} · {key.lastUsedAt ? `dùng ${timeAgo(key.lastUsedAt)}` : 'chưa từng dùng'}</p>
                </div>
                {canManage ? <Button variant="plain" disabled={revoke.isPending} onClick={() => revoke.mutate(key.id)}>Thu hồi</Button> : null}
              </li>
            ))}
          </ul>
        ) : null}
      </Card>}

      <Card>
        <CardHeader icon="account" iconTone="sage" title="Đổi mật khẩu" description="Mật khẩu phải có ít nhất 10 ký tự." />
        <form className="settings-password-form" onSubmit={(event) => {
          event.preventDefault()
          if (newPassword !== confirmPassword) { toast.show('Mật khẩu nhập lại chưa khớp.', 'error'); return }
          changePassword.mutate()
        }}>
          <label>Mật khẩu hiện tại<input type="password" autoComplete="current-password" value={currentPassword} onChange={(event) => setCurrentPassword(event.target.value)} required /></label>
          <label>Mật khẩu mới (từ 10 ký tự)<input type="password" autoComplete="new-password" minLength={10} value={newPassword} onChange={(event) => setNewPassword(event.target.value)} required /></label>
          <label>Nhập lại mật khẩu mới<input type="password" autoComplete="new-password" minLength={10} value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} required /></label>
          <div className="settings-password-form__submit"><Button type="submit" variant="primary" disabled={changePassword.isPending || !currentPassword || !newPassword}>{changePassword.isPending ? 'Đang đổi…' : 'Đổi mật khẩu'}</Button></div>
        </form>
      </Card>

      <Banner tone="success" title="Không hiển thị bí mật trên giao diện">
        Mật khẩu, OAuth token và khóa tích hợp không xuất hiện tại đây. API key mới chỉ được hiển thị một lần.
      </Banner>
    </Page>
  )
}
