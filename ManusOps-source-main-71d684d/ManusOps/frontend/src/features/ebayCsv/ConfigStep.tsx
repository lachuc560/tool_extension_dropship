import { useMemo, useRef, useState, type FormEvent } from 'react'
import { AppSelect } from '../../components/AppSelect'
import { useToast } from '../../components/Toast'
import { Banner, Button, Card, CardHeader, CardSection, ConfirmDialog } from '../../ui'
import Core, { type CsvCatalog } from './core'
import TemplateReader from './templateReader'
import { errorText, type EbayCsvApi } from './useEbayCsv'

const ROUNDING = [
  { value: '99', label: 'Kết thúc .99' },
  { value: '00', label: 'Làm tròn lên số chẵn' },
  { value: 'none', label: 'Không làm tròn' },
]
const CONDITIONS = [
  { value: '1000', label: 'New with tags' },
  { value: '1500', label: 'New without tags' },
]

export function ConfigStep({ csv, canEdit, onNext }: { csv: EbayCsvApi; canEdit: boolean; onNext: () => void }) {
  const toast = useToast()
  const file = useRef<HTMLInputElement>(null)
  const [overrides, setOverrides] = useState<Record<string, string>>({})
  const [saving, setSaving] = useState(false)
  const [reading, setReading] = useState(false)
  const [templateError, setTemplateError] = useState<string[]>([])
  const [confirmReset, setConfirmReset] = useState(false)

  const saved = useMemo(() => {
    const defaults: Record<string, string> = {}
    Object.entries(Core.DEFAULT_CONFIG).forEach(([key, value]) => { if (typeof value === 'string') defaults[key] = value })
    return { ...defaults, ...csv.config }
  }, [csv.config])
  const values = useMemo(() => ({ ...saved, ...overrides }), [saved, overrides])

  const dirty = Object.keys(values).some((key) => (values[key] ?? '') !== (saved[key] ?? ''))
  const issues = useMemo(() => Core.configIssues({ ...Core.DEFAULT_CONFIG, ...values }), [values])
  const categories = useMemo(() => Core.catalogCategories(csv.cfg), [csv.cfg])
  const policies = csv.catalog?.policies

  const issueOf = (key: string) => issues.find((issue) => issue.key === key)?.text
  const set = (key: string) => (value: string) => setOverrides((current) => ({ ...current, [key]: value }))

  function textField(key: string, label: string, hint?: string, inputMode?: 'decimal' | 'numeric') {
    return (
      <label className="csv-field">
        <span>{label}</span>
        <input value={values[key] ?? ''} inputMode={inputMode} autoComplete="off" onChange={(event) => set(key)(event.target.value)} aria-invalid={Boolean(issueOf(key)) || undefined} />
        {hint ? <small className="csv-hint">{hint}</small> : null}
      </label>
    )
  }

  function profileField(key: string, label: string, options: string[] | undefined) {
    if (!options?.length) return textField(key, label)
    const current = values[key] ?? ''
    const list = current && !options.includes(current) ? [current, ...options] : options
    return (
      <div className="csv-field">
        <span>{label}</span>
        <AppSelect aria-label={label} placeholder="Chọn profile" value={current || undefined} onValueChange={set(key)} options={list.map((value) => ({ value, label: value }))} fullWidth />
      </div>
    )
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    try {
      await csv.saveConfig(values)
      setOverrides({})
      toast.show('Đã lưu cấu hình.')
    } catch (error) {
      toast.show(errorText(error, 'Không lưu được cấu hình.'), 'error')
    } finally {
      setSaving(false)
    }
  }

  async function loadTemplates(list: FileList | null) {
    if (!list?.length) return
    setReading(true)
    const errors: string[] = []
    let next: CsvCatalog | null = csv.catalog
    for (const item of Array.from(list)) {
      const read = await TemplateReader.readTemplate(await item.arrayBuffer(), item.name)
      if (!read.fragment) {
        errors.push(`${item.name}: ${read.error ?? 'Không đọc được file.'}`)
        continue
      }
      const merged = Core.mergeCatalog(next, read.fragment)
      if (!merged.catalog) errors.push(`${item.name}: ${merged.error}`)
      else next = merged.catalog
    }
    setTemplateError(errors)
    if (next !== csv.catalog) {
      try {
        await csv.saveCatalog(next)
        toast.show(`Danh mục hiện có ${Object.keys(next?.categories ?? {}).length} ngách.`)
      } catch (error) {
        toast.show(errorText(error, 'Không lưu được template.'), 'error')
      }
    }
    setReading(false)
    if (file.current) file.current.value = ''
  }

  return (
    <div className="csv-stack">
      <Card>
        <CardHeader title="Template eBay" description="Tải template danh mục từ Seller Hub. Tool lấy từ đó danh mục, item specifics bắt buộc, giá trị eBay cho phép và tên profile." />
        <CardSection>
          {categories.length ? (
            <ul className="csv-tags" aria-label="Ngách đã nạp">
              {categories.map((category) => <li key={category.categoryId}>{category.label}</li>)}
            </ul>
          ) : <p className="csv-hint">Chưa nạp template. Cần ít nhất một template để gán danh mục và kiểm item specifics.</p>}
          {templateError.map((text) => <Banner key={text} tone="critical">{text}</Banner>)}
          {canEdit ? (
            <div className="csv-actions">
              <label className="tsw ui-btn ui-btn--md">
                <input ref={file} className="sr-only" type="file" accept=".xlsx" multiple disabled={reading} onChange={(event) => void loadTemplates(event.target.files)} />
                {reading ? 'Đang đọc template...' : 'Nạp thêm template .xlsx'}
              </label>
              {categories.length ? <Button variant="plain" onClick={() => setConfirmReset(true)}>Xóa danh mục đã nạp</Button> : null}
            </div>
          ) : null}
        </CardSection>
      </Card>

      <form onSubmit={(event) => void submit(event)}>
        <fieldset className="csv-fieldset" disabled={!canEdit}>
          <Card>
            <CardHeader title="Thông tin listing" />
            <CardSection>
              <div className="csv-grid">
                {textField('skuPrefix', 'Tiền tố SKU', 'Chỉ chữ, số, gạch nối')}
                {textField('location', 'Location', 'Ví dụ Dallas, TX')}
                {textField('postal', 'Mã bưu chính')}
                {textField('quantity', 'Số lượng mỗi biến thể', 'Không site nào công bố tồn kho', 'numeric')}
                {profileField('shippingProfile', 'Profile giao hàng', policies?.shipping)}
                {profileField('returnProfile', 'Profile đổi trả', policies?.returns)}
                {profileField('paymentProfile', 'Profile thanh toán', policies?.payment)}
                <div className="csv-field">
                  <span>Tình trạng</span>
                  <AppSelect aria-label="Tình trạng" value={values.condition} onValueChange={set('condition')} options={CONDITIONS} fullWidth />
                </div>
              </div>
            </CardSection>
          </Card>
          <Card>
            <CardHeader title="Công thức giá" description="Giá bán = (giá gốc + phí mua và giao + phí cố định) / (1 - phí eBay - lợi nhuận)." />
            <CardSection>
              <div className="csv-grid">
                {textField('shippingCost', 'Phí mua và giao hàng ($)', undefined, 'decimal')}
                {textField('fixedFee', 'Phí cố định ($)', undefined, 'decimal')}
                {textField('feePct', 'Phí eBay (%)', undefined, 'decimal')}
                {textField('marginPct', 'Lợi nhuận (%)', undefined, 'decimal')}
                <div className="csv-field">
                  <span>Làm tròn giá</span>
                  <AppSelect aria-label="Làm tròn giá" value={values.rounding} onValueChange={set('rounding')} options={ROUNDING} fullWidth />
                </div>
                {textField('batchSize', 'Số listing mỗi file', undefined, 'numeric')}
              </div>
              {issues.length ? (
                <Banner tone="warning" title={`Còn ${issues.length} mục cần điền trước khi xuất`}>
                  <ul className="csv-issues">{issues.map((issue) => <li key={issue.key}>{issue.text}</li>)}</ul>
                </Banner>
              ) : null}
              <div className="csv-actions">
                {canEdit ? <Button type="submit" variant={dirty ? 'primary' : 'secondary'} loading={saving} disabled={!dirty}>Lưu cấu hình</Button> : null}
                <Button onClick={onNext} disabled={dirty}>Tiếp tục: Duyệt</Button>
              </div>
            </CardSection>
          </Card>
        </fieldset>
      </form>

      <ConfirmDialog
        open={confirmReset}
        title="Xóa danh mục đã nạp?"
        description="Sản phẩm giữ nguyên Category ID nhưng tool không kiểm được item specifics cho đến khi nạp lại template."
        confirmLabel="Xóa danh mục"
        onCancel={() => setConfirmReset(false)}
        onConfirm={() => {
          setConfirmReset(false)
          csv.saveCatalog(null).catch((error) => toast.show(errorText(error, 'Không xóa được danh mục.'), 'error'))
        }}
      />
    </div>
  )
}
