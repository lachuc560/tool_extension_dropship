import { useEffect, useId, useRef, useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import type { ProductAspect } from '../types'
import { Banner, Button, EmptyState, ErrorBanner, SkeletonRows } from '../ui'
import { AppSelect } from './AppSelect'
import { ItemSpecificsField } from './ItemSpecificsField'
import { aspectErrors, aspectKey, aspectRows, aspectText, aspectValueError, fillEmptyAspects, orderedAspects, parseAspectText, type AspectMappingResult, type CategoryAspectsResponse } from './itemSpecifics'
import './ItemSpecificsForm.css'

type Props = {
  productId: string
  title: string
  categoryId: string
  marketplaceId: string
  aspects: ProductAspect[]
  canOperate: boolean
  onAspectsChange: (aspects: ProductAspect[]) => void
  onCategoryChange: (categoryId: string) => void
  onValidityChange: (valid: boolean) => void
}
type CategorySuggestion = { categoryId: string; name: string; path: string; leaf: boolean }

export function ItemSpecificsForm(props: Props) {
  // Đổi sản phẩm/danh mục huỷ trạng thái đề xuất cũ; phản hồi muộn không được điền sang danh mục mới.
  return <CategorySpecifics key={`${props.productId}:${props.marketplaceId}:${props.categoryId}`} {...props} />
}

function CategorySpecifics({ productId, title, categoryId, marketplaceId, aspects, canOperate, onAspectsChange, onCategoryChange, onValidityChange }: Props) {
  const id = useId()
  const current = useRef(aspects)
  const touched = useRef(new Set<string>())
  const alive = useRef(true)
  useEffect(() => { current.current = aspects }, [aspects])
  useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])
  const [editingCategory, setEditingCategory] = useState(false)
  const [categoryInput, setCategoryInput] = useState(categoryId)
  const [optionalOpen, setOptionalOpen] = useState(false)
  const [textOpen, setTextOpen] = useState(false)
  const [textDraft, setTextDraft] = useState<{ rows: ProductAspect[]; text: string } | null>(null)
  const [mapping, setMapping] = useState<AspectMappingResult | null>(null)
  const [targetFields, setTargetFields] = useState<Record<number, string>>({})
  const [resolvedRows, setResolvedRows] = useState<number[]>([])
  const [actionError, setActionError] = useState('')
  const [aiText, setAiText] = useState('')
  const taxonomy = useQuery({
    queryKey: ['ebay-category-aspects', marketplaceId, categoryId],
    queryFn: () => apiFetch<CategoryAspectsResponse>(`/api/ebay/category-aspects?${new URLSearchParams({ marketplaceId, categoryId })}`),
    enabled: Boolean(categoryId),
  })
  const metadata = taxonomy.data?.aspects ?? []
  const errors = aspectErrors(aspects, metadata)
  const valid = errors.length === 0
  useEffect(() => { onValidityChange(valid) }, [valid, onValidityChange])
  const required = metadata.filter((meta) => meta.required)
  const recommended = metadata.filter((meta) => !meta.required && meta.recommended)
  const optional = metadata.filter((meta) => !meta.required && !meta.recommended)
  const missing = required.filter((meta) => !aspectRows(aspects, meta.name).some((row) => row.value.trim())).map((meta) => meta.name)
  const unknown = aspects.filter((row) => row.value.trim() && !metadata.some((meta) => aspectKey(meta.name) === aspectKey(row.name)))

  function update(next: ProductAspect[]) {
    if (!alive.current || !canOperate) return
    current.current = next
    onAspectsChange(next)
  }
  function editField(name: string, values: ProductAspect[]) {
    touched.current.add(aspectKey(name))
    const rows = current.current
    const first = rows.findIndex((row) => aspectKey(row.name) === aspectKey(name))
    const rest = rows.filter((row) => aspectKey(row.name) !== aspectKey(name))
    rest.splice(first < 0 ? rest.length : first, 0, ...values)
    update(orderedAspects(rest))
  }
  const suggestions = useMutation({
    mutationFn: () => apiFetch<{ suggestions: CategorySuggestion[] }>(`/api/ebay/category-suggestions?${new URLSearchParams({ marketplaceId, q: title })}`),
  })
  const map = useMutation({
    mutationFn: () => apiFetch<AspectMappingResult>(`/api/products/${productId}/aspects/map`, {
      method: 'POST', body: JSON.stringify({ marketplaceId, categoryId }),
    }),
    onSuccess: (result) => {
      if (!alive.current) return
      if (result.categoryId !== categoryId || (result.marketplaceId && result.marketplaceId !== marketplaceId)) {
        setActionError('Kết quả ghép thuộc danh mục khác. Hãy thử ghép lại.')
        return
      }
      // Chỉ loại cặp nguồn đã được endpoint phân loại; giữ nguyên ô người dùng sửa và dữ liệu chưa được xử lý.
      const sourcePairs = [...result.unmapped, ...result.dropped, ...result.mapped.map((row) => ({ name: row.fromName, value: row.value }))]
      const kept = current.current.filter((row) => row.source === 'user' || touched.current.has(aspectKey(row.name))
        || (!result.dropped.some((item) => aspectKey(item.name) === aspectKey(row.name) && item.value === row.value)
          && (metadata.some((meta) => aspectKey(meta.name) === aspectKey(row.name))
            || !sourcePairs.some((source) => aspectKey(source.name) === aspectKey(row.name)
              && (source.value === row.value || result.mapped.some((item) => aspectKey(item.fromName) === aspectKey(row.name)))))))
      const next = fillEmptyAspects(kept, result.mapped.map((row) => ({ name: row.aspectName, value: row.value, source: 'map' })), metadata, touched.current)
      update(next)
      setMapping(result)
      setResolvedRows([])
      setTargetFields({})
      setActionError('')
    },
  })
  const ai = useMutation({
    mutationFn: () => apiFetch<{ suggestions: Record<string, string>; warnings: string[]; missingRequiredAspects: string[]; label: string }>(
      `/api/products/${productId}/ai/aspects`, { method: 'POST', body: JSON.stringify({ marketplaceId, categoryId }) }),
    onSuccess: (result) => {
      if (alive.current) setAiText(Object.entries(result.suggestions).map(([name, value]) => `${name}=${value}`).join('\n'))
    },
  })

  function assignUnmapped(index: number) {
    const row = mapping?.unmapped[index]
    const meta = metadata.find((item) => item.name === targetFields[index])
    if (!row || !meta || !canOperate) return
    const error = aspectValueError(meta, row.value)
    if (error) { setActionError(error); return }
    const existing = aspectRows(current.current, meta.name).filter((value) => value.value.trim())
    if (existing.length && meta.cardinality !== 'MULTI') {
      setActionError(`${meta.name} đã có giá trị. Hãy sửa trực tiếp trong ô nếu muốn thay thế.`)
      return
    }
    editField(meta.name, [...existing.filter((value) => value.value !== row.value), { name: meta.name, value: row.value, source: 'user' }])
    setResolvedRows((rows) => [...rows, index])
    setActionError('')
  }
  function renderGroup(name: string, group: typeof metadata) {
    if (!group.length) return null
    return <fieldset className="isf-group"><legend>{name}</legend><div className="isf-grid">
      {group.map((meta) => <ItemSpecificsField key={meta.name} meta={meta} rows={aspectRows(aspects, meta.name)} canOperate={canOperate} onChange={(values) => editField(meta.name, values)} />)}
    </div></fieldset>
  }

  return <section className="isf" aria-label="Item specifics theo danh mục eBay">
    <div className="isf-category">
      <div className="isf-category-info"><strong>Danh mục eBay</strong>
        <span>{categoryId || 'Chưa chọn danh mục'}</span>
        {categoryId ? <span className="isf-category-path">{taxonomy.data?.categoryPath || taxonomy.data?.categoryName || 'Chưa có đường dẫn danh mục'}</span> : null}
      </div>
      {canOperate ? <div className="isf-actions">
        <Button loading={suggestions.isPending} disabled={!title.trim()} onClick={() => suggestions.mutate()}>Gợi ý danh mục theo tiêu đề</Button>
        <Button onClick={() => setEditingCategory((open) => !open)} aria-expanded={editingCategory}>Đổi danh mục</Button>
      </div> : null}
    </div>
    {editingCategory && canOperate ? <div className="isf-category-editor">
      <label htmlFor={`${id}-category`}>Mã danh mục eBay<input id={`${id}-category`} value={categoryInput} maxLength={40}
        onChange={(event) => setCategoryInput(event.target.value)} onKeyDown={(event) => { if (event.key === 'Enter') event.preventDefault() }} /></label>
      <Button disabled={!categoryInput.trim()} onClick={() => onCategoryChange(categoryInput.trim())}>Dùng danh mục này</Button>
      <Button variant="plain" onClick={() => setEditingCategory(false)}>Huỷ</Button>
      <p>Danh mục chỉ được lưu khi bấm Lưu thay đổi.</p>
    </div> : null}
    {suggestions.isError ? <ErrorBanner message="Không lấy được gợi ý danh mục. Hãy thử lại hoặc nhập mã danh mục." onRetry={() => suggestions.mutate()} /> : null}
    {suggestions.data && canOperate ? <div className="isf-suggestions" aria-label="Gợi ý danh mục">
      {suggestions.data.suggestions.length ? suggestions.data.suggestions.map((item) => <div key={item.categoryId}>
        <span>{item.path || item.name} <small>· {item.categoryId}{item.leaf ? '' : ' · Cần chọn danh mục con'}</small></span>
        <Button disabled={!item.leaf} aria-label={`Chọn danh mục ${item.categoryId}: ${item.name}`} onClick={() => onCategoryChange(item.categoryId)}>Chọn</Button>
      </div>) : <EmptyState compact title="Chưa có gợi ý danh mục" description="Thử điều chỉnh tiêu đề hoặc nhập mã danh mục eBay." />}
    </div> : null}
    {!categoryId ? <EmptyState compact title="Chọn danh mục eBay để hiện đúng các ô thuộc tính" description="Dữ liệu nguồn vẫn được giữ trong dạng văn bản." />
      : taxonomy.isPending ? <SkeletonRows rows={4} label="Đang tải thuộc tính eBay…" />
        : taxonomy.isError ? <ErrorBanner message="Không tải được thuộc tính eBay. Dữ liệu sản phẩm vẫn được giữ." onRetry={() => void taxonomy.refetch()} />
          : !metadata.length ? <EmptyState compact title="Danh mục chưa có thuộc tính từ eBay" description="Bạn có thể giữ và sửa dữ liệu ở dạng văn bản, hoặc thử lại sau." /> : null}
    {taxonomy.data?.warnings?.length ? <Banner tone="warning">{taxonomy.data.warnings.join(' ')}</Banner> : null}
    {missing.length ? <Banner tone="warning" title="Còn thiếu thuộc tính bắt buộc">{`Còn thiếu: ${missing.join(', ')}. eBay sẽ chặn khi đăng. Bạn vẫn có thể lưu bản nháp.`}</Banner> : null}
    {errors.length ? <Banner tone="critical" title="Kiểm tra giá trị thuộc tính">{errors.map((error) => <p key={error}>{error}</p>)}</Banner> : null}
    {canOperate && categoryId ? <div className="isf-actions">
      <Button disabled={!metadata.length} loading={map.isPending} onClick={() => map.mutate()}>Ghép tự động từ dữ liệu nguồn</Button>
      <Button disabled={!metadata.length} loading={ai.isPending} icon="sparkles" onClick={() => ai.mutate()}>AI đề xuất item specifics</Button>
      <span className="isf-note">Đề xuất chỉ lưu khi bấm Lưu thay đổi.</span>
    </div> : null}
    {map.isError ? <ErrorBanner message="Chưa ghép được dữ liệu nguồn. Dữ liệu đang sửa vẫn được giữ." onRetry={() => map.mutate()} /> : null}
    {ai.isError ? <ErrorBanner message="AI không thể đề xuất thuộc tính sản phẩm." onRetry={() => ai.mutate()} /> : null}
    {mapping ? <Banner title={`Đã ghép ${mapping.mapped.length} · Chưa ghép ${mapping.unmapped.length} · Bỏ ${mapping.dropped.length}`}>
      {mapping.label || 'Đề xuất — chưa lưu'}{mapping.warnings.length ? ` · ${mapping.warnings.join(' ')}` : ''}
    </Banner> : null}
    {renderGroup('Bắt buộc', required)}
    {renderGroup('Nên điền', recommended)}
    {optional.length ? <div className="isf-optional">
      <div className="isf-optional-heading"><strong>Tuỳ chọn</strong><Button variant="plain" aria-expanded={optionalOpen} aria-controls={`${id}-optional`} onClick={() => setOptionalOpen((open) => !open)}>{optionalOpen ? 'Thu gọn' : `Hiện thêm ${optional.length} ô`}</Button></div>
      <div id={`${id}-optional`}>{optionalOpen ? renderGroup('Tuỳ chọn', optional) : null}</div>
    </div> : null}
    {mapping && mapping.unmapped.some((_, index) => !resolvedRows.includes(index)) ? <section className="isf-unmapped" aria-label="Chưa ghép">
      <h3>Chưa ghép</h3>
      {mapping.unmapped.map((row, index) => resolvedRows.includes(index) ? null : <div className="isf-unmapped-row" key={`${row.name}-${index}`}>
        <div><strong>{row.name}</strong><span>{row.value}</span><small>{row.reason}</small></div>
        {canOperate ? <div className="isf-unmapped-actions">
          <AppSelect fullWidth showSearch aria-label={`Đưa ${row.name} vào ô`} placeholder="Đưa vào ô…" value={targetFields[index]}
            options={metadata.map((meta) => ({ value: meta.name, label: meta.name }))}
            onValueChange={(value) => setTargetFields((fields) => ({ ...fields, [index]: value }))} />
          <Button disabled={!targetFields[index]} onClick={() => assignUnmapped(index)}>Đưa vào ô</Button>
          <Button variant="plain" onClick={() => { setResolvedRows((rows) => [...rows, index]); setActionError('') }}>Bỏ qua</Button>
        </div> : null}
      </div>)}
    </section> : null}
    {actionError ? <Banner tone="warning">{actionError}</Banner> : null}
    {ai.data && canOperate ? <Banner title="Đề xuất AI · chưa lưu">
      {aiText ? <><label>Item specifics AI đề xuất<textarea aria-label="Item specifics AI đề xuất" rows={4} value={aiText} onChange={(event) => setAiText(event.target.value)} /></label>
        <Button onClick={() => update(fillEmptyAspects(current.current, parseAspectText(aiText, [], 'ai'), metadata, touched.current))}>Áp dụng thuộc tính AI vào biểu mẫu</Button></> : <p>AI chưa có đề xuất thuộc tính.</p>}
      {ai.data.warnings.length ? <p>{ai.data.warnings.join(' ')}</p> : null}
      {ai.data.missingRequiredAspects.length ? <p>Còn thiếu: {ai.data.missingRequiredAspects.join(', ')}</p> : null}
    </Banner> : null}
    <div className="isf-text">
      <Button variant="plain" aria-expanded={textOpen} aria-controls={`${id}-text`} onClick={() => setTextOpen((open) => !open)}>{textOpen ? 'Ẩn dạng văn bản' : 'Xem dạng văn bản (Tên=Giá trị)'}</Button>
      {categoryId && metadata.length && unknown.length ? <span className="isf-note">{unknown.length} cặp ngoài danh mục được giữ trong dạng văn bản.</span> : null}
      {textOpen ? <label id={`${id}-text`}>Item specifics (Tên=Giá trị)<textarea rows={6} readOnly={!canOperate}
        value={textDraft?.rows === aspects ? textDraft.text : aspectText(aspects)} onChange={(event) => {
          const next = parseAspectText(event.target.value, current.current)
          for (const row of [...current.current, ...next]) {
            if (aspectText(aspectRows(current.current, row.name)) !== aspectText(aspectRows(next, row.name))) touched.current.add(aspectKey(row.name))
          }
          update(next)
          setTextDraft({ rows: next, text: event.target.value })
        }} /></label> : null}
    </div>
  </section>
}
