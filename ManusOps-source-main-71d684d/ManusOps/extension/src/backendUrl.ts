export const DEFAULT_BACKEND_URL = 'https://manusops.com'

/**
 * Địa chỉ máy chủ mà extension gửi API key (X-Api-Key) tới. Chỉ nhận https:// có host hợp lệ —
 * http:// (lộ key trên đường truyền) hoặc chuỗi lỗi thì quay về mặc định (AUDIT 2026-11-04).
 */
export function safeBackendUrl(raw: unknown): string {
  const text = String(raw ?? '').trim()
  if (!text) return DEFAULT_BACKEND_URL
  try {
    const url = new URL(text)
    if (url.protocol !== 'https:' || !url.hostname || url.username || url.password) return DEFAULT_BACKEND_URL
    return `${url.origin}${url.pathname}`.replace(/\/+$/, '')
  } catch {
    return DEFAULT_BACKEND_URL
  }
}
