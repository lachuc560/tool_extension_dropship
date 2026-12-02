import { useMemo, useState } from 'react'
import { AppSelect } from '../../components/AppSelect'
import { useToast } from '../../components/Toast'
import { AnchorButton, Badge, Banner, Button, DataTable, Drawer, type TableColumn } from '../../ui'
import Core, { type AspectDef, type CsvEdits, type CsvVariant, type CsvView } from './core'
import { STATUS_LABEL, STATUS_TONE, priceRange } from './labels'
import { errorText, type EbayCsvApi, type StoredProduct } from './useEbayCsv'

type Props = {
  csv: EbayCsvApi
  canEdit: boolean
  id: string | null
  order: string[]
  onNavigate: (id: string) => void
  onClose: () => void
}

const VARIANT_COLUMNS: TableColumn<CsvVariant>[] = [
  { key: 'sell', label: 'Bán', width: 56 },
  { key: 'size', label: 'Size', sort: (x) => x.size },
  { key: 'color', label: 'Màu', sort: (x) => x.color },
  { key: 'cost', label: 'Giá gốc', align: 'right', sort: (x) => x.price },
  { key: 'price', label: 'Giá bán', width: 120 },
  { key: 'stock', label: 'Tồn kho', sort: (x) => String(x.inStock) },
]

export function ProductDrawer({ csv, canEdit, id, order, onNavigate, onClose }: Props) {
  const item = csv.analysed.find((x) => x.p.id === id)
  const position = id ? order.indexOf(id) : -1
  return (
    <Drawer
      open={Boolean(item)}
      onClose={onClose}
      className="csv-drawer"
      title={item?.view.title || 'Sản phẩm'}
      kicker={position >= 0 ? `Sản phẩm ${position + 1}/${order.length}` : undefined}
      headActions={(
        <>
          <Button size="sm" disabled={position <= 0} onClick={() => onNavigate(order[position - 1])}>Trước</Button>
          <Button size="sm" disabled={position < 0 || position >= order.length - 1} onClick={() => onNavigate(order[position + 1])}>Sau</Button>
        </>
      )}
    >
      {item ? <DrawerBody key={item.p.id} csv={csv} canEdit={canEdit} p={item.p} view={item.view} /> : null}
    </Drawer>
  )
}

