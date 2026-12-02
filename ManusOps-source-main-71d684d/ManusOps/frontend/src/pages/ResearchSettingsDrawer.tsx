import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import type { ResearchSettings } from '../lib/trending'
import { Button, Drawer, ErrorBanner, SkeletonRows } from '../ui'

type Draft = {
  enabled: boolean; intervalSeconds: string; dailyCap: string; minItemSales: string; minPrice: string; maxPrice: string; agentKeywordsNeedReview: boolean; explorerEnabled: boolean
  catalogDailyCap: string; zikRateMax: string
}

const toDraft = (s: ResearchSettings): Draft => ({
  enabled: s.enabled,
  intervalSeconds: String(s.intervalSeconds),
  dailyCap: String(s.dailyCap),
  minItemSales: String(s.minItemSales),
  minPrice: String(s.minPrice),
  maxPrice: String(s.maxPrice),
  agentKeywordsNeedReview: s.agentKeywordsNeedReview,
  explorerEnabled: s.explorerEnabled,
  catalogDailyCap: String(s.catalogDailyCap),
  zikRateMax: String(s.zikRateMax),
})

/** Cài đặt nhịp quét keyword / seller (chỉ quản trị hệ thống). */
export function ResearchSettingsDrawer({ open, onClose }: { open: boolean; onClose: () => void }) {
  const settings = useQuery({
    queryKey: ['research', 'settings'],
    queryFn: () => apiFetch<ResearchSettings>('/api/trending/research/settings'),
    enabled: open,
  })
  if (!open) return null
  if (settings.isLoading || settings.isError || !settings.data) {
    return (
      <Drawer open onClose={onClose} title="Cài đặt quét keyword" kicker="Nghiên cứu">
        {settings.isError ? <ErrorBanner message="Không tải được cài đặt." onRetry={() => void settings.refetch()} /> : <SkeletonRows rows={4} label="Đang tải cài đặt…" />}
      </Drawer>
    )
  }
  return <SettingsForm settings={settings.data} onClose={onClose} />
}

