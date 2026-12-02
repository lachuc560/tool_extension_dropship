import { useCallback, useEffect, useRef, useState } from 'react'
import type Konva from 'konva'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import {
  CANVAS, FONTS, FONT_WEIGHTS, LAYER_LABEL, duplicate, hasOverlay, move, newLayer, push, redo, remove, startHistory, undo, update,
  type History, type MockupAsset, type MockupDesign, type MockupLayer, type MockupTemplate,
} from '../lib/mockup'
import { Badge, Banner, Button, EmptyState, ErrorBanner, SkeletonRows } from '../ui'
import { blobToDataUrl, exportStage, uploadAsset } from '../lib/mockupRuntime'
import { MockupCanvas } from './MockupCanvas'

export type EditorTarget = { template: MockupTemplate | null; name: string; tags: string | null; design: MockupDesign }

/**
 * Trình sửa template kiểu Canva: khung 1600×1600, lớp ô sản phẩm / chữ / hình / ảnh, kéo, đổi cỡ, xoay, thứ tự lớp, ẩn, khóa, nhân bản, xóa,
 * hoàn tác / làm lại (Ctrl+Z / Ctrl+Shift+Z), phím mũi tên dịch lớp. Lưu kèm ảnh thu nhỏ xuất từ khung.
 */
