import type { QueryClient } from '@tanstack/react-query'
import type { Conversation, Order } from '../types'

/**
 * Cập nhật lạc quan: vá cache ngay khi người dùng bấm, máy chủ trả lời sau; lỗi thì trả lại bản cũ.
 * Cảm giác "mượt" đến từ đây — pill đổi tức thì thay vì chờ round-trip rồi tải lại cả danh sách.
 * Vá mọi cache danh sách (['orders', <shopId>], ['orders','buyer',<user>]) và cache chi tiết (['orders', <id>]).
 */
export function patchOrderCaches(queryClient: QueryClient, id: string, patch: Partial<Order>): () => void {
  const snapshots = queryClient.getQueriesData<Order[] | Order>({ queryKey: ['orders'] })
  for (const [key, data] of snapshots) {
    if (Array.isArray(data)) {
      queryClient.setQueryData<Order[]>(key, data.map((o) => (o.id === id ? { ...o, ...patch } : o)))
    } else if (data && (data as Order).id === id) {
      queryClient.setQueryData<Order>(key, { ...(data as Order), ...patch })
    }
  }
  return () => { for (const [key, data] of snapshots) queryClient.setQueryData(key, data) }
}

export function patchConversationCaches(queryClient: QueryClient, id: string | null, patch: Partial<Conversation>): () => void {
  const snapshots = queryClient.getQueriesData<Conversation[] | Conversation>({ queryKey: ['inbox'] })
  for (const [key, data] of snapshots) {
    if (Array.isArray(data)) {
      queryClient.setQueryData<Conversation[]>(key, data.map((c) => (c.id === id ? { ...c, ...patch } : c)))
    } else if (data && (data as Conversation).id === id) {
      queryClient.setQueryData<Conversation>(key, { ...(data as Conversation), ...patch })
    }
  }
  return () => { for (const [key, data] of snapshots) queryClient.setQueryData(key, data) }
}

/** Đánh dấu mọi hội thoại của một loại là đã đọc, ngay trên cache. */
export function markConversationsReadInCache(queryClient: QueryClient, kind: 'Member' | 'Ebay'): () => void {
  const snapshots = queryClient.getQueriesData<Conversation[]>({ queryKey: ['inbox'] })
  for (const [key, data] of snapshots) {
    if (Array.isArray(data)) {
      queryClient.setQueryData<Conversation[]>(key, data.map((c) => ((kind === 'Ebay' ? c.kind === 'Ebay' : c.kind !== 'Ebay') ? { ...c, unread: false } : c)))
    }
  }
  return () => { for (const [key, data] of snapshots) queryClient.setQueryData(key, data) }
}
