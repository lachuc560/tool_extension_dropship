import { useState } from 'react'
import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { TITLE_MAX, type AiBatch, type AiStudioProduct, type BulkApplyResult } from '../lib/aiStudio'
import { Badge, Banner, Button, Card, CardHeader, SkeletonRows } from '../ui'

const STATUS: Record<AiBatch['status'], string> = { Queued: 'Đang chờ', Running: 'Đang viết', Done: 'Xong', Canceled: 'Đã hủy' }

const message = (error: unknown, fallback: string) => {
  if (!(error instanceof Error) || !error.message) return fallback
  const fields = error instanceof HttpError && error.fieldErrors ? Object.values(error.fieldErrors).flat() : []
  return fields.length > 0 ? `${error.message} ${fields.join(' ')}` : error.message
}

/** Lô gần nhất: tiến độ (tự cập nhật khi đang chạy), hủy, rồi "Duyệt & dùng". */
export function BatchCard() {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [reviewing, setReviewing] = useState(false)
  const batch = useQuery({
    queryKey: ['ai-studio', 'batch'],
    queryFn: () => apiFetch<AiBatch | null>('/api/ai-studio/batches/latest'),
    refetchInterval: (query) => (query.state.data && ['Queued', 'Running'].includes(query.state.data.status) ? 3000 : false),
  })
  const cancel = useMutation({
    mutationFn: (id: string) => apiFetch<AiBatch>(`/api/ai-studio/batches/${id}/cancel`, { method: 'POST' }),
    onSuccess: (next) => queryClient.setQueryData(['ai-studio', 'batch'], next),
    onError: (error) => toast.show(message(error, 'Không hủy được lô.'), 'error'),
  })
  const data = batch.data
  if (batch.isLoading || !data) return null
  const running = data.status === 'Queued' || data.status === 'Running'
  const finished = data.done + data.failed
  const doneIds = data.items.filter((i) => i.status === 'Done').map((i) => i.productId)

  return (
    <Card>
      <CardHeader icon="sparkles" iconTone="sage" title="Lô AI hàng loạt"
        description={`${STATUS[data.status]} · ${finished}/${data.total} sản phẩm${data.failed ? ` · ${data.failed} lỗi` : ''} · ${[data.titles ? 'title' : null, data.descriptions ? 'mô tả' : null].filter(Boolean).join(' + ')}`}
        actions={running
          ? <Button size="sm" loading={cancel.isPending} onClick={() => cancel.mutate(data.id)}>Hủy lô</Button>
          : doneIds.length > 0 ? <Button size="sm" variant="primary" onClick={() => setReviewing((v) => !v)}>{reviewing ? 'Đóng bảng duyệt' : `Duyệt & dùng (${doneIds.length})`}</Button> : null} />
      <div className="ai-studio__section">
        <div className="ai-studio__progress" role="progressbar" aria-label="Tiến độ lô" aria-valuemin={0} aria-valuemax={data.total} aria-valuenow={finished}>
          <span style={{ width: `${data.total ? (finished / data.total) * 100 : 0}%` }} />
        </div>
        {data.items.some((i) => i.status === 'Failed') ? (
          <ul className="ai-studio__batch-errors">
            {data.items.filter((i) => i.status === 'Failed').slice(0, 8).map((i) => <li key={i.productId}><strong>{i.title || i.productId}</strong>: {i.error}</li>)}
          </ul>
        ) : null}
        {reviewing ? <BulkReview productIds={doneIds} titles={data.titles} descriptions={data.descriptions} onDone={() => setReviewing(false)} /> : null}
      </div>
    </Card>
  )
}

type Row = { use: boolean; title: string; description: boolean }

