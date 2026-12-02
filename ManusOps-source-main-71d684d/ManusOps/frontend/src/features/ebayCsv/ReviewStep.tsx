import { useMemo, useState } from 'react'
import { AppSelect } from '../../components/AppSelect'
import { useToast } from '../../components/Toast'
import { Badge, BulkBar, Button, Card, CardSection, ConfirmDialog, DataTable, EmptyState, Tabs, type TableColumn } from '../../ui'
import Core, { type CsvStatus } from './core'
import { STATUS_LABEL, STATUS_TONE, priceRange } from './labels'
import { ProductDrawer } from './ProductDrawer'
import { errorText, type Analysed, type EbayCsvApi } from './useEbayCsv'

type StatusFilter = 'all' | CsvStatus

const AI_WORKERS = 3

export function ReviewStep({ csv, canEdit, initialStatus = 'all' }: { csv: EbayCsvApi; canEdit: boolean; initialStatus?: StatusFilter }) {
  const toast = useToast()
  const [search, setSearch] = useState('')
  const [site, setSite] = useState('')
  const [issue, setIssue] = useState('')
  const [status, setStatus] = useState<StatusFilter>(initialStatus)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [openId, setOpenId] = useState<string | null>(null)
  const [aiProgress, setAiProgress] = useState<string | null>(null)
  const [confirmAi, setConfirmAi] = useState(false)

  const sites = useMemo(() => Array.from(new Set(csv.analysed.map((x) => x.p.site ?? 'Không rõ'))).sort(), [csv.analysed])
  const counts = useMemo(() => {
    const result: Record<StatusFilter, number> = { all: csv.analysed.length, ready: 0, warn: 0, error: 0, excluded: 0 }
    csv.analysed.forEach((x) => { result[x.status]++ })
    return result
  }, [csv.analysed])
  const issueOptions = useMemo(() => {
    const groups = new Map<string, { label: string; count: number }>()
    csv.analysed.forEach((x) => {
      if (x.status === 'excluded') return
      new Set(x.issues.map((i) => i.code)).forEach((code) => {
        const found = x.issues.find((i) => i.code === code)!
        const label = found.text.split(':')[0]
        const group = groups.get(code) ?? { label, count: 0 }
        group.count++
        groups.set(code, group)
      })
    })
    return Array.from(groups.entries()).sort((a, b) => b[1].count - a[1].count)
  }, [csv.analysed])

  const filtered = useMemo(() => {
    const term = search.trim().toLowerCase()
    return csv.analysed.filter(({ p, view, status: s, issues }) => {
      if (status !== 'all' && s !== status) return false
      if (site && (p.site ?? 'Không rõ') !== site) return false
      if (issue && !issues.some((i) => i.code === issue)) return false
      if (term && !`${view.title ?? ''} ${view.brand ?? ''} ${p.site ?? ''}`.toLowerCase().includes(term)) return false
      return true
    })
  }, [csv.analysed, search, site, issue, status])

  const allSelected = filtered.length > 0 && filtered.every((x) => selected.has(x.p.id))
  const categories = useMemo(() => Core.catalogCategories(csv.cfg), [csv.cfg])
  const selectedProducts = useMemo(() => csv.analysed.filter((x) => selected.has(x.p.id)), [csv.analysed, selected])

  function toggleAll() {
    setSelected(allSelected ? new Set() : new Set(filtered.map((x) => x.p.id)))
  }

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  function suggestCategories() {
    const missing = selectedProducts.filter((x) => !x.view.categoryId)
    if (!missing.length) {
      toast.show('Các sản phẩm đã chọn đều đã có danh mục.')
      return
    }
    let matched = 0
    csv.updateMany(missing.map((x) => x.p.id), (p) => {
      const hit = Core.suggestFromCatalog(p, csv.cfg)
      if (!hit) return null
      matched++
      return { ...p, edits: Core.editsForCategory(p, hit, Core.catalogCategory(csv.cfg, hit.categoryId)?.aspects ?? [], 'suggested') }
    })
    const left = missing.length - matched
    toast.show(`Đã gán ${matched}/${missing.length} sản phẩm.${left ? ` Còn ${left} sản phẩm chưa có ngách phù hợp, nạp thêm template hoặc gán tay.` : ''}`)
  }

  function assignCategory(categoryId: string) {
    const category = Core.catalogCategory(csv.cfg, categoryId)
    if (!category) return
    csv.updateMany(selected, (p) => ({
      ...p,
      edits: Core.editsForCategory(p, { categoryId, categoryName: category.path }, category.aspects, 'manual'),
    }))
    toast.show(`Đã gán ${selected.size} sản phẩm vào ${Core.categoryLabel(category.path)}.`)
  }

  function setExcluded(excluded: boolean) {
    csv.updateMany(selected, (p) => ({ ...p, excluded, excludeReason: excluded ? 'Loại tay' : null }))
  }

  async function runBulkAi() {
    const queue = selectedProducts.filter((x) => !x.p.edits.ai && x.view.title).map((x) => x.p.id)
    const total = queue.length
    if (!total) {
      toast.show('Các sản phẩm đã chọn đều đã có gợi ý AI.')
      return
    }
    let done = 0
    let failure: unknown = null
    setAiProgress(`AI đang viết 0/${total}...`)
    const worker = async () => {
      while (queue.length && !failure) {
        const id = queue.shift()!
        try {
          await csv.requestAi(id)
          done++
          setAiProgress(`AI đang viết ${done}/${total}...`)
        } catch (error) {
          failure = error
        }
      }
    }
    await Promise.all(Array.from({ length: AI_WORKERS }, worker))
    setAiProgress(null)
    if (failure) toast.show(`Dừng ở ${done}/${total}: ${errorText(failure, 'AI không trả lời.')}`, 'error')
    else toast.show(`Đã có gợi ý cho ${done} sản phẩm. Mở từng sản phẩm để xem và chọn.`)
  }

  const columns: TableColumn<Analysed>[] = [
    {
      key: 'select',
      width: 44,
      header: canEdit ? <input type="checkbox" aria-label={`Chọn tất cả ${filtered.length} sản phẩm đang lọc`} checked={allSelected} onChange={toggleAll} /> : null,
    },
    { key: 'title', label: 'Sản phẩm', sort: (x) => x.view.title },
    { key: 'stock', label: 'Có hàng', align: 'right', sort: (x) => Core.sellableVariants(x.p, x.view).length },
    { key: 'price', label: 'Giá bán' },
    { key: 'category', label: 'Danh mục', sort: (x) => x.view.categoryName },
    { key: 'status', label: 'Trạng thái', sort: (x) => STATUS_LABEL[x.status] },
  ]

  if (!csv.analysed.length) {
    return <Card><CardSection><EmptyState title="Chưa có sản phẩm" description="Nhập dữ liệu trước khi duyệt." /></CardSection></Card>
  }

  return (
    <div className="csv-stack">
      <Card>
        <CardSection>
          <div className="csv-filters">
            <input className="csv-search" type="search" aria-label="Tìm theo tiêu đề, thương hiệu, site" placeholder="Tìm theo tiêu đề, thương hiệu, site" value={search} onChange={(event) => setSearch(event.target.value)} />
            <AppSelect aria-label="Lọc theo site" value={site} onValueChange={setSite} options={[{ value: '', label: 'Tất cả site' }, ...sites.map((value) => ({ value, label: value }))]} />
            <AppSelect
              aria-label="Lọc theo vấn đề"
              value={issue}
              onValueChange={setIssue}
              popupMatchSelectWidth={false}
              options={[{ value: '', label: 'Mọi vấn đề' }, ...issueOptions.map(([code, group]) => ({ value: code, label: `${group.label} (${group.count})` }))]}
            />
          </div>
          <Tabs<StatusFilter>
            ariaLabel="Lọc theo trạng thái"
            value={status}
            onChange={setStatus}
            items={[
              { id: 'all', label: 'Tất cả', count: counts.all },
              { id: 'ready', label: 'Sẵn sàng', count: counts.ready },
              { id: 'warn', label: 'Cảnh báo', count: counts.warn },
              { id: 'error', label: 'Lỗi', count: counts.error },
              { id: 'excluded', label: 'Đã loại', count: counts.excluded },
            ]}
          />
        </CardSection>

        {canEdit ? (
          <BulkBar count={selected.size} noun="sản phẩm" onClear={() => setSelected(new Set())}>
            <Button size="sm" onClick={suggestCategories}>Tự gợi ý danh mục</Button>
            {categories.length ? (
              <AppSelect
                aria-label="Gán danh mục cho sản phẩm đã chọn"
                placeholder="Gán danh mục"
                value={null}
                popupMatchSelectWidth={false}
                onValueChange={assignCategory}
                options={categories.map((c) => ({ value: c.categoryId, label: c.label }))}
              />
            ) : null}
            <Button size="sm" icon="sparkles" loading={Boolean(aiProgress)} onClick={() => setConfirmAi(true)}>{aiProgress ?? 'AI gợi ý'}</Button>
            <Button size="sm" onClick={() => setExcluded(true)}>Loại khỏi file</Button>
            <Button size="sm" onClick={() => setExcluded(false)}>Đưa lại vào file</Button>
          </BulkBar>
        ) : null}

        <DataTable
          columns={columns}
          rows={filtered}
          caption="Sản phẩm CSV"
          defaultPageSize={50}
          renderRow={(item) => {
            const { p, view, issues, status: rowStatus } = item
            const sellable = Core.sellableVariants(p, view)
            const firstError = issues.find((i) => i.level === 'error') ?? issues[0]
            return (
              <tr key={p.id} className="csv-row" onClick={() => setOpenId(p.id)}>
                <td onClick={(event) => event.stopPropagation()}>
                  {canEdit ? <input type="checkbox" aria-label={`Chọn ${view.title ?? p.id}`} checked={selected.has(p.id)} onChange={() => toggle(p.id)} /> : null}
                </td>
                <td>
                  <button type="button" className="csv-row-title" onClick={(event) => { event.stopPropagation(); setOpenId(p.id) }}>{view.title || 'Chưa có tiêu đề'}</button>
                  <div className="csv-hint">{view.brand} · {p.site}</div>
                </td>
                <td className="align-r tnum">{sellable.length}/{p.variants.length}</td>
                <td className="tnum">{priceRange(sellable.slice(0, 300).map((x) => Core.variantSellPrice(p, x, csv.cfg)))}</td>
                <td>{view.categoryName ? Core.categoryLabel(view.categoryName) : <span className="csv-hint">Chưa có</span>}</td>
                <td>
                  <Badge tone={STATUS_TONE[rowStatus]}>{STATUS_LABEL[rowStatus]}</Badge>
                  {firstError && rowStatus !== 'excluded' ? <div className="csv-hint csv-row-issue">{firstError.text}{issues.length > 1 ? ` (+${issues.length - 1})` : ''}</div> : null}
                </td>
              </tr>
            )
          }}
        />
        {!filtered.length ? <CardSection><EmptyState title="Không có sản phẩm khớp bộ lọc" description="Đổi bộ lọc để xem sản phẩm khác." /></CardSection> : null}
      </Card>

      <ProductDrawer
        csv={csv}
        canEdit={canEdit}
        id={openId}
        order={filtered.map((x) => x.p.id)}
        onNavigate={setOpenId}
        onClose={() => setOpenId(null)}
      />

      <ConfirmDialog
        open={confirmAi}
        title="Chạy AI cho các sản phẩm đã chọn?"
        description={`Mỗi sản phẩm chưa có gợi ý là một lượt gọi AI tính phí và tính vào hạn mức ngày của AI Studio (${selectedProducts.filter((x) => !x.p.edits.ai).length} lượt). AI chỉ đề xuất, không tự đổi dữ liệu.`}
        confirmLabel="Chạy AI"
        onCancel={() => setConfirmAi(false)}
        onConfirm={() => {
          setConfirmAi(false)
          void runBulkAi()
        }}
      />
    </div>
  )
}
