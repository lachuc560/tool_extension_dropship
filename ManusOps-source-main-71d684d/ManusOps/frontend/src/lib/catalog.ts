import { useLocation } from 'react-router-dom'

export type CatalogChannel = 'Dropship' | 'Pod'

export const DS_SOURCE_OPTIONS = ['AliExpress', 'Amazon', 'Walmart', 'Zoro', 'Staples', 'Ebay', 'Website'] as const
export const POD_SOURCE_OPTIONS = ['Etsy', 'Amazon', 'Ebay', 'Website'] as const

export function sourceOptions(channel: CatalogChannel): readonly string[] {
  return channel === 'Pod' ? POD_SOURCE_OPTIONS : DS_SOURCE_OPTIONS
}

export function sourceLabel(source: string): string {
  if (source === 'Ebay') return 'eBay'
  if (source === 'Website') return 'Website (Shopify/WooCommerce)'
  return source
}

export const POD_KINDS = [
  { id: 'TShirt2D', label: 'T-shirt 2D' },
  { id: 'TShirt3D', label: 'T-shirt 3D' },
  { id: 'Poster', label: 'Poster' },
] as const

export function useCatalog(): { channel: CatalogChannel; base: string; label: string } {
  const { pathname } = useLocation()
  const channel: CatalogChannel = pathname.startsWith('/pod') ? 'Pod' : 'Dropship'
  return {
    channel,
    base: channel === 'Pod' ? '/pod' : '/dropship',
    label: channel === 'Pod' ? 'POD' : 'Dropship',
  }
}

export function podKindLabel(kind?: string | null): string {
  if (kind === 'TShirt2D') return 'T-shirt 2D'
  if (kind === 'TShirt3D') return 'T-shirt 3D'
  if (kind === 'Poster') return 'Poster'
  return ''
}

export function sourceBadgeClass(source: string): string {
  return source.toLowerCase().replace(/[^a-z]/g, '')
}

export function channelQuery(channel: CatalogChannel, extra = ''): string {
  const params = new URLSearchParams(extra)
  params.set('channel', channel)
  return `?${params}`
}

export const LISTING_STATUSES = ['Draft', 'Queued', 'Publishing', 'Published', 'Failed', 'Ended'] as const
export const PRODUCT_STATUSES = ['Draft', 'Ready', 'Archived'] as const

export function listingStatusLabel(status: string): string {
  if (status === 'Draft') return 'Bản nháp'
  if (status === 'Queued') return 'Đang xếp hàng'
  if (status === 'Publishing') return 'Đang đăng'
  if (status === 'Published') return 'Đã đăng'
  if (status === 'Failed') return 'Bị lỗi'
  if (status === 'Ended') return 'Đã kết thúc'
  return status
}

export function listingStatusClass(status: string): string {
  if (status === 'Published') return 'ok'
  if (status === 'Failed') return 'err'
  if (status === 'Queued' || status === 'Publishing') return 'info'
  if (status === 'Draft') return 'warn'
  if (status === 'Ended') return 'mute'
  return 'mute'
}

export function productStatusLabel(status: string): string {
  if (status === 'Draft') return 'Nháp'
  if (status === 'Ready') return 'Sẵn sàng'
  if (status === 'Archived') return 'Đã lưu trữ'
  return status
}

export function productStatusClass(status: string): string {
  if (status === 'Ready') return 'ok'
  if (status === 'Archived') return ''
  return 'warn'
}

export function processingStatusLabel(status: string): string {
  if (status === 'Pending') return 'Chờ xử lý'
  if (status === 'Processing') return 'Đang xử lý'
  if (status === 'Ready') return 'Sẵn sàng'
  if (status === 'Failed') return 'Bị lỗi'
  return status
}

export function formatDateTime(iso?: string | null): string {
  if (!iso) return '·'
  return new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}
