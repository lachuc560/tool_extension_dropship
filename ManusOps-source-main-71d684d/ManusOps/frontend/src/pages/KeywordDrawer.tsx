import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { money } from '../lib/format'
import {
  HEAT_LABEL, HEAT_TONE, KEYWORD_SOURCE_LABEL, RESEARCH_STATUS_LABEL, amazonSearchUrl, growth, itemTitle, lookupLinks, whole,
  type ResearchKeywordDetail,
} from '../lib/trending'
import { AnchorButton, Badge, Button, Drawer, ErrorBanner, SkeletonRows } from '../ui'
import { dayMonth, dayTime, errorText, scoreTone, signedPercent, type GoTo } from './trendingShared'

/** Ngăn kéo chi tiết một keyword: số ZIK + Terapeak, lịch sử các lượt quét (giữ lâu dài), sản phẩm tốt nhất, quét ngay. */
export function KeywordDrawer({ id, onClose, go, canReview }: { id: string | null; onClose: () => void; go: GoTo; canReview: boolean }) {
  return (
    <Drawer open={id !== null} onClose={onClose} title="Chi tiết keyword" kicker="Nghiên cứu">
      {id ? <KeywordDetail id={id} go={go} onClose={onClose} canReview={canReview} /> : null}
    </Drawer>
  )
}

