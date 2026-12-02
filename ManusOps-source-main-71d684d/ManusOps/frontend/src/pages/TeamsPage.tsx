import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { AppSelect } from '../components/AppSelect'
import { useToast } from '../components/Toast'
import type { Team } from '../types'
import { DS_SOURCE_OPTIONS, POD_SOURCE_OPTIONS, sourceLabel } from '../lib/catalog'
import { Badge, Button, Card, CardHeader, EmptyState, ErrorBanner, Page, PageHeader, SkeletonRows, Tabs, type TabItem } from '../ui'
import './TeamsPage.css'

type SettingsTab = 'users' | 'teams' | 'notifications' | 'settings'

type TeamPricing = {
  teamId: string
  defaultMarkupPercent: number
  roundTo: number | null
  sourceMarkupPercents?: Record<string, number>
  updatedAt: string | null
}

/* Nguồn hợp lệ theo thứ tự hiện trên Extension; Amazon và eBay có ở cả hai kho nên chỉ liệt kê một lần. */
const PRICING_SOURCES = [...new Set<string>([...DS_SOURCE_OPTIONS, ...POD_SOURCE_OPTIONS])]

function sourceMarkupDrafts(values: Record<string, number> | undefined): Record<string, string> {
  return Object.fromEntries(Object.entries(values ?? {}).map(([source, markup]) => [source, String(markup)]))
}

const ROUNDING_PRESETS = [0.99, 0.95, 0.49]

function roundingValue(roundTo: number | null): string {
  return roundTo === null ? 'none' : String(roundTo)
}

function roundingLabel(roundTo: number | null): string {
  if (roundTo === null) return 'Không'
  if (ROUNDING_PRESETS.includes(roundTo)) return roundTo.toFixed(2).replace(/^0/, '')
  return `Tùy chỉnh (${roundTo.toFixed(2).replace(/^0(?=\.)/, '')})`
}

function decimalParts(value: number): { integer: bigint; scale: bigint } | null {
  if (!Number.isFinite(value)) return null
  const match = String(value).match(/^(-?)(\d+)(?:\.(\d+))?(?:e([+-]?\d+))?$/i)
  if (!match) return null
  const fraction = match[3] ?? ''
  const exponent = Number(match[4] ?? '0')
  const decimalPlaces = fraction.length - exponent
  let integer = BigInt(`${match[2]}${fraction}`)
  let scale = 1n
  if (decimalPlaces > 0) scale = 10n ** BigInt(decimalPlaces)
  else if (decimalPlaces < 0) integer *= 10n ** BigInt(-decimalPlaces)
  return { integer: match[1] ? -integer : integer, scale }
}

/** Tính bằng số nguyên để mốc giá tròn như 13 không bị sai thành 13.99 do sai số dấu phẩy động. */
function previewPrice(markup: string, roundTo: string): string | null {
  if (!markup.trim()) return null
  const parsed = decimalParts(Number(markup))
  if (!parsed) return null
  const numerator = 100n * parsed.scale + parsed.integer
  const denominator = 10n * parsed.scale
  if (numerator <= 0n) return null

  let cents: bigint
  if (roundTo === 'none') {
    const centsNumerator = numerator * 100n
    cents = centsNumerator / denominator
    if ((centsNumerator % denominator) * 2n >= denominator) cents += 1n
  } else {
    const parsedRoundTo = Number(roundTo)
    if (!Number.isFinite(parsedRoundTo)) return null
    const nextDollar = (numerator + denominator - 1n) / denominator
    cents = (nextDollar - 1n) * 100n + BigInt(Math.round(parsedRoundTo * 100))
  }
  return `${cents / 100n}.${(cents % 100n).toString().padStart(2, '0')}`
}

