import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { DataTable, type TableColumn } from './DataTable'

type Row = { id: string; name: string; total: number | null }

const columns: TableColumn<Row>[] = [
  { key: 'name', label: 'Tên', sort: (row) => row.name },
  { key: 'total', label: 'Tổng', align: 'right', sort: (row) => row.total },
  { key: 'menu', sticky: 'right', width: 44 },
]

function renderRow(row: Row) {
  return <tr key={row.id}><td>{row.name}</td><td className="align-r">{row.total ?? '·'}</td><td className="sticky-r">…</td></tr>
}

function names() {
  return screen.getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[0].textContent)
}

describe('DataTable', () => {
  it('sort theo cột, giá trị thiếu luôn ở cuối, cột dính phải và chân bảng', async () => {
    const rows: Row[] = [
      { id: '1', name: 'Cà phê', total: 20 },
      { id: '2', name: 'Áo thun', total: null },
      { id: '3', name: 'Bình nước', total: 5 },
    ]
    render(<DataTable columns={columns} rows={rows} renderRow={renderRow} />)
    expect(screen.getByText(/Tổng cộng/)).toHaveTextContent('Tổng cộng 3 dòng')
    expect(screen.getAllByRole('columnheader')[2]).toHaveClass('sticky-r')

    await userEvent.click(screen.getByRole('button', { name: 'Tổng' }))
    expect(names()).toEqual(['Bình nước', 'Cà phê', 'Áo thun'])
    await userEvent.click(screen.getByRole('button', { name: 'Tổng' }))
    expect(names()).toEqual(['Cà phê', 'Bình nước', 'Áo thun'])
    expect(screen.getAllByRole('columnheader')[1]).toHaveAttribute('aria-sort', 'descending')
  })

  it('phân trang client theo defaultPageSize', async () => {
    const rows: Row[] = Array.from({ length: 25 }, (_, i) => ({ id: String(i), name: `Dòng ${i + 1}`, total: i }))
    render(<DataTable columns={columns} rows={rows} renderRow={renderRow} defaultPageSize={10} />)
    expect(screen.getAllByRole('row')).toHaveLength(11)
    expect(screen.getByText(/Trang/)).toHaveTextContent('Trang 1/3')
    await userEvent.click(screen.getByRole('button', { name: 'Trang cuối' }))
    expect(screen.getAllByRole('row')).toHaveLength(6)
    expect(screen.getByRole('button', { name: 'Trang sau' })).toBeDisabled()
  })
})

it('server pagination renders supplied rows without slicing and delegates navigation', async () => {
  const pages: number[] = []
  const rows = Array.from({ length: 25 }, (_, i) => ({ id: String(i), name: `Server ${i}`, total: i }))
  render(<DataTable columns={columns} rows={rows} renderRow={renderRow} server={{ page: 2, pageSize: 25, total: 230, onPageChange: p => pages.push(p), onPageSizeChange: () => {} }} />)
  expect(screen.getAllByRole('row')).toHaveLength(26)
  expect(screen.getByText(/Tổng cộng/)).toHaveTextContent('230')
  expect(screen.queryByText(/chỉ 200 dòng/)).not.toBeInTheDocument()
  await userEvent.click(screen.getByRole('button', { name: 'Trang sau' }))
  expect(pages).toEqual([3])
})
