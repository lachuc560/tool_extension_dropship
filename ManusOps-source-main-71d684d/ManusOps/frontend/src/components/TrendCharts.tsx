import { compactNumber } from '../lib/format'
import './TrendCharts.css'

/**
 * Biểu đồ SVG nhẹ cho Tổng quan và Phân tích - không thêm chart lib.
 * Kiểu Aven: trục số tròn (1/2/5×10ⁿ), lưới ngang mảnh, đường 2px không chấm,
 * chỉ tô đậm ngày bận nhất; màu lấy từ token nên tự đúng ở cả light lẫn dark.
 */

export type TrendPoint = { date: string; orders: number; revenue: number; profit: number | null }

const W = 560
/** Chart cột nằm trong cột hẹp hơn nên dùng viewBox ngắn hơn để chữ trục không bị co nhỏ. */
const W_NARROW = 360
const H = 200
const PAD_L = 44
const PAD_R = 12
const PAD_T = 12
const PAD_B = 26
const TICK_FONT = 11

/** Nhãn ngày kiểu Việt: 8/8, 22/8, 6/9. */
function dayLabel(date: string): string {
  const d = new Date(`${date}T00:00:00Z`)
  return `${d.getUTCDate()}/${d.getUTCMonth() + 1}`
}

function fullDate(date: string): string {
  return new Date(`${date}T00:00:00Z`).toLocaleDateString('vi-VN', { timeZone: 'UTC' })
}

/**
 * Thang trục "đẹp": bước 1 / 2 / 2.5 / 5 × 10ⁿ, đỉnh làm tròn lên, đáy 0 (hoặc làm tròn xuống nếu có số âm).
 * `integer` = trục đếm (đơn) thì bước tối thiểu là 1, tránh in "1, 1, 2".
 */
function niceScale(min: number, max: number, integer = false): { min: number; max: number; ticks: number[] } {
  const top = Math.max(max, integer ? 1 : 0.01)
  const bottom = Math.min(min, 0)
  const raw = (top - bottom) / 4
  const mag = 10 ** Math.floor(Math.log10(raw))
  const norm = raw / mag
  let step = norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 2.5 ? 2.5 : norm <= 5 ? 5 : 10
  step *= mag
  if (integer) step = Math.max(1, Math.round(step))
  const niceMax = Math.ceil(top / step) * step
  // Âm rất nhỏ (ví dụ lợi nhuận −$5 khi trục $150): chỉ nới trục xuống một chút, không thêm cả một băng −$50.
  const tinyNegative = bottom < 0 && Math.abs(bottom) < step * 0.35
  const niceMin = bottom < 0 ? (tinyNegative ? -step * 0.35 : Math.floor(bottom / step) * step) : 0
  const ticks: number[] = []
  for (let v = tinyNegative ? 0 : niceMin; v <= niceMax + step / 1000; v += step) ticks.push(Number(v.toFixed(6)))
  return { min: niceMin, max: niceMax, ticks }
}

function xAt(index: number, count: number, width = W): number {
  if (count <= 1) return PAD_L + (width - PAD_L - PAD_R) / 2
  return PAD_L + (index * (width - PAD_L - PAD_R)) / (count - 1)
}

/** Nhãn trục X thưa: đầu · giữa · cuối kỳ */
function XLabels({ points, width = W, xOf }: { points: TrendPoint[]; width?: number; xOf?: (i: number) => number }) {
  const picks = points.length <= 2
    ? points.map((_, i) => i)
    : [0, Math.floor((points.length - 1) / 2), points.length - 1]
  const x = xOf ?? ((i: number) => xAt(i, points.length, width))
  return (
    <>
      {picks.map((i, k) => (
        <text
          key={i}
          x={x(i)}
          y={H - 8}
          textAnchor={k === 0 && picks.length > 1 ? 'start' : k === picks.length - 1 && picks.length > 1 ? 'end' : 'middle'}
          fontSize={TICK_FONT}
          fill="var(--text-3)"
        >
          {dayLabel(points[i].date)}
        </text>
      ))}
    </>
  )
}

function GridRows({ scale, format, width = W }: { scale: { min: number; max: number; ticks: number[] }; format: (v: number) => string; width?: number }) {
  const range = scale.max - scale.min || 1
  return (
    <>
      {scale.ticks.map((v) => {
        const y = PAD_T + ((scale.max - v) / range) * (H - PAD_T - PAD_B)
        return (
          <g key={v}>
            <line x1={PAD_L} x2={width - PAD_R} y1={y} y2={y} stroke="var(--border-2)" strokeWidth="1" />
            <text x={PAD_L - 8} y={y + 4} textAnchor="end" fontSize={TICK_FONT} fill="var(--text-3)">{format(v)}</text>
          </g>
        )
      })}
    </>
  )
}

