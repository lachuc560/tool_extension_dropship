import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import type { AiProvider, AiStudioSettings, SaveAiKeyResult } from '../lib/aiStudio'
import { Badge, Button, Card, CardHeader, ErrorBanner, SkeletonRows } from '../ui'

const KEY_LABEL: Record<string, string> = { app: 'Đã có khóa (dán trong app)', env: 'Đã có khóa (.env máy chủ)' }

/** Tab "Cài đặt AI": chọn dịch vụ viết chữ (DeepSeek / OpenAI / Tùy chỉnh), model, hạn mức ngày; quản trị dán khóa API ngay tại đây. */
export function AiStudioSettingsPanel() {
  const settings = useQuery({ queryKey: ['ai-studio', 'settings'], queryFn: () => apiFetch<AiStudioSettings>('/api/ai-studio/settings') })
  if (settings.isLoading) return <Card><SkeletonRows rows={4} label="Đang tải cài đặt AI…" /></Card>
  if (settings.isError || !settings.data) return <Card><ErrorBanner message="Không tải được cài đặt AI." onRetry={() => void settings.refetch()} /></Card>
  return (
    <div className="ai-studio__settings-stack">
      <SettingsForm settings={settings.data} />
      {settings.data.canManage ? <KeysCard providers={settings.data.providers.filter((p) => p.canSaveKey)} /> : null}
    </div>
  )
}

/** Khóa API: dán vào ô (ẩn ký tự), máy chủ gọi thử dịch vụ rồi lưu mã hóa trong keys/ — không hiện lại, không vào chat / log. */
function KeysCard({ providers }: { providers: AiProvider[] }) {
  return (
    <Card>
      <CardHeader icon="settings" iconTone="dark" title="Khóa API"
        description="Dán khóa lấy ở trang API keys của dịch vụ. Máy chủ gọi thử dịch vụ, khóa đúng mới lưu (mã hóa trên VPS). Khóa không bao giờ hiện lại." />
      <div className="ai-studio__keys">
        {providers.map((p) => <KeyRow key={p.id} provider={p} />)}
      </div>
    </Card>
  )
}

function KeyRow({ provider }: { provider: AiProvider }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [value, setValue] = useState('')
  const [error, setError] = useState<string | null>(null)
  const save = useMutation({
    mutationFn: () => apiFetch<SaveAiKeyResult>(`/api/ai-studio/settings/keys/${provider.id.toLowerCase()}`, { method: 'PUT', body: JSON.stringify({ apiKey: value }) }),
    onSuccess: (result) => {
      setValue('')
      setError(null)
      queryClient.setQueryData(['ai-studio', 'settings'], result.settings)
      toast.show(result.check === 'valid'
        ? `Đã lưu khóa ${provider.label} — ${provider.label} xác nhận khóa dùng được.`
        : `Đã lưu khóa ${provider.label} (chưa gọi thử được vì mạng — viết thử một title để kiểm).`)
    },
    onError: (err) => {
      const fields = err instanceof HttpError && err.fieldErrors ? Object.values(err.fieldErrors).flat() : []
      setError(fields[0] ?? (err instanceof Error ? err.message : 'Không lưu được khóa.'))
    },
  })
  const remove = useMutation({
    mutationFn: () => apiFetch<AiStudioSettings>(`/api/ai-studio/settings/keys/${provider.id.toLowerCase()}`, { method: 'DELETE' }),
    onSuccess: (next) => {
      queryClient.setQueryData(['ai-studio', 'settings'], next)
      toast.show(`Đã xóa khóa ${provider.label} dán trong app.`)
    },
    onError: (err) => toast.show(err instanceof Error ? err.message : 'Không xóa được khóa.', 'error'),
  })
  const inputId = `ai-key-${provider.id}`
  return (
    <form className="ai-studio__key" onSubmit={(event) => { event.preventDefault(); setError(null); save.mutate() }}>
      <div className="ai-studio__key-head">
        <label htmlFor={inputId} className="ai-studio__provider-name">{provider.label}</label>
        <Badge tone={provider.hasKey ? 'success' : 'warning'}>{provider.keySource ? KEY_LABEL[provider.keySource] : 'Chưa có khóa'}</Badge>
        {provider.keySavedAt ? <span className="cell-sub">lưu {new Date(provider.keySavedAt).toLocaleString('vi-VN')}</span> : null}
      </div>
      <div className="ai-studio__key-input">
        <input id={inputId} type="password" autoComplete="off" spellCheck={false} value={value} aria-invalid={error ? true : undefined}
          placeholder={provider.hasKey ? 'Dán khóa mới để thay' : 'Dán khóa API (sk-…)'} onChange={(event) => setValue(event.target.value)} />
        <Button type="submit" variant="primary" disabled={!value.trim()} loading={save.isPending}>Lưu khóa</Button>
        {provider.keySource === 'app' ? <Button variant="plain" loading={remove.isPending} onClick={() => remove.mutate()}>Xóa khóa</Button> : null}
      </div>
      {error ? <small className="ai-studio__error" role="alert">{error}</small> : null}
    </form>
  )
}

