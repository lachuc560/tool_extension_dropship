import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { useAppConfig } from '../lib/appConfig'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { InfoPanel } from '../components/InfoPanel'
import { RowMenu } from '../components/RowMenu'
import { useToast } from '../components/Toast'
import { money } from '../lib/format'
import {
  Badge,
  Banner,
  Button,
  Card,
  CardHeader,
  CardSection,
  DataTable,
  EmptyState,
  ErrorBanner,
  KpiStrip,
  Page,
  PageHeader,
  SkeletonRows,
  SkeletonValue,
  type KpiItem,
  type TableColumn,
} from '../ui'
import type { AccountSyncNowResult, SyncHealth, BalanceReport, BalanceStore, EbayAccount, ConnectEbayResponse, Team, User } from '../types'
import './EbayAccountsPage.css'

function statusLabel(status: string): string {
  if (status === 'Active') return 'Đang hoạt động'
  if (status === 'NeedsReconnect') return 'Cần kết nối lại'
  if (status === 'Expired') return 'Đã hết hạn'
  return status
}

function formatTime(value?: string | null): string {
  if (!value) return 'Chưa đồng bộ'
  return new Date(value).toLocaleString('vi-VN')
}

const CROSS_BROWSER_KEY = 'emk.ebay-connect.allow-other-browser'

const SYNC_JOB_LABELS: Record<string, string> = { orders: 'Đơn hàng', inbox: 'Tin nhắn', 'finance-sync': 'Tài chính', listings: 'Listing' }

/** Trạng thái từng job đồng bộ: xanh khi lần chạy gần nhất thành công, đỏ khi đang chuỗi lỗi (kèm số lần và thông báo). */
function SyncHealthRow({ health }: { health: SyncHealth[] }) {
  if (health.length === 0) return <small className="muted sync-health">Chưa có lượt đồng bộ nào</small>
  return (
    <span className="sync-health" aria-label="Trạng thái từng job đồng bộ">
      {health.map((item) => {
        const failing = item.consecutiveFailures > 0
        const label = SYNC_JOB_LABELS[item.job] ?? item.job
        const at = failing ? item.lastFailedAt : item.lastSucceededAt
        const title = failing
          ? `${label}: lỗi ${item.consecutiveFailures} lần liên tiếp${at ? ` · gần nhất ${formatTime(at)}` : ''}${item.lastError ? ` · ${item.lastError}` : ''}`
          : `${label}: thành công${at ? ` lúc ${formatTime(at)}` : ''}`
        return (
          <Badge key={item.job} tone={failing ? 'critical' : 'success'} title={title}>
            <Icon name={failing ? 'alert' : 'check'} size={11} /> {label}{failing ? ` ×${item.consecutiveFailures}` : ''}
          </Badge>
        )
      })}
    </span>
  )
}

