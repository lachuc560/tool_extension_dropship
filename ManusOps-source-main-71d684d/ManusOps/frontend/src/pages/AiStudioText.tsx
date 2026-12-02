import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import {
  MAX_BULK, TITLE_MAX, toLines, type AiBatch, type AiDescriptionDraft, type AiSpec, type AiStudioProduct, type AiTitles,
} from '../lib/aiStudio'
import { Badge, Banner, BulkBar, Button, Card, CardHeader, EmptyState, ErrorBanner, SkeletonRows } from '../ui'
import { BatchCard } from './AiStudioBulkText'
import { AiStudioProductList } from './AiStudioProductList'

/** Lời nhắn máy chủ + lý do từng ô (vd. "Title không được nhắc Amazon…"). */
const errorText = (error: unknown, fallback: string) => {
  if (!(error instanceof Error) || !error.message) return fallback
  const fields = error instanceof HttpError && error.fieldErrors ? Object.values(error.fieldErrors).flat() : []
  return fields.length > 0 ? `${error.message} ${fields.join(' ')}` : error.message
}

/** Tab "Tiêu đề & mô tả": danh sách sản phẩm Dropship bên trái (tick để làm hàng loạt), khung AI viết title / mô tả bên phải. */
export function AiStudioText() {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [selected, setSelected] = useState<string | null>(null)
  const [checked, setChecked] = useState<ReadonlySet<string>>(new Set())
  const [withTitles, setWithTitles] = useState(true)
  const [withDescriptions, setWithDescriptions] = useState(true)
  const toggle = (id: string) => setChecked((current) => {
    const next = new Set(current)
    if (next.has(id)) next.delete(id)
    else if (next.size < MAX_BULK) next.add(id)
    return next
  })
  const start = useMutation({
    mutationFn: () => apiFetch<AiBatch>('/api/ai-studio/batches', {
      method: 'POST', body: JSON.stringify({ productIds: [...checked], titles: withTitles, descriptions: withDescriptions }),
    }),
    onSuccess: (batch) => {
      queryClient.setQueryData(['ai-studio', 'batch'], batch)
      setChecked(new Set())
      toast.show(`Đã xếp lô ${batch.total} sản phẩm — AI viết nền, có thể làm việc khác.`)
    },
    onError: (error) => toast.show(errorText(error, 'Không bắt đầu được lô.'), 'error'),
  })

  return (
    <div className="ai-studio__stack">
      <BulkBar count={checked.size} noun="sản phẩm" onClear={() => setChecked(new Set())} ariaLabel="AI viết hàng loạt">
        <label className="ai-studio__inline"><input type="checkbox" checked={withTitles} onChange={(event) => setWithTitles(event.target.checked)} /> Title</label>
        <label className="ai-studio__inline"><input type="checkbox" checked={withDescriptions} onChange={(event) => setWithDescriptions(event.target.checked)} /> Mô tả</label>
        <Button size="sm" variant="primary" disabled={!withTitles && !withDescriptions} loading={start.isPending} onClick={() => start.mutate()}>
          AI viết cho {checked.size} sản phẩm
        </Button>
      </BulkBar>
      <div className="ai-studio__grid">
        <AiStudioProductList selected={selected} onSelect={setSelected} checked={checked} onToggle={toggle}
          description={`Chọn sản phẩm để AI viết title / mô tả; tick ô (tối đa ${MAX_BULK}) để làm hàng loạt.`} />
        <div className="ai-studio__panel">
          <BatchCard />
          {selected ? <ProductPanel key={selected} id={selected} /> : (
            <Card>
              <EmptyState icon="sparkles" title="Chọn một sản phẩm" description="AI viết 3 phương án title dùng keyword nóng trong kho nghiên cứu, và mô tả gọn theo khung eBay." />
            </Card>
          )}
        </div>
      </div>
    </div>
  )
}

function ProductPanel({ id }: { id: string }) {
  const product = useQuery({ queryKey: ['ai-studio', 'product', id], queryFn: () => apiFetch<AiStudioProduct>(`/api/ai-studio/products/${id}`) })
  if (product.isLoading) return <Card className="ai-studio__panel"><SkeletonRows rows={8} label="Đang tải sản phẩm…" /></Card>
  if (product.isError || !product.data) {
    return <Card className="ai-studio__panel"><ErrorBanner message="Không tải được sản phẩm." onRetry={() => void product.refetch()} /></Card>
  }
  const data = product.data
  return (
    <div className="ai-studio__panel">
      <Card>
        <div className="ai-studio__product">
          {data.images[0] ? <img src={data.images[0]} alt="" /> : null}
          <div>
            <p className="ai-studio__kicker">{data.sku}{data.aiAppliedAt ? ' · đã dùng AI' : ''}</p>
            <h2 className="ai-studio__product-title">{data.title}</h2>
            <p className="cell-sub">{data.title.length}/{TITLE_MAX} ký tự{data.sourceTitle ? <> · Nguồn: {data.sourceTitle}</> : null}</p>
          </div>
        </div>
      </Card>
      <TitleCard product={data} />
      <DescriptionCard product={data} />
    </div>
  )
}

