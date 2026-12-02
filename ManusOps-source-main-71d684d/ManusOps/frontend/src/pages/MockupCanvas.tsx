import { useEffect, useRef, useState, type RefObject } from 'react'
import Konva from 'konva'
import { Ellipse, Group, Image as KonvaImage, Layer, Line, Rect, Stage, Text, Transformer } from 'react-konva'
import '@fontsource/montserrat/400.css'
import '@fontsource/montserrat/700.css'
import '@fontsource/montserrat/800.css'
import '@fontsource/montserrat/900.css'
import '@fontsource/poppins/400.css'
import '@fontsource/poppins/700.css'
import '@fontsource/poppins/800.css'
import '@fontsource/roboto-condensed/400.css'
import '@fontsource/roboto-condensed/700.css'
import '@fontsource/roboto-condensed/800.css'
import '@fontsource/oswald/400.css'
import '@fontsource/oswald/700.css'
import '@fontsource/bebas-neue/400.css'
import { CANVAS, cssFont, fitContain, ribbonPoints, type MockupDesign, type MockupLayer } from '../lib/mockup'
import { loadDesignFonts, useImage } from '../lib/mockupRuntime'

function useFontsReady(design: MockupDesign) {
  const [version, setVersion] = useState(0)
  const key = design.layers.filter((l) => l.type === 'text').map((l) => `${l.fontFamily}:${l.fontWeight}`).join('|')
  useEffect(() => {
    let alive = true
    void loadDesignFonts(design).then(() => { if (alive) setVersion((v) => v + 1) })
    return () => { alive = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- chỉ tải lại khi danh sách font đổi
  }, [key])
  return version
}

function AssetImage({ layer, common, editable }: { layer: MockupLayer; common: Konva.NodeConfig; editable: boolean }) {
  const image = useImage(layer.src)
  if (image) return <KonvaImage {...common} image={image} width={layer.width} height={layer.height} />
  // Đang tải / hỏng: chỉ trình sửa thấy khung gạch; ảnh xuất không bao giờ có ô xám (xuất chờ đủ ảnh).
  return editable ? <Rect {...common} width={layer.width} height={layer.height} stroke="#9CA3AF" strokeWidth={4} dash={[16, 12]} /> : null
}

function ProductSlot({ layer, common, product, editable }: { layer: MockupLayer; common: Konva.NodeConfig; product: HTMLImageElement | null; editable: boolean }) {
  if (!product) {
    // Chưa có ảnh sản phẩm (đang sửa template): khung gạch để thấy chỗ đặt.
    return (
      <Group {...common}>
        <Rect width={layer.width} height={layer.height} fill="#F9FAFB" stroke="#9CA3AF" strokeWidth={6} dash={[28, 18]} cornerRadius={24} />
        <Text width={layer.width} height={layer.height} text="Ảnh sản phẩm" align="center" verticalAlign="middle" fontSize={64} fill="#6B7280" fontFamily="Inter Variable" />
      </Group>
    )
  }

  const fit = fitContain(product.naturalWidth, product.naturalHeight, { x: 0, y: 0, width: layer.width, height: layer.height })
  return (
    <Group {...common}>
      {editable ? <Rect width={layer.width} height={layer.height} stroke="#9CA3AF" strokeWidth={4} dash={[20, 14]} /> : null}
      <KonvaImage image={product} x={fit.x} y={fit.y} width={fit.width} height={fit.height} />
    </Group>
  )
}

function LayerNode({ layer, product, editable, onSelect, onChange }: {
  layer: MockupLayer
  product: HTMLImageElement | null
  editable: boolean
  onSelect?: (id: string) => void
  onChange?: (id: string, patch: Partial<MockupLayer>) => void
}) {
  const common: Konva.NodeConfig = {
    id: layer.id,
    x: layer.x,
    y: layer.y,
    rotation: layer.rotation ?? 0,
    opacity: layer.opacity ?? 1,
    draggable: editable && !layer.locked,
    // Lớp khóa (vd. khung PNG từ Canva phủ cả ảnh) không bắt chuột → bấm xuyên xuống ô sản phẩm bên dưới; chọn lớp khóa ở danh sách lớp.
    listening: editable && !layer.locked,
    onMouseDown: () => onSelect?.(layer.id),
    onTap: () => onSelect?.(layer.id),
    onDragEnd: (event: Konva.KonvaEventObject<DragEvent>) => onChange?.(layer.id, { x: Math.round(event.target.x()), y: Math.round(event.target.y()) }),
  }

  switch (layer.type) {
    case 'product':
      return <ProductSlot layer={layer} common={common} product={product} editable={editable} />
    case 'image':
      return <AssetImage layer={layer} common={common} editable={editable} />
    case 'shape':
      if (layer.shape === 'ellipse') {
        return (
          <Group {...common}>
            <Ellipse x={layer.width / 2} y={layer.height / 2} radiusX={layer.width / 2} radiusY={layer.height / 2} fill={layer.fill ?? '#F59E0B'}
              stroke={layer.stroke ?? undefined} strokeWidth={layer.strokeWidth ?? 0} />
          </Group>
        )
      }

      if (layer.shape === 'ribbon') {
        return <Line {...common} points={ribbonPoints(layer.width, layer.height)} closed fill={layer.fill ?? '#111827'} stroke={layer.stroke ?? undefined} strokeWidth={layer.strokeWidth ?? 0} />
      }

      return <Rect {...common} width={layer.width} height={layer.height} fill={layer.fill ?? '#F59E0B'} cornerRadius={layer.radius ?? 0}
        stroke={layer.stroke ?? undefined} strokeWidth={layer.strokeWidth ?? 0} />
    case 'text':
      return (
        <Group {...common}>
          <Rect width={layer.width} height={layer.height} fill={layer.background ?? '#00000000'} cornerRadius={Math.min(layer.radius ?? 0, layer.height / 2)}
            stroke={layer.stroke ?? undefined} strokeWidth={layer.strokeWidth ?? 0} />
          <Text width={layer.width} height={layer.height} text={layer.text ?? ''} align={layer.align ?? 'center'} verticalAlign="middle" padding={layer.padding ?? 0}
            fontSize={layer.fontSize ?? 48} fontFamily={cssFont(layer.fontFamily ?? 'Inter')} fontStyle={String(layer.fontWeight ?? 700)} fill={layer.fill ?? '#111827'} wrap="word" />
        </Group>
      )
  }
}

/**
 * Vẽ một template (1600×1600) ở kích thước hiển thị size px. editable: kéo / đổi cỡ / xoay lớp đang chọn. stageRef: để xuất ảnh
 * (stage.toBlob với pixelRatio = 1600 / size → đúng 1600×1600, giống hệt khung đang thấy).
 */
export function MockupCanvas({ design, product, size, editable = false, selectedId, onSelect, onChange, stageRef }: {
  design: MockupDesign
  product: HTMLImageElement | null
  size: number
  editable?: boolean
  selectedId?: string | null
  onSelect?: (id: string | null) => void
  onChange?: (id: string, patch: Partial<MockupLayer>) => void
  stageRef?: RefObject<Konva.Stage | null>
}) {
  const fontsVersion = useFontsReady(design)
  const transformer = useRef<Konva.Transformer>(null)
  const ownStage = useRef<Konva.Stage>(null)
  const stage = stageRef ?? ownStage
  const scale = size / CANVAS
  const selected = design.layers.find((l) => l.id === selectedId && l.visible !== false && !l.locked)

  useEffect(() => {
    const node = selected ? stage.current?.findOne(`#${selected.id}`) : null
    transformer.current?.nodes(node ? [node] : [])
    transformer.current?.getLayer()?.batchDraw()
  }, [selected, stage, design, fontsVersion])

  return (
    <Stage ref={stage} width={size} height={size} scaleX={scale} scaleY={scale}
      onMouseDown={(event) => { if (editable && event.target === event.target.getStage()) onSelect?.(null) }}>
      <Layer key={fontsVersion}>
        <Rect x={0} y={0} width={CANVAS} height={CANVAS} fill={design.background} listening={editable}
          onMouseDown={() => onSelect?.(null)} name="background" />
        {design.layers.filter((l) => l.visible !== false).map((layer) => (
          <LayerNode key={layer.id} layer={layer} product={product} editable={editable} onSelect={onSelect ?? undefined} onChange={onChange} />
        ))}
        {editable ? (
          <Transformer ref={transformer} rotateEnabled keepRatio={false} ignoreStroke
            boundBoxFunc={(oldBox, box) => (box.width < 20 || box.height < 20 ? oldBox : box)}
            onTransformEnd={() => {
              const node = transformer.current?.nodes()[0]
              if (!node || !selected) return
              const scaleX = node.scaleX()
              const scaleY = node.scaleY()
              node.scaleX(1)
              node.scaleY(1)
              onChange?.(selected.id, {
                x: Math.round(node.x()), y: Math.round(node.y()), rotation: Math.round(node.rotation()),
                width: Math.max(20, Math.round(selected.width * scaleX)), height: Math.max(20, Math.round(selected.height * scaleY)),
              })
            }} />
        ) : null}
      </Layer>
    </Stage>
  )
}