function TeamPricingCard({ team, canEdit }: { team: Team; canEdit: boolean }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const dirty = useRef(false)
  const [markup, setMarkup] = useState('')
  const [roundTo, setRoundTo] = useState('none')
  // Mức riêng theo nguồn, giữ dạng chuỗi để người dùng gõ dở "-" hay "5." không bị ép về số.
  const [sourceMarkups, setSourceMarkups] = useState<Record<string, string>>({})
  const [newSource, setNewSource] = useState('')
  const [validationError, setValidationError] = useState('')
  const pricing = useQuery({
    queryKey: ['team-pricing', team.id],
    queryFn: () => apiFetch<TeamPricing>(`/api/teams/${team.id}/pricing`),
  })

  /* Dữ liệu tải lại không được ghi đè phần người dùng đang nhập dở. */
  useEffect(() => {
    if (!pricing.data || dirty.current) return
    setMarkup(String(pricing.data.defaultMarkupPercent))
    setRoundTo(roundingValue(pricing.data.roundTo))
    setSourceMarkups(sourceMarkupDrafts(pricing.data.sourceMarkupPercents))
  }, [pricing.data])

  const save = useMutation({
    mutationFn: (payload: { defaultMarkupPercent: number; roundTo: number | null; sourceMarkupPercents: Record<string, number> }) =>
      apiFetch<TeamPricing>(`/api/teams/${team.id}/pricing`, { method: 'PUT', body: JSON.stringify(payload) }),
    onSuccess: (result) => {
      dirty.current = false
      setMarkup(String(result.defaultMarkupPercent))
      setRoundTo(roundingValue(result.roundTo))
      setSourceMarkups(sourceMarkupDrafts(result.sourceMarkupPercents))
      queryClient.setQueryData(['team-pricing', team.id], result)
      toast.show(`Đã lưu giá bán mặc định cho ${team.name}.`)
    },
  })

  function submit(event: FormEvent) {
    event.preventDefault()
    if (!markup.trim()) {
      setValidationError('Tăng giá là bắt buộc.')
      return
    }
    const nextMarkup = Number(markup)
    if (!Number.isFinite(nextMarkup) || nextMarkup < -90 || nextMarkup > 500) {
      setValidationError('Tăng giá phải từ -90% đến 500%.')
      return
    }
    const sourceMarkupPercents: Record<string, number> = {}
    for (const [source, raw] of Object.entries(sourceMarkups)) {
      const value = Number(raw)
      if (!raw.trim() || !Number.isFinite(value) || value < -90 || value > 500) {
        setValidationError(`Mức của ${sourceLabel(source)} phải từ -90% đến 500%.`)
        return
      }
      sourceMarkupPercents[source] = value
    }
    setValidationError('')
    save.mutate({ defaultMarkupPercent: nextMarkup, roundTo: roundTo === 'none' ? null : Number(roundTo), sourceMarkupPercents })
  }

  function addSource() {
    if (!newSource) return
    dirty.current = true
    setSourceMarkups((current) => ({ ...current, [newSource]: current[newSource] ?? markup }))
    setNewSource('')
  }

  const preview = previewPrice(markup, roundTo)
  const availableSources = PRICING_SOURCES.filter((source) => !(source in sourceMarkups))
  const customRoundTo = pricing.data?.roundTo != null && !ROUNDING_PRESETS.includes(pricing.data.roundTo)

  return (
    <section className="team-pricing" role="group" aria-label={`Giá bán mặc định của ${team.name}`}>
      <div className="team-pricing__heading">
        <div>
          <h3>Giá bán mặc định</h3>
          <p>Chỉ áp dụng cho sản phẩm USD nhập trong tương lai.</p>
        </div>
      </div>
      {pricing.isLoading ? <SkeletonRows rows={2} label="Đang tải giá bán mặc định…" /> : null}
      {pricing.isError ? <ErrorBanner message="Không thể tải giá bán mặc định." onRetry={() => pricing.refetch()} /> : null}
      {pricing.data && !pricing.isError ? canEdit ? (
        <form onSubmit={submit}>
          <div className="team-pricing__fields">
            <label>Tăng giá (%)
              <input
                type="number"
                min="-90"
                max="500"
                step="any"
                value={markup}
                disabled={save.isPending}
                onChange={(event) => { dirty.current = true; setMarkup(event.target.value); setValidationError('') }}
                aria-invalid={validationError ? 'true' : undefined}
                aria-describedby={validationError ? `team-pricing-error-${team.id}` : undefined}
              />
            </label>
            <label>Làm tròn giá
              <AppSelect
                aria-label="Làm tròn giá"
                value={roundTo}
                disabled={save.isPending}
                onChange={(event) => { dirty.current = true; setRoundTo(event.target.value); setValidationError('') }}
              >
                <option value="none">Không</option>
                {ROUNDING_PRESETS.map((value) => <option key={value} value={value}>{roundingLabel(value)}</option>)}
                {customRoundTo ? <option value={roundingValue(pricing.data.roundTo)}>{roundingLabel(pricing.data.roundTo)}</option> : null}
              </AppSelect>
            </label>
          </div>
          <div className="team-pricing__sources" role="group" aria-label="Mức riêng theo nguồn">
            <p className="team-pricing__sources-note">Mức riêng theo nguồn thay cho mức chung khi nhập từ nguồn đó. Ví dụ Walmart −5 là giảm 5% so với giá gốc.</p>
            {Object.entries(sourceMarkups).map(([source, value]) => (
              <div key={source} className="team-pricing__source-row">
                <span>{sourceLabel(source)}</span>
                <input
                  type="number"
                  min="-90"
                  max="500"
                  step="any"
                  aria-label={`Mức của ${sourceLabel(source)} (%)`}
                  value={value}
                  disabled={save.isPending}
                  onChange={(event) => { dirty.current = true; setSourceMarkups((current) => ({ ...current, [source]: event.target.value })); setValidationError('') }}
                />
                <strong className="team-pricing__preview">{previewPrice(value, roundTo) ? `$10 → $${previewPrice(value, roundTo)}` : '—'}</strong>
                <Button type="button" variant="plain" disabled={save.isPending} onClick={() => { dirty.current = true; setSourceMarkups((current) => { const next = { ...current }; delete next[source]; return next }) }}>Bỏ</Button>
              </div>
            ))}
            {availableSources.length > 0 ? (
              <div className="team-pricing__source-add">
                <AppSelect aria-label="Thêm nguồn" value={newSource} disabled={save.isPending} onChange={(event) => setNewSource(event.target.value)}>
                  <option value="">Thêm mức riêng cho nguồn…</option>
                  {availableSources.map((source) => <option key={source} value={source}>{sourceLabel(source)}</option>)}
                </AppSelect>
                <Button type="button" variant="secondary" disabled={!newSource || save.isPending} onClick={addSource}>Thêm</Button>
              </div>
            ) : null}
          </div>
          {validationError ? <p id={`team-pricing-error-${team.id}`} className="field-error" role="alert">{validationError}</p> : null}
          {save.isError ? <p className="field-error" role="alert">{save.error instanceof HttpError ? save.error.message : 'Không thể lưu giá bán mặc định.'}</p> : null}
          <div className="team-pricing__footer">
            <strong className="team-pricing__preview">{preview ? `Giá vốn $10 → giá bán $${preview}` : 'Nhập mức tăng giá hợp lệ để xem ví dụ.'}</strong>
            <Button type="submit" variant="primary" disabled={save.isPending}>{save.isPending ? 'Đang lưu…' : 'Lưu'}</Button>
          </div>
        </form>
      ) : (
        <div className="team-pricing__readonly">
          <dl>
            <div><dt>Tăng giá</dt><dd>{pricing.data.defaultMarkupPercent}%</dd></div>
            <div><dt>Làm tròn</dt><dd>{roundingLabel(pricing.data.roundTo)}</dd></div>
            {Object.entries(pricing.data.sourceMarkupPercents ?? {}).map(([source, value]) => (
              <div key={source}><dt>{sourceLabel(source)}</dt><dd>{value}%</dd></div>
            ))}
          </dl>
          <strong className="team-pricing__preview">Giá vốn $10 → giá bán ${previewPrice(String(pricing.data.defaultMarkupPercent), roundingValue(pricing.data.roundTo))}</strong>
        </div>
      ) : null}
    </section>
  )
}

