export function money(value: number, currency = 'USD'): string {
  try {
    return new Intl.NumberFormat('en-US', { style: 'currency', currency, maximumFractionDigits: 2 }).format(value)
  } catch {
    return `${currency} ${value.toFixed(2)}`
  }
}

export function compactNumber(value: number): string {
  return new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 }).format(value)
}

export function percent(value?: number | null): string {
  if (value == null) return '·'
  const abs = Math.abs(value).toFixed(1).replace(/\.0$/, '')
  return `${value > 0 ? '+' : value < 0 ? '−' : ''}${abs}%`
}

export function initials(name?: string | null): string {
  const parts = (name || '?').trim().split(/\s+/).slice(0, 2)
  return parts.map((part) => part[0]?.toUpperCase() ?? '').join('') || '?'
}

export function avatarTone(name?: string | null): string {
  const code = (name || '?').split('').reduce((sum, ch) => sum + ch.charCodeAt(0), 0)
  return `g${(code % 8) + 1}`
}

/** Khoảng cách tới `now` (mặc định lúc gọi); trang truyền mốc cố định để không gọi Date.now() trong render. */
export function timeAgo(iso: string, now = Date.now()): string {
  const then = new Date(iso).getTime()
  const minutes = Math.max(0, Math.round((now - then) / 60000))
  if (minutes < 1) return 'vừa xong'
  if (minutes < 60) return `${minutes} phút trước`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `${hours} giờ trước`
  const days = Math.round(hours / 24)
  return `${days} ngày trước`
}

export function paymentLabel(status: string): string {
  if (status === 'PAID') return 'Đã thanh toán'
  if (status === 'PENDING') return 'Chờ thanh toán'
  if (status === 'FAILED') return 'Thanh toán lỗi'
  if (status === 'PARTIALLY_REFUNDED') return 'Hoàn tiền một phần'
  if (status === 'FULLY_REFUNDED') return 'Đã hoàn tiền'
  return status || 'Chưa xác định'
}

export function fulfillmentLabel(status: string): string {
  if (status === 'FULFILLED') return 'Đã gửi hàng'
  if (status === 'IN_PROGRESS') return 'Đang xử lý'
  if (status === 'NOT_STARTED') return 'Chờ giao hàng'
  return status || 'Chưa xác định'
}

/** Link tra tracking công khai của hãng vận chuyển - hãng lạ thì tra Google */
export function trackingUrl(trackingNumber: string, carrier?: string | null): string {
  const code = (carrier ?? '').toUpperCase()
  const encoded = encodeURIComponent(trackingNumber)
  if (code.includes('UPS')) return `https://www.ups.com/track?tracknum=${encoded}`
  if (code.includes('FEDEX')) return `https://www.fedex.com/fedextrack/?trknbr=${encoded}`
  if (code.includes('USPS')) return `https://tools.usps.com/go/TrackConfirmAction?tLabels=${encoded}`
  if (code.includes('DHL')) return `https://www.dhl.com/us-en/home/tracking.html?tracking-id=${encoded}`
  return `https://www.google.com/search?q=${encoded}`
}