function SettingsForm({ settings }: { settings: AiStudioSettings }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [provider, setProvider] = useState(settings.provider)
  const [model, setModel] = useState(settings.model ?? '')
  const [limit, setLimit] = useState(String(settings.dailyLimit))
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const dirty = provider !== settings.provider || model !== (settings.model ?? '') || limit !== String(settings.dailyLimit)
  const current = settings.providers.find((p) => p.id === provider)

  const save = useMutation({
    mutationFn: () => apiFetch<AiStudioSettings>('/api/ai-studio/settings', {
      method: 'PUT',
      body: JSON.stringify({ provider, model: model.trim() || null, dailyLimit: Number(limit) }),
    }),
    onSuccess: (next) => {
      queryClient.setQueryData(['ai-studio', 'settings'], next)
      setErrors({})
      toast.show('Đã lưu cài đặt AI.')
    },
    onError: (error) => {
      if (error instanceof HttpError && error.fieldErrors) setErrors(error.fieldErrors)
      toast.show(error instanceof Error ? error.message : 'Không lưu được cài đặt AI.', 'error')
    },
  })

  return (
    <Card>
      <CardHeader icon="settings" iconTone="dark" title="Dịch vụ AI viết chữ"
        description={`Hôm nay đã dùng ${settings.usedToday.toLocaleString('vi-VN')}/${settings.dailyLimit.toLocaleString('vi-VN')} lệnh · đang dùng ${settings.effectiveModel}`} />
      <form className="ai-studio__settings" onSubmit={(event) => { event.preventDefault(); save.mutate() }}>
        <fieldset className="ai-studio__providers" disabled={!settings.canManage}>
          <legend>Dịch vụ</legend>
          {settings.providers.map((p) => (
            <label key={p.id} className={`ai-studio__provider${provider === p.id ? ' is-selected' : ''}`}>
              <input type="radio" name="ai-provider" value={p.id} checked={provider === p.id}
                onChange={() => { setProvider(p.id); if (p.id !== settings.provider) setModel('') }} />
              <span className="ai-studio__provider-name">{p.label}</span>
              <Badge tone={p.hasKey ? 'success' : 'warning'}>{p.keySource ? KEY_LABEL[p.keySource] : 'Chưa có khóa'}</Badge>
              <span className="cell-sub">model mặc định: {p.defaultModel}</span>
            </label>
          ))}
          {errors.provider ? <small className="ai-studio__error" role="alert">{errors.provider[0]}</small> : null}
        </fieldset>
        {current && !current.hasKey ? (
          <div className="ai-studio__keyhelp">
            <p>{current.canSaveKey
              ? `Chưa có khóa ${current.label}: dán khóa ở ô "Khóa API" bên dưới (không dán khóa vào chat).`
              : `Dịch vụ tùy chỉnh dùng AI_API_KEY + AI_TEXT_ENDPOINT trong .env của máy chủ.`}</p>
          </div>
        ) : null}
        <div className="ai-studio__settings-grid">
          <label>Model (để trống = mặc định)
            <input type="text" value={model} placeholder={current?.defaultModel} disabled={!settings.canManage}
              aria-invalid={errors.model ? true : undefined} onChange={(event) => setModel(event.target.value)} />
            {errors.model ? <small className="ai-studio__error" role="alert">{errors.model[0]}</small> : null}
          </label>
          <label>Tối đa lệnh AI Studio mỗi ngày
            <input type="number" min={10} max={20000} step={10} value={limit} disabled={!settings.canManage}
              aria-invalid={errors.dailyLimit ? true : undefined} onChange={(event) => setLimit(event.target.value)} />
            {errors.dailyLimit ? <small className="ai-studio__error" role="alert">{errors.dailyLimit[0]}</small> : null}
          </label>
        </div>
        {settings.canManage ? (
          <div className="ai-studio__actions">
            <span className="cell-sub">Mỗi lần AI Studio viết title hoặc mô tả tính 1 lệnh. Đề xuất tự động khi nhập kho và gợi ý trả lời khách cũng dùng dịch vụ này (không tính vào hạn mức).</span>
            <Button type="submit" variant="primary" disabled={!dirty} loading={save.isPending}>Lưu cài đặt</Button>
          </div>
        ) : <p className="cell-sub">Chỉ quản trị hệ thống đổi được dịch vụ AI.</p>}
      </form>
    </Card>
  )
}
