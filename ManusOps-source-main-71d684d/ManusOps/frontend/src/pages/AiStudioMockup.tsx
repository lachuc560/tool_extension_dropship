import { lazy, Suspense, useRef, useState } from 'react'
import type Konva from 'konva'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { useToast } from '../components/Toast'
import { MAX_BULK, type AiStudioProduct } from '../lib/aiStudio'
import type { MockupTemplate } from '../lib/mockup'
import { Badge, Banner, BulkBar, Button, Card, CardHeader, EmptyState, ErrorBanner, SkeletonRows } from '../ui'
import { BulkMockupRunner } from './AiStudioBulkMockup'
import { AiStudioProductList } from './AiStudioProductList'
import { exportStage, loadDesignFonts, templatesQuery, uploadMockup, useCutout, useImage, useObjectUrl, waitForStageImages } from '../lib/mockupRuntime'
import { MockupCanvas } from './MockupCanvas'
import type { EditorTarget } from './MockupEditor'

const MockupEditor = lazy(() => import('./MockupEditor').then((m) => ({ default: m.MockupEditor })))
const PREVIEW = 480

/** Tab "Ảnh main": chọn sản phẩm + ảnh gốc + template → xem trước → "Dùng làm ảnh chính" (ảnh gốc giữ, lùi xuống); tick nhiều để dựng hàng loạt. */
export function AiStudioMockup() {
  const [selected, setSelected] = useState<string | null>(null)
  const [checked, setChecked] = useState<ReadonlySet<string>>(new Set())
  const [bulkTemplateId, setBulkTemplateId] = useState<string>('')
  const [running, setRunning] = useState<{ ids: string[]; template: MockupTemplate } | null>(null)
  const templates = useQuery(templatesQuery)
  const bulkTemplate = templates.data?.find((t) => t.id === bulkTemplateId) ?? templates.data?.find((t) => t.isDefault) ?? templates.data?.[0] ?? null
  const toggle = (id: string) => setChecked((current) => {
    const next = new Set(current)
    if (next.has(id)) next.delete(id)
    else if (next.size < MAX_BULK) next.add(id)
    return next
  })

  return (
    <div className="ai-studio__stack">
      <BulkBar count={checked.size} noun="sản phẩm" onClear={() => setChecked(new Set())} ariaLabel="Dựng ảnh main hàng loạt">
        <label className="ai-studio__inline">Template
          <select value={bulkTemplate?.id ?? ''} onChange={(event) => setBulkTemplateId(event.target.value)} aria-label="Template cho dựng hàng loạt">
            {(templates.data ?? []).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
          </select>
        </label>
        <Button size="sm" variant="primary" disabled={!bulkTemplate || running !== null}
          onClick={() => { if (bulkTemplate) { setRunning({ ids: [...checked], template: bulkTemplate }); setChecked(new Set()) } }}>
          Dựng ảnh main cho {checked.size} sản phẩm
        </Button>
      </BulkBar>
      <div className="ai-studio__grid">
        <AiStudioProductList selected={selected} onSelect={setSelected} checked={checked} onToggle={toggle}
          description={`Chọn sản phẩm để dựng ảnh chính nền trắng theo template; tick ô (tối đa ${MAX_BULK}) để dựng hàng loạt.`} />
        <div className="ai-studio__panel">
          {running ? <BulkMockupRunner productIds={running.ids} template={running.template} onClose={() => setRunning(null)} /> : null}
          {selected ? <MockupPanel key={selected} productId={selected} /> : (
            <Card>
              <EmptyState icon="palette" title="Chọn một sản phẩm" description="Ảnh sản phẩm được cắt viền, đặt vào khung 1600×1600 nền trắng theo template; xem trước rồi mới dùng." />
            </Card>
          )}
        </div>
      </div>
    </div>
  )
}

function MockupPanel({ productId }: { productId: string }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const product = useQuery({ queryKey: ['ai-studio', 'product', productId], queryFn: () => apiFetch<AiStudioProduct>(`/api/ai-studio/products/${productId}`) })
  const templates = useQuery(templatesQuery)
  const photos = product.data?.photos ?? []
  const originals = photos.filter((p) => p.processing !== 'Mockup')
  const current = photos.find((p) => p.processing === 'Mockup') ?? null
  const [sourceId, setSourceId] = useState<string | null>(null)
  const [templateId, setTemplateId] = useState<string | null>(null)
  const [editing, setEditing] = useState<EditorTarget | null>(null)
  const stage = useRef<Konva.Stage>(null)
  const source = sourceId ?? originals[0]?.id ?? null
  const template = templates.data?.find((t) => t.id === (templateId ?? templates.data?.find((x) => x.isDefault)?.id ?? templates.data?.[0]?.id)) ?? null
  const cutout = useCutout(productId, source)
  const image = useImage(useObjectUrl(cutout.data?.blob))

  const apply = useMutation({
    mutationFn: async () => {
      if (!stage.current || !template || !source) throw new Error('Chưa sẵn sàng để dựng ảnh.')
      await loadDesignFonts(template.design)
      await waitForStageImages(stage.current, template.design)
      const blob = await exportStage(stage.current, PREVIEW, { pixels: 1600, mime: 'image/jpeg', quality: 0.92 })
      return uploadMockup(productId, blob, template.id, source)
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'product', productId] })
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'products'] })
      void queryClient.invalidateQueries({ queryKey: ['mockup', 'templates'] })
      toast.show('Đã đặt ảnh mockup làm ảnh chính (ảnh gốc vẫn giữ phía sau).')
    },
    onError: (err) => toast.show(err instanceof Error ? err.message : 'Không dựng được ảnh.', 'error'),
  })
  const removeMockup = useMutation({
    mutationFn: () => apiFetch<string[]>(`/api/ai-studio/products/${productId}/mockup`, { method: 'DELETE' }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'product', productId] })
      toast.show('Đã bỏ ảnh mockup — ảnh gốc trở lại làm ảnh chính.')
    },
    onError: (err) => toast.show(err instanceof Error ? err.message : 'Không bỏ được mockup.', 'error'),
  })

  if (product.isLoading) return <Card className="ai-studio__panel"><SkeletonRows rows={8} label="Đang tải sản phẩm…" /></Card>
  if (product.isError || !product.data) return <Card className="ai-studio__panel"><ErrorBanner message="Không tải được sản phẩm." onRetry={() => void product.refetch()} /></Card>

  return (
    <div className="ai-studio__panel">
      <Card>
        <CardHeader icon="palette" iconTone="sage" title="Ảnh main" description={product.data.title}
          actions={current ? <Button size="sm" variant="plain" loading={removeMockup.isPending} onClick={() => removeMockup.mutate()}>Bỏ mockup</Button> : null} />
        <div className="ai-studio__section">
          {originals.length === 0 ? <EmptyState icon="inbox" compact title="Sản phẩm chưa có ảnh" description="Nhập ảnh cho sản phẩm trước khi dựng mockup." /> : (
            <>
              <fieldset className="ai-studio__pick">
                <legend>Ảnh gốc</legend>
                <div className="ai-studio__photos">
                  {originals.map((photo, index) => (
                    <label key={photo.id} className={`ai-studio__photo${photo.id === source ? ' is-selected' : ''}`}>
                      <input type="radio" name="mockup-source" className="sr-only" checked={photo.id === source} onChange={() => setSourceId(photo.id)} />
                      <img src={photo.url} alt={`Ảnh gốc ${index + 1}`} loading="lazy" />
                    </label>
                  ))}
                </div>
              </fieldset>
              <fieldset className="ai-studio__pick">
                <legend>Template</legend>
                {templates.isLoading ? <SkeletonRows rows={1} label="Đang tải template…" /> : null}
                {templates.isError ? <ErrorBanner message="Không tải được template." onRetry={() => void templates.refetch()} /> : null}
                <div className="ai-studio__template-strip">
                  {(templates.data ?? []).map((t: MockupTemplate) => (
                    <label key={t.id} className={`ai-studio__template-chip${t.id === template?.id ? ' is-selected' : ''}`}>
                      <input type="radio" name="mockup-template" className="sr-only" checked={t.id === template?.id} onChange={() => setTemplateId(t.id)} />
                      {t.thumbnailUrl ? <img src={t.thumbnailUrl} alt="" /> : <span className="ai-studio__template-blank" aria-hidden="true" />}
                      <span>{t.name}</span>
                    </label>
                  ))}
                </div>
              </fieldset>
              {cutout.data && !cutout.data.whiteBackground ? (
                <Banner tone="warning" title="Ảnh gốc không phải nền trắng">Kết quả có thể không đẹp — chọn ảnh gốc khác (nền trắng) nếu có.</Banner>
              ) : null}
              {cutout.isError ? <ErrorBanner message={cutout.error instanceof Error ? cutout.error.message : 'Không tải được ảnh gốc.'} onRetry={() => void cutout.refetch()} /> : null}
              {template?.hasOverlay ? <Badge tone="attention">Template có chữ / hình trên ảnh — eBay có thể nhắc với ảnh chính</Badge> : null}
              <div className="ai-studio__mockup">
                <div className="ai-studio__mockup-canvas" style={{ width: PREVIEW, height: PREVIEW }} aria-label="Xem trước ảnh chính">
                  {template && image ? <MockupCanvas design={template.design} product={image} size={PREVIEW} stageRef={stage} />
                    : <SkeletonRows rows={6} label={cutout.isLoading ? 'Đang cắt viền ảnh gốc…' : 'Đang chuẩn bị xem trước…'} />}
                </div>
                <div className="ai-studio__mockup-side">
                  {current ? (
                    <div className="ai-studio__current-main">
                      <p className="cell-sub">Ảnh chính hiện tại (mockup)</p>
                      <img src={current.url} alt="Ảnh chính hiện tại" />
                    </div>
                  ) : <p className="cell-sub">Ảnh chính hiện tại là ảnh gốc.</p>}
                  <Button variant="primary" disabled={!template || !image} loading={apply.isPending} onClick={() => apply.mutate()}>
                    {current ? 'Thay ảnh chính bằng bản này' : 'Dùng làm ảnh chính'}
                  </Button>
                  {template ? (
                    <Button onClick={() => setEditing(template.canEdit
                      ? { template, name: template.name, tags: template.tags, design: template.design }
                      : { template: null, name: `${template.name} (bản sao)`, tags: template.tags, design: template.design })}>
                      {template.canEdit ? 'Sửa template với ảnh này' : 'Sửa bản sao với ảnh này'}
                    </Button>
                  ) : null}
                  <p className="cell-sub">Ảnh dựng 1600×1600 JPEG, lưu trên VPS manusops.com. Ảnh gốc giữ nguyên phía sau; bấm "Bỏ mockup" để trả lại.</p>
                </div>
              </div>
            </>
          )}
        </div>
      </Card>
      {editing ? (
        <Suspense fallback={<div className="mockup-editor" role="dialog" aria-label="Đang mở trình sửa"><SkeletonRows rows={6} label="Đang mở trình sửa…" /></div>}>
          <MockupEditor target={editing} product={image} onClose={() => setEditing(null)} />
        </Suspense>
      ) : null}
    </div>
  )
}
