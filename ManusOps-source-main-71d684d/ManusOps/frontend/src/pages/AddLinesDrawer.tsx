import { useRef, useState } from 'react'
import { Button, Drawer } from '../ui'

/** Ngăn kéo dán nhiều dòng (keyword / tên shop eBay) — dùng ở tab Keyword và Seller. */
export function AddLinesDrawer({ open, onClose, onSubmit, busy, title, label, placeholder, hint }: {
  open: boolean
  onClose: () => void
  onSubmit: (text: string) => void
  busy: boolean
  title: string
  label: string
  placeholder: string
  hint: string
}) {
  if (!open) return null
  return <AddLinesForm onClose={onClose} onSubmit={onSubmit} busy={busy} title={title} label={label} placeholder={placeholder} hint={hint} />
}

function AddLinesForm({ onClose, onSubmit, busy, title, label, placeholder, hint }: Omit<Parameters<typeof AddLinesDrawer>[0], 'open'>) {
  const [text, setText] = useState('')
  const ref = useRef<HTMLTextAreaElement>(null)
  const lines = text.split(/[\n;]/).map((line) => line.trim()).filter(Boolean)
  return (
    <Drawer open onClose={onClose} title={title} kicker="Nghiên cứu" dirty={text.trim().length > 0} busy={busy} initialFocusRef={ref} className="trend-settings">
      {({ requestClose }) => (
        <form className="trend-settings__form" onSubmit={(event) => { event.preventDefault(); if (lines.length) onSubmit(text) }}>
          <label className="trend-settings__field">
            {label}
            <textarea ref={ref} rows={10} value={text} placeholder={placeholder} onChange={(event) => setText(event.target.value)} />
          </label>
          <small className="trend-settings__hint">{hint}</small>
          <div className="drawer-actions trend-settings__actions">
            <Button onClick={requestClose}>Hủy</Button>
            <Button type="submit" variant="primary" loading={busy} disabled={lines.length === 0 || lines.length > 500}>
              {lines.length > 500 ? 'Quá 500 dòng' : `Thêm ${lines.length || ''}`.trim()}
            </Button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
