import { useRef, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { useToast } from '../components/Toast'
import type { ZikSettings } from '../lib/trending'
import { Button, Drawer } from '../ui'

type Draft = { enabled: boolean; everyDays: string; reserve: string; name: string; saleRange: string; priceFrom: string; priceTo: string; salesFrom: string; competitionFrom: string; numberOfProducts: string }

function toDraft(settings: ZikSettings): Draft {
  const f = settings.filters
  return {
    enabled: settings.enabled,
    everyDays: String(settings.everyDays),
    reserve: String(settings.reserve),
    name: f.name,
    saleRange: String(f.saleRange),
    priceFrom: String(f.priceFrom),
    priceTo: String(f.priceTo),
    salesFrom: String(f.salesFrom),
    competitionFrom: String(f.competitionFrom),
    numberOfProducts: String(f.numberOfProducts),
  }
}

/** Ngăn kéo cài đặt tự quét Autopilot (chỉ SystemAdmin). Lỗi kiểm tra hiện ngay dưới từng ô; đóng khi đang sửa phải xác nhận. */
export function TrendingSettings({ open, settings, onClose }: { open: boolean; settings: ZikSettings; onClose: () => void }) {
  if (!open) return null
  return <SettingsForm settings={settings} onClose={onClose} />
}

function SettingsForm({ settings, onClose }: { settings: ZikSettings; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const firstRef = useRef<HTMLInputElement>(null)
  const [initial] = useState(() => toDraft(settings))
  const [draft, setDraft] = useState(initial)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const dirty = JSON.stringify(draft) !== JSON.stringify(initial)

  const save = useMutation({
    mutationFn: () => apiFetch<ZikSettings>('/api/trending/zik/settings', {
      method: 'PUT',
      body: JSON.stringify({
        enabled: draft.enabled,
        everyDays: Number(draft.everyDays),
        reserve: Number(draft.reserve),
        filters: {
          name: draft.name.trim(),
          saleRange: Number(draft.saleRange),
          priceFrom: Number(draft.priceFrom),
          priceTo: Number(draft.priceTo),
          salesFrom: Number(draft.salesFrom),
          competitionFrom: Number(draft.competitionFrom),
          numberOfProducts: Number(draft.numberOfProducts),
        },
      }),
    }),
    onSuccess: async () => {
      toast.show('Đã lưu cài đặt tự quét.')
      await queryClient.invalidateQueries({ queryKey: ['trending-zik'] })
      onClose()
    },
    onError: (error) => {
      if (error instanceof HttpError && error.fieldErrors) setErrors(error.fieldErrors)
      toast.show(error instanceof HttpError ? error.message : 'Không lưu được cài đặt.', 'error')
    },
  })

  function set<K extends keyof Draft>(key: K, value: Draft[K]) {
    setDraft((current) => ({ ...current, [key]: value }))
  }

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
    <Drawer open onClose={onClose} className="trend-settings" kicker="ZIK Autopilot" title="Cài đặt tự quét"
      description="Máy chủ kiểm mỗi ngày lúc 09:30 (giờ VN) và chỉ quét khi đã tới hạn và còn dư lượt."
      dirty={dirty} busy={save.isPending} initialFocusRef={firstRef}>
      {({ requestClose }) => (
        <form className="trend-settings__form" onSubmit={(event) => { event.preventDefault(); setErrors({}); save.mutate() }}>
          <label className="trend-settings__toggle">
            <input type="checkbox" checked={draft.enabled} onChange={(event) => set('enabled', event.target.checked)} />
            Tự quét Autopilot theo lịch
          </label>
          <div className="trend-settings__grid">
            {number('everyDays', 'Mỗi lượt cách (ngày)', 'everyDays', { min: 1, max: 30, ref: firstRef })}
            {number('reserve', 'Chừa lại cho người (lượt)', 'reserve', { min: 0, max: 10 })}
          </div>

          <fieldset className="trend-settings__filters">
            <legend>Bộ lọc mỗi lượt (Amazon.com)</legend>
            <label className="trend-settings__field">Tên bộ lọc
              <input type="text" maxLength={60} value={draft.name} aria-invalid={fieldError('filters.name') ? true : undefined} onChange={(event) => set('name', event.target.value)} />
              {fieldError('filters.name') ? <small className="trend-settings__error" role="alert">{fieldError('filters.name')}</small> : null}
            </label>
            <div className="trend-settings__grid">
              {number('priceFrom', 'Giá Amazon từ', 'filters.price', { min: 0, step: 0.01, prefix: '$' })}
              {number('priceTo', 'Giá Amazon đến', 'filters.price', { min: 1, step: 0.01, prefix: '$' })}
              {number('salesFrom', 'Bán tối thiểu trên eBay', 'filters.salesFrom', { min: 0 })}
              <label className="trend-settings__field">Trong khoảng
                <AppSelect fullWidth value={draft.saleRange} onChange={(event) => set('saleRange', event.target.value)}>
                  <option value="7">7 ngày</option>
                  <option value="14">14 ngày</option>
                  <option value="30">30 ngày</option>
                </AppSelect>
              </label>
              {number('competitionFrom', 'Cạnh tranh tối thiểu', 'filters.competitionFrom', { min: 0 })}
              {number('numberOfProducts', 'Số sản phẩm mỗi lượt', 'filters.numberOfProducts', { min: 10, max: 200 })}
            </div>
            <small className="trend-settings__hint">Bộ gốc của ZIK (bán ≥ 30, giá $30–500) chỉ ra khoảng 2 sản phẩm/lượt; bộ nới mặc định ra nhiều hơn.</small>
          </fieldset>

          <div className="drawer-actions trend-settings__actions">
            <Button onClick={requestClose}>Hủy</Button>
            <Button type="submit" variant="primary" loading={save.isPending} disabled={!dirty}>Lưu cài đặt</Button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
