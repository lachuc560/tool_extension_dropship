import { useEffect, useMemo, useState } from 'react'
import type Konva from 'konva'
import { useQuery } from '@tanstack/react-query'
import { apiFetch, apiFetchBlob } from '../api/client'
import { cssFont, type MockupAsset, type MockupDesign, type MockupTemplate } from './mockup'

/** Phần chạy trên trình duyệt của mockup (tải ảnh, font, xuất ảnh, gọi API) — tách khỏi component để giữ fast refresh. */

export const templatesQuery = { queryKey: ['mockup', 'templates'], queryFn: () => apiFetch<MockupTemplate[]>('/api/mockup/templates') }

/** Tải ảnh vào thư viện dùng chung (logo, badge, PNG từ Canva). */
export async function uploadAsset(file: File) {
  const form = new FormData()
  form.append('file', file)
  return apiFetch<MockupAsset>('/api/mockup/assets', { method: 'POST', body: form })
}

/** Tải ảnh (URL cùng nguồn / object URL) cho canvas; null khi chưa có hoặc đang tải ảnh mới. */
export function useImage(src: string | null | undefined) {
  const [loaded, setLoaded] = useState<{ src: string; image: HTMLImageElement } | null>(null)
  useEffect(() => {
    if (!src) return
    let alive = true
    const element = new window.Image()
    element.onload = () => { if (alive) setLoaded({ src, image: element }) }
    element.onerror = () => { if (alive) setLoaded(null) } // ảnh hỏng: không vẽ (xuất ảnh sẽ báo thiếu ảnh thay vì ra ô trống)
    element.src = src
    return () => { alive = false }
  }, [src])
  return src && loaded?.src === src ? loaded.image : null
}

/** Chờ font của các lớp chữ tải xong (canvas không tự vẽ lại khi font về) rồi mới vẽ / xuất ảnh. */
export async function loadDesignFonts(design: MockupDesign) {
  if (typeof document === 'undefined' || !('fonts' in document)) return
  await Promise.all(design.layers.filter((l) => l.type === 'text' && l.fontFamily)
    .map((l) => document.fonts.load(`${l.fontWeight ?? 700} 48px "${cssFont(l.fontFamily!)}"`).catch(() => [])))
}

/** Ảnh sản phẩm đã cắt viền (PNG cùng nguồn qua API) → object URL cho canvas; whiteBackground từ máy chủ. */
export function useCutout(productId: string, imageId: string | null) {
  return useQuery({
    queryKey: ['ai-studio', 'cutout', productId, imageId],
    enabled: Boolean(imageId),
    staleTime: 10 * 60_000,
    queryFn: async () => {
      const { blob, headers } = await apiFetchBlob(`/api/ai-studio/products/${productId}/images/${imageId}/cutout`)
      return { blob, whiteBackground: headers.get('X-White-Background') !== '0' }
    },
  })
}

/** Object URL cho blob, thu hồi khi đổi / rời trang (blob giữ trong cache, URL thì không). */
export function useObjectUrl(blob: Blob | undefined) {
  const url = useMemo(() => (blob ? URL.createObjectURL(blob) : null), [blob])
  useEffect(() => () => { if (url) URL.revokeObjectURL(url) }, [url])
  return url
}

/** Gửi ảnh 1600×1600 vừa dựng lên máy chủ làm ảnh chính. */
export async function uploadMockup(productId: string, blob: Blob, templateId: string, sourceImageId: string) {
  const form = new FormData()
  form.append('file', blob, 'mockup.jpg')
  form.append('templateId', templateId)
  form.append('sourceImageId', sourceImageId)
  return apiFetch<{ imageId: string; url: string; images: string[] }>(`/api/ai-studio/products/${productId}/mockup`, { method: 'POST', body: form })
}

/** Xuất đúng 1600×1600 từ khung đang hiển thị (ảnh JPEG cho mockup, hoặc ảnh thu nhỏ). */
export async function exportStage(stage: Konva.Stage, size: number, options: { pixels: number; mime: 'image/jpeg' | 'image/png'; quality?: number }) {
  const transformers = stage.find('Transformer')
  transformers.forEach((t) => t.hide())
  try {
    const blob = await stage.toBlob({ pixelRatio: options.pixels / size, mimeType: options.mime, quality: options.quality ?? 0.92 })
    if (!(blob instanceof Blob)) throw new Error('Không xuất được ảnh.')
    return blob
  } finally {
    transformers.forEach((t) => t.show())
  }
}

export const blobToDataUrl = (blob: Blob) => new Promise<string>((resolve, reject) => {
  const reader = new FileReader()
  reader.onload = () => resolve(String(reader.result))
  reader.onerror = () => reject(reader.error)
  reader.readAsDataURL(blob)
})

/**
 * Chờ khung vẽ đủ ảnh (ảnh sản phẩm + mọi lớp ảnh / logo của template) trước khi xuất — ảnh lớp tải bất đồng bộ, xuất sớm sẽ thiếu badge / khung.
 * Hết thời gian thì báo lỗi thay vì xuất ảnh thiếu.
 */
export async function waitForStageImages(stage: Konva.Stage, design: MockupDesign, timeoutMs = 8000) {
  const expected = 1 + design.layers.filter((l) => l.type === 'image' && l.visible !== false).length
  const started = Date.now()
  while (stage.find('Image').length < expected) {
    if (Date.now() - started > timeoutMs) throw new Error('Ảnh trong template chưa tải xong — thử lại.')
    await new Promise((resolve) => setTimeout(resolve, 50))
  }
}