function moneyTick(v: number): string {
  const abs = Math.abs(v)
  const text = abs >= 1000 ? compactNumber(abs) : abs % 1 === 0 ? String(abs) : abs.toFixed(1)
  return `${v < 0 ? '−' : ''}$${text}`
}

/** Line chart: doanh thu (charcoal) + lợi nhuận ước tính (xanh lá, nét đứt) theo ngày. Không chấm; rê chuột vào cột ngày để xem số. */
export function RevenueProfitChart({ points }: { points: TrendPoint[] }) {
  const showProfit = points.every((p) => p.profit != null)
  const values = points.flatMap((p) => (p.profit != null ? [p.revenue, p.profit] : [p.revenue]))
  const scale = niceScale(Math.min(...values, 0), Math.max(...values, 0))
  const range = scale.max - scale.min || 1
  const yAt = (v: number) => PAD_T + ((scale.max - v) / range) * (H - PAD_T - PAD_B)
  const line = (get: (p: TrendPoint) => number) =>
    points.map((p, i) => `${xAt(i, points.length).toFixed(1)},${yAt(get(p)).toFixed(1)}`).join(' ')
  const slot = points.length > 1 ? (W - PAD_L - PAD_R) / (points.length - 1) : W - PAD_L - PAD_R
  const last = points[points.length - 1]

  return (
    <svg className="chart-svg" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Doanh thu và lợi nhuận theo ngày">
      <GridRows scale={scale} format={moneyTick} />
      <polyline points={line((p) => p.revenue)} fill="none" stroke="var(--text-title)" strokeWidth="2" strokeLinejoin="round" strokeLinecap="round" />
      {/* Lợi nhuận vẽ nét đứt để phân biệt với doanh thu ngay cả khi không nhìn màu */}
      {showProfit ? <polyline points={line((p) => p.profit ?? 0)} fill="none" stroke="var(--success-text)" strokeWidth="1.5" strokeLinejoin="round" strokeLinecap="round" strokeDasharray="4 4" /> : null}
      {/* Điểm cuối kỳ đánh dấu để biết đường kết thúc ở đâu */}
      {last ? <circle cx={xAt(points.length - 1, points.length)} cy={yAt(last.revenue)} r="3" fill="var(--surface)" stroke="var(--text-title)" strokeWidth="2" /> : null}
      {/* Vùng rê chuột từng ngày: trong suốt, chỉ để hiện tooltip */}
      {points.map((p, i) => (
        <rect key={p.date} className="chart-hit" x={xAt(i, points.length) - slot / 2} y={PAD_T} width={slot} height={H - PAD_T - PAD_B} fill="transparent">
          <title>{`${fullDate(p.date)} · Doanh thu $${p.revenue.toFixed(2)}${p.profit != null ? ` · Lợi nhuận ước tính $${p.profit.toFixed(2)}` : ''} · ${p.orders} đơn`}</title>
        </rect>
      ))}
      <XLabels points={points} />
    </svg>
  )
}

/** Bar chart: số đơn theo ngày, ngày bận nhất tô đậm; các ngày khác màu nhạt cùng tông. */
export function OrdersBarChart({ points }: { points: TrendPoint[] }) {
  const scale = niceScale(0, Math.max(...points.map((p) => p.orders), 0), true)
  const innerW = W_NARROW - PAD_L - PAD_R
  const step = innerW / Math.max(points.length, 1)
  const barW = Math.max(3, Math.min(24, step * 0.6))
  const total = points.reduce((sum, p) => sum + p.orders, 0)
  const max = Math.max(...points.map((p) => p.orders), 0)
  const xCenter = (i: number) => PAD_L + i * step + step / 2

  return (
    <svg className="chart-svg" viewBox={`0 0 ${W_NARROW} ${H}`} role="img" aria-label={`Đơn hàng theo ngày, tổng ${total} đơn trong ${points.length} ngày`}>
      <GridRows scale={scale} format={(v) => String(v)} width={W_NARROW} />
      {points.map((p, i) => {
        const h = (p.orders / (scale.max || 1)) * (H - PAD_T - PAD_B)
        const busiest = p.orders === max && p.orders > 0
        return (
          <g key={p.date}>
            {p.orders > 0 ? (
              <rect x={xCenter(i) - barW / 2} y={H - PAD_B - h} width={barW} height={h} rx={Math.min(2, barW / 2)} fill={busiest ? 'var(--accent)' : 'var(--chart-bar-muted)'} />
            ) : null}
            <rect className="chart-hit" x={PAD_L + i * step} y={PAD_T} width={step} height={H - PAD_T - PAD_B} fill="transparent">
              <title>{`${fullDate(p.date)}: ${p.orders} đơn`}</title>
            </rect>
          </g>
        )
      })}
      <XLabels points={points} width={W_NARROW} xOf={xCenter} />
    </svg>
  )
}
