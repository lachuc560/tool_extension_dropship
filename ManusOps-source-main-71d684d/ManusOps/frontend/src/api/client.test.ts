import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { LoginResponse } from '../types'

function session(id: string): LoginResponse {
  return { accessToken: id, user: { id } } as LoginResponse
}

describe('T?ch phi?n tr?n tr?nh duy?t d?ng chung', () => {
  beforeEach(() => {
    vi.resetModules()
    const values = new Map<string, string>()
    vi.stubGlobal('localStorage', {
      getItem: (key: string) => values.get(key) ?? null,
      setItem: (key: string, value: string) => values.set(key, value),
      removeItem: (key: string) => values.delete(key),
    })
  })

  it('tab seller cu kh?ng th? g?i y?u c?u b?ng phi?n c?a seller v?a dang nh?p ? tab kh?c', async () => {
    const { apiFetch, storeSession, TOKEN_KEY } = await import('./client')
    const fetch = vi.fn()
    vi.stubGlobal('fetch', fetch)
    storeSession(session('seller-a'))
    localStorage.setItem(TOKEN_KEY, 'seller-b')
    await expect(apiFetch('/api/products', { method: 'POST' })).rejects.toMatchObject({ status: 409 })
    expect(fetch).not.toHaveBeenCalled()
  })

  it('ph?n h?i 401 c?a phi?n cu kh?ng dang xu?t phi?n m?i', async () => {
    const { apiFetch, getToken, storeSession } = await import('./client')
    let finish!: (response: Response) => void
    vi.stubGlobal('fetch', () => new Promise<Response>(resolve => { finish = resolve }))
    storeSession(session('seller-a'))
    const pending = apiFetch('/api/products')
    storeSession(session('seller-b'))
    finish(Response.json({}, { status: 401 }))
    await expect(pending).rejects.toMatchObject({ status: 401 })
    expect(getToken()).toBe('seller-b')
  })
})
