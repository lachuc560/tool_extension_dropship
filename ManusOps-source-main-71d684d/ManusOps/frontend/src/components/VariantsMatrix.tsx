import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HttpError, apiFetch } from '../api/client'
import { useToast } from './Toast'
import { Icon } from './Icon'
import { money } from '../lib/format'
import type { ProductVariant } from '../types'
import { SkeletonRows } from './Skeleton'
import './VariantsMatrix.css'

type Row = ProductVariant & { key: string }

function toRow(variant: ProductVariant, index: number): Row {
  return { ...variant, key: variant.id ?? `new-${index}-${variant.sku}` }
}

/**
 * Ma trận biến thể size×màu - dữ liệu nội bộ cho giá/tồn/COGS và fulfill thủ công.
 * Push eBay hiện vẫn theo SKU product; InventoryItemGroup là phase sau.
 */
export function VariantsMatrix({ productId, skuPrefix }: { productId: string; skuPrefix: string }) {
  const toast = useToast()
  const queryClient = useQueryClient()
  const [rows, setRows] = useState<Row[]>([])
  const [sizesInput, setSizesInput] = useState('S, M, L, XL')
  const [colorsInput, setColorsInput] = useState('Black, White')
  const [basePrice, setBasePrice] = useState('19.99')
  const variants = useQuery({
    queryKey: ['variants', productId],
    queryFn: () => apiFetch<ProductVariant[]>(`/api/products/${productId}/variants`),
    enabled: Boolean(productId),
  })

  /* oxlint-disable react/set-state-in-effect -- API data hydrates editable matrix */
  useEffect(() => {
    if (variants.data) setRows(variants.data.map(toRow))
  }, [variants.data])
  /* oxlint-enable react/set-state-in-effect */

  const save = useMutation({
    mutationFn: () => apiFetch<ProductVariant[]>(`/api/products/${productId}/variants`, {
      method: 'PUT',
      body: JSON.stringify({
        variants: rows.map((row, index) => {
          const optional = (value: unknown) => {
            const text = String(value ?? '').trim()
            return text === '' ? null : Number(text)
          }
          return {
            size: row.size,
            color: row.color,
            sku: row.sku,
            salePrice: Number(row.salePrice),
            listPrice: optional(row.listPrice),
            costPrice: optional(row.costPrice),
            quantity: Number(row.quantity) || 0,
            imageUrl: row.imageUrl || null,
            sortOrder: index,
          }
        }),
      }),
    }),
    onSuccess: async () => {
      toast.show(`Đã lưu ${rows.length} biến thể.`)
      await queryClient.invalidateQueries({ queryKey: ['variants', productId] })
    },
    onError: (error) => toast.show(error instanceof HttpError ? error.message : 'Không thể lưu biến thể.', 'error'),
  })

  function patch(key: string, field: keyof ProductVariant, value: string) {
    setRows((current) => current.map((row) => row.key === key ? { ...row, [field]: value } : row))
  }

  function addRow() {
    setRows((current) => [...current, toRow({ size: '', color: '', sku: '', salePrice: Number(basePrice) || 0, quantity: 0 }, current.length)])
  }

  function removeRow(key: string) {
    setRows((current) => current.filter((row) => row.key !== key))
  }

  function generateMatrix() {
    const sizes = sizesInput.split(',').map((s) => s.trim()).filter(Boolean)
    const colors = colorsInput.split(',').map((s) => s.trim()).filter(Boolean)
    if (sizes.length === 0 || colors.length === 0) {
      toast.show('Hãy nhập ít nhất một kích cỡ và một màu.', 'error')
      return
    }
    const price = Number(basePrice) || 0
    const existing = new Set(rows.map((row) => row.sku.toUpperCase()))
    const generated: Row[] = []
    for (const color of colors) {
      for (const size of sizes) {
        const sku = `${skuPrefix}-${size}-${color}`.toUpperCase().replace(/[^A-Z0-9-]/g, '')
        if (existing.has(sku)) continue
        generated.push(toRow({ size, color, sku, salePrice: price, quantity: 0 }, rows.length + generated.length))
      }
    }
    setRows((current) => [...current, ...generated])
    toast.show(`Đã tạo ${generated.length} biến thể (chưa lưu).`)
  }

  const cogsCoverage = rows.length > 0 ? rows.filter((row) => row.costPrice != null && Number(row.costPrice) > 0).length : 0

  return (
    <article className="panel" style={{ marginTop: 16 }}>
      <div className="panel-head">
        <div><span className="section-kicker">Kích cỡ × Màu · tự đồng bộ khi crawl & tự động đăng nhiều biến thể lên eBay (≥ 2 biến thể)</span><h2>Biến thể</h2></div>
        <span className="mono muted">{rows.length} biến thể · {cogsCoverage}/{rows.length} có giá vốn</span>
      </div>
      <div className="filter-bar" style={{ flexWrap: 'wrap' }}>
        <label className="compact-field">Kích cỡ (cách nhau bằng dấu phẩy)<input value={sizesInput} onChange={(event) => setSizesInput(event.target.value)} style={{ minWidth: 160 }} /></label>
        <label className="compact-field">Màu (cách nhau bằng dấu phẩy)<input value={colorsInput} onChange={(event) => setColorsInput(event.target.value)} style={{ minWidth: 140 }} /></label>
        <label className="compact-field">Giá cơ bản<input value={basePrice} onChange={(event) => setBasePrice(event.target.value)} inputMode="decimal" style={{ minWidth: 80 }} /></label>
        <button type="button" className="btn sm" onClick={generateMatrix}>Tạo ma trận</button>
        <span className="push" />
        <button type="button" className="btn sm" onClick={addRow}><Icon name="plus" size={12} /> Thêm dòng</button>
        <button type="button" className="btn accent sm" disabled={save.isPending} onClick={() => save.mutate()}>{save.isPending ? 'Đang lưu…' : 'Lưu biến thể'}</button>
      </div>
      {variants.isLoading ? <SkeletonRows rows={4} label="Đang tải biến thể…" /> : null}
      {!variants.isLoading && rows.length === 0 ? (
        <div className="empty">Chưa có biến thể. Hãy tạo ma trận kích cỡ × màu hoặc thêm từng dòng.</div>
      ) : null}
      {rows.length > 0 ? (
        <div className="tbl-wrap">
          <table className="tbl2 variants-tbl">
            <thead>
              <tr><th>Kích cỡ</th><th>Màu</th><th>SKU</th><th>Giá bán</th><th>Giá niêm yết</th><th>Giá vốn</th><th>Tồn kho</th><th></th></tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={row.key}>
                  <td><input value={row.size} onChange={(event) => patch(row.key, 'size', event.target.value)} aria-label="Kích cỡ" /></td>
                  <td><input value={row.color} onChange={(event) => patch(row.key, 'color', event.target.value)} aria-label="Màu" /></td>
                  <td><input className="mono" value={row.sku} onChange={(event) => patch(row.key, 'sku', event.target.value)} aria-label="SKU" style={{ minWidth: 140 }} /></td>
                  <td><input inputMode="decimal" value={String(row.salePrice ?? '')} onChange={(event) => patch(row.key, 'salePrice', event.target.value)} aria-label="Giá bán" /></td>
                  <td><input inputMode="decimal" value={row.listPrice == null ? '' : String(row.listPrice)} onChange={(event) => patch(row.key, 'listPrice', event.target.value)} aria-label="Giá niêm yết" placeholder=" - " /></td>
                  <td><input inputMode="decimal" value={row.costPrice == null ? '' : String(row.costPrice)} onChange={(event) => patch(row.key, 'costPrice', event.target.value)} aria-label="Giá vốn" placeholder=" - " /></td>
                  <td><input inputMode="numeric" value={String(row.quantity ?? 0)} onChange={(event) => patch(row.key, 'quantity', event.target.value)} aria-label="Tồn kho" /></td>
                  <td><button type="button" className="tsw tlink" onClick={() => removeRow(row.key)}>Xóa</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
      {rows.length > 0 ? (
        <p className="fine-print" style={{ padding: '8px 18px 14px' }}>
          Khoảng giá: {money(Math.min(...rows.map((row) => Number(row.salePrice) || 0)))} - {money(Math.max(...rows.map((row) => Number(row.salePrice) || 0)))}. Bấm “Lưu biến thể” để ghi dữ liệu; thao tác này thay thế toàn bộ ma trận hiện tại.
        </p>
      ) : null}
    </article>
  )
}
