/** Template mockup ảnh main (AI Studio AI2): kiểu dữ liệu + thao tác thuần (dễ test, không cần canvas). Khớp MockupDesign của máy chủ. */

export const CANVAS = 1600
export const FONTS = ['Inter', 'Montserrat', 'Poppins', 'Roboto Condensed', 'Bebas Neue', 'Oswald'] as const
export type FontName = (typeof FONTS)[number]
export const FONT_WEIGHTS = [400, 500, 600, 700, 800, 900] as const

/** Tên font trong CSS (Inter dùng bản variable của @fontsource-variable). */
export const cssFont = (font: string) => (font === 'Inter' ? 'Inter Variable' : font)

export type LayerType = 'product' | 'text' | 'shape' | 'image'
export type ShapeKind = 'rect' | 'ellipse' | 'ribbon'

export type MockupLayer = {
  id: string
  type: LayerType
  x: number
  y: number
  width: number
  height: number
  rotation?: number
  opacity?: number
  visible?: boolean
  locked?: boolean
  name?: string | null
  text?: string | null
  fontFamily?: string | null
  fontSize?: number | null
  fontWeight?: number | null
  fill?: string | null
  align?: 'left' | 'center' | 'right' | null
  background?: string | null
  radius?: number | null
  padding?: number | null
  shape?: ShapeKind | null
  stroke?: string | null
  strokeWidth?: number | null
  src?: string | null
}

export type MockupDesign = { version: number; background: string; layers: MockupLayer[] }

export type MockupTemplate = {
  id: string; name: string; tags: string | null; design: MockupDesign; thumbnailUrl: string | null
  isBuiltIn: boolean; isDefault: boolean; hasOverlay: boolean; usageCount: number; canEdit: boolean; updatedAt: string
}

export type MockupAsset = { id: string; name: string; url: string; width: number; height: number; createdAt: string }

export const LAYER_LABEL: Record<LayerType, string> = { product: 'Ảnh sản phẩm', text: 'Chữ', shape: 'Hình', image: 'Ảnh' }

let counter = 0
export const newId = (prefix: string) => `${prefix}-${Date.now().toString(36)}${(counter++).toString(36)}`

export const blankDesign = (): MockupDesign => ({
  version: 1,
  background: '#FFFFFF',
  layers: [{ id: 'product', type: 'product', x: 110, y: 110, width: CANVAS - 220, height: CANVAS - 220, name: 'Ảnh sản phẩm' }],
})

/** Template từ PNG xuất từ Canva: ô sản phẩm ở dưới, PNG phủ toàn khung ở trên (chỗ trong suốt để lộ sản phẩm). */
export const designFromOverlay = (src: string): MockupDesign => ({
  version: 1,
  background: '#FFFFFF',
  layers: [
    { id: 'product', type: 'product', x: 200, y: 200, width: CANVAS - 400, height: CANVAS - 400, name: 'Ảnh sản phẩm' },
    { id: newId('overlay'), type: 'image', x: 0, y: 0, width: CANVAS, height: CANVAS, src, name: 'Khung từ Canva', locked: true },
  ],
})

export function newLayer(type: Exclude<LayerType, 'product'>, extra: Partial<MockupLayer> = {}): MockupLayer {
  switch (type) {
    case 'text':
      return {
        id: newId('text'), type, x: 60, y: 60, width: 520, height: 120, name: 'Badge', text: 'FREE SHIPPING', fontFamily: 'Montserrat', fontSize: 56,
        fontWeight: 800, fill: '#FFFFFF', align: 'center', background: '#D7263D', radius: 60, padding: 20, ...extra,
      }
    case 'shape':
      return { id: newId('shape'), type, x: 1100, y: 80, width: 400, height: 400, name: 'Hình', shape: 'ellipse', fill: '#F59E0B', strokeWidth: 0, radius: 0, ...extra }
    case 'image':
      return { id: newId('image'), type, x: 1180, y: 60, width: 360, height: 360, name: 'Ảnh', ...extra }
  }
}

export const update = (design: MockupDesign, id: string, patch: Partial<MockupLayer>): MockupDesign => ({
  ...design,
  layers: design.layers.map((layer) => (layer.id === id ? { ...layer, ...patch } : layer)),
})