function SettingsForm({ settings, onClose }: { settings: ResearchSettings; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const firstRef = useRef<HTMLInputElement>(null)
  const [initial] = useState(() => toDraft(settings))
  const [draft, setDraft] = useState(initial)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const dirty = JSON.stringify(draft) !== JSON.stringify(initial)
  const perDay = Math.floor(86_400 / Math.max(5, Number(draft.intervalSeconds) || 20))

  const save = useMutation({
    mutationFn: () => apiFetch<ResearchSettings>('/api/trending/research/settings', {
      method: 'PUT',
      body: JSON.stringify({
        enabled: draft.enabled,
        intervalSeconds: Number(draft.intervalSeconds),
        dailyCap: Number(draft.dailyCap),
        minItemSales: Number(draft.minItemSales),
        minPrice: Number(draft.minPrice),
        maxPrice: Number(draft.maxPrice),
        agentKeywordsNeedReview: draft.agentKeywordsNeedReview,
        explorerEnabled: draft.explorerEnabled,
        catalogDailyCap: Number(draft.catalogDailyCap),
        zikRateMax: Number(draft.zikRateMax),
      }),
    }),
    onSuccess: async () => {
      toast.show('Đã lưu cài đặt quét keyword.')
      await queryClient.invalidateQueries({ queryKey: ['research'] })
      onClose()
    },
    onError: (error) => {
      if (error instanceof HttpError && error.fieldErrors) setErrors(error.fieldErrors)
      toast.show(error instanceof HttpError ? error.message : 'Không lưu được cài đặt.', 'error')
    },
  })

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((current) => ({ ...current, [key]: value }))
  const fieldError = (key: string) => errors[key]?.[0]
  const number = (key: keyof Draft, label: string, errorKey: string, props: { min?: number; max?: number; step?: number; prefix?: string; ref?: typeof firstRef } = {}) => (
    <label className="trend-settings__field">
      {label}
      <span className="trend-settings__input">
        {props.prefix ? <span aria-hidden="true">{props.prefix}</span> : null}
        <input ref={props.ref} type="number" inputMode="decimal" min={props.min} max={props.max} step={props.step ?? 1}
          value={draft[key] as string} aria-invalid={fieldError(errorKey) ? true : undefined}
          onChange={(event) => set(key, event.target.value as Draft[typeof key])} />
      </span>
      {fieldError(errorKey) ? <small className="trend-settings__error" role="alert">{fieldError(errorKey)}</small> : null}
    </label>
  )

  return (
    <Drawer open onClose={onClose} className="trend-settings" kicker="Nghiên cứu" title="Cài đặt quét keyword"
      description="Category / Competitor Research của ZIK không tính lượt gói — chỉ cần giữ nhịp để không bị nghi bot."
      dirty={dirty} busy={save.isPending} initialFocusRef={firstRef}>
      {({ requestClose }) => (
        <form className="trend-settings__form" onSubmit={(event) => { event.preventDefault(); setErrors({}); save.mutate() }}>
          <label className="trend-settings__toggle">
            <input type="checkbox" checked={draft.enabled} onChange={(event) => set('enabled', event.target.checked)} />
            Máy chủ quét keyword / seller liên tục
          </label>
          <div className="trend-settings__grid">
            {number('intervalSeconds', 'Mỗi lệnh ZIK cách (giây)', 'intervalSeconds', { min: 5, max: 120, ref: firstRef })}
            {number('dailyCap', 'Tối đa lệnh mỗi ngày', 'dailyCap', { min: 100, max: 10000, step: 100 })}
          </div>
          <small className="trend-settings__hint">Nhịp này cho tối đa khoảng {perDay.toLocaleString('vi-VN')} lệnh/ngày; trần ngày chặn trước.</small>
          <label className="trend-settings__toggle">
            <input type="checkbox" checked={draft.explorerEnabled} onChange={(event) => set('explorerEnabled', event.target.checked)} />
            Kéo Product Explorer mỗi ngày + tự tìm hàng Amazon / Walmart
          </label>
          <small className="trend-settings__hint">Không tốn lượt gói ZIK. ZIK mà trừ lượt Product Explorer thì máy chủ tự tắt mục này.</small>
          <fieldset className="trend-settings__filters">
            <legend>Kéo kho song song (Explorer · Amazon ×2 · Walmart · giá)</legend>
            <div className="trend-settings__grid">
              {number('zikRateMax', 'Tốc độ ZIK tối đa (lệnh/phút)', 'zikRateMax', { min: 10, max: 60 })}
              {number('catalogDailyCap', 'Tối đa lệnh kéo kho mỗi ngày', 'catalogDailyCap', { min: 1000, max: 100000, step: 1000 })}
            </div>
            <small className="trend-settings__hint">Bắt đầu 20 lệnh/phút, mỗi giờ êm tăng 2 tới mức tối đa. ZIK báo gọi quá nhanh thì tự giảm một nửa và nghỉ 10 phút.</small>
          </fieldset>
          <fieldset className="trend-settings__filters">
            <legend>Lưu listing vào Sản phẩm khi</legend>
            <div className="trend-settings__grid">
              {number('minItemSales', 'Bán tối thiểu', 'minItemSales', { min: 1 })}
              <span />
              {number('minPrice', 'Giá eBay từ', 'price', { min: 0, step: 0.01, prefix: '$' })}
              {number('maxPrice', 'Giá eBay đến', 'price', { min: 1, step: 0.01, prefix: '$' })}
            </div>
          </fieldset>
          <label className="trend-settings__toggle">
            <input type="checkbox" checked={draft.agentKeywordsNeedReview} onChange={(event) => set('agentKeywordsNeedReview', event.target.checked)} />
            Keyword trợ lý AI đề xuất cũng phải duyệt mới quét
          </label>
          <small className="trend-settings__hint">Mặc định tắt: quét chỉ là đọc dữ liệu, càng nhiều keyword càng tốt. Sản phẩm agent đề xuất luôn phải duyệt.</small>
          <div className="drawer-actions trend-settings__actions">
            <Button onClick={requestClose}>Hủy</Button>
            <Button type="submit" variant="primary" loading={save.isPending} disabled={!dirty}>Lưu cài đặt</Button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