function DrawerBody({ csv, canEdit, p, view }: { csv: EbayCsvApi; canEdit: boolean; p: StoredProduct; view: CsvView }) {
  const issues = csv.analysed.find((x) => x.p === p)?.issues ?? []
  const status = Core.statusOf(p, issues)
  const setEdits = (fn: (edits: CsvEdits) => CsvEdits) => csv.updateProduct(p.id, (current) => ({ ...current, edits: fn(current.edits) }))
  const setField = (key: 'title' | 'brand' | 'department' | 'material' | 'description', value: string) => setEdits((edits) => ({ ...edits, [key]: value }))
  const setAspect = (name: string, value: string) => setEdits((edits) => ({ ...edits, aspects: { ...edits.aspects, [name]: value } }))
  const safeUrl = p.url && /^https:\/\//i.test(p.url) ? p.url : null
  const rawTitle = p.edits.title ?? p.title ?? ''

  return (
    <fieldset className="csv-fieldset csv-drawer-body" disabled={!canEdit}>
      <section>
        <h3>Trạng thái</h3>
        <Badge tone={STATUS_TONE[status]}>{STATUS_LABEL[status]}</Badge>
        {p.excluded ? <p className="csv-hint">{p.excludeReason || 'Sản phẩm đã được loại khỏi file.'}</p> : null}
        {!p.excluded && issues.length ? (
          <ul className="csv-issues">
            {issues.map((issue) => <li key={issue.code} className={`csv-issue csv-issue--${issue.level}`}>{issue.level === 'error' ? 'Lỗi: ' : 'Cảnh báo: '}{issue.text}</li>)}
          </ul>
        ) : null}
      </section>

      <Preview csv={csv} p={p} view={view} />
      {canEdit ? <AiArea csv={csv} p={p} view={view} setEdits={setEdits} setAspect={setAspect} /> : null}

      <section>
        <h3>Listing</h3>
        <label className="csv-field">
          <span>Tiêu đề eBay</span>
          <input value={rawTitle} autoComplete="off" onChange={(event) => setField('title', event.target.value)} />
          <small className={rawTitle.length > Core.TITLE_MAX ? 'csv-over' : 'csv-hint'}>{rawTitle.length}/{Core.TITLE_MAX} ký tự{rawTitle.length > Core.TITLE_MAX ? ', sẽ bị cắt khi xuất' : ''}</small>
        </label>
        <div className="csv-grid">
          <label className="csv-field"><span>Thương hiệu</span><input value={view.brand ?? ''} autoComplete="off" onChange={(event) => setField('brand', event.target.value)} /></label>
          <label className="csv-field"><span>Department</span><input value={view.department ?? ''} autoComplete="off" onChange={(event) => setField('department', event.target.value)} /></label>
          <label className="csv-field"><span>Chất liệu</span><input value={view.material ?? ''} autoComplete="off" onChange={(event) => setField('material', event.target.value)} /></label>
        </div>
        <label className="csv-field">
          <span>Mô tả</span>
          <textarea rows={6} value={p.edits.description ?? p.description ?? ''} onChange={(event) => setField('description', event.target.value)} />
        </label>
      </section>

      <section>
        <h3>Danh mục và item specifics</h3>
        <CategoryPicker csv={csv} p={p} view={view} />
        <AspectForm p={p} view={view} setAspect={setAspect} />
      </section>

      <VariantMaps p={p} view={view} setEdits={setEdits} />

      <section>
        <h3>Ảnh ({view.images.length})</h3>
        {view.images.length ? (
          <ul className="csv-gallery">
            {view.images.map((url, index) => (
              <li key={url}>
                <img src={url} alt={`Ảnh ${index + 1}`} loading="lazy" referrerPolicy="no-referrer" />
                {index === 0 ? <span className="csv-hint">Ảnh chính</span> : (
                  <Button size="sm" variant="plain" onClick={() => setEdits((edits) => ({ ...edits, images: [url, ...view.images.filter((_, i) => i !== index)] }))}>Đặt làm chính</Button>
                )}
                <Button size="sm" variant="plain" onClick={() => setEdits((edits) => ({ ...edits, images: view.images.filter((_, i) => i !== index) }))}>Bỏ ảnh</Button>
              </li>
            ))}
          </ul>
        ) : <p className="csv-hint">Không có ảnh. eBay bắt buộc có ảnh nên sản phẩm này chưa xuất được.</p>}
      </section>

      <VariantTable csv={csv} p={p} view={view} setEdits={setEdits} />

      <section>
        <h3>Nguồn</h3>
        <p className="csv-hint">{p.site ?? 'Không rõ site'}{p.crawledAt ? `, lấy lúc ${p.crawledAt}` : ''}</p>
        {p.updatedBy ? <p className="csv-hint">Sửa gần nhất: {p.updatedBy}</p> : null}
        {p.breadcrumb.length ? <p className="csv-hint">{p.breadcrumb.join(' / ')}</p> : null}
        {p.shippingNote ? <p className="csv-hint">Giao hàng: {p.shippingNote}</p> : null}
        {p.returnNote ? <p className="csv-hint">Đổi trả: {p.returnNote}</p> : null}
        <div className="csv-actions">
          {safeUrl ? <AnchorButton href={safeUrl} target="_blank" rel="noopener noreferrer">Mở trang gốc</AnchorButton> : null}
          <Button
            variant={p.excluded ? 'secondary' : 'critical'}
            onClick={() => csv.updateProduct(p.id, (current) => ({ ...current, excluded: !current.excluded, excludeReason: current.excluded ? null : 'Loại tay' }))}
          >
            {p.excluded ? 'Đưa lại vào file' : 'Loại khỏi file'}
          </Button>
        </div>
      </section>
    </fieldset>
  )
}

