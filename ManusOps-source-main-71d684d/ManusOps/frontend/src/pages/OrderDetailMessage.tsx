import { useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { HttpError, apiFetch } from '../api/client'
import { Drawer } from '../components/Drawer'
import { useToast } from '../components/Toast'
import { timeAgo } from '../lib/format'
import type { Conversation, Macro, Order } from '../types'
import { Button, SkeletonText } from '../ui'

type OrderConversation = { conversationId?: string | null; buyerUsername: string; listingId?: string | null }

/** Mẫu trả lời điền sẵn theo đơn đang mở (cùng biến với Tin nhắn + {tracking}). */
function fillMacro(body: string, order: Order): string {
  const tracking = order.lines.find((line) => line.trackingNumber)
  return body
    .replaceAll('{buyer_name}', order.buyerName?.split(' ')[0] || order.buyerUsername || '')
    .replaceAll('{store}', order.storeName ?? '')
    .replaceAll('{item_id}', order.lines[0]?.itemId ?? '')
    .replaceAll('{item_title}', order.lines[0]?.title ?? '')
    .replaceAll('{order_id}', order.ebayOrderId)
    .replaceAll('{tracking}', tracking?.trackingNumber ?? '{tracking}')
}

/**
 * OD.9 (Minsu 2026-09-29: "ấn Nhắn người mua lại chuyển sang khung chat, không tối ưu"): nhắn ngay trên Chi tiết đơn.
 * Có hội thoại → hiện tin gần nhất + trả lời vào đó; chưa có → tin đầu mở hội thoại mới theo listing của đơn.
 * Người dùng bấm Gửi — không tự gửi.
 */
export function OrderDetailMessage({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  if (!open) return null
  return <MessagePanel order={order} onClose={onClose} />
}

function MessagePanel({ order, onClose }: { order: Order; onClose: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const textRef = useRef<HTMLTextAreaElement>(null)
  const [openedAt] = useState(() => Date.now())
  const [text, setText] = useState('')
  const target = useQuery({ queryKey: ['orders', order.id, 'conversation'], queryFn: () => apiFetch<OrderConversation>(`/api/orders/${order.id}/conversation`) })
  const conversationId = target.data?.conversationId ?? null
  const thread = useQuery({ queryKey: ['inbox', conversationId], queryFn: () => apiFetch<Conversation>(`/api/inbox/${conversationId}`), enabled: Boolean(conversationId) })
  const macros = useQuery({ queryKey: ['macros'], queryFn: () => apiFetch<Macro[]>('/api/macros') })
  const recent = (thread.data?.messages ?? []).filter((m) => m.direction !== 'Note').slice(-6)
  const buyerLabel = order.buyerName?.trim() || order.buyerUsername || 'người mua'

  const send = useMutation({
    mutationFn: () => conversationId
      ? apiFetch<Conversation>(`/api/inbox/${conversationId}/reply`, { method: 'POST', body: JSON.stringify({ body: text.trim() }) })
      : apiFetch<OrderConversation>(`/api/orders/${order.id}/message`, { method: 'POST', body: JSON.stringify({ body: text.trim() }) }),
    onSuccess: async () => {
      toast.show(`Đã gửi cho ${buyerLabel}.`)
      setText('')
      await queryClient.invalidateQueries({ queryKey: ['orders', order.id, 'conversation'] })
      await queryClient.invalidateQueries({ queryKey: ['inbox'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Chưa gửi được, thử lại.', 'error'),
  })

  function insert(macro: Macro) {
    const filled = fillMacro(macro.body, order)
    setText((current) => current.trim() ? `${current.trimEnd()}\n\n${filled}` : filled)
    textRef.current?.focus()
  }

  const canSend = text.trim().length > 0 && !target.isLoading && Boolean(order.buyerUsername)

  return (
    <Drawer
      open
      onClose={onClose}
      className="od-msg"
      kicker={`Đơn #${order.ebayOrderId}`}
      title={`Nhắn ${buyerLabel}`}
      description={order.buyerUsername && order.buyerName ? order.buyerUsername : undefined}
      closeLabel="Đóng"
      dirty={text.trim().length > 0}
      dirtyDescription="Tin nhắn chưa gửi. Đóng bây giờ sẽ mất nội dung đã soạn."
      busy={send.isPending}
      initialFocusRef={textRef}
    >
      {() => (
        <form className="od-msg__form" onSubmit={(event) => { event.preventDefault(); if (canSend) send.mutate() }}>
          <section className="od-msg__thread" aria-label="Tin gần nhất">
            {target.isLoading || thread.isLoading ? <SkeletonText lines={3} /> : null}
            {target.isError || thread.isError ? <p className="od-msg__empty">Không tải được hội thoại — vẫn gửi được tin mới.</p> : null}
            {target.data && !conversationId ? <p className="od-msg__empty">Chưa nhắn với người mua này. Tin đầu sẽ mở hội thoại về sản phẩm của đơn.</p> : null}
            {recent.map((m) => (
              <div key={m.id} className={`od-msg__bubble od-msg__bubble--${m.direction === 'Outbound' ? 'out' : 'in'}`}>
                <p>{m.body}</p>
                <small>{m.direction === 'Outbound' ? (m.senderName ?? 'Cửa hàng') : buyerLabel} · {timeAgo(m.sentAt, openedAt)}{m.media.length ? ` · ${m.media.length} tệp` : ''}</small>
              </div>
            ))}
            {conversationId ? <Link className="od-msg__full" to={`/inbox?conversation=${conversationId}`}>Mở đầy đủ trong Tin nhắn</Link> : null}
          </section>

          {macros.data && macros.data.length > 0 ? (
            <div className="od-msg__macros" aria-label="Mẫu trả lời">
              {macros.data.map((macro) => <button key={macro.id} type="button" className="od-msg__macro" title={macro.body} onClick={() => insert(macro)}>{macro.name}</button>)}
            </div>
          ) : null}

          <label className="od-msg__compose">
            <span className="sr-only">Nội dung tin nhắn</span>
            <textarea ref={textRef} value={text} onChange={(event) => setText(event.target.value)} rows={4} maxLength={2000}
              placeholder={`Viết cho ${buyerLabel}… (⌘/Ctrl + Enter để gửi)`}
              onKeyDown={(event) => { if ((event.metaKey || event.ctrlKey) && event.key === 'Enter' && canSend) { event.preventDefault(); send.mutate() } }} />
          </label>

          <div className="drawer-actions od-msg__actions">
            <small>{text.length}/2000</small>
            <Button type="submit" variant="primary" icon="arrow" disabled={!canSend} loading={send.isPending}>Gửi</Button>
          </div>
        </form>
      )}
    </Drawer>
  )
}