function useApply(productId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { title?: string; description?: { intro: string; features: string[]; package: string[] } }) =>
      apiFetch<AiStudioProduct>(`/api/ai-studio/products/${productId}/apply`, { method: 'POST', body: JSON.stringify(body) }),
    onSuccess: (product) => {
      queryClient.setQueryData(['ai-studio', 'product', productId], product)
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'products'] })
    },
  })
}

function TitleCard({ product }: { product: AiStudioProduct }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [titles, setTitles] = useState<AiTitles | null>(product.titles)
  const [drafts, setDrafts] = useState<string[]>(() => product.titles?.options.map((o) => o.title) ?? [])
  const [choice, setChoice] = useState(0)
  const write = useMutation({
    mutationFn: () => apiFetch<AiTitles>(`/api/ai-studio/products/${product.id}/titles`, { method: 'POST' }),
    onSuccess: (result) => {
      setTitles(result)
      setDrafts(result.options.map((o) => o.title))
      setChoice(0)
      queryClient.setQueryData<AiStudioProduct>(['ai-studio', 'product', product.id], (old) => (old ? { ...old, titles: result } : old))
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'products'] })
    },
    onError: (error) => toast.show(errorText(error, 'AI chưa viết được title.'), 'error'),
  })
  const apply = useApply(product.id)
  const chosen = drafts[choice]?.trim() ?? ''
  const tooLong = chosen.length > TITLE_MAX

  return (
    <Card>
      <CardHeader icon="sparkles" iconTone="sage" title="Title" description="3 phương án ≤ 80 ký tự, dùng keyword nóng khớp sản phẩm. Sửa được trước khi dùng."
        actions={<Button size="sm" variant={titles ? 'secondary' : 'primary'} loading={write.isPending} onClick={() => write.mutate()}>{titles ? 'Viết lại' : 'AI viết 3 title'}</Button>} />
      {write.isPending && !titles ? <SkeletonRows rows={3} label="AI đang viết title…" /> : null}
      {titles ? (
        <div className="ai-studio__section">
          {titles.warnings.length > 0 ? <Banner tone="warning" title="Lưu ý">{titles.warnings.join(' ')}</Banner> : null}
          <fieldset className="ai-studio__options">
            <legend className="sr-only">Chọn title</legend>
            {titles.options.map((option, index) => {
              const value = drafts[index] ?? option.title
              const length = value.trim().length
              return (
                <div key={index} className={`ai-studio__option${choice === index ? ' is-selected' : ''}`}>
                  <span className="ai-studio__option-head">
                    <label>
                      <input type="radio" name="ai-title" checked={choice === index} onChange={() => setChoice(index)} />
                      <span>Phương án {index + 1}{option.angle ? ` · ${option.angle}` : ''}</span>
                    </label>
                    <span className={`ai-studio__count${length > TITLE_MAX ? ' is-over' : ''}`}>{length}/{TITLE_MAX}</span>
                  </span>
                  <input type="text" value={value} aria-label={`Title phương án ${index + 1}`} onFocus={() => setChoice(index)}
                    onChange={(event) => { setChoice(index); setDrafts((current) => current.map((d, i) => (i === index ? event.target.value : d))) }} />
                  {option.keywordsUsed.length + option.keywordsMissing.length > 0 ? (
                    <span className="ai-studio__chips">
                      {option.keywordsUsed.map((k) => <Badge key={k} tone="success">{k}</Badge>)}
                      {option.keywordsMissing.slice(0, 4).map((k) => <Badge key={k} tone="default">thiếu: {k}</Badge>)}
                    </span>
                  ) : null}
                </div>
              )
            })}
          </fieldset>
          {titles.keywords.length === 0 ? <p className="cell-sub">Chưa có keyword nóng khớp sản phẩm này trong kho nghiên cứu.</p> : null}
          <div className="ai-studio__actions">
            <span className="cell-sub">{titles.provider} · {titles.model}</span>
            <Button variant="primary" disabled={!chosen || tooLong || chosen === product.title} loading={apply.isPending}
              onClick={() => apply.mutate({ title: chosen }, {
                onSuccess: () => toast.show('Đã lưu title vào sản phẩm.'),
                onError: (error) => toast.show(errorText(error, 'Không lưu được title.'), 'error'),
              })}>
              Dùng title này
            </Button>
          </div>
        </div>
      ) : !write.isPending ? <p className="ai-studio__hint">Chưa có đề xuất. Bấm "AI viết 3 title".</p> : null}
    </Card>
  )
}

