import { useId, useState } from 'react'
import type { CategoryAspectMeta, ProductAspect } from '../types'
import { Badge, Button } from '../ui'
import { AppSelect } from './AppSelect'
import { aspectValueError } from './itemSpecifics'

const sourceLabels = { crawl: 'Từ crawl', map: 'Đã ghép', ai: 'AI đề xuất', user: 'Bạn nhập' }

function SourceBadge({ source }: { source: ProductAspect['source'] }) {
  return <Badge tone={source === 'ai' ? 'warning' : source === 'map' ? 'info' : 'default'}>{sourceLabels[source ?? 'user']}</Badge>
}

export function ItemSpecificsField({ meta, rows, canOperate, onChange }: {
  meta: CategoryAspectMeta
  rows: ProductAspect[]
  canOperate: boolean
  onChange: (values: ProductAspect[]) => void
}) {
  const id = useId()
  const [entry, setEntry] = useState('')
  const multi = meta.cardinality === 'MULTI'
  const values = rows.filter((row) => row.value.trim())
  const single = rows[0]?.value ?? ''
  const selection = meta.mode === 'SELECTION_ONLY'
  const currentLength = Math.max(entry.length, ...rows.map((row) => row.value.length), 0)

  function change(value: string) {
    if (!canOperate || aspectValueError(meta, value)) return
    if (!multi) onChange([{ name: meta.name, value, source: 'user' }])
    else if (value.trim() && !values.some((row) => row.value === value.trim())) {
      onChange([...values, { name: meta.name, value: value.trim(), source: 'user' }])
      setEntry('')
    }
  }

  return <div className="isf-field">
    <div className="isf-field-heading">
      <label htmlFor={id}>{meta.name}</label>
      {!multi && values[0] ? <SourceBadge source={values[0].source} /> : null}
    </div>
    {selection ? <AppSelect id={id} aria-label={meta.name} aria-describedby={`${id}-hint`} fullWidth showSearch
      disabled={!canOperate} value={multi ? undefined : single || undefined} placeholder="Chọn giá trị" allowClear={!multi}
      options={meta.values.map((value) => ({ value, label: value, disabled: multi && values.some((row) => row.value === value) }))}
      onValueChange={(value) => change(value ?? '')}
    /> : <div className="isf-entry">
      <input id={id} aria-label={meta.name} aria-describedby={`${id}-hint`} list={`${id}-values`} disabled={!canOperate}
        value={multi ? entry : single} maxLength={meta.maxLength ?? undefined} placeholder={multi ? 'Nhập giá trị rồi Enter' : 'Nhập hoặc chọn gợi ý'}
        onChange={(event) => multi ? setEntry(event.target.value) : change(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === 'Enter' && !event.nativeEvent.isComposing) {
            event.preventDefault()
            if (multi) change(entry)
          }
        }} />
      <datalist id={`${id}-values`}>{meta.values.map((value) => <option key={value} value={value} />)}</datalist>
      {multi && canOperate ? <Button size="sm" disabled={!entry.trim()} onClick={() => change(entry)}>Thêm</Button> : null}
    </div>}
    {multi && values.length ? <div className="isf-chips" aria-label={`Giá trị ${meta.name}`}>
      {values.map((row, index) => <span className="isf-chip" key={`${row.value}-${index}`}>
        <span>{row.value}</span><SourceBadge source={row.source} />
        {canOperate ? <Button size="sm" variant="plain" aria-label={`Xoá ${meta.name}: ${row.value}`} onClick={() => {
          const next = values.filter((_, at) => at !== index)
          onChange(next.length ? next : [{ name: meta.name, value: '', source: 'user' }])
        }}>×</Button> : null}
      </span>)}
    </div> : null}
    <div id={`${id}-hint`} className="isf-hint">
      {meta.required ? <span className="isf-required">Bắt buộc</span> : meta.recommended ? <span>eBay gợi ý</span> : null}
      {meta.maxLength ? <span>{currentLength >= meta.maxLength * .8 ? `${currentLength}/${meta.maxLength} ký tự` : `Tối đa ${meta.maxLength} ký tự`}</span> : null}
      {multi ? <span>Có thể chọn nhiều giá trị</span> : null}
      {meta.valuesTruncated ? <span>eBay còn giá trị gợi ý chưa tải hết.</span> : null}
    </div>
  </div>
}