/** Bảng duyệt hàng loạt: mỗi dòng phương án 1 chọn sẵn (sửa được), bỏ tick dòng không muốn; "Dùng tất cả đã chọn". */
function BulkReview({ productIds, titles, descriptions, onDone }: { productIds: string[]; titles: boolean; descriptions: boolean; onDone: () => void }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const products = useQueries({
    queries: productIds.map((id) => ({ queryKey: ['ai-studio', 'product', id], queryFn: () => apiFetch<AiStudioProduct>(`/api/ai-studio/products/${id}`) })),
  })
  const [rows, setRows] = useState<Record<string, Row>>({})
  const [result, setResult] = useState<BulkApplyResult | null>(null)
  const row = (product: AiStudioProduct): Row => rows[product.id] ?? {
    use: true,
    title: titles ? product.titles?.options[0]?.title ?? '' : '',
    description: descriptions && Boolean(product.descriptionDraft),
  }
  const set = (product: AiStudioProduct, patch: Partial<Row>) => setRows((current) => ({ ...current, [product.id]: { ...row(product), ...patch } }))
  const loaded = products.map((q) => q.data).filter((p): p is AiStudioProduct => Boolean(p))
  const chosen = loaded.filter((p) => row(p).use && (row(p).title.trim() || row(p).description))
  const invalid = chosen.some((p) => row(p).title.trim().length > TITLE_MAX)

  const apply = useMutation({
    mutationFn: () => apiFetch<BulkApplyResult>('/api/ai-studio/apply-bulk', {
      method: 'POST',
      body: JSON.stringify({ items: chosen.map((p) => ({ productId: p.id, title: row(p).title.trim() || null, description: row(p).description })) }),
    }),
    onSuccess: (next) => {
      setResult(next)
      void queryClient.invalidateQueries({ queryKey: ['ai-studio'] })
      toast.show(`Đã lưu ${next.applied} sản phẩm${next.errors.length ? `, ${next.errors.length} lỗi` : ''}.`, next.errors.length ? 'error' : 'ok')
      if (next.errors.length === 0) onDone()
    },
    onError: (error) => toast.show(message(error, 'Không lưu được.'), 'error'),
  })

  if (products.some((q) => q.isLoading)) return <SkeletonRows rows={4} label="Đang tải đề xuất…" />
  return (
    <div className="ai-studio__review">
      {result && result.errors.length > 0 ? (
        <Banner tone="critical" title={`${result.errors.length} sản phẩm chưa lưu`}>
          {result.errors.map((e) => `${loaded.find((p) => p.id === e.productId)?.sku ?? e.productId}: ${e.message}`).join(' · ')}
        </Banner>
      ) : null}
      <table className="ai-studio__review-table">
        <thead><tr><th scope="col">Dùng</th><th scope="col">Sản phẩm / title mới</th>{descriptions ? <th scope="col">Mô tả AI</th> : null}</tr></thead>
        <tbody>
          {loaded.map((p) => {
            const r = row(p)
            const length = r.title.trim().length
            return (
              <tr key={p.id} className={r.use ? undefined : 'is-off'}>
                <td><input type="checkbox" checked={r.use} onChange={(event) => set(p, { use: event.target.checked })} aria-label={`Dùng đề xuất cho ${p.sku}`} /></td>
                <td>
                  <span className="cell-sub">{p.sku} · hiện tại: {p.title}</span>
                  {titles ? (
                    <span className="ai-studio__review-title">
                      <input type="text" value={r.title} disabled={!r.use} aria-label={`Title mới cho ${p.sku}`} onChange={(event) => set(p, { title: event.target.value })} />
                      <span className={`ai-studio__count${length > TITLE_MAX ? ' is-over' : ''}`}>{length}/{TITLE_MAX}</span>
                    </span>
                  ) : null}
                </td>
                {descriptions ? (
                  <td>
                    {p.descriptionDraft ? (
                      <label className="ai-studio__inline"><input type="checkbox" checked={r.description} disabled={!r.use} onChange={(event) => set(p, { description: event.target.checked })} /> Dùng</label>
                    ) : <Badge tone="warning">Chưa có</Badge>}
                  </td>
                ) : null}
              </tr>
            )
          })}
        </tbody>
      </table>
      <div className="ai-studio__actions">
        <span className="cell-sub">{chosen.length} sản phẩm sẽ được lưu{invalid ? ' · có title quá 80 ký tự' : ''}.</span>
        <Button variant="primary" disabled={chosen.length === 0 || invalid} loading={apply.isPending} onClick={() => apply.mutate()}>Dùng tất cả đã chọn</Button>
      </div>
    </div>
  )
}
