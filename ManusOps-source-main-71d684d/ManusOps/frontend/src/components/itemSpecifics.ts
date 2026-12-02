import type { CategoryAspectMeta, ProductAspect } from '../types'

export type CategoryAspectsResponse = {
  aspects: CategoryAspectMeta[]
  categoryName?: string | null
  categoryPath?: string | null
  warnings: string[]
}
export type AspectMappingResult = {
  categoryId: string
  marketplaceId: string
  aspects: CategoryAspectMeta[]
  mapped: { aspectName: string; value: string; fromName: string; confidence: number }[]
  unmapped: { name: string; value: string; reason: string }[]
  dropped: { name: string; value: string; reason: string }[]
  missingRequired: string[]
  warnings: string[]
  label: string
}

export const aspectKey = (name: string) => name.trim().toLocaleLowerCase()
export const aspectText = (rows: ProductAspect[]) => rows.map(({ name, value }) => `${name}=${value}`).join('\n')
export const orderedAspects = (rows: ProductAspect[]) => rows.map((row, sortOrder) => ({ ...row, sortOrder }))
export const aspectRows = (rows: ProductAspect[], name: string) => rows.filter((row) => aspectKey(row.name) === aspectKey(name))

export function parseAspectText(text: string, previous: ProductAspect[], source: ProductAspect['source'] = 'user'): ProductAspect[] {
  return orderedAspects(text.split('\n').filter((line) => line.trim()).map((line) => {
    const [name, ...rest] = line.split('=')
    const row = { name: name.trim(), value: rest.join('=').trim() }
    const existing = previous.find((item) => item.name === row.name && item.value === row.value)
    return { ...row, source: existing?.source ?? source }
  }))
}

export function aspectValueError(meta: CategoryAspectMeta, value: string): string | undefined {
  if (!value.trim()) return undefined
  if (meta.mode === 'SELECTION_ONLY' && !meta.values.includes(value)) return `${meta.name}: giá trị phải nằm trong danh sách eBay.`
  if (meta.maxLength && value.length > meta.maxLength) return `${meta.name}: tối đa ${meta.maxLength} ký tự.`
}

export function aspectErrors(rows: ProductAspect[], metadata: CategoryAspectMeta[]): string[] {
  return metadata.flatMap((meta) => {
    const values = aspectRows(rows, meta.name).filter((row) => row.value.trim())
    const errors = values.flatMap((row) => aspectValueError(meta, row.value) ?? [])
    if (meta.cardinality !== 'MULTI' && values.length > 1) errors.push(`${meta.name}: chỉ được điền một giá trị.`)
    return errors
  })
}

// Kết quả mạng về muộn vẫn phải đối chiếu bản nháp mới nhất, kể cả ô người dùng đã xoá trắng.
export function fillEmptyAspects(current: ProductAspect[], proposed: ProductAspect[], metadata: CategoryAspectMeta[], touched: Set<string>): ProductAspect[] {
  const result = [...current]
  const blocked = new Set(current.filter((row) => row.value.trim() || row.source === 'user').map((row) => aspectKey(row.name)))
  for (const row of proposed) {
    const meta = metadata.find((item) => aspectKey(item.name) === aspectKey(row.name))
    if (!meta || blocked.has(aspectKey(row.name)) || touched.has(aspectKey(row.name)) || !row.value.trim() || aspectValueError(meta, row.value)) continue
    const existing = aspectRows(result, meta.name).filter((item) => item.value.trim())
    if (existing.some((item) => item.value === row.value) || (meta.cardinality !== 'MULTI' && existing.length)) continue
    result.push({ ...row, name: meta.name })
  }
  return orderedAspects(result)
}
