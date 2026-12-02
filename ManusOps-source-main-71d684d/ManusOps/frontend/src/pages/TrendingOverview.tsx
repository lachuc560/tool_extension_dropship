import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { RowMenu } from '../components/RowMenu'
import { money, timeAgo } from '../lib/format'
import {
  HEAT_LABEL, HEAT_TONE, SUPPLIER_LABEL, amazonSearchUrl, growth, itemTitle, keywordSales, lookupLinks, productReasons, whole,
  type ResearchDay, type ResearchKeyword, type ResearchOverview, type TrendingItem,
} from '../lib/trending'
import { Badge, Banner, Button, Card, CardHeader, EmptyState, ErrorBanner, KpiStrip, SkeletonRows, SkeletonValue } from '../ui'
import { KeywordDrawer } from './KeywordDrawer'
import { dayMonth, dayTime, scoreTone, signedPercent, type GoTo } from './trendingShared'

/** Tab "Nên bán ngay": seller mở ra là thấy keyword nào nên list, sản phẩm nào nên bán, cái gì đang lên, mùa vụ sắp tới. */
export function TrendingOverview({ now, go }: { now: number; go: GoTo }) {
  const [keywordId, setKeywordId] = useState<string | null>(null)
  const overview = useQuery({
    queryKey: ['research', 'overview'],
    queryFn: () => apiFetch<ResearchOverview>('/api/trending/research/overview'),
    refetchInterval: 60_000,
  })
  const data = overview.data
  const k = data?.kpis
  const engine = data?.engine

  if (overview.isError) return <ErrorBanner title="Không tải được bảng xếp hạng" message="Thử lại sau ít phút." onRetry={() => void overview.refetch()} />

  return (
    <>
      {engine && engine.configured && !engine.enabled ? (
        <Banner tone="warning" title="Máy chủ đang tắt quét keyword">Quản trị hệ thống bật lại trong tab Keyword → Cài đặt quét.</Banner>
      ) : null}
      {engine?.pausedUntil ? (
        <Banner tone="warning" title={`ZIK báo lỗi — tạm dừng quét tới ${dayTime(engine.pausedUntil)}`}>{engine.lastError ?? 'Máy chủ sẽ tự thử lại.'}</Banner>
      ) : null}

      <KpiStrip ariaLabel="Tổng quan nghiên cứu" items={[
        { key: 'hot', label: 'Keyword nóng', value: k ? whole(k.hotKeywords) : <SkeletonValue />, icon: 'zap', iconTone: 'dark', tone: (k?.hotKeywords ?? 0) > 0 ? 'success' : 'default',
          helper: k ? `+${whole(k.newHotThisWeek)} mới nổi tuần này` : undefined },
        { key: 'pool', label: 'Keyword trong kho', value: k ? whole(k.keywords) : <SkeletonValue />, icon: 'search', iconTone: 'dark',
          helper: engine ? `${whole(engine.dueKeywords)} đang chờ quét` : undefined },
        { key: 'scanned', label: 'Quét hôm nay', value: k ? whole(k.scannedToday) : <SkeletonValue />, icon: 'scan', iconTone: 'sage',
          helper: engine ? `trần ${whole(engine.dailyCap)}/ngày · nhịp ${engine.intervalSeconds} giây` : undefined },
        { key: 'products', label: 'Sản phẩm đã tìm', value: k ? whole(k.products) : <SkeletonValue />, icon: 'product', iconTone: 'sage',
          helper: k ? `+${whole(k.productsThisWeek)} trong 7 ngày` : undefined },
        { key: 'agent', label: 'Đề xuất chờ duyệt', value: k ? whole(k.proposalsWaiting) : <SkeletonValue />, icon: 'sparkles', iconTone: 'sage',
          tone: (k?.proposalsWaiting ?? 0) > 0 ? 'warning' : 'default', helper: k ? `${whole(k.tasksQueued)} việc chờ agent · ${whole(k.terapeakToday)} Terapeak hôm nay` : undefined,
          to: (k?.proposalsWaiting ?? 0) > 0 ? '/dropship/trending?view=products&status=Proposed' : undefined },
      ]} />

      {overview.isLoading ? <Card><SkeletonRows rows={8} label="Đang xếp hạng keyword và sản phẩm…" /></Card> : null}
      {data && k && k.keywords === 0 && k.products === 0 ? (
        <Card>
          <EmptyState icon="sparkles" title="Kho nghiên cứu đang trống"
            description={engine?.configured
              ? 'Sau lượt đồng bộ ZIK đầu tiên, máy chủ tự nạp ngách, sự kiện mùa vụ, seller nóng và cụm từ trong kho sản phẩm rồi quét liên tục. Có thể thêm keyword tay ngay ở tab Keyword.'
              : 'Kết nối ZIK trên máy chủ (ZIK_EMAIL / ZIK_PASSWORD trong .env) để máy chủ bắt đầu quét.'}
            action={<Button size="sm" icon="plus" onClick={() => go('keywords')}>Thêm keyword</Button>} />
        </Card>
      ) : null}

      {data && (k?.keywords ?? 0) + (k?.products ?? 0) > 0 ? (
        <div className="trend-grid">
          <Card flush className="trend-grid__wide">
            <CardHeader icon="zap" iconTone="dark" title="Keyword nên list ngay" count={data.topKeywords.length}
              description="Điểm cao nhất trong 30 ngày — số Terapeak 90 ngày khi có, không thì số ZIK."
              actions={<Button size="sm" variant="plain" onClick={() => go('keywords', { heat: 'Hot' })}>Xem tất cả</Button>} />
            {data.topKeywords.length === 0 ? <EmptyState compact icon="search" title="Chưa có keyword đủ điểm" description="Máy chủ đang quét; keyword có điểm sẽ hiện ở đây." /> : (
              <div className="trend-rank-wrap">
                <table className="trend-rank">
                  <thead>
                    <tr><th className="trend-rank__n">#</th><th>Keyword</th><th className="align-r">Điểm</th><th className="align-r">Bán</th><th className="align-r">Sell-through</th><th className="align-r">Giá TB</th><th className="align-r">Seller</th><th aria-label="Thao tác" /></tr>
                  </thead>
                  <tbody>
                    {data.topKeywords.map((kw, index) => <KeywordRankRow key={kw.id} kw={kw} rank={index + 1} onOpen={() => setKeywordId(kw.id)} go={go} />)}
                  </tbody>
                </table>
              </div>
            )}
          </Card>

          <Card flush className="trend-grid__wide">
            <CardHeader icon="product" iconTone="dark" title="Sản phẩm nên bán ngay" count={data.topProducts.length}
              description="Chưa xử lý hoặc đã chọn, thấy trong 30 ngày, xếp theo điểm."
              actions={<Button size="sm" variant="plain" onClick={() => go('products')}>Xem tất cả</Button>} />
            {data.topProducts.length === 0 ? <EmptyState compact icon="product" title="Chưa có sản phẩm đủ điểm" description="Sản phẩm từ keyword, seller, ZIK Trending và Autopilot sẽ hiện ở đây." /> : (
              <ul className="trend-list trend-list--products">
                {data.topProducts.map((item, index) => <ProductRankItem key={item.id} item={item} rank={index + 1} />)}
              </ul>
            )}
          </Card>

          <Card flush>
            <CardHeader icon="activity" iconTone="sage" title="Đang lên" description="Bán tăng ≥30% so lượt quét trước." />
            {data.risingKeywords.length + data.risingProducts.length === 0 ? <EmptyState compact icon="activity" title="Chưa thấy gì tăng mạnh" description="Cần ít nhất hai lượt quét cho cùng keyword / sản phẩm." /> : (
              <ul className="trend-list">
                {data.risingKeywords.map((kw) => {
                  const g = kw.terapeakPreviousSold != null ? growth(kw.terapeakSold, kw.terapeakPreviousSold) : growth(kw.zikSales, kw.zikPreviousSales)
                  return (
                    <li key={kw.id}>
                      <Badge tone="info">Keyword</Badge>
                      <button type="button" className="trend-link trend-list__title" onClick={() => setKeywordId(kw.id)}>{kw.keyword}</button>
                      {g != null ? <span className="trend-up">{signedPercent(g)}</span> : null}
                    </li>
                  )
                })}
                {data.risingProducts.map((item) => (
                  <li key={item.id}>
                    <Badge>Sản phẩm</Badge>
                    <a className="trend-list__title" href={item.supplierUrl ?? item.ebayUrl} target="_blank" rel="noopener noreferrer">{itemTitle(item)}</a>
                    {growth(item.sales, item.previousSales) != null ? <span className="trend-up">{signedPercent(growth(item.sales, item.previousSales)!)}</span> : <span className="trend-up">7 ngày tăng</span>}
                  </li>
                ))}
              </ul>
            )}
          </Card>

          <Card flush>
            <CardHeader icon="clock" iconTone="sage" title="Mùa vụ sắp tới" description="Sự kiện trong 60 ngày tới (ZIK) và keyword nên chuẩn bị." />
            {data.events.length === 0 ? <EmptyState compact icon="clock" title="Chưa có sự kiện" description="Sự kiện mùa vụ nạp sau mỗi lượt đồng bộ ZIK." /> : (
              <ul className="trend-events">
                {data.events.map((event) => (
                  <li key={`${event.name}-${event.date}`}>
                    <div className="trend-events__head">
                      <strong>{event.name}</strong>
                      <span className="cell-sub">{event.date ? `${dayMonth(event.date)} · còn ${Math.max(0, Math.ceil((Date.parse(event.date) - now) / 86_400_000))} ngày` : ''} · {event.keywords} keyword{event.hotKeywords ? `, ${event.hotKeywords} nóng` : ''}</span>
                    </div>
                    <div className="trend-chips">
                      {event.top.map((kw) => (
                        <button key={kw.id} type="button" className={`trend-chip${kw.heat === 'Hot' ? ' is-hot' : ''}`} onClick={() => setKeywordId(kw.id)} title={kw.score != null ? `Điểm ${kw.score}` : 'Chưa quét'}>
                          {kw.keyword}{kw.score != null ? <span>{kw.score}</span> : null}
                        </button>
                      ))}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </Card>

          <Card flush>
            <CardHeader icon="store" iconTone="sage" title="Seller đáng học" description="Shop bán chạy đang theo dõi — xem họ bán gì."
              actions={<Button size="sm" variant="plain" onClick={() => go('sellers')}>Xem tất cả</Button>} />
            {data.topSellers.length === 0 ? <EmptyState compact icon="store" title="Chưa có seller" description="Seller nóng của ZIK và seller nổi trong keyword nóng sẽ tự vào danh sách." /> : (
              <ul className="trend-list">
                {data.topSellers.map((seller) => (
                  <li key={seller.id}>
                    {seller.score != null ? <Badge tone={scoreTone(seller.score)} className="trend-score">{seller.score}</Badge> : null}
                    <button type="button" className="trend-link trend-list__title" onClick={() => go('products', { seller: seller.sellerName })}>{seller.sellerName}</button>
                    <span className="trend-list__meta">{seller.quantitySold != null ? `bán ${whole(seller.quantitySold)}/30 ngày` : ''}{seller.sellThroughPercent != null ? ` · ST ${whole(seller.sellThroughPercent)}%` : ''}</span>
                    {seller.isAmazonDropship ? <Badge tone="attention">Amazon</Badge> : null}
                  </li>
                ))}
              </ul>
            )}
          </Card>

          <Card flush>
            <CardHeader icon="scan" iconTone="sage" title="Máy chủ đang làm" description="Tự động, không tốn lượt gói ZIK." />
            <EngineStatus data={data} now={now} />
          </Card>

          <Card flush>
            <CardHeader icon="activity" iconTone="sage" title="30 ngày qua" description={engine?.lastCallAt ? `Lượt quét gần nhất ${timeAgo(engine.lastCallAt, now)}` : 'Lượt quét mỗi ngày và số keyword nóng'} />
            <DaysChart days={data.days} />
          </Card>
        </div>
      ) : null}

      <KeywordDrawer id={keywordId} onClose={() => setKeywordId(null)} go={go} canReview={data?.canReview ?? false} />
    </>
  )
}

function KeywordRankRow({ kw, rank, onOpen, go }: { kw: ResearchKeyword; rank: number; onOpen: () => void; go: GoTo }) {
  const sales = keywordSales(kw)
  const g = kw.terapeakPreviousSold != null ? growth(kw.terapeakSold, kw.terapeakPreviousSold) : growth(kw.zikSales, kw.zikPreviousSales)
  const links = lookupLinks(kw.keyword)
  return (
    <tr>
      <td className="trend-rank__n">{rank}</td>
      <td>
        <button type="button" className="trend-link trend-rank__kw" onClick={onOpen}>{kw.keyword}</button>
        <span className="cell-sub"><Badge tone={HEAT_TONE[kw.heat]}>{HEAT_LABEL[kw.heat]}</Badge>{kw.sourceDetail ? ` ${kw.sourceDetail}` : ''}</span>
      </td>
      <td className="align-r"><Badge tone={scoreTone(kw.score)} className="trend-score">{kw.score ?? '—'}</Badge></td>
      <td className="align-r" title={sales.label}>
        <strong>{sales.value != null ? whole(sales.value) : '—'}</strong>
        <span className="cell-sub">{kw.terapeakSold != null ? '90 ngày' : 'ZIK'}{g != null ? <span className={g >= 0 ? 'trend-up' : 'trend-down'}> {signedPercent(g)}</span> : null}</span>
      </td>
      <td className="align-r">{kw.terapeakSellThroughPercent != null ? `${whole(kw.terapeakSellThroughPercent)}%` : kw.zikListingsWithSales != null && kw.zikListingsReturned ? <span title="Tỉ lệ listing có bán (ZIK)">{Math.round(kw.zikListingsWithSales / kw.zikListingsReturned * 100)}%*</span> : '—'}</td>
      <td className="align-r">{kw.terapeakAveragePrice != null ? money(kw.terapeakAveragePrice) : kw.zikAveragePrice != null ? money(kw.zikAveragePrice) : '—'}</td>
      <td className="align-r">{kw.terapeakSellers != null ? whole(kw.terapeakSellers) : kw.zikSellers != null ? whole(kw.zikSellers) : '—'}</td>
      <td className="trend-rank__actions"><div>
        <Button size="sm" variant="plain" onClick={() => go('products', { keyword: kw.id, keywordName: kw.keyword })}>Sản phẩm</Button>
        <RowMenu ariaLabel={`Tra cứu ${kw.keyword}`} items={[
          ...links.slice(0, 2).map((link) => ({ label: link.label, onClick: () => window.open(link.url, '_blank', 'noopener') })),
          { label: 'Tìm trên Amazon', onClick: () => window.open(amazonSearchUrl(kw.keyword), '_blank', 'noopener') },
        ]} />
      </div></td>
    </tr>
  )
}

function ProductRankItem({ item, rank }: { item: TrendingItem; rank: number }) {
  const reasons = productReasons(item)
  const image = item.supplierImageUrl || item.ebayImageUrl
  return (
    <li>
      <span className="trend-rank__n">{rank}</span>
      {image ? <img src={image} alt="" loading="lazy" /> : <span className="src-thumb" />}
      <div className="trend-list__body">
        <a className="trend-list__title" href={item.supplierUrl ?? item.ebayUrl} target="_blank" rel="noopener noreferrer" title={itemTitle(item)}>{itemTitle(item)}</a>
        <span className="cell-sub">
          {item.supplierPrice != null ? `${money(item.supplierPrice)} → ` : ''}{item.ebayPrice != null ? money(item.ebayPrice) : ''}
          {item.supplierItemId ? ` · ${SUPPLIER_LABEL[item.supplier]}${item.supplierInStock === false ? ' (hết hàng)' : ''}` : ' · chưa có nguồn'}
          {reasons.length ? ` · ${reasons.join(' · ')}` : ''}
        </span>
      </div>
      <Badge tone={scoreTone(item.score)} className="trend-score">{item.score ?? '—'}</Badge>
    </li>
  )
}

/** Cột: lượt quét keyword + seller mỗi ngày; đường: số keyword nóng (chụp cuối ngày). */
function DaysChart({ days }: { days: ResearchDay[] }) {
  const width = 360
  const height = 140
  const pad = 18
  const runs = days.map((d) => d.keywordRuns + d.sellerRuns)
  const maxRuns = Math.max(1, ...runs)
  const maxHot = Math.max(1, ...days.map((d) => d.hotKeywords))
  const barWidth = (width - pad * 2) / days.length
  const total = runs.reduce((sum, value) => sum + value, 0)
  const hotPoints = days.map((d, i) => `${(pad + i * barWidth + barWidth / 2).toFixed(1)},${(height - pad - (d.hotKeywords / maxHot) * (height - pad * 2)).toFixed(1)}`).join(' ')
  return (
    <div className="trend-chart">
      <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={`30 ngày: ${whole(total)} lượt quét, keyword nóng hiện tại ${days[days.length - 1]?.hotKeywords ?? 0}`}>
        {runs.map((value, i) => {
          const h = (value / maxRuns) * (height - pad * 2)
          return <rect key={days[i].day} className="trend-chart__bar" x={pad + i * barWidth + 1} y={height - pad - h} width={Math.max(1, barWidth - 2)} height={h}><title>{`${dayMonth(days[i].day)}: ${value} lượt quét, ${days[i].hotKeywords} keyword nóng`}</title></rect>
        })}
        <polyline className="trend-chart__line" points={hotPoints} fill="none" />
        <text x={pad} y={height - 4} className="trend-chart__tick">{dayMonth(days[0].day)}</text>
        <text x={width - pad} y={height - 4} className="trend-chart__tick" textAnchor="end">{dayMonth(days[days.length - 1].day)}</text>
      </svg>
      <div className="trend-chart__legend"><span className="is-bar">Lượt quét / ngày (cao nhất {whole(maxRuns)})</span><span className="is-line">Keyword nóng</span></div>
    </div>
  )
}

function EngineStatus({ data, now }: { data: ResearchOverview; now: number }) {
  const { engine, catalog: c } = data
  const explorer = !c.explorerEnabled ? `Đang tắt${c.explorerError ? ` — ${c.explorerError}` : ''}`
    : c.sweepRunning ? `Đang quét bước ${c.categoryIndex + 1}/${c.categoryCount}${c.currentCategory ? `: ${c.currentCategory}` : ''}`
    : c.sweepFinishedAt ? `Xong vòng ${c.categoryCount} bước ${timeAgo(c.sweepFinishedAt, now)}`
    : 'Chưa chạy vòng nào'
  const cooling = c.rateCooldownUntil && new Date(c.rateCooldownUntil).getTime() > now
  return (
    <dl className="trend-engine">
      <div>
        <dt>Tốc độ ZIK</dt>
        <dd>
          {cooling
            ? <>ZIK báo gọi quá nhanh — nghỉ tới {new Date(c.rateCooldownUntil!).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })}, đã giảm còn {whole(c.ratePerMinute)} lệnh/phút</>
            : <>{whole(c.ratePerMinute)}/{whole(c.rateMax)} lệnh/phút</>}
          <span className="cell-sub">kéo kho {whole(c.callsToday)}/{whole(c.dailyCap)} lệnh hôm nay · Explorer, Amazon ×2, Walmart, giá chạy song song · êm thì tự tăng tốc</span>
        </dd>
      </div>
      <div>
        <dt>Keyword / seller</dt>
        <dd>{whole(engine.callsToday)}/{whole(engine.dailyCap)} lệnh hôm nay · {whole(engine.dueKeywords)} keyword chờ quét</dd>
      </div>
      <div>
        <dt>Product Explorer</dt>
        <dd>{explorer}<span className="cell-sub">+{whole(c.explorerItemsToday)} sản phẩm mới hôm nay · {whole(c.explorerPagesToday)} trang · hàng đang dropship từ Amazon US / Walmart</span></dd>
      </div>
      <div>
        <dt>Tìm nguồn</dt>
        <dd>Tìm thấy {whole(c.amazonFoundToday + c.walmartFoundToday)}/{whole(c.amazonCheckedToday)} sản phẩm hôm nay (Amazon {whole(c.amazonFoundToday)} · Walmart {whole(c.walmartFoundToday)})<span className="cell-sub">còn {whole(c.amazonQueue)} chờ Amazon · {whole(c.walmartQueue)} chờ Walmart · giá, Prime, còn hàng · Walmart "Đã chọn" tự nhập kho bằng dữ liệu ZIK</span></dd>
      </div>
      <div>
        <dt>Giá nguồn</dt>
        <dd>{whole(c.pricesUpdatedToday)} sản phẩm có giá mới hôm nay<span className="cell-sub">mỗi ngày cập nhật lại giá + còn hàng · "Đã chọn" trước · còn {whole(c.priceQueue)} chờ</span></dd>
      </div>
    </dl>
  )
}
