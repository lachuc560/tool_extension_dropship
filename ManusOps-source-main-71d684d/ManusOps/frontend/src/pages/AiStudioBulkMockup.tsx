import { useEffect, useRef, useState } from 'react'
import type Konva from 'konva'
import { useQueryClient } from '@tanstack/react-query'
import { apiFetch, apiFetchBlob } from '../api/client'
import type { AiStudioProduct } from '../lib/aiStudio'
import type { MockupTemplate } from '../lib/mockup'
import { exportStage, loadDesignFonts, uploadMockup, useImage, waitForStageImages } from '../lib/mockupRuntime'
import { Banner, Button, Card, CardHeader } from '../ui'
import { MockupCanvas } from './MockupCanvas'

type Step = { productId: string; label: string; status: 'Queued' | 'Running' | 'Done' | 'Failed' | 'Skipped'; note?: string }
const RENDER = 400

/**
 * Dựng ảnh main hàng loạt trên trình duyệt: lần lượt từng sản phẩm — ảnh gốc đầu tiên (không phải mockup) → cắt viền → khung ẩn dựng theo template
 * → xuất 1600×1600 → gửi lên làm ảnh chính. Lỗi dòng nào ghi dòng đó; đóng trang thì dừng (cái nào đã lưu thì giữ).
 */
export function BulkMockupRunner({ productIds, template, onClose }: { productIds: string[]; template: MockupTemplate; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [steps, setSteps] = useState<Step[]>(() => productIds.map((productId) => ({ productId, label: productId, status: 'Queued' })))
  const [index, setIndex] = useState(0)
  const [current, setCurrent] = useState<{ productId: string; sourceId: string; url: string } | null>(null)
  const [stopped, setStopped] = useState(false)
  const stage = useRef<Konva.Stage>(null)
  const image = useImage(current?.url)
  const busy = useRef(false)
  const finished = index >= productIds.length || stopped

  const mark = (productId: string, patch: Partial<Step>) => setSteps((all) => all.map((s) => (s.productId === productId ? { ...s, ...patch } : s)))

  // Bước 1: nạp sản phẩm kế tiếp + ảnh gốc đã cắt viền.
  useEffect(() => {
    if (finished || current) return
    const productId = productIds[index]
    let alive = true
    mark(productId, { status: 'Running' })
    void (async () => {
      try {
        const product = await apiFetch<AiStudioProduct>(`/api/ai-studio/products/${productId}`)
        const source = (product.photos ?? []).find((p) => p.processing !== 'Mockup')
        if (!alive) return
        mark(productId, { label: `${product.sku} · ${product.title}` })
        if (!source) {
          mark(productId, { status: 'Skipped', note: 'Chưa có ảnh gốc.' })
          setIndex((i) => i + 1)
          return
        }

        const { blob } = await apiFetchBlob(`/api/ai-studio/products/${productId}/images/${source.id}/cutout`)
        if (alive) setCurrent({ productId, sourceId: source.id, url: URL.createObjectURL(blob) })
      } catch (error) {
        if (!alive) return
        mark(productId, { status: 'Failed', note: error instanceof Error ? error.message : 'Không tải được ảnh gốc.' })
        setIndex((i) => i + 1)
      }
    })()
    return () => { alive = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- chạy lại khi sang sản phẩm kế
  }, [index, current, finished])

  // Bước 2: ảnh đã vào khung ẩn → chờ font → xuất 1600×1600 → gửi lên → sang sản phẩm kế.
  useEffect(() => {
    if (!current || !image || !stage.current || busy.current) return
    busy.current = true
    const { productId, sourceId, url } = current
    void (async () => {
      try {
        await loadDesignFonts(template.design)
        await waitForStageImages(stage.current!, template.design)
        await new Promise((resolve) => requestAnimationFrame(resolve))
        const blob = await exportStage(stage.current!, RENDER, { pixels: 1600, mime: 'image/jpeg', quality: 0.92 })
        await uploadMockup(productId, blob, template.id, sourceId)
        mark(productId, { status: 'Done' })
        void queryClient.invalidateQueries({ queryKey: ['ai-studio', 'product', productId] })
      } catch (error) {
        mark(productId, { status: 'Failed', note: error instanceof Error ? error.message : 'Không dựng được ảnh.' })
      } finally {
        URL.revokeObjectURL(url)
        busy.current = false
        setCurrent(null)
        setIndex((i) => i + 1)
      }
    })()
    // eslint-disable-next-line react-hooks/exhaustive-deps -- chạy khi ảnh của sản phẩm hiện tại sẵn sàng
  }, [current, image])

  const done = steps.filter((s) => s.status === 'Done').length
  const failed = steps.filter((s) => s.status === 'Failed').length
  return (
    <Card>
      <CardHeader icon="palette" iconTone="sage" title={`Dựng ảnh main hàng loạt · ${template.name}`}
        description={`${done}/${productIds.length} xong${failed ? ` · ${failed} lỗi` : ''}${finished ? '' : ' — giữ trang này mở tới khi xong'}`}
        actions={finished ? <Button size="sm" onClick={onClose}>Đóng</Button> : <Button size="sm" onClick={() => setStopped(true)}>Dừng</Button>} />
      <div className="ai-studio__section">
        <div className="ai-studio__progress" role="progressbar" aria-label="Tiến độ dựng ảnh" aria-valuemin={0} aria-valuemax={productIds.length} aria-valuenow={Math.min(index, productIds.length)}>
          <span style={{ width: `${(Math.min(index, productIds.length) / Math.max(1, productIds.length)) * 100}%` }} />
        </div>
        {stopped ? <Banner tone="info" title="Đã dừng">Sản phẩm đã dựng xong vẫn giữ ảnh mới.</Banner> : null}
        <ul className="ai-studio__batch-errors" aria-label="Kết quả từng sản phẩm">
          {steps.map((s) => (
            <li key={s.productId} className={`is-${s.status.toLowerCase()}`}>
              <strong>{s.label}</strong> — {({ Queued: 'chờ', Running: 'đang dựng', Done: 'đã đặt làm ảnh chính', Failed: 'lỗi', Skipped: 'bỏ qua' } as const)[s.status]}
              {s.note ? `: ${s.note}` : ''}
            </li>
          ))}
        </ul>
      </div>
      {/* Khung ẩn để dựng ảnh (Konva cần phần tử thật trong trang). */}
      <div className="ai-studio__offscreen" aria-hidden="true">
        {current && image ? <MockupCanvas key={current.productId} design={template.design} product={image} size={RENDER} stageRef={stage} /> : null}
      </div>
    </Card>
  )
}
