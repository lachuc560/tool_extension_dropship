import { describe, expect, it } from 'vitest'
import { DEFAULT_BACKEND_URL, safeBackendUrl } from './backendUrl'

describe('safeBackendUrl', () => {
  it('keeps https backends and strips trailing slash', () => {
    expect(safeBackendUrl('https://manusops.com/')).toBe('https://manusops.com')
    expect(safeBackendUrl(' https://staging.example.com ')).toBe('https://staging.example.com')
  })

  it('rejects http, other schemes, credentials and garbage', () => {
    expect(safeBackendUrl('http://evil.example.com')).toBe(DEFAULT_BACKEND_URL)
    expect(safeBackendUrl('javascript:alert(1)')).toBe(DEFAULT_BACKEND_URL)
    expect(safeBackendUrl('https://user:pass@evil.example.com')).toBe(DEFAULT_BACKEND_URL)
    expect(safeBackendUrl('not a url')).toBe(DEFAULT_BACKEND_URL)
    expect(safeBackendUrl('')).toBe(DEFAULT_BACKEND_URL)
    expect(safeBackendUrl(undefined)).toBe(DEFAULT_BACKEND_URL)
  })

  it('drops query and hash so the key is never sent to an odd path', () => {
    expect(safeBackendUrl('https://manusops.com/?x=1#y')).toBe('https://manusops.com')
  })
})
