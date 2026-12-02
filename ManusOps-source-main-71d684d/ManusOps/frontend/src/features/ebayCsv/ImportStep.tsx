import { useMemo, useRef, useState } from 'react'
import { useToast } from '../../components/Toast'
import { Banner, Button, Card, CardHeader, CardSection, ConfirmDialog, DataTable, EmptyState, type TableColumn } from '../../ui'
import { errorText, type EbayCsvApi } from './useEbayCsv'

type SiteRow = { site: string; total: number; ready: number; warn: number; error: number; excluded: number }

const COLUMNS: TableColumn<SiteRow>[] = [
  { key: 'site', label: 'Site', sort: (r) => r.site },
  { key: 'total', label: 'Sản phẩm', align: 'right', sort: (r) => r.total },
  { key: 'ready', label: 'Sẵn sàng', align: 'right', sort: (r) => r.ready },
  { key: 'warn', label: 'Cảnh báo', align: 'right', sort: (r) => r.warn },
  { key: 'error', label: 'Lỗi', align: 'right', sort: (r) => r.error },
  { key: 'excluded', label: 'Đã loại', align: 'right', sort: (r) => r.excluded },
]

export function ImportStep({ csv, canEdit, onNext }: { csv: EbayCsvApi; canEdit: boolean; onNext: () => void }) {
  const toast = useToast()
  const input = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false)
  const [dragging, setDragging] = useState(false)
  const [fileErrors, setFileErrors] = useState<{ name: string; error: string }[]>([])
  const [confirmClear, setConfirmClear] = useState(false)
  const [showErrors, setShowErrors] = useState(false)

  const sites = useMemo(() => {
    const rows = new Map<string, SiteRow>()
    csv.analysed.forEach(({ p, status }) => {
      const site = p.site ?? 'Không rõ'
      const row = rows.get(site) ?? { site, total: 0, ready: 0, warn: 0, error: 0, excluded: 0 }
      row.total++
      row[status]++
      rows.set(site, row)
    })
    return Array.from(rows.values()).sort((a, b) => b.total - a.total)
  }, [csv.analysed])

  const errorsBySite = useMemo(() => {
    const groups = new Map<string, number>()
    csv.siteErrors.forEach((e) => {
      const key = `${e.site}: ${e.error}`
      groups.set(key, (groups.get(key) ?? 0) + 1)
    })
    return Array.from(groups.entries()).sort((a, b) => b[1] - a[1])
  }, [csv.siteErrors])

  async function handleFiles(list: FileList | null) {
    if (!list?.length || !canEdit) return
    setBusy(true)
    setFileErrors([])
    try {
      const summary = await csv.importFiles(Array.from(list))
      setFileErrors(summary.fileErrors)
      if (summary.added || summary.updated) {
        toast.show(`Đã nhập ${summary.added} sản phẩm mới, cập nhật ${summary.updated} sản phẩm.${summary.merged ? ` Gộp ${summary.merged} bản trùng.` : ''}`)
      }
    } catch (error) {
      toast.show(errorText(error, 'Không nhập được dữ liệu.'), 'error')
    } finally {
      setBusy(false)
      if (input.current) input.current.value = ''
    }
  }

  return (
    <div className="csv-stack">
      {canEdit ? (
        <Card>
          <CardHeader title="Nhập dữ liệu crawl" />
          <CardSection>
            <label
              className={`csv-drop${dragging ? ' is-over' : ''}`}
              onDragOver={(event) => { event.preventDefault(); setDragging(true) }}
              onDragLeave={() => setDragging(false)}
              onDrop={(event) => { event.preventDefault(); setDragging(false); void handleFiles(event.dataTransfer.files) }}
            >
              <input ref={input} className="sr-only" type="file" accept=".json,.csv" multiple disabled={busy} onChange={(event) => void handleFiles(event.target.files)} />
              <strong>{busy ? 'Đang nhập dữ liệu...' : 'Chọn hoặc kéo file vào đây'}</strong>
              <span className="csv-hint">File JSON hoặc CSV, nhập được nhiều file và cả errors.json. Nhập lại cùng sản phẩm thì giá và tồn kho được cập nhật, phần đã sửa vẫn giữ nguyên.</span>
            </label>
            {fileErrors.map((item) => <Banner key={item.name} tone="critical" title={item.name}>{item.error}</Banner>)}
          </CardSection>
        </Card>
      ) : null}

      <Card>
        <CardHeader title="Theo site" />
        {sites.length ? (
          <DataTable
            columns={COLUMNS}
            rows={sites}
            caption="Số sản phẩm theo site"
            renderRow={(row) => (
              <tr key={row.site}>
                <td>{row.site}</td>
                <td className="align-r tnum">{row.total}</td>
                <td className="align-r tnum">{row.ready}</td>
                <td className="align-r tnum">{row.warn}</td>
                <td className="align-r tnum">{row.error}</td>
                <td className="align-r tnum">{row.excluded}</td>
              </tr>
            )}
          />
        ) : (
          <CardSection><EmptyState title="Chưa có sản phẩm" description="Nhập file từ công cụ crawl để bắt đầu." /></CardSection>
        )}
        {sites.length ? (
          <CardSection>
            <div className="csv-actions">
              <Button variant="primary" onClick={onNext}>Tiếp tục: Cấu hình</Button>
              {canEdit ? <Button variant="critical" onClick={() => setConfirmClear(true)}>Xóa toàn bộ dữ liệu</Button> : null}
            </div>
          </CardSection>
        ) : null}
      </Card>

      {csv.siteErrors.length ? (
        <Card>
          <CardHeader title={`Link không lấy được (${csv.siteErrors.length})`} />
          <CardSection>
            <ul className="csv-issues">
              {(showErrors ? errorsBySite : errorsBySite.slice(0, 5)).map(([text, count]) => (
                <li key={text}><span className="tnum">{count}</span> {text}</li>
              ))}
            </ul>
            {errorsBySite.length > 5 ? <Button variant="plain" size="sm" onClick={() => setShowErrors((x) => !x)}>{showErrors ? 'Thu gọn' : `Xem cả ${errorsBySite.length} nhóm`}</Button> : null}
          </CardSection>
        </Card>
      ) : null}

      <ConfirmDialog
        open={confirmClear}
        title="Xóa toàn bộ dữ liệu CSV?"
        description={`Xóa ${csv.products.length} sản phẩm và mọi phần đã sửa của cả team. Không khôi phục được. Template và cấu hình vẫn giữ.`}
        confirmLabel="Xóa dữ liệu"
        onCancel={() => setConfirmClear(false)}
        onConfirm={() => {
          setConfirmClear(false)
          csv.clearProducts().then(
            () => toast.show('Đã xóa dữ liệu.'),
            (error) => toast.show(errorText(error, 'Không xóa được dữ liệu.'), 'error'),
          )
        }}
      />
    </div>
  )
}
