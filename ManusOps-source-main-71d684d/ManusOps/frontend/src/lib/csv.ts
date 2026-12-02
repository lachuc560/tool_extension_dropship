/**
 * Xuất CSV client-side dùng chung (UI-13) - cùng cơ chế với exportOrdersCsv (lib/orders):
 * BOM để Excel đọc UTF-8, escape dấu nháy kép, dữ liệu là số thật đã tải về.
 */
/**
 * Một ô CSV: escape dấu nháy kép; chuỗi bắt đầu bằng = + - @ tab/CR được thêm ' đứng trước để Excel/Sheets
 * không chạy như công thức (SKU, memo eBay, tên người mua đều là dữ liệu ngoài — AUDIT 2026-11-04).
 * Số thật (kể cả số âm) giữ nguyên.
 */
export function csvCell(value: unknown): string {
  let text = String(value ?? '')
  if (typeof value === 'string' && /^[=+\-@\t\r]/.test(text)) text = `'${text}`
  return `"${text.replace(/"/g, '""')}"`
}

export function exportCsv(
  filename: string,
  header: string[],
  rows: (string | number | null | undefined)[][],
): void {
  const lines = rows.map((row) => row.map(csvCell).join(','))
  const blob = new Blob(['﻿' + [header.join(','), ...lines].join('\n')], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = `${filename}-${new Date().toISOString().slice(0, 10)}.csv`
  link.click()
  URL.revokeObjectURL(url)
}