export function EbayAccountsPage() {
  const cfg = useAppConfig()
  const { user } = useAuth()
  const toast = useToast()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const [teamId, setTeamId] = useState(user?.teamId ?? '')
  const [authUrl, setAuthUrl] = useState<ConnectEbayResponse | null>(null)
  // Nhiều tài khoản eBay nằm ở nhiều hồ sơ Chrome khác nhau, nên lựa chọn này được nhớ lại giữa các lần.
  const [allowOtherBrowser, setAllowOtherBrowser] = useState(() => localStorage.getItem(CROSS_BROWSER_KEY) === '1')
  const [assigningId, setAssigningId] = useState<string | null>(null)
  const [selectedUserIds, setSelectedUserIds] = useState<string[]>([])
  const canManage = user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin'
  // Kế toán chỉ xem; người vận hành/quản trị được kích đồng bộ ngay (khớp AccessRules.EnsureCanOperate ở API)
  const canOperate = user?.role !== 'Accountant'

  // Cột tiền chỉ dành cho vai trò có quyền tài chính - backend chặn Employee ở /api/finance/*
  const canFinance = user?.role !== 'Employee'
  // Mốc "bây giờ" chốt lúc mở trang - đủ cho cảnh báo token sắp hết hạn, tránh gọi Date.now() trong render
  const [pageOpenedAt] = useState(() => Date.now())
  const accounts = useQuery({
    queryKey: ['ebay-accounts'],
    queryFn: () => apiFetch<EbayAccount[]>('/api/ebay-accounts'),
  })
  const balance = useQuery({
    queryKey: ['finance', 'balance', ''],
    queryFn: () => apiFetch<BalanceReport>('/api/finance/balance'),
    enabled: canFinance,
  })
  const teams = useQuery({
    queryKey: ['teams'],
    queryFn: () => apiFetch<Team[]>('/api/teams'),
  })
  // L4: chỉ có đúng một team thì coi như đã chọn sẵn — không bắt mở dropdown chỉ để chọn phương án duy nhất.
  // Tính khi render thay vì đồng bộ bằng effect, tránh vòng render thừa.
  const effectiveTeamId = teamId || (teams.data?.length === 1 ? teams.data[0].id : '')

  const users = useQuery({
    queryKey: ['users'],
    queryFn: () => apiFetch<User[]>('/api/users'),
  })

  useEffect(() => {
    const connected = params.get('connected')
    const error = params.get('error')
    const store = params.get('store')
    if (connected === '1') {
      toast.show(store ? `Đã kết nối cửa hàng ${store}. Đang kéo đơn hàng, tài chính và tin nhắn 90 ngày gần nhất về nền — vài phút với cửa hàng nhiều đơn.` : 'Đã kết nối eBay. Đang kéo dữ liệu 90 ngày gần nhất về nền.')
      void queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] })
    }
    if (error) {
      toast.show(error, 'error')
    }
    if (connected || error) {
      setParams({}, { replace: true })
    }
  }, [params, queryClient, setParams, toast])

  const connect = useMutation({
    mutationFn: (selectedTeamId: string) => apiFetch<ConnectEbayResponse>('/api/ebay-accounts/connect', {
      method: 'POST',
      body: JSON.stringify({ teamId: selectedTeamId, allowOtherBrowser }),
    }),
    onSuccess: (result) => {
      setAuthUrl(result)
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể bắt đầu kết nối eBay.', 'error')
    },
  })

  const reconnect = useMutation({
    mutationFn: (id: string) => apiFetch<ConnectEbayResponse>(`/api/ebay-accounts/${id}/reconnect?allowOtherBrowser=${allowOtherBrowser}`, { method: 'POST' }),
    onSuccess: (result) => {
      setAuthUrl(result)
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể kết nối lại.', 'error')
    },
  })

  const disconnect = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/ebay-accounts/${id}/disconnect`, { method: 'POST' }),
    onSuccess: async () => {
      toast.show('Đã ngắt kết nối cửa hàng.')
      await queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể ngắt kết nối.', 'error')
    },
  })

  // Đồng bộ ngay đơn hàng + tài chính của một cửa hàng; kết quả là số thật từ sàn.
  const [syncingId, setSyncingId] = useState<string | null>(null)
  const syncNow = useMutation({
    mutationFn: (id: string) => apiFetch<AccountSyncNowResult>(`/api/ebay-accounts/${id}/sync`, { method: 'POST' }),
    onMutate: (id) => setSyncingId(id),
    onSuccess: async (result) => {
      const parts = [`${result.orders} đơn (${result.newOrders} mới)`, `${result.payouts} payout`, `${result.transactions} giao dịch (${result.matched} khớp đơn)`]
      const failed = Object.values(result.errors)
      toast.show(failed.length > 0 ? `Đồng bộ xong một phần: ${parts.join(', ')}. ${failed.join(' ')}` : `Đã đồng bộ: ${parts.join(', ')}.`, failed.length > 0 ? 'error' : undefined)
      await queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] })
      await queryClient.invalidateQueries({ queryKey: ['orders'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không đồng bộ được cửa hàng.', 'error')
    },
    onSettled: () => setSyncingId(null),
  })

  // UI-10: đổi tên hiển thị nội bộ (không đụng StoreName eBay trả về)
  const [editingNameId, setEditingNameId] = useState<string | null>(null)
  const [nameDraft, setNameDraft] = useState('')
  const rename = useMutation({
    mutationFn: ({ id, displayName }: { id: string; displayName: string }) =>
      apiFetch<EbayAccount>(`/api/ebay-accounts/${id}/display-name`, {
        method: 'PUT',
        body: JSON.stringify({ displayName }),
      }),
    onSuccess: async () => {
      setEditingNameId(null)
      toast.show('Đã lưu tên hiển thị.')
      await queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể lưu tên hiển thị.', 'error')
    },
  })

  const assign = useMutation({
    mutationFn: ({ id, userIds }: { id: string; userIds: string[] }) =>
      apiFetch<EbayAccount>(`/api/ebay-accounts/${id}/assignments`, {
        method: 'PUT',
        body: JSON.stringify({ userIds }),
      }),
    onSuccess: async () => {
      setAssigningId(null)
      toast.show('Đã lưu phân công nhân viên.')
      await queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể lưu phân công.', 'error')
    },
  })

  const teamEmployees = useMemo(() => {
    const account = accounts.data?.find((item) => item.id === assigningId)
    if (!account) return []
    return (users.data ?? []).filter((member) => member.teamId === account.teamId && member.role !== 'SystemAdmin')
  }, [accounts.data, assigningId, users.data])

  function onConnect(event: FormEvent) {
    event.preventDefault()
    const selected = user?.role === 'TeamAdmin' ? user.teamId : effectiveTeamId
    if (!selected) {
      toast.show('Hãy tạo hoặc chọn team trước khi kết nối eBay.', 'error')
      return
    }
    connect.mutate(selected)
  }

  async function copyAuthUrl() {
    if (!authUrl) return
    try {
      await navigator.clipboard.writeText(authUrl.authorizationUrl)
      toast.show(authUrl.allowOtherBrowser
        ? `Đã sao chép liên kết. Dán vào hồ sơ Chrome có tài khoản eBay cần kết nối, trong vòng ${authUrl.expiresInMinutes} phút.`
        : 'Đã sao chép liên kết. Chỉ dán lại trong chính trình duyệt này; trình duyệt khác sẽ hỏng ở bước quay về.')
    } catch {
      toast.show('Không thể tự sao chép. Hãy bấm vào ô liên kết, chọn toàn bộ rồi sao chép thủ công.', 'error')
    }
  }

  function onDisconnect(account: EbayAccount) {
    const ok = window.confirm(`Ngắt kết nối ${account.storeName || account.username || 'cửa hàng này'}? Token sẽ bị xóa và cửa hàng phải kết nối lại trước khi đăng sản phẩm.`)
    if (!ok) return
    disconnect.mutate(account.id)
  }

  function openAssign(account: EbayAccount) {
    setAssigningId(account.id)
    setSelectedUserIds(account.assignedUsers.map((member) => member.id))
  }

  const rows = accounts.data ?? []
  const active = rows.filter((row) => row.status === 'Active').length
  const reconnectCount = rows.filter((row) => row.status === 'NeedsReconnect' || row.status === 'Expired').length
  const unassignedCount = rows.filter((row) => row.assignedUsers.length === 0).length
  const orders30Total = rows.reduce((sum, row) => sum + (row.orderCount30d ?? 0), 0)
  // Tiền là số eBay trả về qua đồng bộ tài chính; app không tự cộng trừ, thiếu thì bằng 0.
  const totalFunds = (balance.data?.stores ?? []).reduce((sum, store) => sum + (store.totalFunds ?? 0), 0)
  const heldFunds = (balance.data?.stores ?? []).reduce((sum, store) => sum + (store.onHoldFunds ?? 0), 0)
  const fundsByStore = useMemo(
    () => new Map<string, BalanceStore>((balance.data?.stores ?? []).map((store) => [store.ebayAccountId, store])),
    [balance.data],
  )

  const storeColumns: TableColumn<EbayAccount>[] = ([
    { key: 'store', label: 'Cửa hàng', sort: (a) => a.displayName || a.storeName || a.username || a.ebayUserId },
    { key: 'status', label: 'Trạng thái', sort: (a) => statusLabel(a.status) },
    // Ba cột tiền gộp một (tổng + dòng phụ khả dụng/đang giữ): 11 cột làm bảng tràn ở 1440 và che nút Đồng bộ ngay.
    canFinance ? { key: 'funds', label: 'Số dư', align: 'right', sort: (a) => fundsByStore.get(a.id)?.totalFunds ?? null } : null,
    { key: 'listings', label: 'Listing', align: 'right', sort: (a) => a.listingCount ?? null },
    { key: 'orders30', label: 'Đơn (30 ngày)', align: 'right', sort: (a) => a.orderCount30d ?? null },
    { key: 'token', label: 'Token hết hạn', sort: (a) => a.accessTokenExpiresAt },
    { key: 'synced', label: 'Đồng bộ gần nhất', sort: (a) => a.lastSyncedAt ?? null },
    { key: 'staff', label: 'Nhân viên', align: 'right', sort: (a) => a.assignedUsers.length },
    { key: 'chat', label: 'Tin nhắn' },
    canManage ? { key: 'menu', width: 44, sticky: 'right' as const } : null,
  ] as (TableColumn<EbayAccount> | null)[]).filter(Boolean) as TableColumn<EbayAccount>[]

  const kpiItems: KpiItem[] = [
    { key: 'connected', label: 'Cửa hàng đã kết nối', value: rows.length, helper: reconnectCount > 0 ? `${active} đang hoạt động · ${reconnectCount} cần kết nối lại` : 'Đều ổn định', icon: 'store', iconTone: 'dark' },
    { key: 'reconnect', label: 'Cần kết nối lại', value: reconnectCount, helper: 'Token hết hạn hoặc bị thu hồi', tone: reconnectCount > 0 ? 'warning' : 'default', icon: 'refresh', iconTone: 'sage' },
    ...(canFinance ? [
      { key: 'funds', label: 'Tổng số dư', value: balance.isLoading ? <SkeletonValue /> : money(totalFunds), helper: 'Số eBay báo, app không tự cộng trừ', icon: 'finance', iconTone: 'green' },
      { key: 'held', label: 'Số dư đang giữ', value: balance.isLoading ? <SkeletonValue /> : money(heldFunds), helper: 'eBay chưa giải phóng cho các cửa hàng này', tone: heldFunds > 0 ? 'warning' : 'default', icon: 'finance', iconTone: 'green' },
    ] as KpiItem[] : []),
    { key: 'orders30', label: 'Đơn (30 ngày)', value: orders30Total, helper: 'Tổng đơn của mọi cửa hàng trong phạm vi', icon: 'orders', iconTone: 'dark' },
    { key: 'env', label: 'Môi trường', value: cfg.env, helper: 'Token OAuth luôn được mã hóa và ẩn', icon: 'alert', iconTone: 'sage' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Cửa hàng' }]}
        title="Quản lý cửa hàng"
        info={<InfoPanel title="Hướng dẫn cửa hàng" sections={[
          { h: 'Kết nối cửa hàng', p: `Bấm "Kết nối eBay" để tạo liên kết OAuth dùng một lần, hết hạn sau 30 phút. Mặc định liên kết chỉ hoàn tất được trong chính cửa sổ đã bấm nút. Nếu tài khoản eBay nằm ở hồ sơ Chrome khác, hãy tích "Mở liên kết ở hồ sơ Chrome khác" trước khi bấm. Môi trường hiện tại: ${cfg.env}. Token được mã hóa trước khi lưu và không hiển thị trên giao diện.` },
          { h: 'Tên hiển thị nội bộ', p: 'Di chuột lên một dòng và bấm ✎ để đặt tên dễ nhớ. Tên gốc từ eBay vẫn nằm ở dòng phụ.' },
          { h: 'Số dư', p: 'Tổng số dư, khả dụng và đang giữ là số eBay trả về qua đồng bộ tài chính. Ứng dụng không tự cộng trừ. Cột tiền chỉ hiển thị cho vai trò có quyền tài chính.' },
          { h: 'Phân công nhân viên', p: 'Cửa hàng chưa giao nhân viên sẽ không tính đơn và tin nhắn vào hiệu suất của ai. Nhân viên chỉ thấy cửa hàng được giao.' },
          { h: 'Hạn token', p: 'Hệ thống cảnh báo trước 7 ngày. Dùng Kết nối lại OAuth trong menu của dòng để gia hạn mà không xóa cửa hàng.' },
        ]} />}
        subtitle="Token được mã hóa trước khi lưu. Nhân viên chỉ thấy cửa hàng được phân công."
      />

      <KpiStrip className="store-kpis" items={kpiItems} />

      {canManage && unassignedCount > 0 ? (
        <Banner tone="warning" title={`${unassignedCount} cửa hàng chưa được giao nhân viên`}>
          Đơn và tin nhắn của các cửa hàng này chưa được tính vào hiệu suất. Hãy phân công từ menu thao tác của từng dòng.
        </Banner>
      ) : null}

      {canManage ? (
        <Card>
          <CardHeader icon="store" title={`Kết nối cửa hàng ${cfg.env}`} description="Tạo liên kết OAuth eBay và mở ngay trong trình duyệt này. Token không bao giờ hiển thị trên giao diện." />
          <CardSection>
            <form onSubmit={onConnect}>
              <div className="store-connect-fields">
                {user?.role === 'SystemAdmin' ? (
                  <AppSelect value={effectiveTeamId} onChange={(event) => setTeamId(event.target.value)} required aria-label="Chọn team">
                    <option value="">Chọn team</option>
                    {teams.data?.map((team) => (
                      <option key={team.id} value={team.id}>{team.name}</option>
                    ))}
                  </AppSelect>
                ) : <span className="muted">Kết nối cửa hàng cho team của bạn</span>}
                <Button type="submit" variant="primary" icon="store" disabled={connect.isPending}>
                  {connect.isPending ? 'Đang tạo liên kết…' : 'Kết nối eBay'}
                </Button>
              </div>
              <label className="check-row store-connect-check">
                <input
                  type="checkbox"
                  checked={allowOtherBrowser}
                  onChange={(event) => {
                    setAllowOtherBrowser(event.target.checked)
                    localStorage.setItem(CROSS_BROWSER_KEY, event.target.checked ? '1' : '0')
                  }}
                />
                <span>
                  Mở liên kết ở hồ sơ Chrome khác
                  <small className="muted"> — bật khi tài khoản eBay cần kết nối đang đăng nhập ở hồ sơ khác. Khi bật, liên kết trở thành bí mật mang quyền: ai cầm được nó trong hạn đều gắn được cửa hàng của họ vào team này, nên đừng chuyển cho người khác.</small>
                </span>
              </label>
            </form>
          </CardSection>
        </Card>
      ) : (
        <p className="muted">Bạn chỉ thấy cửa hàng được giao. Hãy liên hệ quản trị team nếu còn thiếu cửa hàng.</p>
      )}

      {authUrl ? (
        <Card>
          <CardHeader icon="store" iconTone="sage" title="Liên kết xác thực đã sẵn sàng" />
          <CardSection>
            <p className="subtitle">
              {authUrl.allowOtherBrowser ? (
                <>
                  Liên kết dùng <strong>một lần</strong>, hết hạn sau <strong>{authUrl.expiresInMinutes} phút</strong>, và
                  <strong> mở được ở hồ sơ Chrome khác</strong>. Sao chép rồi dán vào hồ sơ đang đăng nhập tài khoản eBay cần kết nối.
                  Đừng chuyển liên kết cho người khác: trong lúc còn hạn, ai mở cũng gắn được cửa hàng của họ vào team này.
                </>
              ) : (
                <>
                  Liên kết dùng <strong>một lần</strong>, hết hạn sau <strong>{authUrl.expiresInMinutes} phút</strong>, và chỉ hoàn tất được trong
                  <strong> chính cửa sổ này</strong>. Muốn mở ở hồ sơ Chrome khác thì đóng khối này, tích
                  “Mở liên kết ở hồ sơ Chrome khác” rồi bấm Kết nối eBay lại.
                </>
              )}
            </p>
            <input
              readOnly
              value={authUrl.authorizationUrl}
              onFocus={(event) => event.currentTarget.select()}
              className="store-auth-url"
              aria-label="Liên kết xác thực eBay"
            />
            <div className="store-actions-row">
              <Button variant="primary" icon="store" onClick={() => { window.location.href = authUrl.authorizationUrl }}>Mở eBay trong tab này</Button>
              <Button variant="secondary" onClick={copyAuthUrl} title={authUrl.allowOtherBrowser ? 'Dán vào hồ sơ Chrome có tài khoản eBay cần kết nối' : 'Chỉ dùng lại trong chính cửa sổ này'}>Sao chép liên kết</Button>
              <Button variant="plain" onClick={() => setAuthUrl(null)}>Đóng</Button>
            </div>
          </CardSection>
        </Card>
      ) : null}

      {accounts.isLoading ? <Card><CardSection><SkeletonRows rows={4} label="Đang tải cửa hàng…" /></CardSection></Card> : null}
      {accounts.isError ? <ErrorBanner message="Không thể tải danh sách cửa hàng eBay." onRetry={() => accounts.refetch()} /> : null}
      {!accounts.isLoading && !accounts.isError && rows.length === 0 ? (
        <EmptyState icon="store" title="Chưa có cửa hàng eBay" description="Chưa có cửa hàng eBay trong phạm vi của bạn." />
      ) : null}

      {rows.length > 0 ? (
        <Card flush>
          <CardHeader icon="store" title="Cửa hàng eBay" count={rows.length} description={canFinance && balance.isError ? 'Không thể tải số dư' : undefined} />
          <DataTable
            columns={storeColumns}
            rows={rows}
            renderRow={(account) => {
              const funds = fundsByStore.get(account.id)
              const tokenExpiring = new Date(account.accessTokenExpiresAt).getTime() - pageOpenedAt < 7 * 24 * 3_600_000
              return (
                <tr key={account.id}>
                  <td>
                    <div className="order-cell store-name-cell">
                      {editingNameId === account.id ? (
                        <span className="inline-form" style={{ gap: 6 }}>
                          <input
                            autoFocus
                            value={nameDraft}
                            maxLength={120}
                            onChange={(event) => setNameDraft(event.target.value)}
                            onKeyDown={(event) => {
                              if (event.key === 'Enter') { event.preventDefault(); rename.mutate({ id: account.id, displayName: nameDraft }) }
                              if (event.key === 'Escape') setEditingNameId(null)
                            }}
                            placeholder={account.storeName || 'Tên hiển thị nội bộ'}
                            aria-label="Tên hiển thị"
                            style={{ minHeight: 30, fontSize: 13, width: 200 }}
                          />
                          <Button variant="plain" size="sm" disabled={rename.isPending} onClick={() => rename.mutate({ id: account.id, displayName: nameDraft })}>{rename.isPending ? 'Đang lưu…' : 'Lưu'}</Button>
                          <Button variant="plain" size="sm" onClick={() => setEditingNameId(null)}>Hủy</Button>
                        </span>
                      ) : (
                        <strong>
                          {account.displayName || account.storeName || account.username || 'Cửa hàng eBay'}
                          {canManage ? (
                            <Button
                              variant="plain"
                              size="sm"
                              iconOnly
                              icon="note"
                              title="Đổi tên hiển thị nội bộ"
                              aria-label={`Đổi tên hiển thị của ${account.displayName || account.storeName || account.username || 'cửa hàng'}`}
                              onClick={() => { setEditingNameId(account.id); setNameDraft(account.displayName ?? '') }}
                            />
                          ) : null}
                        </strong>
                      )}
                      <ListingStyleHintEditor key={`${account.id}-${account.listingStyleHint ?? ''}`} account={account} canManage={canManage} />
                      <span className="cell-sub">
                        {account.displayName && account.storeName ? `${account.storeName} · ` : ''}
                        Người bán {account.ebayUserId} · {account.environment}{account.teamName ? ` · ${account.teamName}` : ''}
                      </span>
                    </div>
                  </td>
                  <td>
                    <Badge tone={account.status === 'Active' ? 'success' : 'warning'}>{statusLabel(account.status)}</Badge>
                    {account.lastError ? <small className="store-row-error" title={account.lastError}>{account.lastError}</small> : null}
                  </td>
                  {canFinance ? (
                    <td className="align-r">
                      {funds?.totalFunds != null ? <span className="money">{money(funds.totalFunds, funds.fundsCurrency ?? 'USD')}</span> : <span className="muted">chưa đồng bộ</span>}
                      {funds?.totalFunds != null ? (
                        <span className="cell-sub store-funds-sub">
                          khả dụng {funds.availableFunds != null ? money(funds.availableFunds, funds.fundsCurrency ?? 'USD') : '·'}
                          {funds.onHoldFunds != null && funds.onHoldFunds > 0 ? <> · <span className="store-hold">giữ {money(funds.onHoldFunds, funds.fundsCurrency ?? 'USD')}</span></> : null}
                        </span>
                      ) : null}
                    </td>
                  ) : null}
                  <td className="align-r tnum">{account.listingCount != null && account.listingCount > 0 ? account.listingCount : <span className="dot-empty">·</span>}</td>
                  <td className="align-r tnum">{account.orderCount30d != null && account.orderCount30d > 0 ? account.orderCount30d : <span className="dot-empty">·</span>}</td>
                  <td className="date-cell">
                    {new Date(account.accessTokenExpiresAt).toLocaleDateString('vi-VN')}
                    {tokenExpiring ? <small className="status-need">sắp hết hạn — hãy kết nối lại</small> : <small>{new Date(account.accessTokenExpiresAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })}</small>}
                  </td>
                  <td className="sync-cell">
                    <span>{account.lastSyncedAt ? formatTime(account.lastSyncedAt) : <span className="muted">chưa đồng bộ</span>}</span>
                    <SyncHealthRow health={account.syncHealth ?? []} />
                    {canOperate && account.status === 'Active' ? (
                      <Button variant="secondary" icon="refresh" className="sync-now" disabled={syncNow.isPending} onClick={() => syncNow.mutate(account.id)}>
                        {syncingId === account.id ? 'Đang đồng bộ…' : 'Đồng bộ ngay'}
                      </Button>
                    ) : null}
                  </td>
                  <td className="align-r" title={account.assignedUsers.map((member) => member.displayName).join(', ') || 'Chưa phân công'}>
                    {account.assignedUsers.length > 0 ? <span className="mono">{account.assignedUsers.length}</span> : <span className="muted">chưa phân công</span>}
                  </td>
                  <td>
                    <Link to={`/inbox?store=${encodeURIComponent(account.id)}`} className="tlink" title="Mở tin nhắn của cửa hàng"><Icon name="chat" size={13} /> Tin nhắn</Link>
                  </td>
                  {canManage ? (
                    <td className="align-r sticky-r">
                      <RowMenu
                        ariaLabel={`Thao tác với ${account.displayName || account.storeName || account.username || account.ebayUserId}`}
                        items={[
                          { label: 'Đổi tên', onClick: () => { setEditingNameId(account.id); setNameDraft(account.displayName ?? '') } },
                          { label: 'Kết nối lại OAuth', onClick: () => reconnect.mutate(account.id) },
                          { label: 'Phân công nhân viên', onClick: () => openAssign(account) },
                          { label: 'Ngắt kết nối', danger: true, onClick: () => onDisconnect(account) },
                        ]}
                      />
                    </td>
                  ) : null}
                </tr>
              )
            }}
          />
        </Card>
      ) : null}

      {assigningId ? (
        <Card>
          <CardHeader icon="users" title="Phân công nhân viên cho cửa hàng" />
          <CardSection>
            <form
              onSubmit={(event) => {
                event.preventDefault()
                assign.mutate({ id: assigningId, userIds: selectedUserIds })
              }}
            >
              {teamEmployees.length === 0 ? <p className="muted">Team này chưa có nhân viên.</p> : null}
              <ul className="check-list">
                {teamEmployees.map((member) => (
                  <li key={member.id}>
                    <label className="check-row">
                      <input
                        type="checkbox"
                        checked={selectedUserIds.includes(member.id)}
                        onChange={(event) => {
                          setSelectedUserIds((current) => event.target.checked
                            ? [...current, member.id]
                            : current.filter((id) => id !== member.id))
                        }}
                      />
                      {member.displayName} ({member.email}) · {member.role}
                    </label>
                  </li>
                ))}
              </ul>
              <div className="store-actions-row">
                <Button type="submit" variant="secondary" disabled={assign.isPending}>{assign.isPending ? 'Đang lưu…' : 'Lưu phân công'}</Button>
                <Button type="button" variant="plain" onClick={() => setAssigningId(null)}>Hủy</Button>
              </div>
            </form>
          </CardSection>
        </Card>
      ) : null}
    </Page>
  )
}

function ListingStyleHintEditor({ account, canManage }: { account: EbayAccount; canManage: boolean }) {
  const [draft, setDraft] = useState(account.listingStyleHint ?? '')
  const [editing, setEditing] = useState(false)
  const queryClient = useQueryClient()
  const toast = useToast()
  const save = useMutation({
    mutationFn: () => apiFetch<EbayAccount>(`/api/ebay-accounts/${account.id}/listing-style-hint`, { method: 'PUT', body: JSON.stringify({ listingStyleHint: draft }) }),
    onSuccess: async () => { setEditing(false); toast.show('Đã lưu gợi ý phong cách.'); await queryClient.invalidateQueries({ queryKey: ['ebay-accounts'] }) },
    onError: error => toast.show(error instanceof Error ? error.message : 'Không lưu được gợi ý phong cách.', 'error'),
  })
  return <div style={{ maxWidth: 300, whiteSpace: 'normal' }}>
    {canManage ? <Button variant="plain" size="sm" onClick={() => setEditing(value => !value)}>Gợi ý phong cách listing</Button> : account.listingStyleHint ? <small className="cell-sub">Gợi ý phong cách: {account.listingStyleHint}</small> : null}
    {editing && canManage ? <div style={{ display: 'grid', gap: 6, paddingBlock: 8 }}>
      <label>Gợi ý phong cách listing<textarea rows={3} maxLength={300} value={draft} disabled={save.isPending} placeholder="Tiêu đề ngắn, nhấn từ khoá thương hiệu" onChange={event => setDraft(event.target.value)} style={{ width: '100%', resize: 'vertical' }} /></label>
      <small className="muted">{draft.length}/300 · AI dùng gợi ý này khi sinh biến thể cho cửa hàng; để trống thì bỏ qua.</small>
      <Button size="sm" disabled={save.isPending} onClick={() => save.mutate()}>Lưu gợi ý</Button>
    </div> : null}
  </div>
}