function Preview({ csv, p, view }: { csv: EbayCsvApi; p: StoredProduct; view: CsvView }) {
  const sellable = Core.sellableVariants(p, view)
  const sizes = Array.from(new Set(sellable.map((x) => Core.ebaySize(p, view, x.size)).filter(Boolean)))
  const colors = Array.from(new Set(sellable.map((x) => Core.ebayColor(p, x.color)).filter(Boolean)))
  const specifics = (view.aspectDefs ?? [])
    .filter((d) => !Core.isVariationAspect(d.name))
    .map((d) => [d.name, Core.aspectValue(p, view, d.name)] as const)
    .filter(([, value]) => value)
  return (
    <section>
      <h3>Xem trước listing</h3>
      <div className="csv-preview">
        {view.images[0] ? <img src={view.images[0]} alt="" loading="lazy" referrerPolicy="no-referrer" /> : <div className="csv-preview-empty">Chưa có ảnh</div>}
        <div>
          <p className="csv-preview-title">{view.title || 'Chưa có tiêu đề'}</p>
          <p className="csv-preview-price tnum">{priceRange(sellable.map((x) => Core.variantSellPrice(p, x, csv.cfg)))}</p>
          {colors.length ? <p className="csv-hint">Màu: {colors.join(', ')}</p> : null}
          {sizes.length ? <p className="csv-hint">Size: {sizes.join(', ')}</p> : null}
          {view.categoryName ? <p className="csv-hint">{Core.categoryLabel(view.categoryName)}</p> : null}
        </div>
      </div>
      {specifics.length ? (
        <dl className="csv-specs">
          {specifics.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value}</dd></div>)}
        </dl>
      ) : null}
    </section>
  )
}