/** Ô ảnh sản phẩm là bắt buộc — không xóa được. */
export const remove = (design: MockupDesign, id: string): MockupDesign => ({
  ...design,
  layers: design.layers.filter((layer) => layer.id !== id || layer.type === 'product'),
})

export function duplicate(design: MockupDesign, id: string): { design: MockupDesign; id: string | null } {
  const index = design.layers.findIndex((layer) => layer.id === id)
  const source = design.layers[index]
  if (!source || source.type === 'product') return { design, id: null }
  const copy = { ...source, id: newId(source.type), x: source.x + 40, y: source.y + 40, name: `${source.name ?? LAYER_LABEL[source.type]} (bản sao)`, locked: false }
  const layers = [...design.layers]
  layers.splice(index + 1, 0, copy)
  return { design: { ...design, layers }, id: copy.id }
}

/** Đổi thứ tự lớp: "up" = lên trên (vẽ sau), "down" = xuống dưới. */
export function move(design: MockupDesign, id: string, direction: 'up' | 'down'): MockupDesign {
  const index = design.layers.findIndex((layer) => layer.id === id)
  const target = direction === 'up' ? index + 1 : index - 1
  if (index < 0 || target < 0 || target >= design.layers.length) return design
  const layers = [...design.layers]
  ;[layers[index], layers[target]] = [layers[target], layers[index]]
  return { ...design, layers }
}

/** Ảnh sản phẩm vừa khít ô (giữ tỉ lệ, căn giữa). */
export function fitContain(imageWidth: number, imageHeight: number, slot: { x: number; y: number; width: number; height: number }) {
  if (imageWidth <= 0 || imageHeight <= 0) return { ...slot }
  const scale = Math.min(slot.width / imageWidth, slot.height / imageHeight)
  const width = imageWidth * scale
  const height = imageHeight * scale
  return { x: slot.x + (slot.width - width) / 2, y: slot.y + (slot.height - height) / 2, width, height }
}

/** Ruy băng: chữ nhật có đuôi cắt chữ V bên trái (tọa độ trong lớp). */
export const ribbonPoints = (width: number, height: number) => [0, 0, width, 0, width, height, 0, height, height * 0.35, height / 2]

/** Lớp có chữ / hình / ảnh phủ lên sản phẩm — eBay không khuyến khích trên ảnh chính. */
export const hasOverlay = (design: MockupDesign) => design.layers.some((layer) => layer.visible !== false && layer.type !== 'product')

/** Lịch sử hoàn tác / làm lại (tối đa 50 bước). */
export type History = { past: MockupDesign[]; present: MockupDesign; future: MockupDesign[] }
export const startHistory = (design: MockupDesign): History => ({ past: [], present: design, future: [] })
export const push = (history: History, next: MockupDesign): History =>
  next === history.present ? history : { past: [...history.past, history.present].slice(-50), present: next, future: [] }
export const undo = (history: History): History =>
  history.past.length === 0 ? history : { past: history.past.slice(0, -1), present: history.past[history.past.length - 1], future: [history.present, ...history.future] }
export const redo = (history: History): History =>
  history.future.length === 0 ? history : { past: [...history.past, history.present], present: history.future[0], future: history.future.slice(1) }

/** Tệp .json để chép template giữa máy (ảnh trong template là /media của app). */
export const exportTemplate = (name: string, tags: string | null, design: MockupDesign) =>
  JSON.stringify({ kind: 'manusops-mockup-template', version: 1, name, tags, design }, null, 2)

export function importTemplate(text: string): { name: string; tags: string | null; design: MockupDesign } {
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  } catch {
    throw new Error('Tệp không phải JSON.')
  }

  const data = parsed as { kind?: string; name?: unknown; tags?: unknown; design?: MockupDesign }
  if (data?.kind !== 'manusops-mockup-template' || !data.design || !Array.isArray(data.design.layers)) throw new Error('Tệp không phải template ManusOps.')
  if (data.design.layers.filter((layer) => layer.type === 'product').length !== 1) throw new Error('Template cần đúng một ô ảnh sản phẩm.')
  return { name: typeof data.name === 'string' && data.name.trim() ? data.name.trim() : 'Template nhập', tags: typeof data.tags === 'string' ? data.tags : null, design: data.design }
}
