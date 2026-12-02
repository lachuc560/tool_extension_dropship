import type { ApiError, LoginResponse } from '../types'

const API_BASE = import.meta.env.VITE_API_URL ?? ''
export const TOKEN_KEY = 'ebay_manager_token'
export const USER_KEY = 'ebay_manager_user'
export const UNAUTHORIZED_EVENT = 'em:unauthorized'
let sessionToken = localStorage.getItem(TOKEN_KEY)

export function storeSession(session: LoginResponse) {
  localStorage.setItem(USER_KEY, JSON.stringify(session.user))
  localStorage.setItem(TOKEN_KEY, session.accessToken)
  sessionToken = session.accessToken
}

export class HttpError extends Error {
  status: number
  fieldErrors?: Record<string, string[]>

  constructor(status: number, message: string, fieldErrors?: Record<string, string[]>) {
    super(message)
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

export function clearStoredSession(): void {
  if (sessionToken === localStorage.getItem(TOKEN_KEY)) {
    localStorage.removeItem(TOKEN_KEY)
    localStorage.removeItem(USER_KEY)
  }
  sessionToken = null
}

export function getToken(): string | null {
  if (sessionToken !== localStorage.getItem(TOKEN_KEY)) throw new HttpError(409, 'Tài khoản đã thay đổi. Hãy tải lại trang.')
  return sessionToken
}

export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  // FormData (tải tệp): để trình duyệt tự đặt Content-Type kèm boundary.
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json')
  }

  const token = getToken()
  if (token) {
    headers.set('Authorization', `Bearer ${token}`)
  }

  let response: Response
  try {
    response = await fetch(`${API_BASE}${path}`, { ...init, headers })
  } catch {
    throw new HttpError(0, 'Không kết nối được máy chủ. Hãy mở http://localhost:5173 và kiểm tra backend đang chạy.')
  }

  if (response.status === 204) {
    return undefined as T
  }

  const text = await response.text()
  let data: T | ApiError | null = null
  if (text) {
    try {
      data = JSON.parse(text) as T | ApiError
    } catch {
      throw new HttpError(response.status, 'Máy chủ trả về dữ liệu không đọc được. Hãy dùng http://localhost:5173 thay vì cổng 5080.')
    }
  }

  if (!response.ok) {
    if (response.status === 401 && token === sessionToken && token === localStorage.getItem(TOKEN_KEY) && path !== '/api/auth/login') {
      clearStoredSession()
      // AuthContext lắng nghe để xoá phiên trên giao diện và đưa về trang đăng nhập.
      window.dispatchEvent(new CustomEvent(UNAUTHORIZED_EVENT))
    }
    const error = (data ?? {}) as ApiError
    throw new HttpError(
      response.status,
      error.message || 'Không thể hoàn tất yêu cầu. Hãy thử lại.',
      error.fieldErrors,
    )
  }

  return data as T
}

/** Tải tệp nhị phân (ảnh) qua API có đăng nhập — <img src> không gửi được Bearer token. Trả blob + header để đọc thêm. */
export async function apiFetchBlob(path: string): Promise<{ blob: Blob; headers: Headers }> {
  const headers = new Headers()
  const token = getToken()
  if (token) headers.set('Authorization', `Bearer ${token}`)
  let response: Response
  try {
    response = await fetch(`${API_BASE}${path}`, { headers })
  } catch {
    throw new HttpError(0, 'Không kết nối được máy chủ.')
  }

  if (!response.ok) {
    let message = 'Không tải được tệp.'
    try {
      message = ((await response.json()) as ApiError).message || message
    } catch {
      // thân lỗi không phải JSON
    }
    if (response.status === 401 && token === sessionToken && token === localStorage.getItem(TOKEN_KEY)) {
      clearStoredSession()
      window.dispatchEvent(new CustomEvent(UNAUTHORIZED_EVENT))
    }
    throw new HttpError(response.status, message)
  }

  return { blob: await response.blob(), headers: response.headers }
}