function DescriptionCard({ product }: { product: AiStudioProduct }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [draft, setDraft] = useState<AiDescriptionDraft | null>(product.descriptionDraft)
  const [intro, setIntro] = useState(product.descriptionDraft?.intro ?? '')
  const [features, setFeatures] = useState(product.descriptionDraft?.features.join('\n') ?? '')
  const [pack, setPack] = useState(product.descriptionDraft?.package.join('\n') ?? '')
  const write = useMutation({
    mutationFn: () => apiFetch<AiDescriptionDraft>(`/api/ai-studio/products/${product.id}/description`, { method: 'POST' }),
    onSuccess: (result) => {
      setDraft(result)
      setIntro(result.intro)
      setFeatures(result.features.join('\n'))
      setPack(result.package.join('\n'))
      queryClient.setQueryData<AiStudioProduct>(['ai-studio', 'product', product.id], (old) => (old ? { ...old, descriptionDraft: result } : old))
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'products'] })
    },
    onError: (error) => toast.show(errorText(error, 'AI chưa viết được mô tả.'), 'error'),
  })
  const apply = useApply(product.id)
  const featureLines = toLines(features)
  const packLines = toLines(pack)

  return (
    <Card>
      <CardHeader icon="note" iconTone="sage" title="Mô tả" description="Khung eBay sạch: giới thiệu, tính năng, thông số (lấy từ item specifics), hộp gồm. Không link, không nhắc nhà cung cấp."
        actions={<Button size="sm" variant={draft ? 'secondary' : 'primary'} loading={write.isPending} onClick={() => write.mutate()}>{draft ? 'Viết lại' : 'AI viết mô tả'}</Button>} />
      {write.isPending && !draft ? <SkeletonRows rows={4} label="AI đang viết mô tả…" /> : null}
      {draft ? (
        <div className="ai-studio__section">
          {draft.warnings.length > 0 ? <Banner tone="warning" title="Đã lọc khỏi mô tả">{draft.warnings.join(' ')}</Banner> : null}
          <div className="ai-studio__desc">
            <div className="ai-studio__fields">
              <label>Giới thiệu<textarea rows={4} value={intro} onChange={(event) => setIntro(event.target.value)} /></label>
              <label>Tính năng (mỗi dòng một ý)<textarea rows={6} value={features} onChange={(event) => setFeatures(event.target.value)} /></label>
              <label>Hộp gồm (mỗi dòng một món, để trống nếu không rõ)<textarea rows={2} value={pack} onChange={(event) => setPack(event.target.value)} /></label>
            </div>
            <DescriptionPreview intro={intro} features={featureLines} specs={product.specs} pack={packLines} />
          </div>
          <div className="ai-studio__actions">
            <span className="cell-sub">{draft.provider} · {draft.model}</span>
            <Button variant="primary" disabled={!intro.trim() && featureLines.length === 0} loading={apply.isPending}
              onClick={() => apply.mutate({ description: { intro, features: featureLines, package: packLines } }, {
                onSuccess: () => toast.show('Đã lưu mô tả vào sản phẩm.'),
                onError: (error) => toast.show(errorText(error, 'Không lưu được mô tả.'), 'error'),
              })}>
              Dùng mô tả này
            </Button>
          </div>
        </div>
      ) : !write.isPending ? <p className="ai-studio__hint">Chưa có đề xuất. Bấm "AI viết mô tả".</p> : null}
      {product.description ? (
        <details className="ai-studio__current">
          <summary>Mô tả hiện tại của sản phẩm</summary>
          <iframe title="Mô tả hiện tại" sandbox="" srcDoc={product.description} />
        </details>
      ) : null}
    </Card>
  )
}

/** Xem trước đúng khung máy chủ dựng khi bấm Dùng (React tự escape chữ). */
function DescriptionPreview({ intro, features, specs, pack }: { intro: string; features: string[]; specs: AiSpec[]; pack: string[] }) {
  return (
    <div className="ai-studio__preview" aria-label="Xem trước mô tả">
      {intro.trim() ? <p>{intro.trim()}</p> : null}
      {features.length > 0 ? <><h3>Features</h3><ul>{features.map((f, i) => <li key={i}>{f}</li>)}</ul></> : null}
      {specs.length > 0 ? (
        <><h3>Specifications</h3><table><tbody>{specs.map((s, i) => <tr key={i}><th>{s.name}</th><td>{s.value}</td></tr>)}</tbody></table></>
      ) : null}
      {pack.length > 0 ? <><h3>Package Includes</h3><ul>{pack.map((p, i) => <li key={i}>{p}</li>)}</ul></> : null}
    </div>
  )
}