export function MockupEditor({ target, product, onClose }: { target: EditorTarget; product: HTMLImageElement | null; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const stage = useRef<Konva.Stage>(null)
  const wrap = useRef<HTMLDivElement>(null)
  const [history, setHistory] = useState<History>(() => startHistory(target.design))
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [name, setName] = useState(target.name)
  const [tags, setTags] = useState(target.tags ?? '')
  const [size, setSize] = useState(560)
  const [pickAsset, setPickAsset] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const design = history.present
  const selected = design.layers.find((l) => l.id === selectedId) ?? null
  const dirty = history.past.length > 0 || name !== target.name || tags !== (target.tags ?? '')

  const lastEdit = useRef<{ key: string; at: number } | null>(null)
  const commit = useCallback((next: MockupDesign) => {
    lastEdit.current = null
    setHistory((h) => push(h, next))
  }, [])
  // Gõ chữ / chỉnh số liên tục trên cùng một ô = một bước hoàn tác (không phải mỗi ký tự một bước).
  const change = useCallback((id: string, patch: Partial<MockupLayer>) => {
    const key = `${id}:${Object.keys(patch).sort().join(',')}`
    const now = Date.now()
    const merge = lastEdit.current?.key === key && now - lastEdit.current.at < 1000
    lastEdit.current = { key, at: now }
    setHistory((h) => (merge && h.past.length > 0 ? { ...h, present: update(h.present, id, patch) } : push(h, update(h.present, id, patch))))
  }, [])

  useEffect(() => {
    const element = wrap.current
    if (!element) return
    const observer = new ResizeObserver(([entry]) => setSize(Math.max(260, Math.min(720, Math.floor(entry.contentRect.width)))))
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (pickAsset) {
        if (event.key === 'Escape') setPickAsset(false)
        return // hộp chọn ảnh đang mở: phím không tác động lên lớp phía sau
      }

      const typing = event.target instanceof HTMLElement && /^(INPUT|TEXTAREA|SELECT)$/.test(event.target.tagName)
      if (typing) return
      const mod = event.metaKey || event.ctrlKey
      if (mod && event.key.toLowerCase() === 'z') {
        event.preventDefault()
        lastEdit.current = null
        setHistory((h) => (event.shiftKey ? redo(h) : undo(h)))
      } else if (mod && event.key.toLowerCase() === 'y') {
        event.preventDefault()
        lastEdit.current = null
        setHistory(redo)
      } else if (selected && !selected.locked && (event.key === 'Delete' || event.key === 'Backspace') && selected.type !== 'product') {
        event.preventDefault()
        commit(remove(design, selected.id))
        setSelectedId(null)
      } else if (selected && !selected.locked && event.key.startsWith('Arrow')) {
        event.preventDefault()
        const step = event.shiftKey ? 20 : 2
        const dx = event.key === 'ArrowLeft' ? -step : event.key === 'ArrowRight' ? step : 0
        const dy = event.key === 'ArrowUp' ? -step : event.key === 'ArrowDown' ? step : 0
        change(selected.id, { x: selected.x + dx, y: selected.y + dy })
      } else if (event.key === 'Escape') {
        setSelectedId(null)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [selected, design, commit, change, pickAsset])

  const save = useMutation({
    mutationFn: async () => {
      setSelectedId(null)
      await new Promise((resolve) => setTimeout(resolve, 30)) // bỏ khung chọn trước khi xuất ảnh thu nhỏ
      const thumbnail = stage.current ? await blobToDataUrl(await exportStage(stage.current, size, { pixels: 480, mime: 'image/jpeg', quality: 0.85 })) : null
      const body = JSON.stringify({ name, tags: tags || null, design, thumbnail })
      return target.template && target.template.canEdit
        ? apiFetch<MockupTemplate>(`/api/mockup/templates/${target.template.id}`, { method: 'PUT', body })
        : apiFetch<MockupTemplate>('/api/mockup/templates', { method: 'POST', body })
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['mockup', 'templates'] })
      toast.show('Đã lưu template.')
      onClose()
    },
    onError: (err) => {
      const fields = err instanceof HttpError && err.fieldErrors ? Object.values(err.fieldErrors).flat() : []
      setError(fields[0] ?? (err instanceof Error ? err.message : 'Không lưu được template.'))
    },
  })

  const add = (layer: MockupLayer) => {
    commit({ ...design, layers: [...design.layers, layer] })
    setSelectedId(layer.id)
  }

  const close = () => {
    if (dirty && !window.confirm('Bỏ các thay đổi chưa lưu?')) return
    onClose()
  }

  return (
    <div className="mockup-editor" role="dialog" aria-modal="true" aria-label="Sửa template mockup">
      <header className="mockup-editor__bar">
        <label className="mockup-editor__name">
          <span className="sr-only">Tên template</span>
          <input value={name} onChange={(event) => setName(event.target.value)} maxLength={80} placeholder="Tên template" />
        </label>
        <input className="mockup-editor__tags" value={tags} onChange={(event) => setTags(event.target.value)} maxLength={200} placeholder="Tag, cách nhau dấu phẩy" aria-label="Tag" />
        <div className="mockup-editor__history">
          <Button size="sm" variant="plain" disabled={history.past.length === 0} onClick={() => { lastEdit.current = null; setHistory(undo) }} aria-label="Hoàn tác">Hoàn tác</Button>
          <Button size="sm" variant="plain" disabled={history.future.length === 0} onClick={() => { lastEdit.current = null; setHistory(redo) }} aria-label="Làm lại">Làm lại</Button>
        </div>
        <Button onClick={close}>Hủy</Button>
        <Button variant="primary" loading={save.isPending} disabled={!name.trim()} onClick={() => { setError(null); save.mutate() }}>Lưu template</Button>
      </header>
      {error ? <div className="mockup-editor__error"><Banner tone="critical" title="Chưa lưu được">{error}</Banner></div> : null}
      <div className="mockup-editor__body">
        <aside className="mockup-editor__tools" aria-label="Thêm lớp và danh sách lớp">
          <p className="mockup-editor__label">Thêm</p>
          <div className="mockup-editor__add">
            <Button size="sm" onClick={() => add(newLayer('text'))}>Chữ / badge</Button>
            <Button size="sm" onClick={() => add(newLayer('shape', { shape: 'rect', radius: 24, fill: '#111827', width: 500, height: 140 }))}>Chữ nhật</Button>
            <Button size="sm" onClick={() => add(newLayer('shape', { shape: 'ellipse', x: CANVAS - 440, y: 40 }))}>Tròn</Button>
            <Button size="sm" onClick={() => add(newLayer('shape', { shape: 'ribbon', fill: '#111827', width: 520, height: 130, x: CANVAS - 560, y: 80 }))}>Ruy băng</Button>
            <Button size="sm" onClick={() => setPickAsset(true)}>Ảnh / logo</Button>
          </div>
          <label className="mockup-editor__field">Màu nền
            <input type="color" value={design.background.slice(0, 7)} onChange={(event) => commit({ ...design, background: event.target.value.toUpperCase() })} />
          </label>
          <p className="mockup-editor__label">Lớp (trên cùng ở đầu)</p>
          <ol className="mockup-editor__layers">
            {[...design.layers].reverse().map((layer) => (
              <li key={layer.id} className={layer.id === selectedId ? 'is-selected' : ''}>
                <button type="button" className="mockup-editor__layer" onClick={() => setSelectedId(layer.id)} aria-pressed={layer.id === selectedId}>
                  <span>{layer.name || LAYER_LABEL[layer.type]}</span>
                  <span className="cell-sub">{LAYER_LABEL[layer.type]}{layer.visible === false ? ' · ẩn' : ''}{layer.locked ? ' · khóa' : ''}</span>
                </button>
                <span className="mockup-editor__layer-actions">
                  <button type="button" aria-label={`Đưa ${layer.name ?? LAYER_LABEL[layer.type]} lên trên`} onClick={() => commit(move(design, layer.id, 'up'))}>↑</button>
                  <button type="button" aria-label={`Đưa ${layer.name ?? LAYER_LABEL[layer.type]} xuống dưới`} onClick={() => commit(move(design, layer.id, 'down'))}>↓</button>
                  <button type="button" aria-label={layer.visible === false ? 'Hiện lớp' : 'Ẩn lớp'} onClick={() => change(layer.id, { visible: layer.visible === false })}>{layer.visible === false ? 'Hiện' : 'Ẩn'}</button>
                  <button type="button" aria-label={layer.locked ? 'Mở khóa lớp' : 'Khóa lớp'} onClick={() => change(layer.id, { locked: !layer.locked })}>{layer.locked ? 'Mở' : 'Khóa'}</button>
                </span>
              </li>
            ))}
          </ol>
        </aside>
        <div className="mockup-editor__stage" ref={wrap}>
          <div className="mockup-editor__canvas" style={{ width: size, height: size }}>
            <MockupCanvas design={design} product={product} size={size} editable selectedId={selectedId} onSelect={setSelectedId} onChange={change} stageRef={stage} />
          </div>
          <p className="cell-sub">Khung {CANVAS}×{CANVAS} px · kéo để dời, kéo góc để đổi cỡ / xoay · mũi tên dịch 2 px (Shift: 20 px) · Delete xóa lớp</p>
          {hasOverlay(design) ? <Badge tone="attention">Có chữ / hình trên ảnh — eBay có thể nhắc với ảnh chính</Badge> : null}
        </div>
        <aside className="mockup-editor__props" aria-label="Thuộc tính lớp đang chọn">
          {selected ? (
            <LayerProps layer={selected} onChange={(patch) => change(selected.id, patch)}
              onDuplicate={() => { const result = duplicate(design, selected.id); commit(result.design); setSelectedId(result.id) }}
              onRemove={() => { commit(remove(design, selected.id)); setSelectedId(null) }} />
          ) : <p className="cell-sub">Chọn một lớp trên khung hoặc trong danh sách để sửa.</p>}
        </aside>
      </div>
      {pickAsset ? (
        <AssetPicker onClose={() => setPickAsset(false)}
          onPick={(asset) => {
            const ratio = asset.height / Math.max(1, asset.width)
            const width = asset.width >= CANVAS * 0.9 ? CANVAS : 360
            add(newLayer('image', { src: asset.url, name: asset.name, width, height: Math.round(width * ratio), x: width === CANVAS ? 0 : 1180, y: width === CANVAS ? 0 : 60 }))
            setPickAsset(false)
          }} />
      ) : null}
    </div>
  )
}

function NumberField({ label, value, min, max, step = 1, onChange }: { label: string; value: number; min: number; max: number; step?: number; onChange: (value: number) => void }) {
  return (
    <label className="mockup-editor__field">{label}
      <input type="number" value={Math.round(value * 100) / 100} min={min} max={max} step={step}
        onChange={(event) => { const next = Number(event.target.value); if (Number.isFinite(next)) onChange(Math.min(max, Math.max(min, next))) }} />
    </label>
  )
}

function ColorField({ label, value, onChange, allowNone = false }: { label: string; value: string | null | undefined; onChange: (value: string | null) => void; allowNone?: boolean }) {
  const none = !value || value.length === 9 && value.endsWith('00')
  return (
    <label className="mockup-editor__field">{label}
      <span className="mockup-editor__color">
        <input type="color" value={(value ?? '#000000').slice(0, 7)} onChange={(event) => onChange(event.target.value.toUpperCase())} />
        {allowNone ? (
          <label className="mockup-editor__none"><input type="checkbox" checked={none} onChange={(event) => onChange(event.target.checked ? '#00000000' : '#111827')} /> Không màu</label>
        ) : null}
      </span>
    </label>
  )
}

function LayerProps({ layer, onChange, onDuplicate, onRemove }: { layer: MockupLayer; onChange: (patch: Partial<MockupLayer>) => void; onDuplicate: () => void; onRemove: () => void }) {
  return (
    <div className="mockup-editor__propgrid">
      <p className="mockup-editor__label">{LAYER_LABEL[layer.type]}</p>
      <label className="mockup-editor__field">Tên lớp
        <input value={layer.name ?? ''} maxLength={60} onChange={(event) => onChange({ name: event.target.value })} />
      </label>
      {layer.type === 'text' ? (
        <>
          <label className="mockup-editor__field">Nội dung
            <textarea rows={2} maxLength={200} value={layer.text ?? ''} onChange={(event) => onChange({ text: event.target.value })} />
          </label>
          <label className="mockup-editor__field">Font
            <select value={layer.fontFamily ?? 'Inter'} onChange={(event) => onChange({ fontFamily: event.target.value })}>
              {FONTS.map((font) => <option key={font} value={font}>{font}</option>)}
            </select>
          </label>
          <div className="mockup-editor__row">
            <NumberField label="Cỡ chữ" value={layer.fontSize ?? 48} min={8} max={600} onChange={(fontSize) => onChange({ fontSize })} />
            <label className="mockup-editor__field">Độ đậm
              <select value={layer.fontWeight ?? 700} onChange={(event) => onChange({ fontWeight: Number(event.target.value) })}>
                {FONT_WEIGHTS.map((weight) => <option key={weight} value={weight}>{weight}</option>)}
              </select>
            </label>
          </div>
          <label className="mockup-editor__field">Căn chữ
            <select value={layer.align ?? 'center'} onChange={(event) => onChange({ align: event.target.value as MockupLayer['align'] })}>
              <option value="left">Trái</option>
              <option value="center">Giữa</option>
              <option value="right">Phải</option>
            </select>
          </label>
          <div className="mockup-editor__row">
            <ColorField label="Màu chữ" value={layer.fill} onChange={(fill) => onChange({ fill })} />
            <ColorField label="Nền" value={layer.background} allowNone onChange={(background) => onChange({ background })} />
          </div>
          <div className="mockup-editor__row">
            <NumberField label="Bo góc" value={layer.radius ?? 0} min={0} max={800} onChange={(radius) => onChange({ radius })} />
            <NumberField label="Đệm" value={layer.padding ?? 0} min={0} max={400} onChange={(padding) => onChange({ padding })} />
          </div>
        </>
      ) : null}
      {layer.type === 'shape' ? (
        <>
          <label className="mockup-editor__field">Kiểu hình
            <select value={layer.shape ?? 'rect'} onChange={(event) => onChange({ shape: event.target.value as MockupLayer['shape'] })}>
              <option value="rect">Chữ nhật</option>
              <option value="ellipse">Tròn / elip</option>
              <option value="ribbon">Ruy băng</option>
            </select>
          </label>
          <div className="mockup-editor__row">
            <ColorField label="Màu" value={layer.fill} onChange={(fill) => onChange({ fill })} />
            <ColorField label="Viền" value={layer.stroke} allowNone onChange={(stroke) => onChange({ stroke })} />
          </div>
          <div className="mockup-editor__row">
            <NumberField label="Độ dày viền" value={layer.strokeWidth ?? 0} min={0} max={200} onChange={(strokeWidth) => onChange({ strokeWidth })} />
            {layer.shape === 'rect' ? <NumberField label="Bo góc" value={layer.radius ?? 0} min={0} max={800} onChange={(radius) => onChange({ radius })} /> : null}
          </div>
        </>
      ) : null}
      <div className="mockup-editor__row">
        <NumberField label="X" value={layer.x} min={-CANVAS} max={2 * CANVAS} onChange={(x) => onChange({ x })} />
        <NumberField label="Y" value={layer.y} min={-CANVAS} max={2 * CANVAS} onChange={(y) => onChange({ y })} />
      </div>
      <div className="mockup-editor__row">
        <NumberField label="Rộng" value={layer.width} min={20} max={3 * CANVAS} onChange={(width) => onChange({ width })} />
        <NumberField label="Cao" value={layer.height} min={20} max={3 * CANVAS} onChange={(height) => onChange({ height })} />
      </div>
      <div className="mockup-editor__row">
        <NumberField label="Xoay (độ)" value={layer.rotation ?? 0} min={-360} max={360} onChange={(rotation) => onChange({ rotation })} />
        <NumberField label="Độ mờ" value={layer.opacity ?? 1} min={0} max={1} step={0.05} onChange={(opacity) => onChange({ opacity })} />
      </div>
      <div className="mockup-editor__align">
        <Button size="sm" onClick={() => onChange({ x: Math.round((CANVAS - layer.width) / 2) })}>Giữa ngang</Button>
        <Button size="sm" onClick={() => onChange({ y: Math.round((CANVAS - layer.height) / 2) })}>Giữa dọc</Button>
      </div>
      {layer.type !== 'product' ? (
        <div className="mockup-editor__align">
          <Button size="sm" onClick={onDuplicate}>Nhân bản</Button>
          <Button size="sm" variant="critical" onClick={onRemove}>Xóa lớp</Button>
        </div>
      ) : <p className="cell-sub">Ô ảnh sản phẩm: ảnh tự vừa khít ô, căn giữa. Không xóa được.</p>}
    </div>
  )
}

function AssetPicker({ onPick, onClose }: { onPick: (asset: MockupAsset) => void; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const assets = useQuery({ queryKey: ['mockup', 'assets'], queryFn: () => apiFetch<MockupAsset[]>('/api/mockup/assets') })
  const upload = useMutation({
    mutationFn: uploadAsset,
    onSuccess: (asset) => {
      void queryClient.invalidateQueries({ queryKey: ['mockup', 'assets'] })
      onPick(asset)
    },
    onError: (err) => toast.show(err instanceof Error ? err.message : 'Không tải được ảnh.', 'error'),
  })
  return (
    <div className="mockup-picker" role="dialog" aria-modal="true" aria-label="Chọn ảnh từ thư viện">
      <div className="mockup-picker__panel">
        <header className="mockup-picker__head">
          <strong>Thư viện ảnh (dùng chung)</strong>
          <label className="ui-btn ui-btn--secondary ui-btn--sm mockup-picker__upload">
            {upload.isPending ? 'Đang tải…' : 'Tải ảnh lên'}
            <input type="file" accept="image/png,image/jpeg,image/webp" className="sr-only" disabled={upload.isPending}
              onChange={(event) => { const file = event.target.files?.[0]; if (file) upload.mutate(file); event.target.value = '' }} />
          </label>
          <Button size="sm" variant="plain" onClick={onClose}>Đóng</Button>
        </header>
        {assets.isLoading ? <SkeletonRows rows={3} label="Đang tải thư viện ảnh…" /> : null}
        {assets.isError ? <ErrorBanner message="Không tải được thư viện ảnh." onRetry={() => void assets.refetch()} /> : null}
        {assets.data && assets.data.length === 0 ? <EmptyState icon="inbox" compact title="Thư viện trống" description="Tải logo, badge hoặc PNG từ Canva lên (PNG / JPG / WebP, ≤ 8 MB)." /> : null}
        {assets.data && assets.data.length > 0 ? (
          <ul className="mockup-picker__grid">
            {assets.data.map((asset) => (
              <li key={asset.id}>
                <button type="button" onClick={() => onPick(asset)} aria-label={`Chọn ${asset.name}`}>
                  <img src={asset.url} alt="" loading="lazy" />
                  <span className="cell-sub">{asset.name}</span>
                </button>
              </li>
            ))}
          </ul>
        ) : null}
      </div>
    </div>
  )
}
