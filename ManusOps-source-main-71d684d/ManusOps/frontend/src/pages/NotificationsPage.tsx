import { useMemo, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { apiFetch, HttpError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AlertRuleEditor, type AlertRuleInput } from '../components/AlertRuleEditor'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { InfoPanel } from '../components/InfoPanel'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { timeAgo } from '../lib/format'
import type { AlertChannel, AlertDelivery, AlertEvaluationResult, AlertRule, AlertRuleOptions, Team } from '../types'
import { Badge, Banner, Button, Card, CardHeader, ConfirmDialog, DataTable, EmptyState, ErrorBanner, KpiStrip, Page, PageHeader, SkeletonRows, Tabs, type BadgeTone, type TableColumn, type TabItem } from '../ui'
import './NotificationsPage.css'

type SettingsTab = 'users' | 'teams' | 'notifications' | 'settings'

const channelTone: Record<AlertChannel, BadgeTone> = {
  InApp: 'success',
}

function thresholdLabel(rule: AlertRule): string {
  if (rule.thresholdKind === 'Hours') return `${rule.thresholdHours ?? '·'} giờ`
  if (rule.thresholdKind === 'Count') return `${rule.thresholdCount ?? '·'} lần`
  return 'Ngay khi phát sinh'
}

function statusTone(status: AlertDelivery['status']): BadgeTone {
  if (status === 'Sent') return 'success'
  if (status === 'Failed') return 'critical'
  return 'warning'
}

export function NotificationsPage() {
  const { user } = useAuth()
  const canManage = user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin'
  const toast = useToast()
  const queryClient = useQueryClient()
  const [selectedTeamId, setSelectedTeamId] = useState(user?.teamId ?? '')
  const [editing, setEditing] = useState<AlertRule | null | undefined>(undefined)
  const [deleting, setDeleting] = useState<AlertRule | null>(null)
  const [formError, setFormError] = useState('')

  const teams = useQuery({
    queryKey: ['teams'],
    queryFn: () => apiFetch<Team[]>('/api/teams'),
    enabled: user?.role === 'SystemAdmin',
  })
  const effectiveTeamId = user?.role === 'SystemAdmin'
    ? selectedTeamId || teams.data?.[0]?.id || ''
    : user?.teamId ?? ''

  const options = useQuery({
    queryKey: ['alert-rule-options'],
    queryFn: () => apiFetch<AlertRuleOptions>('/api/alert-rules/options'),
    enabled: canManage,
  })
  const rules = useQuery({
    queryKey: ['alert-rules', effectiveTeamId],
    queryFn: () => apiFetch<AlertRule[]>(`/api/alert-rules${effectiveTeamId ? `?teamId=${encodeURIComponent(effectiveTeamId)}` : ''}`),
    enabled: canManage && Boolean(effectiveTeamId),
  })
  const deliveries = useQuery({
    queryKey: ['alert-deliveries', effectiveTeamId],
    queryFn: () => apiFetch<AlertDelivery[]>(`/api/alert-rules/deliveries?teamId=${encodeURIComponent(effectiveTeamId)}&take=50`),
    enabled: canManage && Boolean(effectiveTeamId),
    refetchInterval: 60_000,
  })

  const save = useMutation({
    mutationFn: ({ id, input }: { id?: string; input: AlertRuleInput }) => apiFetch<AlertRule>(id ? `/api/alert-rules/${id}` : '/api/alert-rules', {
      method: id ? 'PUT' : 'POST',
      body: JSON.stringify(input),
    }),
    onSuccess: async (_, variables) => {
      setEditing(undefined)
      setFormError('')
      toast.show(variables.id ? 'Đã cập nhật quy tắc cảnh báo.' : 'Đã tạo quy tắc cảnh báo.')
      await queryClient.invalidateQueries({ queryKey: ['alert-rules'] })
    },
    onError: (error) => setFormError(error instanceof HttpError ? error.message : 'Không thể lưu quy tắc cảnh báo.'),
  })
  const remove = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/alert-rules/${id}`, { method: 'DELETE' }),
    onSuccess: async () => {
      setDeleting(null)
      toast.show('Đã xóa quy tắc cảnh báo.')
      await queryClient.invalidateQueries({ queryKey: ['alert-rules'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể xóa quy tắc.', 'error'),
  })
  const toggle = useMutation({
    mutationFn: (rule: AlertRule) => apiFetch<AlertRule>(`/api/alert-rules/${rule.id}`, {
      method: 'PUT',
      body: JSON.stringify({
        teamId: rule.teamId,
        eventKey: rule.eventKey,
        thresholdHours: rule.thresholdHours,
        thresholdCount: rule.thresholdCount,
        channel: rule.channel,
        template: rule.template,
        isActive: !rule.isActive,
      }),
    }),
    onSuccess: async (rule) => {
      toast.show(rule.isActive ? 'Đã bật quy tắc.' : 'Đã tạm dừng quy tắc.')
      await queryClient.invalidateQueries({ queryKey: ['alert-rules'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể đổi trạng thái.', 'error'),
  })
  const evaluate = useMutation({
    mutationFn: () => apiFetch<AlertEvaluationResult>(`/api/alert-rules/evaluate?teamId=${encodeURIComponent(effectiveTeamId)}`, { method: 'POST' }),
    onSuccess: async (result) => {
      toast.show(result.deliveriesCreated > 0
        ? `Đã phát hiện ${result.deliveriesCreated} cảnh báo mới.`
        : 'Đã quét xong, không có cảnh báo mới.')
      await queryClient.invalidateQueries({ queryKey: ['alert-deliveries'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể quét cảnh báo.', 'error'),
  })

  const rows = useMemo(() => rules.data ?? [], [rules.data])
  const deliveryRows = useMemo(() => deliveries.data ?? [], [deliveries.data])
  const stats = useMemo(() => ({
    active: rows.filter((rule) => rule.isActive).length,
    website: rows.filter((rule) => rule.channel === 'InApp').length,
    supported: rows.filter((rule) => rule.isEngineSupported).length,
    detected: deliveryRows.length,
  }), [rows, deliveryRows.length])
  const columns = useMemo<TableColumn<AlertRule>[]>(() => [
    { key: 'event', label: 'Sự kiện', sort: (rule) => rule.eventLabel },
    { key: 'threshold', label: 'Điều kiện', sort: (rule) => rule.thresholdHours ?? rule.thresholdCount ?? 0 },
    { key: 'channel', label: 'Kênh', sort: (rule) => rule.channel },
    { key: 'status', label: 'Trạng thái', sort: (rule) => Number(rule.isActive) },
    { key: 'updated', label: 'Cập nhật', sort: (rule) => new Date(rule.updatedAt).getTime() },
    { key: 'actions', label: '', width: 48, sticky: 'right' },
  ], [])

  const tabs: TabItem<SettingsTab>[] = [
    { id: 'users', label: 'Thành viên', to: '/users' },
    ...(user?.role === 'SystemAdmin' ? [{ id: 'teams' as const, label: 'Team', to: '/teams' }] : []),
    { id: 'notifications', label: 'Cảnh báo', to: '/settings/notifications' },
    { id: 'settings', label: 'Cài đặt chung', to: '/settings' },
  ]

  if (!canManage) {
    return (
      <Page>
        <PageHeader breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Cảnh báo' }]} title="Cảnh báo" subtitle="Chỉ quản trị viên được thay đổi quy tắc cảnh báo." />
        <Card>
          <EmptyState icon="alert" title="Bạn không có quyền truy cập" description="Hãy liên hệ quản trị viên của team nếu cần thay đổi tín hiệu hoặc ngưỡng cảnh báo." />
        </Card>
      </Page>
    )
  }

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Cài đặt', to: '/settings' }, { label: 'Cảnh báo' }]}
        title="Cảnh báo"
        info={<InfoPanel title="Cách dùng quy tắc cảnh báo" sections={[
          { h: 'Chọn đúng tín hiệu', p: 'Mỗi quy tắc theo dõi một sự kiện vận hành. Ngưỡng giờ hoặc số lần giúp tránh báo quá sớm.' },
          { h: 'Hiển thị trên website', p: 'Cảnh báo xuất hiện trong chuông thông báo và nhật ký vận hành, không cần cấu hình Telegram hay email.' },
          { h: 'Theo dõi rõ ràng', p: 'Mỗi thành viên có trạng thái chưa đọc và đã đọc riêng, không ảnh hưởng tới đồng nghiệp.' },
        ]} />}
        subtitle="Theo dõi rủi ro đơn hàng, kết nối cửa hàng, listing và hạn trả lời tin nhắn theo từng team."
        primaryAction={<Button variant="primary" icon="plus" disabled={!effectiveTeamId || options.isLoading} onClick={() => { setFormError(''); setEditing(null) }}>Tạo quy tắc</Button>}
        secondaryActions={<>
          {user?.role === 'SystemAdmin' ? (
            <AppSelect value={effectiveTeamId} onChange={(event) => setSelectedTeamId(event.target.value)} aria-label="Chọn team">
              <option value="">Chọn team</option>
              {teams.data?.map((team) => <option key={team.id} value={team.id}>{team.name}</option>)}
            </AppSelect>
          ) : null}
          <Button icon="refresh" disabled={!effectiveTeamId || evaluate.isPending} onClick={() => evaluate.mutate()}>{evaluate.isPending ? 'Đang quét…' : 'Quét ngay'}</Button>
        </>}
      />
      <Tabs items={tabs} value="notifications" onChange={() => {}} ariaLabel="Chuyển mục cài đặt" variant="segmented" className="settings-subnav" />

      <KpiStrip
        ariaLabel="Số liệu cảnh báo"
        items={[
          { key: 'active', label: 'Đang bật', value: stats.active, helper: `trên ${rows.length} quy tắc`, icon: 'broadcast', iconTone: 'dark' },
          { key: 'website', label: 'Trên website', value: stats.website, helper: 'không cần kết nối ngoài', tone: 'success', icon: 'bell', iconTone: 'dark' },
          { key: 'supported', label: 'Tín hiệu đang quét', value: stats.supported, helper: 'có dữ liệu vận hành thật', icon: 'activity', iconTone: 'sage' },
          { key: 'detected', label: 'Đã phát hiện', value: stats.detected, helper: 'trong 50 bản ghi gần nhất', icon: 'alert', iconTone: 'sage' },
        ]}
      />

      <Banner tone="info" title="Engine quét tự động mỗi 5 phút và chống tạo cảnh báo trùng.">
        Hiện đã đánh giá 6 tín hiệu có dữ liệu thật: đơn quá hạn, mất kết nối, kết nối eBay sắp hết hạn, listing lỗi hàng loạt, trễ hạn trả lời tin nhắn và đồng bộ thất bại liên tiếp. Kết quả xuất hiện trực tiếp trong chuông thông báo của website.
      </Banner>

      <Card flush>
        <CardHeader icon="broadcast" title="Quy tắc của team" count={rows.length} />
        {rules.isLoading ? <SkeletonRows rows={4} label="Đang tải quy tắc…" /> : null}
        {rules.isError ? <ErrorBanner message="Không tải được quy tắc." onRetry={() => rules.refetch()} /> : null}
        {!rules.isLoading && !rules.isError && rows.length === 0 ? (
          <EmptyState icon="broadcast" title="Chưa có quy tắc cảnh báo" description="Tạo quy tắc đầu tiên để định nghĩa sự kiện, ngưỡng và kênh cần dùng." action={<Button variant="secondary" icon="plus" onClick={() => setEditing(null)}>Tạo quy tắc</Button>} />
        ) : null}
        {rows.length > 0 ? (
          <DataTable
            columns={columns}
            rows={rows}
            defaultPageSize={20}
            caption="Quy tắc cảnh báo"
            renderRow={(rule) => (
              <tr key={rule.id}>
                <td><strong>{rule.eventLabel}</strong><span className="cell-sub">{rule.eventDescription}</span><span className="notifications-engine-state"><code className="notifications-code">{rule.eventKey}</code><Badge tone={rule.isEngineSupported ? 'success' : 'default'}>{rule.isEngineSupported ? 'Đang được quét' : 'Chờ dữ liệu eBay'}</Badge></span></td>
                <td><strong className="tnum">{thresholdLabel(rule)}</strong><span className="cell-sub">{rule.thresholdKind === 'None' ? 'Không trì hoãn' : 'Ngưỡng kích hoạt'}</span></td>
                <td><Badge tone={channelTone[rule.channel]}>{rule.channelLabel}</Badge></td>
                <td>
                  <button type="button" className={`notifications-toggle${rule.isActive ? ' active' : ''}`} role="switch" aria-checked={rule.isActive} disabled={toggle.isPending} onClick={() => toggle.mutate(rule)}>
                    <span aria-hidden="true" /><b>{rule.isActive ? 'Đang bật' : 'Tạm dừng'}</b>
                  </button>
                </td>
                <td><span>{timeAgo(rule.updatedAt)}</span><span className="cell-sub">GMT+7</span></td>
                <td className="sticky-r"><RowMenu ariaLabel={`Hành động cho ${rule.eventLabel}`} items={[
                  { label: 'Chỉnh sửa', onClick: () => { setFormError(''); setEditing(rule) } },
                  { label: rule.isActive ? 'Tạm dừng' : 'Bật lại', onClick: () => toggle.mutate(rule) },
                  { label: 'Xóa quy tắc', danger: true, onClick: () => setDeleting(rule) },
                ]} /></td>
              </tr>
            )}
          />
        ) : null}
      </Card>

      <Card flush>
        <CardHeader icon="activity" iconTone="sage" title="Cảnh báo đã phát hiện" description="Tất cả tín hiệu được lưu trong hệ thống để quản trị viên theo dõi và xử lý." count={deliveryRows.length} />
        {deliveries.isLoading ? <SkeletonRows rows={4} label="Đang tải lịch sử cảnh báo…" /> : null}
        {deliveries.isError ? <ErrorBanner message="Không tải được lịch sử." onRetry={() => deliveries.refetch()} /> : null}
        {!deliveries.isLoading && !deliveries.isError && deliveryRows.length === 0 ? (
          <EmptyState icon="activity" title="Chưa phát hiện tín hiệu nào" description="Bật ít nhất một quy tắc rồi chọn “Quét ngay”, hoặc chờ lượt quét tự động tiếp theo." />
        ) : null}
        {deliveryRows.length > 0 ? (
          <div className="notifications-delivery-list">
            {deliveryRows.map((delivery) => (
              <div className="notifications-delivery-row" key={delivery.id}>
                <span className="notifications-delivery-icon"><Icon name="broadcast" size={15} /></span>
                <span className="notifications-delivery-copy"><strong>{delivery.title}</strong><small title={delivery.message}>{delivery.message}</small><code>{delivery.eventKey}</code></span>
                <span className="notifications-delivery-channel"><Badge tone={channelTone[delivery.channel]}>{delivery.channelLabel}</Badge><small>{timeAgo(delivery.detectedAt)}</small></span>
                <Badge tone={statusTone(delivery.status)}>{delivery.statusLabel}</Badge>
                {delivery.targetUrl ? <Link to={delivery.targetUrl} className="tlink">Mở dữ liệu</Link> : <span />}
              </div>
            ))}
          </div>
        ) : null}
      </Card>

      {options.data && editing !== undefined ? (
        <AlertRuleEditor
          key={editing?.id ?? 'new'}
          rule={editing}
          options={options.data}
          teamId={effectiveTeamId || undefined}
          saving={save.isPending}
          error={formError}
          onClose={() => { if (!save.isPending) { setEditing(undefined); setFormError('') } }}
          onSave={(input) => save.mutate({ id: editing?.id, input })}
        />
      ) : null}
      <ConfirmDialog
        open={Boolean(deleting)}
        title="Xóa quy tắc cảnh báo?"
        description={`Quy tắc "${deleting?.eventLabel ?? ''}" trên kênh ${deleting?.channelLabel ?? ''} sẽ bị xóa. Lịch sử audit vẫn được giữ lại.`}
        confirmLabel="Xóa quy tắc"
        danger
        busy={remove.isPending}
        onCancel={() => setDeleting(null)}
        onConfirm={() => { if (deleting) remove.mutate(deleting.id) }}
      />
    </Page>
  )
}
