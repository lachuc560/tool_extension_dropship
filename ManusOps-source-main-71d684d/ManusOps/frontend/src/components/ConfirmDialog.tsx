import { useEffect, useRef } from 'react'
import { createPortal } from 'react-dom'
import { Button } from '../ui/Button'
import { useFocusReturn } from './useFocusReturn'

export function ConfirmDialog({
  open,
  title,
  description,
  eyebrow,
  confirmLabel = 'Xác nhận',
  busy = false,
  danger = false,
  onCancel,
  onConfirm,
}: {
  open: boolean
  title: string
  description: string
  eyebrow?: string
  confirmLabel?: string
  busy?: boolean
  danger?: boolean
  onCancel: () => void
  onConfirm: () => void
}) {
  const cancelRef = useRef<HTMLButtonElement>(null)
  useFocusReturn(open)

  useEffect(() => {
    if (!open) return
    cancelRef.current?.focus()
    function onKey(event: KeyboardEvent) {
      if (event.key === 'Escape' && !busy) onCancel()
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [open, busy, onCancel])

  if (!open) return null
  return createPortal(
    <div className="dialog-backdrop" role="presentation" onMouseDown={() => { if (!busy) onCancel() }}>
      <section
        className="confirm-dialog"
        role="alertdialog"
        aria-modal="true"
        aria-labelledby="confirm-dialog-title"
        aria-describedby="confirm-dialog-description"
        onMouseDown={(event) => event.stopPropagation()}
      >
        <div>
          {eyebrow ? <p className="confirm-dialog-eyebrow">{eyebrow}</p> : null}
          <h2 id="confirm-dialog-title">{title}</h2>
          <p id="confirm-dialog-description">{description}</p>
        </div>
        <div className="confirm-dialog-actions">
          <button ref={cancelRef} type="button" className="tsw ui-btn ui-btn--secondary ui-btn--lg" disabled={busy} onClick={onCancel}>Hủy</button>
          <Button variant={danger ? 'critical' : 'primary'} size="lg" disabled={busy} onClick={onConfirm}>
            {busy ? 'Đang xử lý…' : confirmLabel}
          </Button>
        </div>
      </section>
    </div>,
    document.body,
  )
}
