import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { timeAgo } from '../lib/format'
import { whole, type AgentOverview, type AgentTaskRow } from '../lib/trending'
import { AnchorButton, Badge, Banner, Button, Card, CardHeader, ConfirmDialog, DataTable, EmptyState, ErrorBanner, KpiStrip, SkeletonRows, SkeletonValue, type TableColumn } from '../ui'
import { errorText } from './trendingShared'

const TASK_LABEL: Record<AgentTaskRow['type'], string> = { terapeak: 'Tra Terapeak', amazon_match: 'Tìm hàng Amazon', import: 'Nhập kho (extension)' }
const TASK_STATUS: Record<AgentTaskRow['status'], { label: string; tone: 'info' | 'warning' | 'success' | 'critical' }> = {
  Queued: { label: 'Chờ', tone: 'info' },
  Leased: { label: 'Đang làm', tone: 'warning' },
  Done: { label: 'Xong', tone: 'success' },
  Failed: { label: 'Lỗi', tone: 'critical' },
}

/** Tab "AI agent" (Admin): khóa cho Muse / Grokbot, hàng việc Terapeak / tìm nguồn, cách nối. */
export function TrendingAgents({ now }: { now: number }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [name, setName] = useState('')
  const [readOnly, setReadOnly] = useState(false)
  const [created, setCreated] = useState<{ name: string; apiKey: string } | null>(null)
  const [revokeId, setRevokeId] = useState<string | null>(null)
  const overview = useQuery({
    queryKey: ['research', 'agents'],
    queryFn: () => apiFetch<AgentOverview>('/api/trending/agents'),
    refetchInterval: 30_000,
  })
  const create = useMutation({
    mutationFn: () => apiFetch<{ id: string; name: string; apiKey: string }>('/api/trending/agents', { method: 'POST', body: JSON.stringify({ name: name.trim(), ...(readOnly ? { kind: 'WorkReader' } : {}) }) }),
    onSuccess: async (result) => {
      setCreated({ name: result.name, apiKey: result.apiKey })
      setName('')
      setReadOnly(false)
      await queryClient.invalidateQueries({ queryKey: ['research', 'agents'] })
    },
    onError: (error) => toast.show(errorText(error, 'Không tạo được khóa agent.'), 'error'),
  })
  const revoke = useMutation({
    mutationFn: (id: string) => apiFetch(`/api/trending/agents/${id}/revoke`, { method: 'POST' }),
    onSuccess: async () => {
      setRevokeId(null)
      toast.show('Đã thu hồi khóa — agent dùng khóa này sẽ bị từ chối ngay.')
      await queryClient.invalidateQueries({ queryKey: ['research', 'agents'] })
    },
    onError: (error) => { setRevokeId(null); toast.show(errorText(error, 'Không thu hồi được khóa.'), 'error') },
  })

  const data = overview.data
  const columns: TableColumn<AgentTaskRow>[] = [
    { key: 'type', label: 'Việc', width: 140 },
    { key: 'subject', label: 'Keyword / sản phẩm' },
    { key: 'status', label: 'Trạng thái', width: 110 },
    { key: 'who', label: 'Trợ lý AI', width: 120 },
    { key: 'when', label: 'Lúc', width: 120 },
  ]

  return (
    <>
      <KpiStrip ariaLabel="Hàng việc trợ lý AI" items={[
        { key: 'terapeak', label: 'Chờ tra Terapeak', value: data ? whole(data.terapeakQueued) : <SkeletonValue />, icon: 'search', iconTone: 'dark' },
        { key: 'amazon', label: 'Chờ tìm hàng Amazon', value: data ? whole(data.amazonQueued) : <SkeletonValue />, icon: 'product', iconTone: 'dark' },
        { key: 'import', label: 'Chờ extension nhập kho', value: data ? whole(data.importQueued ?? 0) : <SkeletonValue />, icon: 'source', iconTone: 'sage',
          helper: 'Sản phẩm "Đã chọn" có link nguồn' },
        { key: 'leased', label: 'Agent đang làm', value: data ? whole(data.leased) : <SkeletonValue />, icon: 'activity', iconTone: 'sage' },
        { key: 'done', label: 'Xong hôm nay', value: data ? whole(data.doneToday) : <SkeletonValue />, icon: 'check', iconTone: 'sage', tone: (data?.doneToday ?? 0) > 0 ? 'success' : 'default' },
        { key: 'failed', label: 'Lỗi hôm nay', value: data ? whole(data.failedToday) : <SkeletonValue />, icon: 'alert', iconTone: 'sage', tone: (data?.failedToday ?? 0) > 0 ? 'warning' : 'default' },
      ]} />

      {overview.isError ? <ErrorBanner message="Không tải được thông tin agent." onRetry={() => void overview.refetch()} /> : null}

      {created ? (
        <Banner tone="success" title={`Khóa cho ${created.name} — chỉ hiện một lần`} action={<Button size="sm" onClick={() => { void navigator.clipboard?.writeText(created.apiKey); toast.show('Đã sao chép khóa.') }}>Sao chép</Button>}>
          <code className="trend-key">{created.apiKey}</code>
          <span className="cell-sub">Tự dán khóa này vào cấu hình của agent (biến môi trường trên máy của agent). Không gửi khóa qua chat. Mất khóa thì thu hồi và tạo khóa mới.</span>
          <Button size="sm" variant="plain" onClick={() => setCreated(null)}>Đã lưu, ẩn khóa</Button>
        </Banner>
      ) : null}

      <div className="trend-grid">
        <Card flush>
          <CardHeader icon="sparkles" iconTone="dark" title="Khóa trợ lý AI" count={data?.keys.length}
            description="Mỗi agent một khóa. Khóa agent chỉ đề xuất và nhận việc tra cứu — không nhập, không đăng được gì." />
          <form className="trend-agent-form" onSubmit={(event) => { event.preventDefault(); if (name.trim()) create.mutate() }}>
            <input type="text" maxLength={60} placeholder="Tên agent, ví dụ Muse" value={name} onChange={(event) => setName(event.target.value)} aria-label="Tên agent" />
            <Button type="submit" variant="primary" size="sm" loading={create.isPending} disabled={!name.trim()}>Tạo khóa</Button>
          </form>
          <label className="cell-sub" style={{ display: 'flex', gap: 8, alignItems: 'center', padding: '0 16px 12px' }}>
            <input type="checkbox" checked={readOnly} onChange={(event) => setReadOnly(event.target.checked)} />
            Khóa chỉ đọc việc nội bộ, dành cho app Manuswork (không đề xuất, không nhận việc)
          </label>
          {overview.isLoading ? <SkeletonRows rows={2} label="Đang tải khóa…" /> : null}
          {data && data.keys.length === 0 ? <EmptyState compact icon="sparkles" title="Chưa có agent nào" description={'Tạo khóa "Muse" và "Grokbot", dán vào từng agent rồi nhờ AI nhắn hướng dẫn cho agent.'} /> : null}
          {data && data.keys.length > 0 ? (
            <ul className="trend-list">
              {data.keys.map((key) => (
                <li key={key.id}>
                  <Badge tone={key.lastUsedAt && now - Date.parse(key.lastUsedAt) < 3_600_000 ? 'success' : 'default'}>{key.lastUsedAt && now - Date.parse(key.lastUsedAt) < 3_600_000 ? 'Đang chạy' : 'Im lặng'}</Badge>
                  <div className="trend-list__body">
                    <strong>{key.name}</strong> <span className="cell-sub">{key.keyPrefix}…</span>{key.kind === 'WorkReader' ? <Badge>Chỉ đọc việc</Badge> : null}
                    <span className="cell-sub">
                      {key.lastUsedAt ? `gọi gần nhất ${timeAgo(key.lastUsedAt, now)}` : 'chưa gọi lần nào'} · hôm nay: {key.tasksDoneToday} việc xong, {key.keywordsToday} keyword, {key.productsToday} sản phẩm{key.tasksLeased ? ` · đang giữ ${key.tasksLeased} việc` : ''}
                    </span>
                  </div>
                  <Button size="sm" variant="plain" onClick={() => setRevokeId(key.id)}>Thu hồi</Button>
                </li>
              ))}
            </ul>
          ) : null}
        </Card>

        <Card>
          <CardHeader icon="help" iconTone="sage" title="Cách nối Muse / Grokbot" />
          <ol className="trend-steps">
            <li>Tạo khóa cho agent ở bên cạnh, tự dán vào agent (khóa là bí mật, không gửi qua chat).</li>
            <li>Đăng nhập eBay tài khoản research trong trình duyệt của agent để agent tra Terapeak 24/7.</li>
            <li>Bảo agent đọc hướng dẫn và dựng lịch: mỗi 10 phút nhận việc; mỗi ngày đề xuất keyword và sản phẩm có bằng chứng.</li>
            <li>Sản phẩm agent đề xuất vào tab Sản phẩm → "Agent đề xuất"; Admin hoặc nhân viên được bật quyền ở trang Thành viên duyệt.</li>
          </ol>
          {data ? <AnchorButton size="sm" href={data.guideUrl} target="_blank" rel="noopener noreferrer">Mở hướng dẫn cho agent</AnchorButton> : null}
        </Card>
      </div>

      <Card flush>
        <CardHeader icon="activity" iconTone="sage" title="Việc gần đây" description="Tự làm mới mỗi 30 giây." />
        {data && data.recentTasks.length === 0 ? <EmptyState compact icon="activity" title="Chưa có việc nào" description="Keyword nóng / ấm tự sinh việc tra Terapeak; sản phẩm điểm ≥70 chưa có nguồn tự sinh việc tìm hàng Amazon." /> : null}
        {data && data.recentTasks.length > 0 ? (
          <DataTable columns={columns} rows={data.recentTasks} caption="Việc gần đây của trợ lý AI" renderRow={(task) => (
            <tr key={task.id}>
              <td>{TASK_LABEL[task.type]}</td>
              <td><span title={task.error ?? undefined}>{task.subject ?? '—'}</span>{task.error ? <span className="cell-sub">{task.error}</span> : null}</td>
              <td><Badge tone={TASK_STATUS[task.status].tone}>{TASK_STATUS[task.status].label}</Badge>{task.attempts > 1 ? <span className="cell-sub">lần {task.attempts}</span> : null}</td>
              <td>{task.leasedBy ?? '—'}</td>
              <td>{timeAgo(task.completedAt ?? task.createdAt, now)}</td>
            </tr>
          )} />
        ) : null}
      </Card>

      <ConfirmDialog open={revokeId !== null} title="Thu hồi khóa agent?" eyebrow="Không hoàn tác"
        description="Agent dùng khóa này sẽ bị từ chối ngay. Việc nó đang giữ sẽ tự quay lại hàng sau 20 phút."
        confirmLabel="Thu hồi" busy={revoke.isPending} onCancel={() => setRevokeId(null)} onConfirm={() => revokeId && revoke.mutate(revokeId)} />
    </>
  )
}
