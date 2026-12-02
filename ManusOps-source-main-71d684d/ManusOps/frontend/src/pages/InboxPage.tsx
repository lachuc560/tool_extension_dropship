import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { AppSelect } from '../components/AppSelect'
import { Icon } from '../components/Icon'
import { InfoPanel } from '../components/InfoPanel'
import { TaskComposer } from '../features/tasks/TaskComposer'
import { useToast } from '../components/Toast'
import { useAuth } from '../auth/AuthContext'
import { initials } from '../lib/format'
import { markConversationsReadInCache, patchConversationCaches } from '../lib/optimistic'
import { useListParams, useParamListState, useParamSearch, useParamState } from '../lib/useListParams'
import { Badge, Banner, Button, Card, EmptyState, ErrorBanner, FilterChip, LinkButton, Page, PageHeader, SkeletonRows, type BadgeTone } from '../ui'
import type { Conversation, ConversationState, Macro, Order, User } from '../types'
import './InboxPage.css'

// G2a: bộ lọc hộp thư nằm trên cùng, danh sách 380px cạnh hội thoại. Mọi bộ lọc, quyền và thao tác vẫn dùng logic cũ.

const STATE_LABELS: Record<ConversationState, string> = {
  Open: 'Đang mở',
  WaitingBuyer: 'Chờ người mua',
  Done: 'Hoàn tất',
}

/** Các "hộp" ở cột trái — mỗi hộp là một cách lọc, giống Inbox / From members / Unread… của eBay. */
type MailBox = 'member' | 'memberUnread' | 'awaiting' | 'mine' | 'sent' | 'waiting' | 'done' | 'ebay' | 'ebayUnread' | 'all'
const BOXES: { id: MailBox; label: string; group: 'buyer' | 'ebay' | 'all' }[] = [
  { id: 'member', label: 'Từ người mua', group: 'buyer' },
  { id: 'memberUnread', label: 'Chưa đọc', group: 'buyer' },
  { id: 'awaiting', label: 'Chờ phản hồi', group: 'buyer' },
  { id: 'mine', label: 'Của tôi', group: 'buyer' },
  { id: 'sent', label: 'Đã trả lời', group: 'buyer' },
  { id: 'waiting', label: 'Đang chờ khách', group: 'buyer' },
  { id: 'done', label: 'Hoàn tất', group: 'buyer' },
  { id: 'ebay', label: 'Từ eBay', group: 'ebay' },
  { id: 'ebayUnread', label: 'Chưa đọc từ eBay', group: 'ebay' },
  { id: 'all', label: 'Tất cả', group: 'all' },
]

function inBox(c: Conversation, box: MailBox, myId?: string): boolean {
  const member = c.kind !== 'Ebay'
  switch (box) {
    case 'member': return member
    case 'memberUnread': return member && c.unread
    case 'awaiting': return member && c.awaitingReply
    case 'mine': return member && c.assigneeUserId === myId
    case 'sent': return member && c.lastMessageDirection === 'Outbound'
    case 'waiting': return member && c.state === 'WaitingBuyer'
    case 'done': return member && c.state === 'Done'
    case 'ebay': return !member
    case 'ebayUnread': return !member && c.unread
    default: return true
  }
}

/** SLA trả lời 12 giờ: quá hạn = đỏ, dưới 3 giờ = cam, còn lại = xám. `now` là mốc tải dữ liệu, không lấy giờ lúc render. */
function replySla(conversation: Conversation, now: number): { label: string; tone: BadgeTone; late: boolean } | null {
  if (!conversation.awaitingReply || !conversation.replyDueAt) return null
  const hours = (new Date(conversation.replyDueAt).getTime() - now) / 3_600_000
  if (hours < 0) return { label: `Trễ hạn trả lời ${Math.round(Math.abs(hours))} giờ`, tone: 'critical', late: true }
  if (hours < 3) return { label: `Còn ${Math.round(hours * 60)} phút`, tone: 'warning', late: false }
  return { label: `Còn ${Math.round(hours)} giờ`, tone: 'default', late: false }
}

/** "12 ph", "4 g", "3 ng", "24/08" — ngắn như cột thời gian của eBay. */
function shortAgo(iso: string, now: number): string {
  const minutes = Math.max(0, Math.round((now - new Date(iso).getTime()) / 60_000))
  if (minutes < 60) return `${minutes} ph`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `${hours} g`
  const days = Math.round(hours / 24)
  if (days < 7) return `${days} ng`
  return new Date(iso).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })
}

