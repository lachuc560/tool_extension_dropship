import { describe, expect, it } from 'vitest'
import {
  CANVAS, blankDesign, designFromOverlay, duplicate, exportTemplate, fitContain, hasOverlay, importTemplate, move, newLayer, push, redo, remove, ribbonPoints,
  startHistory, undo, update,
} from './mockup'

describe('Mockup template model', () => {
  it('keeps exactly one product slot: it cannot be removed or duplicated', () => {
    const design = blankDesign()
    expect(remove(design, 'product').layers).toHaveLength(1)
    expect(duplicate(design, 'product').id).toBeNull()
    const withText = { ...design, layers: [...design.layers, newLayer('text')] }
    const textId = withText.layers[1].id
    expect(remove(withText, textId).layers.map((l) => l.type)).toEqual(['product'])
  })

  it('duplicates a layer right above it, offset and unlocked, and reorders layers', () => {
    const text = newLayer('text', { locked: true, name: 'Badge' })
    const shape = newLayer('shape')
    const design = { ...blankDesign(), layers: [...blankDesign().layers, text, shape] }
    const { design: next, id } = duplicate(design, text.id)
    expect(next.layers.map((l) => l.id)).toEqual(['product', text.id, id, shape.id])
    expect(next.layers[2]).toMatchObject({ x: text.x + 40, y: text.y + 40, locked: false, name: 'Badge (bản sao)' })
    expect(move(design, shape.id, 'up')).toBe(design) // đã trên cùng
    expect(move(design, shape.id, 'down').layers.map((l) => l.id)).toEqual(['product', shape.id, text.id])
    expect(update(design, text.id, { text: 'NEW' }).layers[1].text).toBe('NEW')
  })

  it('fits the product image inside its slot keeping the aspect ratio, centred', () => {
    expect(fitContain(1000, 500, { x: 100, y: 100, width: 1400, height: 1400 })).toEqual({ x: 100, y: 450, width: 1400, height: 700 })
    expect(fitContain(300, 600, { x: 0, y: 0, width: 800, height: 800 })).toEqual({ x: 200, y: 0, width: 400, height: 800 })
    expect(ribbonPoints(500, 100)).toEqual([0, 0, 500, 0, 500, 100, 0, 100, 35, 50])
  })

  it('undoes and redoes edits, dropping the redo branch after a new edit', () => {
    const base = blankDesign()
    const a = update(base, 'product', { x: 10 })
    const b = update(a, 'product', { x: 20 })
    let history = push(push(startHistory(base), a), b)
    history = undo(history)
    expect(history.present.layers[0].x).toBe(10)
    history = redo(history)
    expect(history.present.layers[0].x).toBe(20)
    history = push(undo(history), update(a, 'product', { x: 99 }))
    expect(history.future).toHaveLength(0)
    expect(undo(startHistory(base)).present).toBe(base)
  })

  it('builds a Canva template with the PNG on top of the product slot and flags overlays', () => {
    const design = designFromOverlay('/media/assets/frame.png')
    expect(design.layers.map((l) => l.type)).toEqual(['product', 'image'])
    expect(design.layers[1]).toMatchObject({ x: 0, y: 0, width: CANVAS, height: CANVAS, src: '/media/assets/frame.png' })
    expect(hasOverlay(design)).toBe(true)
    expect(hasOverlay(blankDesign())).toBe(false)
  })

  it('exports and imports template files, refusing foreign or broken files', () => {
    const design = { ...blankDesign(), layers: [...blankDesign().layers, newLayer('text')] }
    expect(importTemplate(exportTemplate('Shop', 'badge', design))).toEqual({ name: 'Shop', tags: 'badge', design })
    expect(() => importTemplate('nope')).toThrow('Tệp không phải JSON.')
    expect(() => importTemplate(JSON.stringify({ kind: 'other' }))).toThrow('Tệp không phải template ManusOps.')
    expect(() => importTemplate(exportTemplate('x', null, { ...design, layers: design.layers.slice(1) }))).toThrow('đúng một ô ảnh sản phẩm')
  })
})
