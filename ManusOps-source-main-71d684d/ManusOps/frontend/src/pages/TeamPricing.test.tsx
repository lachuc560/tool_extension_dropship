import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ToastProvider } from '../components/Toast'
import { TeamsPage } from './TeamsPage'

const { api, auth } = vi.hoisted(() => ({
  api: vi.fn(),
  auth: { user: { id: 'u1', role: 'TeamAdmin', teamId: 't1' } },
}))

vi.mock('../api/client', () => ({ apiFetch: api, HttpError: class extends Error {} }))
vi.mock('../auth/AuthContext', () => ({ useAuth: () => auth }))

const team = { id: 't1', name: 'Team Áo Việt', isActive: true, memberCount: 3, createdAt: '2026-09-01T00:00:00Z' }

function mount() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  const view = render(
    <QueryClientProvider client={client}>
      <ToastProvider><MemoryRouter><TeamsPage /></MemoryRouter></ToastProvider>
    </QueryClientProvider>,
  )
  return { ...view, client }
}

async function chooseRounding(option: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Làm tròn giá' }))
  fireEvent.click(await screen.findByText(option, { selector: '.ant-select-item-option-content' }))
}

describe('TeamsPage team pricing', () => {
  beforeEach(() => {
    auth.user.role = 'TeamAdmin'
    auth.user.teamId = 't1'
    api.mockReset()
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing' && init?.method === 'PUT') {
        const body = JSON.parse(String(init.body))
        return Promise.resolve({ teamId: 't1', ...body, updatedAt: '2026-09-07T00:00:00Z' })
      }
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30, roundTo: null, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })
  })

  it('previews exact rounding examples and persists the selected payload', async () => {
    mount()
    const card = within(await screen.findByRole('group', { name: 'Giá bán mặc định của Team Áo Việt' }))
    expect(await card.findByText('Giá vốn $10 → giá bán $13.00')).toBeVisible()

    await chooseRounding('.99')
    expect(card.getByText('Giá vốn $10 → giá bán $12.99')).toBeVisible()
    await chooseRounding('.95')
    expect(card.getByText('Giá vốn $10 → giá bán $12.95')).toBeVisible()
    await chooseRounding('.49')
    expect(card.getByText('Giá vốn $10 → giá bán $12.49')).toBeVisible()

    fireEvent.click(card.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: 30, roundTo: 0.49, sourceMarkupPercents: {} }),
    })))
  })

  it('adds a per-source markup row, previews it and saves it with the payload', async () => {
    mount()
    const card = within(await screen.findByRole('group', { name: 'Giá bán mặc định của Team Áo Việt' }))
    fireEvent.mouseDown(await card.findByRole('combobox', { name: 'Thêm nguồn' }))
    fireEvent.click(await screen.findByText('Walmart', { selector: '.ant-select-item-option-content' }))
    fireEvent.click(card.getByRole('button', { name: 'Thêm' }))
    const walmart = card.getByRole('spinbutton', { name: 'Mức của Walmart (%)' })
    fireEvent.change(walmart, { target: { value: '-5' } })
    expect(card.getByText('$10 → $9.50')).toBeVisible()
    fireEvent.click(card.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: 30, roundTo: null, sourceMarkupPercents: { Walmart: -5 } }),
    })))
  })

  it('rejects a blank source markup before saving', async () => {
    api.mockImplementation((path: string) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30, roundTo: null, sourceMarkupPercents: { Walmart: -5 }, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })
    mount()
    const walmart = await screen.findByRole('spinbutton', { name: 'Mức của Walmart (%)' })
    // Ngoài khoảng -90..500 đã bị min/max của trình duyệt chặn; ô để trống thì phải do form báo.
    fireEvent.change(walmart, { target: { value: '' } })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Mức của Walmart phải từ -90% đến 500%.')).toBeVisible()
    expect(api).not.toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({ method: 'PUT' }))
  })

  it('preserves and displays a persisted custom rounding value', async () => {
    api.mockImplementation((path: string) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30, roundTo: 0.25, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })

    mount()
    expect(await screen.findByText('Tùy chỉnh (.25)')).toBeVisible()
    expect(screen.getByText('Giá vốn $10 → giá bán $12.25')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: 30, roundTo: 0.25, sourceMarkupPercents: {} }),
    })))
  })

  it('accepts persisted markup precision supported by the API', async () => {
    api.mockImplementation((path: string) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30.125, roundTo: null, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })

    mount()
    expect(await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })).toBeValid()
  })

  it('previews and saves the same normalized markup after precision collapses', async () => {
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing' && init?.method === 'PUT') {
        const body = JSON.parse(String(init.body))
        return Promise.resolve({ teamId: 't1', ...body, updatedAt: null })
      }
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30, roundTo: 0.99, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })

    mount()
    const input = await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })
    fireEvent.change(input, { target: { value: '30.000000000000001' } })
    expect(screen.getByText('Giá vốn $10 → giá bán $12.99')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: 30, roundTo: 0.99, sourceMarkupPercents: {} }),
    })))
  })

  it.each([
    ['.5', 'Giá vốn $10 → giá bán $10.05', 0.5],
    ['1e1', 'Giá vốn $10 → giá bán $11.00', 10],
  ])('uses one numeric normalization for markup %s preview and payload', async (raw, expectedPreview, expectedMarkup) => {
    mount()
    const input = await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })
    fireEvent.change(input, { target: { value: raw } })
    expect(screen.getByText(expectedPreview)).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: expectedMarkup, roundTo: null, sourceMarkupPercents: {} }),
    })))
  })

  it('previews exponent notation returned by the API and preserves its save payload', async () => {
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing' && init?.method === 'PUT') {
        const body = JSON.parse(String(init.body))
        return Promise.resolve({ teamId: 't1', ...body, updatedAt: null })
      }
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 0.0000001, roundTo: 0.99, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })

    mount()
    expect(await screen.findByText('Giá vốn $10 → giá bán $10.99')).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(api).toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({
      method: 'PUT',
      body: JSON.stringify({ defaultMarkupPercent: 0.0000001, roundTo: 0.99, sourceMarkupPercents: {} }),
    })))
  })

  it('rejects a blank markup instead of silently saving zero', async () => {
    mount()
    const input = await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })
    fireEvent.change(input, { target: { value: '' } })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    expect(await screen.findByText('Tăng giá là bắt buộc.')).toBeVisible()
    expect(api).not.toHaveBeenCalledWith('/api/teams/t1/pricing', expect.objectContaining({ method: 'PUT' }))
  })

  it('disables pricing fields while a save is pending', async () => {
    api.mockImplementation((path: string, init?: RequestInit) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing' && init?.method === 'PUT') return new Promise(() => {})
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: 30, roundTo: null, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })

    mount()
    const input = await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu' }))
    await waitFor(() => expect(input).toBeDisabled())
    expect(screen.getByRole('combobox', { name: 'Làm tròn giá' })).toBeDisabled()
  })

  it('keeps an unsaved markup when pricing refetches', async () => {
    let markup = 30
    api.mockImplementation((path: string) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing') return Promise.resolve({ teamId: 't1', defaultMarkupPercent: markup, roundTo: null, updatedAt: null })
      throw new Error(`Unexpected API: ${path}`)
    })
    const { client } = mount()
    const input = await screen.findByRole('spinbutton', { name: 'Tăng giá (%)' })
    fireEvent.change(input, { target: { value: '35' } })
    markup = 40
    await client.invalidateQueries({ queryKey: ['team-pricing', 't1'] })
    expect(input).toHaveValue(35)
  })

  it.each(['Employee', 'Accountant'])('shows pricing as read-only for %s', async (role) => {
    auth.user.role = role
    mount()
    const card = within(await screen.findByRole('group', { name: 'Giá bán mặc định của Team Áo Việt' }))
    expect(await card.findByText('30%')).toBeVisible()
    expect(card.queryByRole('combobox', { name: 'Thêm nguồn' })).not.toBeInTheDocument()
    expect(card.queryByRole('spinbutton', { name: 'Tăng giá (%)' })).not.toBeInTheDocument()
    expect(card.queryByRole('button', { name: 'Lưu' })).not.toBeInTheDocument()
  })

  it('does not expose editable defaults while pricing is loading or failed and allows retry', async () => {
    let rejectPricing: ((reason: Error) => void) | undefined
    api.mockImplementation((path: string) => {
      if (path === '/api/teams') return Promise.resolve([team])
      if (path === '/api/teams/t1/pricing') return new Promise((_resolve, reject) => { rejectPricing = reject })
      throw new Error(`Unexpected API: ${path}`)
    })
    mount()
    await screen.findByText('Team Áo Việt')
    expect(screen.queryByRole('button', { name: 'Lưu' })).not.toBeInTheDocument()
    rejectPricing?.(new Error('offline'))
    expect(await screen.findByText('Không thể tải giá bán mặc định.')).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Lưu' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Thử lại' })).toBeVisible()
  })
})