function KeywordDetail({ id, go, onClose, canReview }: { id: string; go: GoTo; onClose: () => void; canReview: boolean }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const detail = useQuery({
    queryKey: ['research', 'keyword', id],
    queryFn: () => apiFetch<ResearchKeywordDetail>(`/api/trending/research/keywords/${id}`),
  })
  const run = useMutation({
    mutationFn: (terapeak: boolean) => apiFetch<{ terapeakQueued: boolean }>(`/api/trending/research/keywords/${id}/run`, { method: 'POST', body: JSON.stringify({ terapeak }) }),
    onSuccess: async (result, terapeak) => {
      toast.show(terapeak
        ? result.terapeakQueued ? 'Đã đưa lên đầu hàng quét ZIK và nhờ agent tra Terapeak.' : 'Đã đưa lên đầu hàng quét ZIK (việc Terapeak đang chờ agent).'
        : 'Đã đưa lên đầu hàng quét — kết quả về trong vài phút.')
      await queryClient.invalidateQueries({ queryKey: ['research'] })
    },
    onError: (error) => toast.show(errorText(error, 'Không xếp được lượt quét.'), 'error'),
  })

  if (detail.isLoading) return <SkeletonRows rows={5} label="Đang tải keyword…" />
  if (detail.isError || !detail.data) return <ErrorBanner message="Không tải được keyword." onRetry={() => void detail.refetch()} />
  const { keyword: k, runs, topItems, openTask } = detail.data
  const zikRuns = runs.filter((r) => r.source === 'ZikKeyword')
  const terapeakRuns = runs.filter((r) => r.source === 'Terapeak')
  const zikGrowth = growth(k.zikSales, k.zikPreviousSales)
  const tpGrowth = growth(k.terapeakSold, k.terapeakPreviousSold)
  const canRun = k.status === 'Active' || (k.status === 'Paused' && canReview)

  return (
    <div className="trend-kw">
      <div className="trend-kw__head">
        <h3>{k.keyword}</h3>
        <div className="trend-kw__badges">
          {k.score != null ? <Badge tone={scoreTone(k.score)} className="trend-score">Điểm {k.score}</Badge> : null}
          <Badge tone={HEAT_TONE[k.heat]}>{HEAT_LABEL[k.heat]}</Badge>
          {k.status !== 'Active' ? <Badge>{RESEARCH_STATUS_LABEL[k.status]}</Badge> : null}
          {k.rising ? <Badge tone="success">Đang lên</Badge> : null}
        </div>
        <p className="cell-sub">{KEYWORD_SOURCE_LABEL[k.source]}{k.sourceDetail ? ` · ${k.sourceDetail}` : ''}{k.createdByAgent ? ` · ${k.createdByAgent}` : ''}</p>
        {k.reason ? <p className="trend-kw__reason">{k.reason}</p> : null}
      </div>

      <dl className="trend-kw__stats">
        <div><dt>Terapeak 90 ngày</dt><dd>{k.terapeakSold != null ? <>{whole(k.terapeakSold)} món{tpGrowth != null ? <span className={tpGrowth >= 0 ? 'trend-up' : 'trend-down'}> {signedPercent(tpGrowth)}</span> : null}</> : openTask ? 'Agent đang tra' : 'Chưa tra'}</dd></div>
        <div><dt>Sell-through</dt><dd>{k.terapeakSellThroughPercent != null ? `${k.terapeakSellThroughPercent}%` : '—'}</dd></div>
        <div><dt>Seller (Terapeak)</dt><dd>{k.terapeakSellers != null ? whole(k.terapeakSellers) : '—'}</dd></div>
        <div><dt>Giá bán TB</dt><dd>{k.terapeakAveragePrice != null ? money(k.terapeakAveragePrice) : k.zikAveragePrice != null ? money(k.zikAveragePrice) : '—'}{k.terapeakPriceChangePercent != null ? <span className="cell-sub"> {k.terapeakPriceChangePercent > 0 ? '+' : ''}{k.terapeakPriceChangePercent}% so kỳ trước</span> : null}</dd></div>
        <div><dt>Bán (ZIK)</dt><dd>{k.zikSales != null ? <>{whole(k.zikSales)}{zikGrowth != null ? <span className={zikGrowth >= 0 ? 'trend-up' : 'trend-down'}> {signedPercent(zikGrowth)}</span> : null}</> : '—'}</dd></div>
        <div><dt>Listing có bán</dt><dd>{k.zikListingsWithSales != null && k.zikListingsReturned ? `${k.zikListingsWithSales}/${k.zikListingsReturned}` : '—'}</dd></div>
        <div><dt>Listing đang bán</dt><dd>{k.zikTotalListings != null ? whole(k.zikTotalListings) : '—'}</dd></div>
        <div><dt>Dropship từ Amazon</dt><dd>{k.zikAmazonDropshipListings != null ? `${k.zikAmazonDropshipListings} listing` : '—'}</dd></div>
      </dl>
      <p className="cell-sub">Quét {k.runCount} lần{k.lastRunAt ? ` · lần cuối ${dayTime(k.lastRunAt)}` : ''} · lần tới {dayTime(k.nextRunAt)}{k.lastError ? ` · lỗi: ${k.lastError}` : ''}</p>

      <div className="trend-kw__actions">
        {canRun ? (
          <>
            <Button size="sm" variant="primary" loading={run.isPending && run.variables === false} onClick={() => run.mutate(false)}>{k.status === 'Paused' ? 'Bật lại + quét ngay' : 'Quét ngay'}</Button>
            <Button size="sm" loading={run.isPending && run.variables === true} onClick={() => run.mutate(true)}>Quét + tra Terapeak</Button>
          </>
        ) : null}
        <Button size="sm" variant="plain" onClick={() => { onClose(); go('products', { keyword: k.id, keywordName: k.keyword }) }}>Xem sản phẩm</Button>
        <AnchorButton size="sm" variant="plain" href={lookupLinks(k.keyword)[1].url} target="_blank" rel="noopener noreferrer">Terapeak</AnchorButton>
        <AnchorButton size="sm" variant="plain" href={amazonSearchUrl(k.keyword)} target="_blank" rel="noopener noreferrer">Amazon</AnchorButton>
      </div>

      <h4 className="trend-kw__title">Lịch sử quét</h4>
      {runs.length === 0 ? <p className="cell-sub">Chưa quét lần nào — keyword mới vào hàng sẽ được quét trong vài phút.</p> : (
        <>
          {zikRuns.length > 1 ? <Sparkline values={[...zikRuns].reverse().map((r) => r.sales ?? 0)} label="Bán theo từng lượt ZIK" /> : null}
          <table className="trend-kw__runs">
            <thead><tr><th>Ngày</th><th>Nguồn</th><th className="align-r">Bán</th><th className="align-r">Seller</th><th className="align-r">Giá TB</th><th className="align-r">Điểm</th></tr></thead>
            <tbody>
              {runs.slice(0, 20).map((r) => (
                <tr key={`${r.source}-${r.ranAt}`}>
                  <td>{dayMonth(r.ranAt)}</td>
                  <td>{r.source === 'Terapeak' ? `Terapeak${r.reportedBy ? ` (${r.reportedBy})` : ''}` : 'ZIK'}</td>
                  <td className="align-r">{r.sales != null ? whole(r.sales) : '—'}</td>
                  <td className="align-r">{r.sellers != null ? whole(r.sellers) : '—'}</td>
                  <td className="align-r">{r.averagePrice != null ? money(r.averagePrice) : '—'}</td>
                  <td className="align-r">{r.score ?? '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {terapeakRuns.length === 0 ? <p className="cell-sub">Chưa có số Terapeak — keyword nóng/ấm tự được giao cho trợ lý AI tra.</p> : null}
        </>
      )}

      <h4 className="trend-kw__title">Sản phẩm tốt nhất</h4>
      {topItems.length === 0 ? <p className="cell-sub">Chưa lưu listing nào (chỉ lưu listing bán đủ nhiều trong khoảng giá cài đặt).</p> : (
        <ul className="trend-list">
          {topItems.slice(0, 8).map((item) => (
            <li key={item.id}>
              {item.ebayImageUrl || item.supplierImageUrl ? <img src={item.supplierImageUrl || item.ebayImageUrl!} alt="" loading="lazy" /> : <span className="src-thumb" />}
              <a href={item.supplierUrl ?? item.ebayUrl} target="_blank" rel="noopener noreferrer" className="trend-list__title">{itemTitle(item)}</a>
              <span className="trend-list__meta">{item.ebayPrice != null ? money(item.ebayPrice) : ''}{item.sales != null ? ` · bán ${whole(item.sales)}` : ''}</span>
              {item.score != null ? <Badge tone={scoreTone(item.score)} className="trend-score">{item.score}</Badge> : null}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

/** Đường nhỏ số bán qua các lượt (SVG, màu theo token). */
export function Sparkline({ values, label }: { values: number[]; label: string }) {
  const width = 280
  const height = 48
  // Co giãn theo khoảng thấp–cao của chính dãy số để thấy rõ lên/xuống (không tính từ 0).
  const max = Math.max(...values)
  const min = Math.min(...values)
  const span = Math.max(1, max - min)
  const step = values.length > 1 ? width / (values.length - 1) : 0
  const points = values.map((v, i) => `${(i * step).toFixed(1)},${(height - 4 - ((v - min) / span) * (height - 8)).toFixed(1)}`).join(' ')
  return (
    <svg className="trend-spark" viewBox={`0 0 ${width} ${height}`} role="img" aria-label={`${label}: ${values.join(', ')}`} preserveAspectRatio="none">
      <polyline points={points} fill="none" />
    </svg>
  )
}
