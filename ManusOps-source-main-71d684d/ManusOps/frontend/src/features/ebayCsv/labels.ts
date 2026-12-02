import type { BadgeTone } from '../../ui'
import type { CsvStatus } from './core'

export const STATUS_LABEL: Record<CsvStatus, string> = { ready: 'Sẵn sàng', warn: 'Cảnh báo', error: 'Lỗi', excluded: 'Đã loại' }
export const STATUS_TONE: Record<CsvStatus, BadgeTone> = { ready: 'success', warn: 'warning', error: 'critical', excluded: 'default' }

export function priceRange(values: (string | null)[]): string {
  const numbers = values.map(Number).filter((n) => Number.isFinite(n) && n > 0)
  if (!numbers.length) return 'Chưa có giá'
  const low = Math.min(...numbers).toFixed(2)
  const high = Math.max(...numbers).toFixed(2)
  return low === high ? `$${low}` : `$${low} - $${high}`
}
