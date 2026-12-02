import { useMemo } from 'react'
import { useToast } from '../../components/Toast'
import { Banner, Button, Card, CardHeader, CardSection, EmptyState } from '../../ui'
import Core from './core'
import type { EbayCsvApi } from './useEbayCsv'

const DOWNLOAD_GAP_MS = 600
const KEY_COLUMNS = ['Custom label (SKU)', 'Relationship', 'Relationship details', 'Title', 'Start price', 'Quantity', 'Category ID']

function download(content: string, filename: string) {
  const url = URL.createObjectURL(new Blob([`﻿${content}`], { type: 'text/csv;charset=utf-8;' }))
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  document.body.appendChild(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

const stamp = () => new Date().toISOString().slice(0, 16).replace(/[-:T]/g, '')

function grouped(items: EbayCsvApi['analysed'], level: 'error' | 'warn') {
  const groups = new Map<string, number>()
  items.filter((x) => x.status !== 'excluded').forEach((x) => {
    new Set(x.issues.filter((i) => i.level === level).map((i) => i.text.split(':')[0])).forEach((text) => {
      groups.set(text, (groups.get(text) ?? 0) + 1)
    })
  })
  return Array.from(groups.entries()).sort((a, b) => b[1] - a[1])
}

export function ExportStep({ csv, onConfig, onShowErrors }: { csv: EbayCsvApi; onConfig: () => void; onShowErrors: () => void }) {
  const toast = useToast()
  const configIssues = useMemo(() => Core.configIssues(csv.cfg), [csv.cfg])
  const passing = csv.analysed.filter((x) => x.status === 'ready' || x.status === 'warn').length
  const failing = csv.analysed.filter((x) => x.status === 'error').length
  const excluded = csv.analysed.filter((x) => x.status === 'excluded').length
  const canExport = !configIssues.length && passing > 0
  const out = useMemo(() => (canExport ? Core.buildExport(csv.products, csv.cfg) : null), [canExport, csv.products, csv.cfg])
  const errors = useMemo(() => grouped(csv.analysed, 'error'), [csv.analysed])
  const warnings = useMemo(() => grouped(csv.analysed, 'warn'), [csv.analysed])
  const columns = out
    ? KEY_COLUMNS.map((name) => ({ name, index: out.headers.findIndex((h) => h.replace(/^\*/, '').toLowerCase() === name.toLowerCase()) })).filter((c) => c.index >= 0)
    : []

  async function downloadCsv() {
    if (!out) return
    if (out.duplicates.length) {
      toast.show(`Dừng xuất: trùng ${out.duplicates.length} SKU (${out.duplicates[0]}).`, 'error')
      return
    }
    for (let i = 0; i < out.files.length; i++) {
      download(out.files[i], `ebay_${csv.cfg.skuPrefix}_${stamp()}_${i + 1}of${out.files.length}.csv`)
      if (i < out.files.length - 1) await new Promise((resolve) => setTimeout(resolve, DOWNLOAD_GAP_MS))
    }
    toast.show(`Đã tải ${out.files.length} file CSV, ${out.listingCount} listing.`)
  }

  if (!csv.analysed.length) {
    return <Card><CardSection><EmptyState title="Chưa có sản phẩm" description="Nhập dữ liệu trước khi xuất." /></CardSection></Card>
  }

  return (
    <div className="csv-stack">
      <Card>
        <CardHeader title={out ? `${out.listingCount} listing, ${out.rowCount} dòng` : configIssues.length ? `Còn ${configIssues.length} mục cấu hình` : 'Chưa có listing nào đạt'} description={`${out ? `Sẽ tạo ${out.files.length} file CSV.` : 'Chưa thể tạo file.'} ${failing} sản phẩm lỗi và ${excluded} sản phẩm đã loại không vào file.`} />
        <CardSection>
          {configIssues.length ? (
            <Banner tone="critical" title="Cần điền xong trước khi xuất" action={<Button size="sm" onClick={onConfig}>Mở Cấu hình</Button>}>
              <ul className="csv-issues">{configIssues.map((issue) => <li key={issue.key}>{issue.text}</li>)}</ul>
            </Banner>
          ) : null}
          <div className="csv-actions">
            <Button variant="primary" disabled={!out} onClick={() => void downloadCsv()}>Tải file CSV</Button>
            <Button disabled={!out} onClick={() => out && download(Core.buildSkuMapCsv(out.map), `sku-map_${csv.cfg.skuPrefix}_${stamp()}.csv`)}>Tải bảng đối chiếu SKU</Button>
          </div>
          <p className="csv-hint">Bảng đối chiếu nối mỗi SKU với link nguồn, giá gốc và giá bán để tra lại khi có đơn. Không upload bảng này lên eBay.</p>
        </CardSection>
      </Card>

      {errors.length ? (
        <Card>
          <CardHeader title="Lỗi cần sửa (không vào file)" />
          <CardSection>
            <ul className="csv-issues">{errors.map(([text, count]) => <li key={text}><span className="tnum">{count}</span> sản phẩm: {text}</li>)}</ul>
            <Button size="sm" onClick={onShowErrors}>Xem sản phẩm lỗi</Button>
          </CardSection>
        </Card>
      ) : null}

      {warnings.length ? (
        <Card>
          <CardHeader title="Cảnh báo (vẫn vào file)" />
          <CardSection>
            <ul className="csv-issues">{warnings.map(([text, count]) => <li key={text}><span className="tnum">{count}</span> sản phẩm: {text}</li>)}</ul>
          </CardSection>
        </Card>
      ) : null}

      {out ? (
        <Card>
          <CardHeader title={`Xem trước ${out.preview.length} dòng đầu`} />
          <CardSection>
            <div className="csv-scroll" tabIndex={0} role="region" aria-label="Xem trước file CSV">
              <table className="csv-table">
                <thead><tr>{columns.map((c) => <th key={c.name}>{c.name}</th>)}</tr></thead>
                <tbody>{out.preview.map((row, i) => <tr key={i}>{columns.map((c) => <td key={c.name}>{row[c.index]}</td>)}</tr>)}</tbody>
              </table>
            </div>
          </CardSection>
        </Card>
      ) : null}
    </div>
  )
}