export function TeamsPage() {
  const { user } = useAuth()
  const toast = useToast()
  const queryClient = useQueryClient()
  const [name, setName] = useState('')
  const teams = useQuery({ queryKey: ['teams'], queryFn: () => apiFetch<Team[]>('/api/teams') })
  const canCreate = user?.role === 'SystemAdmin'
  const canManage = user?.role === 'SystemAdmin' || user?.role === 'TeamAdmin'
  const createTeam = useMutation({
    mutationFn: (teamName: string) => apiFetch<Team>('/api/teams', {
      method: 'POST',
      body: JSON.stringify({ name: teamName }),
    }),
    onSuccess: async () => {
      setName('')
      toast.show('Đã tạo team.')
      await queryClient.invalidateQueries({ queryKey: ['teams'] })
    },
    onError: (error) => {
      toast.show(error instanceof HttpError ? error.message : 'Không thể tạo team.', 'error')
    },
  })

  const updateTeam = useMutation({
    mutationFn: ({ id, patch }: { id: string; patch: Record<string, unknown> }) =>
      apiFetch<Team>(`/api/teams/${id}`, { method: 'PUT', body: JSON.stringify(patch) }),
    onSuccess: async (row) => {
      toast.show(`Đã cập nhật team ${row.name}.`)
      await queryClient.invalidateQueries({ queryKey: ['teams'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật team.', 'error'),
  })

  function renameTeam(team: Team) {
    const next = window.prompt('Tên team mới:', team.name)?.trim()
    if (!next || next === team.name) return
    updateTeam.mutate({ id: team.id, patch: { name: next } })
  }

  const rows = teams.data ?? []

  const tabs: TabItem<SettingsTab>[] = [
    { id: 'users', label: 'Thành viên', to: '/users' },
    { id: 'teams', label: 'Team', to: '/teams' },
    ...(canManage ? [{ id: 'notifications' as const, label: 'Cảnh báo', to: '/settings/notifications' }] : []),
    { id: 'settings', label: 'Cài đặt chung', to: '/settings' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Team' }]}
        title="Quản lý team"
        subtitle="Mỗi team chỉ xem được dữ liệu trong phạm vi của mình; quyền được kiểm soát từ máy chủ."
      />
      <Tabs items={tabs} value="teams" onChange={() => {}} ariaLabel="Chuyển mục cài đặt" variant="segmented" className="settings-subnav" />

      {canCreate ? (
        <Card>
          <CardHeader icon="team" title="Tạo team" description="Chỉ System Admin có thể tạo team. Team mới chưa có cửa hàng hoặc thành viên." />
          <form className="teams-create-form" onSubmit={(event: FormEvent) => { event.preventDefault(); createTeam.mutate(name) }}>
            <input placeholder="Tên team" value={name} onChange={(event) => setName(event.target.value)} required />
            <Button type="submit" variant="dark" icon="plus" disabled={createTeam.isPending}>
              {createTeam.isPending ? 'Đang tạo…' : 'Tạo team'}
            </Button>
          </form>
        </Card>
      ) : (
        <p className="muted">Chỉ System Admin có thể tạo team.</p>
      )}

      {teams.isLoading ? <Card><SkeletonRows rows={4} label="Đang tải danh sách team…" /></Card> : null}
      {teams.isError ? <ErrorBanner message="Không thể tải danh sách team." onRetry={() => teams.refetch()} /> : null}
      {!teams.isLoading && !teams.isError && rows.length === 0 ? <EmptyState icon="team" title="Chưa có team nào trong phạm vi của bạn" /> : null}

      {rows.length > 0 ? (
        <div className="teams-grid">
          {rows.map((team) => (
            <Card key={team.id}>
              <CardHeader icon="team" title={team.name} actions={<Badge tone={team.isActive ? 'success' : 'default'}>{team.isActive ? 'Đang hoạt động' : 'Đã tắt'}</Badge>} />
              <dl className="teams-detail-list">
                <div><dt>Thành viên</dt><dd>{team.memberCount}</dd></div>
                <div><dt>Ngày tạo</dt><dd>{new Date(team.createdAt).toLocaleString('vi-VN')}</dd></div>
              </dl>
              <TeamPricingCard team={team} canEdit={user?.role === 'SystemAdmin' || (user?.role === 'TeamAdmin' && user.teamId === team.id)} />
              {canCreate ? (
                <div className="teams-detail-actions">
                  <Button variant="secondary" disabled={updateTeam.isPending} onClick={() => renameTeam(team)}>Đổi tên</Button>
                  <Button variant="secondary" disabled={updateTeam.isPending} onClick={() => updateTeam.mutate({ id: team.id, patch: { isActive: !team.isActive } })}>
                    {team.isActive ? 'Tạm ngưng' : 'Kích hoạt'}
                  </Button>
                </div>
              ) : null}
            </Card>
          ))}
        </div>
      ) : null}
    </Page>
  )
}