function AiArea({ csv, p, view, setEdits, setAspect }: {
  csv: EbayCsvApi
  p: StoredProduct
  view: CsvView
  setEdits: (fn: (edits: CsvEdits) => CsvEdits) => void
  setAspect: (name: string, value: string) => void
}) {
  const toast = useToast()
  const [busy, setBusy] = useState(false)
  const s = p.edits.ai

  async function run() {
    setBusy(true)
    try {
      await csv.requestAi(p.id)
    } catch (error) {
      toast.show(errorText(error, 'AI không trả lời. Thử lại sau.'), 'error')
    } finally {
      setBusy(false)
    }
  }

  const reset = (key: 'title' | 'description') => setEdits((edits) => {
    const next = { ...edits }
    delete next[key]
    return next
  })

  return (
    <section>
      <h3>AI gợi ý</h3>
      <div className="csv-actions"><Button icon="sparkles" loading={busy} onClick={() => void run()}>{s ? 'Tạo lại gợi ý' : 'AI gợi ý tiêu đề, mô tả, item specifics'}</Button></div>
      {!s ? <p className="csv-hint">AI chỉ đề xuất. Không trường nào thay đổi cho đến khi bạn bấm Dùng.</p> : (
        <>
          {s.categoryId !== view.categoryId ? <Banner tone="warning">Gợi ý này tạo khi sản phẩm ở danh mục khác. Nên tạo lại.</Banner> : null}
          <h4>Tiêu đề</h4>
          <ul className="csv-options">
            {s.titles.map((title) => {
              const active = title === view.title
              return (
                <li key={title} className={active ? 'is-active' : undefined}>
                  <div><p>{title}</p><small className="csv-hint">{title.length}/{Core.TITLE_MAX} ký tự</small></div>
                  <Button size="sm" disabled={active} onClick={() => setEdits((edits) => ({ ...edits, title }))}>{active ? 'Đang dùng' : 'Dùng'}</Button>
                </li>
              )
            })}
          </ul>
          {p.edits.title !== undefined ? <Button size="sm" variant="plain" onClick={() => reset('title')}>Về tiêu đề gốc</Button> : null}

          <h4>Mô tả</h4>
          <div className="csv-compare">
            <div><strong>Đang dùng</strong><p>{view.description || 'Trống'}</p></div>
            <div><strong>AI đề xuất</strong><p>{s.description}</p></div>
          </div>
          <div className="csv-actions">
            <Button size="sm" disabled={s.description === view.description} onClick={() => setEdits((edits) => ({ ...edits, description: s.description }))}>{s.description === view.description ? 'Đang dùng mô tả AI' : 'Dùng mô tả AI'}</Button>
            {p.edits.description !== undefined ? <Button size="sm" variant="plain" onClick={() => reset('description')}>Về mô tả gốc</Button> : null}
          </div>

          <h4>Item specifics</h4>
          {s.aspects.length ? (
            <>
              <div className="csv-scroll" tabIndex={0} role="region" aria-label="Item specifics do AI gợi ý">
                <table className="csv-table">
                  <thead><tr><th>Thuộc tính</th><th>Đang dùng</th><th>AI gợi ý</th><th>Căn cứ</th><th><span className="sr-only">Thao tác</span></th></tr></thead>
                  <tbody>
                    {s.aspects.map((aspect) => {
                      const current = Core.aspectValue(p, view, aspect.name)
                      const same = current === aspect.value
                      return (
                        <tr key={aspect.name}>
                          <td>{aspect.name}{Core.aspectDef(view, aspect.name)?.required ? ' *' : ''}</td>
                          <td>{current || <span className="csv-hint">Trống</span>}</td>
                          <td><strong>{aspect.value}</strong></td>
                          <td>{aspect.source === 'stated' ? 'Có trong dữ liệu gốc' : 'AI suy luận, nên kiểm tra'}</td>
                          <td><Button size="sm" disabled={same} onClick={() => setAspect(aspect.name, aspect.value)}>{same ? 'Đang dùng' : 'Dùng'}</Button></td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              </div>
              <div className="csv-actions">
                <Button
                  size="sm"
                  onClick={() => setEdits((edits) => {
                    const aspects = { ...edits.aspects }
                    s.aspects.forEach((a) => { if (!Core.aspectValue(p, view, a.name)) aspects[a.name] = a.value })
                    return { ...edits, aspects }
                  })}
                >
                  Dùng gợi ý cho các ô còn trống
                </Button>
              </div>
            </>
          ) : <p className="csv-hint">AI không đủ căn cứ để gợi ý item specifics cho sản phẩm này.</p>}
        </>
      )}
    </section>
  )
}

function CategoryPicker({ csv, p, view }: { csv: EbayCsvApi; p: StoredProduct; view: CsvView }) {
  const options = useMemo(() => Core.catalogCategories(csv.cfg), [csv.cfg])
  if (!options.length) return <p className="csv-hint">Chưa nạp template. Nạp ở bước Cấu hình để chọn danh mục.</p>
  const known = options.some((o) => o.categoryId === view.categoryId)
  return (
    <div className="csv-field">
      <span>Danh mục eBay{view.categorySource === 'suggested' ? ' (tool gợi ý, nên kiểm tra)' : ''}</span>
      <AppSelect
        aria-label="Danh mục eBay"
        placeholder="Chọn danh mục"
        value={view.categoryId || undefined}
        showSearch
        optionFilterProp="label"
        fullWidth
        options={[
          ...(view.categoryId && !known ? [{ value: view.categoryId, label: `${view.categoryId} (chưa có trong template)` }] : []),
          ...options.map((o) => ({ value: o.categoryId, label: o.label })),
        ]}
        onValueChange={(categoryId) => {
          const category = Core.catalogCategory(csv.cfg, categoryId)
          if (!category) return
          csv.updateProduct(p.id, (current) => ({
            ...current,
            edits: Core.editsForCategory(current, { categoryId, categoryName: category.path }, category.aspects, 'manual'),
          }))
        }}
      />
    </div>
  )
}

function AspectField({ def, value, onChange }: { def: AspectDef; value: string; onChange: (value: string) => void }) {
  const label = `${def.name}${def.required ? ' *' : ''}`
  if (def.mode === 'SELECTION_ONLY' && def.values.length) {
    const invalid = value && !def.values.includes(value)
    return (
      <div className="csv-field">
        <span>{label}</span>
        <AppSelect
          aria-label={def.name}
          aria-required={def.required}
          value={value}
          showSearch
          optionFilterProp="label"
          fullWidth
          onValueChange={onChange}
          options={[
            { value: '', label: 'Chưa chọn' },
            ...(invalid ? [{ value, label: `${value} (eBay không nhận)` }] : []),
            ...def.values.map((x) => ({ value: x, label: x })),
          ]}
        />
      </div>
    )
  }
  const listId = `csv-aspect-${def.name.replace(/\W/g, '')}`
  return (
    <label className="csv-field">
      <span>{label}</span>
      <input value={value} autoComplete="off" aria-required={def.required} list={def.values.length ? listId : undefined} onChange={(event) => onChange(event.target.value)} />
      {def.values.length ? <datalist id={listId}>{def.values.map((x) => <option key={x} value={x} />)}</datalist> : null}
    </label>
  )
}

function AspectForm({ p, view, setAspect }: { p: StoredProduct; view: CsvView; setAspect: (name: string, value: string) => void }) {
  if (!view.categoryId) return null
  if (!view.aspectDefs) return <p className="csv-hint">Danh mục này chưa có trong template đã nạp nên chưa kiểm được item specifics.</p>
  const editable = view.aspectDefs.filter((d) => !Core.isVariationAspect(d.name) && !Core.isFieldAspect(d.name))
  const main = editable.filter((d) => d.required || d.usage === 'RECOMMENDED')
  const rest = editable.filter((d) => !d.required && d.usage !== 'RECOMMENDED')
  const field = (d: AspectDef) => <AspectField key={d.name} def={d} value={p.edits.aspects?.[d.name] ?? Core.aspectValue(p, view, d.name) ?? ''} onChange={(value) => setAspect(d.name, value)} />
  return (
    <>
      <div className="csv-grid">{main.map(field)}</div>
      {rest.length ? (
        <details className="csv-more">
          <summary>Thêm {rest.length} trường không bắt buộc</summary>
          <div className="csv-grid">{rest.map(field)}</div>
        </details>
      ) : null}
    </>
  )
}

/** Quy đổi theo từng size và màu gốc: sửa một lần áp cho mọi biến thể, kể cả sản phẩm hàng nghìn biến thể. */
function VariantMaps({ p, view, setEdits }: { p: StoredProduct; view: CsvView; setEdits: (fn: (edits: CsvEdits) => CsvEdits) => void }) {
  const sizes = Array.from(new Set(p.variants.map((x) => x.size).filter((x): x is string => Boolean(x))))
  const colors = Array.from(new Set(p.variants.map((x) => x.color).filter((x): x is string => Boolean(x))))
  const allowed = Core.allowedSizes(p, view)
  if (!sizes.length && !colors.length) return null
  return (
    <section>
      <h3>Quy đổi size và màu sang eBay</h3>
      <p className="csv-hint">Sửa một lần là áp cho mọi biến thể cùng size hoặc màu.</p>
      {allowed ? <datalist id="csv-allowed-sizes">{allowed.map((x) => <option key={x} value={x} />)}</datalist> : null}
      <div className="csv-maps">
        {sizes.length ? (
          <div>
            <h4>Size ({sizes.length})</h4>
            <ul className="csv-map">
              {sizes.map((raw) => {
                const current = p.edits.sizeMap?.[raw] ?? Core.ebaySize(p, view, raw) ?? ''
                const bad = allowed && !allowed.includes(current)
                return (
                  <li key={raw}>
                    <span>{raw}</span>
                    <input aria-label={`Size eBay cho ${raw}`} aria-invalid={bad || undefined} list={allowed ? 'csv-allowed-sizes' : undefined} value={current} autoComplete="off" onChange={(event) => setEdits((edits) => ({ ...edits, sizeMap: { ...edits.sizeMap, [raw]: event.target.value } }))} />
                  </li>
                )
              })}
            </ul>
          </div>
        ) : null}
        {colors.length ? (
          <div>
            <h4>Màu ({colors.length})</h4>
            <ul className="csv-map">
              {colors.map((raw) => (
                <li key={raw}>
                  <span>{raw}</span>
                  <input aria-label={`Màu eBay cho ${raw}`} value={p.edits.colorMap?.[raw] ?? raw} autoComplete="off" onChange={(event) => setEdits((edits) => ({ ...edits, colorMap: { ...edits.colorMap, [raw]: event.target.value } }))} />
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </div>
    </section>
  )
}

function VariantTable({ csv, p, view, setEdits }: { csv: EbayCsvApi; p: StoredProduct; view: CsvView; setEdits: (fn: (edits: CsvEdits) => CsvEdits) => void }) {
  const skipped = new Set(view.skippedVariants)
  return (
    <section>
      <h3>Biến thể ({p.variants.length})</h3>
      {p.variants.length ? (
        <>
          <DataTable
            columns={VARIANT_COLUMNS}
            rows={p.variants}
            caption="Biến thể"
            defaultPageSize={25}
            renderRow={(x) => {
              const key = Core.variantKey(x)
              const canSell = x.inStock === true
              const price = Core.variantSellPrice(p, x, csv.cfg) ?? ''
              return (
                <tr key={`${x.sku ?? ''}|${key}`}>
                  <td>
                    <input
                      type="checkbox"
                      aria-label={`Bán biến thể ${x.size ?? ''} ${x.color ?? ''}`}
                      checked={canSell && !skipped.has(key)}
                      disabled={!canSell}
                      onChange={(event) => setEdits((edits) => {
                        const list = new Set(edits.skippedVariants ?? [])
                        if (event.target.checked) list.delete(key)
                        else list.add(key)
                        return { ...edits, skippedVariants: Array.from(list) }
                      })}
                    />
                  </td>
                  <td>
                    {Core.ebaySize(p, view, x.size)}
                    {x.extra ? <div className="csv-hint">{Object.entries(x.extra).map(([name, value]) => `${name}: ${value}`).join(', ')}</div> : null}
                  </td>
                  <td>{Core.ebayColor(p, x.color)}</td>
                  <td className="align-r tnum">{x.price === null ? 'Thiếu' : `$${x.price.toFixed(2)}`}</td>
                  <td>
                    <input
                      key={price}
                      className="csv-price"
                      aria-label={`Giá bán ${x.size ?? ''} ${x.color ?? ''}`}
                      inputMode="decimal"
                      defaultValue={price}
                      onBlur={(event) => {
                        if (event.target.value.trim() === price) return
                        const value = event.target.value.trim()
                        setEdits((edits) => ({ ...edits, priceMap: { ...edits.priceMap, [key]: value } }))
                      }}
                    />
                  </td>
                  <td>{x.inStock === true ? 'Có hàng' : x.inStock === false ? 'Hết hàng' : 'Không rõ'}</td>
                </tr>
              )
            }}
          />
          <p className="csv-hint">Giá để trống sẽ quay về công thức ở bước Cấu hình.</p>
        </>
      ) : <p className="csv-hint">Không có biến thể.</p>}
    </section>
  )
}
