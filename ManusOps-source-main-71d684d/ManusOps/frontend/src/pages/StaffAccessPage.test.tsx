import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import type { User } from '../types'
import { StaffAccessPage } from './StaffAccessPage'

const state = vi.hoisted(() => ({
  actor: null as User | null,
  users: [] as User[],
  puts: [] as { id: string; role: string; teamId?: string }[],
  reads: [] as string[],
  failUpdate: false,
}))

vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: state.actor }) }))
vi.mock('../api/client', () => {
  class HttpError extends Error {}
  return { HttpError, apiFetch: async (path: string, init?: RequestInit) => {
    if (init?.method === 'PUT') {
      const id = path.split('/').at(-1)!
      const patch = JSON.parse(String(init.body))
      state.puts.push({ id, ...patch })
      if (state.failUpdate) throw new HttpError('Vai trò chưa được lưu.')
      const previous = state.users.find(member => member.id === id)!
      const updated = { ...previous, ...patch }
      state.users = state.users.map(member => member.id === id ? updated : member)
      return updated
    }
    state.reads.push(path)
    if (path === '/api/users') return state.users
    if (path === '/api/teams') return [{ id: 't1', name: 'Team Hà Nội', isActive: true }]
    throw new Error(path)
  } }
})

function member(id: string, role: User['role'], teamId: string | null): User {
  return { id, displayName: id, email: id + '@example.test', role, teamId, isActive: true }
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={client}><ToastProvider><MemoryRouter>
    <StaffAccessPage />
  </MemoryRouter></ToastProvider></QueryClientProvider>)
}

async function choose(name: string, label: string) {
  fireEvent.mouseDown(await screen.findByRole('combobox', { name }))
  fireEvent.click(await screen.findByText(label, { selector: '.ant-select-item-option-content' }))
}

beforeEach(() => {
  state.actor = member('Admin', 'SystemAdmin', null)
  state.users = [state.actor, member('Mai', 'Employee', 't1'), member('Owner', 'SystemAdmin', null)]
  state.reads = []
  state.puts = []
  state.failUpdate = false
})

describe('Nhân sự & Phân quyền', () => {
  it('hiện bốn thẻ vai trò cố định và vai trò thực của từng tài khoản', async () => {
    renderPage()
    const cards = screen.getByRole('region', { name: 'Bốn vai trò' })
    for (const name of ['Quản trị hệ thống', 'Quản trị team', 'Nhân viên', 'Kế toán']) {
      expect(within(cards).getByRole('heading', { name })).toBeVisible()
    }
    expect(within(cards).getByText('Xem cả POD và Dropship')).toBeVisible()
    expect(within(cards).getByText('Không xem tài chính hoặc báo cáo')).toBeVisible()
    expect(within(cards).getByText('Không thao tác đơn hàng, chat hoặc listing')).toBeVisible()
    expect(await screen.findByText('Mai')).toBeVisible()
    expect(screen.queryByRole('combobox', { name: 'Vai trò của Admin' })).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(state.reads).not.toContain('/api/page-access')
  })

  it('đổi một vai trò bằng chính API tài khoản', async () => {
    renderPage()
    await choose('Vai trò của Mai', 'Kế toán')
    await waitFor(() => expect(state.puts).toEqual([{ id: 'Mai', role: 'Accountant' }]))
    expect(await screen.findByText('Đã đổi vai trò của Mai thành Kế toán.')).toBeVisible()
    expect(within(screen.getByText('Mai').closest('tr')!).getByTitle('Kế toán')).toBeVisible()
  })

  it('chọn team khi chuyển chủ hệ thống sang vai trò theo team', async () => {
    renderPage()
    await choose('Vai trò của Owner', 'Quản trị team')
    expect(state.puts).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Lưu vai trò' })).toBeDisabled()
    await choose('Team của Owner', 'Team Hà Nội')
    fireEvent.click(screen.getByRole('button', { name: 'Lưu vai trò' }))
    await waitFor(() => expect(state.puts).toEqual([{ id: 'Owner', role: 'TeamAdmin', teamId: 't1' }]))
  })

  it('quản trị team chỉ thấy nhân sự cùng team và chỉ gán được vai trò theo team', async () => {
    state.actor = member('Quản lý', 'TeamAdmin', 't1')
    state.users.push(state.actor, member('An', 'Employee', 't2'))
    renderPage()
    const role = await screen.findByRole('combobox', { name: 'Vai trò của Mai' })
    expect(screen.queryByText('An')).not.toBeInTheDocument()
    expect(screen.queryByText('Owner')).not.toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Vai trò của Quản lý' })).not.toBeInTheDocument()
    fireEvent.mouseDown(role)
    expect(screen.queryByText('Quản trị hệ thống', { selector: '.ant-select-item-option-content' })).not.toBeInTheDocument()
    fireEvent.click(await screen.findByText('Kế toán', { selector: '.ant-select-item-option-content' }))
    await waitFor(() => expect(state.puts).toEqual([{ id: 'Mai', role: 'Accountant' }]))
  })

  it.each(['Employee', 'Accountant'] as const)('vai trò %s không tải danh sách quản lý', role => {
    state.actor = member('Mai', role, 't1')
    renderPage()
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument()
    expect(state.reads).toHaveLength(0)
  })

  it('giữ vai trò gốc và hiển thị lỗi ở đúng dòng nếu máy chủ từ chối', async () => {
    state.failUpdate = true
    renderPage()
    await choose('Vai trò của Mai', 'Kế toán')
    const row = screen.getByText('Mai').closest('tr')!
    expect(await within(row).findByRole('alert')).toHaveTextContent('Vai trò chưa được lưu.')
    expect(within(row).getByTitle('Nhân viên')).toBeVisible()
  })
})