function fullTime(iso: string): string {
  return new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

function dayLabel(iso: string, now: number): string {
  const date = new Date(iso)
  const today = new Date(now)
  const sameDay = (a: Date, b: Date) => a.toDateString() === b.toDateString()
  if (sameDay(date, today)) return 'Hôm nay'
  const yesterday = new Date(today)
  yesterday.setDate(today.getDate() - 1)
  if (sameDay(date, yesterday)) return 'Hôm qua'
  return date.toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' })
}

function conversationTitle(c: Pick<Conversation, 'kind' | 'buyerUsername'> | undefined): string {
  if (!c) return 'Người mua'
  if (c.kind === 'Ebay') return 'eBay'
  return c.buyerUsername || 'Người mua'
}

function fillMacro(body: string, conversation: Conversation, latestOrder?: Order): string {
  return body
    .replaceAll('{buyer_name}', conversation.buyerUsername)
    .replaceAll('{store}', conversation.storeName ?? '')
    .replaceAll('{item_id}', conversation.itemId ?? '')
    .replaceAll('{item_title}', conversation.itemTitle ?? conversation.itemId ?? '')
    .replaceAll('{order_id}', latestOrder?.ebayOrderId ?? conversation.ebayOrderId ?? '{order_id}')
}

function Avatar({ name, size = 'md', className }: { name?: string | null; size?: 'sm' | 'md' | 'lg'; className?: string }) {
  const tone = [...(name ?? '')].reduce((sum, character) => sum + character.charCodeAt(0), 0) % 12 + 1
  return <span className={`inbox-avatar inbox-avatar--${size} inbox-avatar--tone-${tone}${className ? ` ${className}` : ''}`} aria-hidden="true">{initials(name)}</span>
}

/** Biểu tượng kẹp giấy vẽ tại chỗ vì bộ Icon nền chưa có `paperclip` (ghi ở handoff mục 8). */
function AttachmentMark() {
  return (
    <span className="inbox-row__mark" role="img" aria-label="Có tệp đính kèm" title="Có tệp đính kèm">
      <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M21.44 11.05l-9.19 9.19a6 6 0 0 1-8.49-8.49l9.19-9.19a4 4 0 0 1 5.66 5.66l-9.2 9.19a2 2 0 0 1-2.83-2.83l8.49-8.48" />
      </svg>
    </span>
  )
}

function MessageMedia({ media }: { media: Conversation['messages'][number]['media'] | undefined }) {
  if (!media?.length) return null
  return (
    <div className="inbox-media">
      {media.map((item, index) => item.type.toUpperCase() === 'IMAGE' ? (
        <a
          key={`${item.url}-${index}`}
          className="inbox-media__image"
          href={item.url}
          target="_blank"
          rel="noreferrer"
          aria-label={`Mở ${item.name || 'ảnh đính kèm'} trong tab mới`}
        >
          <img src={item.url} alt={item.name || 'Ảnh đính kèm'} width="96" height="96" loading="lazy" />
        </a>
      ) : (
        <a key={`${item.url}-${index}`} className="inbox-media__file" href={item.url} target="_blank" rel="noreferrer">
          <span>{item.name || 'Tệp đính kèm'}</span>
          <small>{item.type}</small>
        </a>
      ))}
    </div>
  )
}

export function InboxPage() {
  const toast = useToast()
  const { user } = useAuth()
  const canOperate = user?.role !== 'Accountant'
  const queryClient = useQueryClient()
  const [searchParams] = useSearchParams()
  const linkedConversationId = searchParams.get('conversation')
  const [selectedId, setSelectedId] = useState<string | null>(linkedConversationId)
  const [reply, setReply] = useState('')
  const [noteMode, setNoteMode] = useState(false)
  const { patch: patchParams } = useListParams()
  // box rỗng = chưa chọn tay: suy ra từ hội thoại đang mở (deep-link) để danh sách luôn khớp thread.
  const [boxParam] = useParamState('box')
  const [search, setSearch] = useParamSearch('q')
  const [taskComposerOpen, setTaskComposerOpen] = useState(false)
  const [storeFilter, setStoreFilter] = useParamListState('store')
  const [expandedEmails, setExpandedEmails] = useState<Set<string>>(new Set())
  // Cuộn xuống tin mới nhất mỗi khi mở hội thoại hoặc có tin mới — như eBay/chat thông thường.
  const messagesRef = useRef<HTMLDivElement>(null)
  const list = useQuery({ queryKey: ['inbox'], queryFn: () => apiFetch<Conversation[]>('/api/inbox') })
  const detail = useQuery({
    queryKey: ['inbox', selectedId],
    queryFn: () => apiFetch<Conversation>(`/api/inbox/${selectedId}`),
    enabled: Boolean(selectedId),
  })
  const users = useQuery({ queryKey: ['users'], queryFn: () => apiFetch<User[]>('/api/users') })
  const macros = useQuery({ queryKey: ['macros'], queryFn: () => apiFetch<Macro[]>('/api/macros') })
  const thread = detail.data
  const isEbayMail = thread?.kind === 'Ebay'
  const messageCount = thread?.messages.length ?? 0
  // Mốc "bây giờ" = lúc react-query tải xong (không Date.now() trong render); chưa có dữ liệu thì chưa vẽ dòng nào.
  const listNow = list.dataUpdatedAt
  const threadNow = detail.dataUpdatedAt
  useEffect(() => {
    const node = messagesRef.current
    if (node) node.scrollTop = node.scrollHeight
  }, [selectedId, messageCount])
  // Còn nháp chưa gửi thì trình duyệt hỏi trước khi đóng/tải lại tab (mất nháp là lỗi hay gặp khi trả lời dài).
  useEffect(() => {
    if (!reply.trim()) return
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault() }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [reply])
  const box: MailBox = (BOXES.some((b) => b.id === boxParam) ? boxParam : thread?.kind === 'Ebay' ? 'ebay' : 'member') as MailBox
  const buyerOrders = useQuery({
    queryKey: ['orders', 'buyer', thread?.buyerUsername],
    queryFn: () => apiFetch<Order[]>(`/api/orders?search=${encodeURIComponent(thread?.buyerUsername ?? '')}`),
    enabled: Boolean(thread?.buyerUsername) && !isEbayMail,
  })

  const send = useMutation({
    mutationFn: () => apiFetch<Conversation>(
      noteMode ? `/api/inbox/${selectedId}/notes` : `/api/inbox/${selectedId}/reply`,
      { method: 'POST', body: JSON.stringify({ body: reply }) },
    ),
    onSuccess: async () => {
      setReply('')
      toast.show(noteMode ? 'Đã lưu ghi chú nội bộ.' : 'Đã gửi phản hồi.')
      setNoteMode(false)
      await queryClient.invalidateQueries({ queryKey: ['inbox'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể gửi.', 'error'),
  })
  const aiSuggest = useMutation({
    mutationFn: () => apiFetch<{ reply: string; source: string; label: string }>(`/api/inbox/${selectedId}/ai-reply`, { method: 'POST', body: JSON.stringify({}) }),
    onSuccess: (result) => {
      setNoteMode(false)
      setReply(result.reply)
      toast.show(result.source === 'model'
        ? 'AI đã soạn bản nháp. Hãy kiểm tra kỹ, chỉnh sửa rồi mới gửi.'
        : 'Đã tạo khung phản hồi lịch sự. AI chưa được cấu hình nên chưa có nội dung chi tiết; hãy chỉnh sửa rồi gửi.')
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'AI không thể tạo đề xuất.', 'error'),
  })
  // Cập nhật lạc quan: đổi ngay trên danh sách và thread, máy chủ từ chối thì trả lại.
  const setState = useMutation({
    mutationFn: (state: string) => apiFetch<Conversation>(`/api/inbox/${selectedId}/state`, { method: 'PUT', body: JSON.stringify({ state }) }),
    onMutate: async (state) => {
      await queryClient.cancelQueries({ queryKey: ['inbox'] })
      return { rollback: patchConversationCaches(queryClient, selectedId, { state: state as ConversationState }) }
    },
    onSuccess: (row) => {
      toast.show(`Hội thoại → ${STATE_LABELS[row.state]}.`)
      patchConversationCaches(queryClient, row.id, { state: row.state, awaitingReply: row.awaitingReply, replyDueAt: row.replyDueAt })
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể cập nhật trạng thái.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['inbox'] }),
  })
  const setAssignee = useMutation({
    mutationFn: (userId: string) => apiFetch<Conversation>(`/api/inbox/${selectedId}/assignee`, { method: 'PUT', body: JSON.stringify({ assigneeUserId: userId || null }) }),
    onMutate: async (userId) => {
      await queryClient.cancelQueries({ queryKey: ['inbox'] })
      const member = (users.data ?? []).find((u) => u.id === userId)
      return { rollback: patchConversationCaches(queryClient, selectedId, { assigneeUserId: userId || null, assigneeName: member?.displayName ?? null }) }
    },
    onSuccess: (row) => {
      toast.show(row.assigneeName ? `Đã giao cho ${row.assigneeName}.` : 'Đã bỏ người phụ trách.')
      patchConversationCaches(queryClient, row.id, { assigneeUserId: row.assigneeUserId, assigneeName: row.assigneeName })
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể giao việc.', 'error')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['inbox'] }),
  })
  const saveMacro = useMutation({
    mutationFn: (payload: { name: string; body: string }) => apiFetch<Macro>('/api/macros', { method: 'POST', body: JSON.stringify(payload) }),
    onSuccess: async () => {
      toast.show('Đã lưu mẫu phản hồi.')
      await queryClient.invalidateQueries({ queryKey: ['macros'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể lưu mẫu.', 'error'),
  })
  const deleteMacro = useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/macros/${id}`, { method: 'DELETE' }),
    onSuccess: async () => {
      toast.show('Đã xóa mẫu.')
      await queryClient.invalidateQueries({ queryKey: ['macros'] })
    },
  })
  const syncNow = useMutation({
    mutationFn: () => apiFetch<{ synced: number }>('/api/inbox/sync', { method: 'POST', body: JSON.stringify(storeFilter.length === 1 ? { ebayAccountId: storeFilter[0] } : {}) }),
    onSuccess: async (result) => {
      toast.show(result.synced > 0 ? `Đã kéo tin mới cho ${result.synced} cửa hàng.` : 'Không có cửa hàng đang hoạt động trong phạm vi.')
      await queryClient.invalidateQueries({ queryKey: ['inbox'] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Đồng bộ thất bại.', 'error'),
  })
  const markAllRead = useMutation({
    mutationFn: () => apiFetch<{ marked: number }>('/api/inbox/mark-all-read', { method: 'POST', body: JSON.stringify({ kind: box === 'ebay' || box === 'ebayUnread' ? 'Ebay' : 'Member' }) }),
    onMutate: async () => {
      await queryClient.cancelQueries({ queryKey: ['inbox'] })
      return { rollback: markConversationsReadInCache(queryClient, box === 'ebay' || box === 'ebayUnread' ? 'Ebay' : 'Member') }
    },
    onSuccess: async (result) => {
      toast.show(result.marked > 0 ? `Đã đánh dấu ${result.marked} hội thoại là đã đọc.` : 'Không có hội thoại chưa đọc.')
      await queryClient.invalidateQueries({ queryKey: ['inbox'] })
      await queryClient.invalidateQueries({ queryKey: ['dashboard'] })
    },
    onError: (error, _vars, context) => {
      context?.rollback()
      toast.show(error instanceof HttpError ? error.message : 'Không thể đánh dấu đã đọc.', 'error')
    },
  })

  const allRows = useMemo(() => list.data ?? [], [list.data])
  const boxCounts = useMemo(
    () => Object.fromEntries(BOXES.map((b) => [b.id, allRows.filter((c) => inBox(c, b.id, user?.id)).length])) as Record<MailBox, number>,
    [allRows, user?.id],
  )
  // Hội thoại khách đã quá SLA: hộp "Chờ phản hồi" chuyển badge đỏ để thấy ngay từ cột trái.
  const lateCount = useMemo(() => allRows.filter((c) => replySla(c, listNow)?.late).length, [allRows, listNow])
  const storeOptions = useMemo(() => {
    const map = new Map<string, string>()
    for (const item of allRows) if (!map.has(item.ebayAccountId)) map.set(item.ebayAccountId, item.storeName || 'Cửa hàng eBay')
    return [...map.entries()].map(([id, label]) => ({ id, label }))
  }, [allRows])
  const filtered = useMemo(() => {
    const needle = search.trim().toLowerCase()
    return allRows.filter((item) => {
      if (!inBox(item, box, user?.id)) return false
      if (storeFilter.length > 0 && !storeFilter.includes(item.ebayAccountId)) return false
      if (!needle) return true
      return `${item.buyerUsername} ${item.subject ?? ''} ${item.itemTitle ?? ''} ${item.ebayOrderId ?? ''} ${item.lastMessagePreview ?? ''} ${item.storeName ?? ''} ${item.assigneeName ?? ''}`.toLowerCase().includes(needle)
    })
  }, [allRows, box, search, storeFilter, user?.id])

  const teamUsers = (users.data ?? []).filter((u) => u.isActive)
  const latestOrder = buyerOrders.data?.find((o) => o.id === thread?.orderId) ?? buyerOrders.data?.[0]
  // Có mã listing thì chỉ tin tên/ảnh khớp đúng listing đó; đơn khác của người mua không được đóng vai "sản phẩm đang hỏi".
  const itemTitle = thread?.itemTitle || (thread?.itemId ? null : latestOrder?.lines[0]?.title) || null
  const itemImage = thread?.itemImageUrl || (thread?.itemId ? null : latestOrder?.lines[0]?.imageUrl) || null
  const orderId = thread?.orderId ?? latestOrder?.id ?? null
  const threadSla = thread ? replySla(thread, threadNow) : null
  const unreadInBox = filtered.filter((c) => c.unread).length
  const ebayBox = box === 'ebay' || box === 'ebayUnread'

  function insertMacro(macro: Macro) {
    if (!thread) return
    setNoteMode(false)
    setReply(fillMacro(macro.body, thread, latestOrder))
  }
  function saveCurrentAsMacro() {
    if (!reply.trim()) { toast.show('Hãy nhập nội dung trước khi lưu thành mẫu.', 'error'); return }
    const name = window.prompt('Tên mẫu (ví dụ: "Gửi mã vận đơn"):')?.trim()
    if (!name) return
    saveMacro.mutate({ name, body: reply })
  }
  function openBox(next: MailBox) {
    patchParams({ box: next })
    setSelectedId(null)
  }
  function openConversation(id: string) {
    setSelectedId(id)
    setNoteMode(false)
  }

  const navItem = (b: (typeof BOXES)[number]) => {
    const count = boxCounts[b.id]
    const current = box === b.id
    // Chỉ ba hộp cần chú ý mới có badge màu: Chưa đọc (xanh), Chờ phản hồi (cam; đỏ khi có hội thoại quá SLA), Chưa đọc từ eBay (xám).
    const tone: BadgeTone | null = b.id === 'memberUnread' ? 'info' : b.id === 'awaiting' ? (lateCount > 0 ? 'critical' : 'warning') : b.id === 'ebayUnread' ? 'default' : null
    return (
      <button key={b.id} type="button" className={`tsw inbox-nav__item${current ? ' on' : ''}`} aria-current={current ? 'true' : undefined} onClick={() => openBox(b.id)}>
        <span className="inbox-nav__label">{b.label}</span>
        {tone && count > 0
          ? <Badge tone={tone}>{count}</Badge>
          : <span className="inbox-nav__count">{list.isSuccess ? count : list.isError ? '–' : '…'}</span>}
      </button>
    )
  }

  const headerActions = canOperate ? (
    <>
      {unreadInBox > 0 ? (
        <Button icon="check" loading={markAllRead.isPending} onClick={() => markAllRead.mutate()}>Đọc tất cả ({unreadInBox})</Button>
      ) : null}
      <Button icon="refresh" loading={syncNow.isPending} onClick={() => syncNow.mutate()}>{syncNow.isPending ? 'Đang đồng bộ…' : 'Đồng bộ'}</Button>
    </>
  ) : undefined

  return (
    <Page width="full" className="inbox-page">
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: '/' }, { label: 'Tin nhắn' }]}
        title="Tin nhắn"
        info={(
          <InfoPanel title="Hướng dẫn Tin nhắn" sections={[
            { h: 'Bố cục', p: 'Bộ lọc hộp thư ở trên danh sách hội thoại; khung bên phải hiển thị tin nhắn, sản phẩm và mã đơn liên quan.' },
            { h: 'Hạn trả lời', p: 'Thời hạn 12 giờ tính từ tin gần nhất của người mua. Còn dưới 3 giờ chuyển cam; quá hạn chuyển đỏ. Thư hệ thống eBay không tính hạn trả lời.' },
            { h: 'Đồng bộ', p: 'Tin nhắn tự kéo mỗi 5 phút. Bấm Đồng bộ để kéo ngay; đang lọc một cửa hàng thì chỉ kéo cửa hàng đó.' },
            { h: 'AI và mẫu trả lời', p: 'AI chỉ soạn bản nháp. Nhân viên kiểm tra, chỉnh rồi gửi. Ghi chú nội bộ không bao giờ hiện cho người mua.' },
          ]} />
        )}
        meta={list.isSuccess ? `${boxCounts.awaiting} chờ phản hồi · ${boxCounts.memberUnread} chưa đọc · ${boxCounts.mine} của tôi` : undefined}
        secondaryActions={headerActions}
      />

      {!canOperate ? <Banner tone="info">Kế toán chỉ có quyền xem hội thoại và đơn hàng liên kết.</Banner> : null}

      <Card flush className={`inbox-layout${selectedId ? ' has-thread' : ''}`}>
        <nav className="inbox-nav" aria-label="Hộp thư">
          <p className="inbox-nav__group">Người mua</p>
          {BOXES.filter((b) => b.group === 'buyer').map(navItem)}
          <p className="inbox-nav__group">Hệ thống</p>
          {BOXES.filter((b) => b.group === 'ebay').map(navItem)}
          {BOXES.filter((b) => b.group === 'all').map(navItem)}
        </nav>

        <section className="inbox-list" aria-label="Danh sách hội thoại">
          <div className="inbox-search" role="search">
            <label className="inbox-search__field">
              <span className="sr-only">Tìm hội thoại</span>
              <Icon name="search" size={16} className="inbox-search__icon" />
              <input type="search" name="q" autoComplete="off" spellCheck={false} value={search} onChange={(event) => setSearch(event.target.value)} placeholder={ebayBox ? 'Tìm trong thư eBay…' : 'Tìm người mua, sản phẩm, mã đơn…'} />
            </label>
            {storeOptions.length > 1 ? <FilterChip label="Cửa hàng" options={storeOptions} selected={storeFilter} onChange={setStoreFilter} /> : null}
          </div>
          <div className="inbox-list__scroll">
            {list.isLoading ? <SkeletonRows rows={6} thumb label="Đang tải hội thoại…" className="inbox-skeleton" /> : null}
            {list.isError ? <ErrorBanner className="inbox-list__banner" title="Không tải được hộp thư" message={list.error instanceof HttpError ? list.error.message : undefined} onRetry={() => list.refetch()} /> : null}
            {filtered.map((c) => {
              const sla = replySla(c, listNow)
              const isMail = c.kind === 'Ebay'
              const selected = selectedId === c.id
              return (
                <button
                  key={c.id}
                  type="button"
                  className={`tsw inbox-row${selected ? ' is-selected' : ''}${c.unread ? ' is-unread' : ''}`}
                  aria-current={selected ? 'true' : undefined}
                  onClick={() => openConversation(c.id)}
                >
                  <span className="inbox-row__dot" aria-hidden="true" />
                  {c.unread ? <span className="sr-only">Chưa đọc.</span> : null}
                  <Avatar name={isMail ? 'eBay' : c.buyerUsername} size="lg" className="inbox-row__avatar-main" />
                  <span className="inbox-row__body">
                    <span className="inbox-row__top">
                      <span className="inbox-row__title">{conversationTitle(c)}</span>
                      {c.assigneeName ? <Avatar name={c.assigneeName} size="sm" className="inbox-row__assignee" /> : null}
                      <time className="inbox-row__time" dateTime={c.lastMessageAt} title={fullTime(c.lastMessageAt)}>{shortAgo(c.lastMessageAt, listNow)}</time>
                    </span>
                    {isMail
                      ? <span className="inbox-row__sub">{c.lastMessageHasMedia ? <AttachmentMark /> : null}{c.subject || c.lastMessagePreview || 'Thư hệ thống eBay'}</span>
                      : <span className="inbox-row__sub">{c.itemTitle || (c.itemId ? `Listing ${c.itemId}` : c.ebayOrderId ? `Đơn #${c.ebayOrderId}` : c.storeName || 'Cửa hàng eBay')}</span>}
                    {!isMail && (c.lastMessagePreview || c.lastMessageHasMedia || sla) ? (
                      <span className="inbox-row__last">
                        <span className={`inbox-row__preview${c.lastMessageDirection === 'Outbound' ? ' is-replied' : ''}`}>
                          {c.lastMessageDirection === 'Outbound' ? <span className="inbox-row__mark" title="Tin cuối do cửa hàng gửi">↩</span> : null}
                          {c.lastMessageHasMedia ? <AttachmentMark /> : null}
                          {c.lastMessagePreview}
                        </span>
                        {sla ? <Badge tone={sla.tone}>{sla.label}</Badge> : null}
                      </span>
                    ) : null}
                  </span>
                </button>
              )
            })}
            {list.isSuccess && allRows.length > 0 && filtered.length === 0 ? (
              <EmptyState compact icon="inbox" title="Hộp này chưa có hội thoại" description={search.trim() || storeFilter.length > 0 ? 'Thử đổi từ khóa hoặc bỏ lọc cửa hàng.' : 'Hội thoại sẽ xuất hiện khi có tin phù hợp.'} />
            ) : null}
            {list.isSuccess && allRows.length === 0 ? (
              <EmptyState
                compact
                icon="inbox"
                title="Chưa đồng bộ tin nhắn nào"
                description="Tin nhắn tự kéo mỗi 5 phút sau khi kết nối cửa hàng."
                action={canOperate ? <Button size="sm" icon="refresh" loading={syncNow.isPending} onClick={() => syncNow.mutate()}>Đồng bộ ngay</Button> : undefined}
              />
            ) : null}
          </div>
        </section>

        <section className={`inbox-thread${selectedId ? '' : ' inbox-thread--empty'}`} aria-label="Hội thoại">
          {!selectedId ? (
            <div className="inbox-thread__empty">
              <EmptyState icon="chat" title="Chọn một hội thoại" description="Tin nhắn, sản phẩm và mã đơn liên quan sẽ hiển thị tại đây." />
            </div>
          ) : (
            <>
              <header className="inbox-thread__head">
                <Button className="inbox-thread__back" iconOnly icon="previous" aria-label="Quay lại danh sách" onClick={() => setSelectedId(null)} />
                <Avatar name={isEbayMail ? 'e' : thread?.buyerUsername} size="lg" />
                <div className="inbox-thread__who">
                  <strong>{detail.isLoading ? 'Đang mở hội thoại…' : conversationTitle(thread)}</strong>
                  <span>{isEbayMail ? `Thư hệ thống · ${thread?.storeName || 'Cửa hàng'}` : `${thread?.storeName || 'Cửa hàng eBay'}${thread?.assigneeName ? ` · ${thread.assigneeName} phụ trách` : ''}`}</span>
                </div>
                {thread ? (
                  <div className="inbox-thread__controls">
                    {isEbayMail ? (
                      <>
                        <Badge>Chỉ đọc</Badge>
                        {canOperate ? <Button icon="plus" title="Tạo công việc cho bộ phận Tài nguyên từ thư này" onClick={() => setTaskComposerOpen(true)}>Tạo việc từ thư</Button> : null}
                      </>
                    ) : !canOperate ? <Badge>Chỉ xem</Badge> : (
                      <>
                        {threadSla ? <Badge tone={threadSla.tone} dot={threadSla.tone !== 'default'}>{threadSla.label}</Badge> : null}
                        {thread.orderId || latestOrder ? <LinkButton variant="secondary" size="sm" to={`/orders/${thread.orderId ?? latestOrder!.id}`}>Mở đơn</LinkButton> : null}
                        {thread.state !== 'Done' ? <Button variant="primary" size="sm" loading={setState.isPending} onClick={() => setState.mutate('Done')}>Hoàn tất</Button> : null}
                        {user && thread.assigneeUserId !== user.id ? <Button disabled={setAssignee.isPending} onClick={() => setAssignee.mutate(user.id)}>Giao cho tôi</Button> : null}
                        <AppSelect aria-label="Trạng thái hội thoại" value={thread.state} onChange={(event) => setState.mutate(event.target.value)} disabled={setState.isPending}>
                          {(Object.keys(STATE_LABELS) as ConversationState[]).map((key) => <option key={key} value={key}>{STATE_LABELS[key]}</option>)}
                        </AppSelect>
                        <AppSelect aria-label="Người phụ trách" value={thread.assigneeUserId ?? ''} onChange={(event) => setAssignee.mutate(event.target.value)} disabled={setAssignee.isPending}>
                          <option value="">Chưa giao</option>
                          {teamUsers.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
                        </AppSelect>
                      </>
                    )}
                  </div>
                ) : null}
              </header>

              {!isEbayMail && thread ? (
                <div className="inbox-thread__item">
                  <span className="inbox-thumb">{itemImage ? <img src={itemImage} alt="" width="48" height="48" /> : <Icon name="product" size={22} />}</span>
                  <div className="inbox-thread__item-body">
                    <strong title={itemTitle ?? undefined}>{itemTitle || (thread.itemId ? 'Chưa lấy được tên sản phẩm' : 'Chưa khớp được sản phẩm')}</strong>
                    {thread.itemId ? (
                      <span>
                        Listing <span className="mono">{thread.itemId}</span> · <a className="tlink" href={`https://www.ebay.com/itm/${encodeURIComponent(thread.itemId)}`} target="_blank" rel="noopener noreferrer">Xem trên eBay ↗</a>
                      </span>
                    ) : null}
                    <span>
                      {orderId
                        ? <>{thread.orderMatchesItem ? 'Mã đơn' : thread.itemId ? 'Người mua chưa mua listing này · đơn gần nhất' : 'Đơn gần nhất'}: <Link className="tlink mono" to={`/orders/${orderId}`}>{thread.ebayOrderId ?? latestOrder?.ebayOrderId}</Link></>
                        : buyerOrders.isLoading ? 'Đang tìm đơn của người mua…' : buyerOrders.isError ? 'Không tra được đơn của người mua' : 'Người mua chưa có đơn nào — hỏi trước khi mua'}
                      {buyerOrders.data && buyerOrders.data.length > 1 ? <> · <Link className="tlink" to={`/orders?search=${encodeURIComponent(thread.buyerUsername)}`}>{buyerOrders.data.length} đơn của người mua</Link></> : null}
                    </span>
                  </div>
                </div>
              ) : <div />}

              <div className="inbox-messages" ref={messagesRef}>
                {detail.isLoading ? <SkeletonRows rows={3} label="Đang tải tin nhắn…" className="inbox-thread-skeleton" /> : null}
                {detail.isError ? <ErrorBanner className="inbox-thread__banner" title="Không tải được hội thoại" message={detail.error instanceof HttpError ? detail.error.message : undefined} onRetry={() => detail.refetch()} /> : null}
                {thread && thread.messages.length === 0 ? <EmptyState compact icon="chat" title="Chưa có tin nào" description="Hội thoại này chưa có nội dung." /> : null}
                {thread?.messages.map((message, index, all) => {
                  const previous = index > 0 ? all[index - 1] : null
                  const daySeparator = !previous || new Date(previous.sentAt).toDateString() !== new Date(message.sentAt).toDateString()
                    ? <div className="inbox-day" role="separator">{dayLabel(message.sentAt, threadNow)}</div>
                    : null
                  const time = new Date(message.sentAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
                  if (message.isSystemEmail) {
                    const isOpen = expandedEmails.has(message.id)
                    const lines = message.body.split('\n')
                    const long = lines.length > 4 || message.body.length > 300
                    return (
                      <div key={message.id} className="inbox-msg inbox-msg--mail">
                        {daySeparator}
                        <article className={`inbox-mail${long && !isOpen ? ' is-collapsed' : ''}`}>
                          <strong className="inbox-mail__subject"><Icon name="mail" size={14} /> {lines[0]}</strong>
                          <p>{lines.slice(1).join('\n')}</p>
                          <MessageMedia media={message.media} />
                          {long ? (
                            <Button variant="plain" size="sm" aria-expanded={isOpen} onClick={() => setExpandedEmails((current) => { const next = new Set(current); if (next.has(message.id)) next.delete(message.id); else next.add(message.id); return next })}>{isOpen ? 'Thu gọn' : 'Xem đầy đủ'}</Button>
                          ) : null}
                          <div className="inbox-mail__meta">Thư hệ thống eBay · <time dateTime={message.sentAt}>{time}</time></div>
                        </article>
                      </div>
                    )
                  }
                  const side = message.direction === 'Outbound' ? 'out' : message.direction === 'Note' ? 'note' : 'in'
                  return (
                    <div key={message.id} className={`inbox-msg inbox-msg--${side}`}>
                      {daySeparator}
                      <article className="inbox-bubble">
                        {side === 'note' ? <div className="inbox-bubble__sender"><Icon name="note" size={12} /> Ghi chú nội bộ · {message.senderName ?? 'nhân viên'}</div> : null}
                        {message.body ? <p>{message.body}</p> : null}
                        <MessageMedia media={message.media} />
                      </article>
                      <time className="inbox-msg__time" dateTime={message.sentAt}>{side === 'out' ? `${message.senderName ?? thread?.storeName ?? 'Cửa hàng'} · ` : ''}{time}</time>
                    </div>
                  )
                })}
              </div>

              {isEbayMail ? (
                <div className="inbox-composer inbox-composer--note"><p className="inbox-composer__hint">Thư hệ thống eBay chỉ đọc trong ManusOps. Hãy xử lý trực tiếp trên eBay khi cần thao tác.</p></div>
              ) : !canOperate ? (
                <div className="inbox-composer inbox-composer--note"><p className="inbox-composer__hint">Kế toán không có quyền phản hồi, giao người phụ trách hoặc đổi trạng thái hội thoại.</p></div>
              ) : thread ? (
                <form className="inbox-composer" onSubmit={(event) => { event.preventDefault(); send.mutate() }}>
                  <div className={`inbox-composer__box${noteMode ? ' is-note' : ''}`}>
                    <textarea
                      name="reply"
                      aria-label={noteMode ? 'Ghi chú nội bộ' : 'Nội dung tin nhắn'}
                      value={reply}
                      onChange={(event) => setReply(event.target.value)}
                      rows={2}
                      placeholder={noteMode ? 'Ghi chú nội bộ — người mua không nhìn thấy…' : 'Gửi tin nhắn…'}
                    />
                    <div className="inbox-composer__row">
                      <label className="check-row"><input type="checkbox" checked={noteMode} onChange={(event) => setNoteMode(event.target.checked)} /> Ghi chú nội bộ</label>
                      <Button size="sm" icon="sparkles" loading={aiSuggest.isPending} disabled={noteMode} onClick={() => aiSuggest.mutate()}>{aiSuggest.isPending ? 'AI đang soạn…' : 'AI soạn nháp'}</Button>
                      <Button type="submit" size="sm" variant="dark" loading={send.isPending} disabled={!reply.trim()}>{send.isPending ? 'Đang gửi…' : noteMode ? 'Lưu ghi chú' : 'Gửi'}</Button>
                    </div>
                  </div>
                  <div className="inbox-macros" aria-label="Mẫu trả lời">
                    {macros.isError ? <span className="inbox-macros__hint">Không tải được mẫu trả lời. <button type="button" className="tsw tlink inbox-macros__retry" onClick={() => macros.refetch()}>Thử lại</button></span> : null}
                    {macros.data?.map((macro) => (
                      <span key={macro.id} className="inbox-macro">
                        <button type="button" className="tsw inbox-macro__use" title={macro.body} onClick={() => insertMacro(macro)}>{macro.name}</button>
                        <button type="button" className="tsw inbox-macro__x" aria-label={`Xóa mẫu ${macro.name}`} disabled={deleteMacro.isPending} onClick={() => deleteMacro.mutate(macro.id)}><Icon name="close" size={12} /></button>
                      </span>
                    ))}
                    <Button variant="plain" size="sm" icon="plus" onClick={saveCurrentAsMacro}>Lưu thành mẫu</Button>
                  </div>
                </form>
              ) : null}
            </>
          )}
        </section>
      </Card>
      <TaskComposer
        open={taskComposerOpen}
        onClose={() => setTaskComposerOpen(false)}
        preset={thread ? {
          teamId: thread.teamId,
          type: 'AccountIssue',
          department: 'Resources',
          priority: 'High',
          title: `Kiểm tra tài khoản ${thread.storeName || 'eBay'}`,
          description: thread.messages[thread.messages.length - 1]?.body?.slice(0, 1800) ?? thread.lastMessagePreview ?? '',
          linkedEntityType: 'Conversation',
          linkedEntityId: thread.id,
          linkedEntityReference: `${thread.storeName || 'eBay'} · ${thread.subject || thread.buyerUsername}`,
          lockWorkflow: true,
        } : undefined}
      />
    </Page>
  )
}
