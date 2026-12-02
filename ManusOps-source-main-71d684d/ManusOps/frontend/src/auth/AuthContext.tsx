/* oxlint-disable react/only-export-components */
import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { UNAUTHORIZED_EVENT, USER_KEY, TOKEN_KEY, apiFetch, clearStoredSession, storeSession } from '../api/client'
import type { LoginResponse, User } from '../types'

type AuthContextValue = {
  user: User | null
  token: string | null
  ready: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => void
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [token, setToken] = useState<string | null>(() => localStorage.getItem(TOKEN_KEY))
  const [user, setUser] = useState<User | null>(null)
  const [ready, setReady] = useState(false)

  useEffect(() => {
    let cancelled = false

    async function restoreSession() {
      const storedToken = localStorage.getItem(TOKEN_KEY)
      if (!storedToken) {
        if (!cancelled) {
          setUser(null)
          setToken(null)
          setReady(true)
        }
        return
      }

      try {
        const me = await apiFetch<User>('/api/auth/me')
        if (!cancelled && localStorage.getItem(TOKEN_KEY) === storedToken) {
          setToken(storedToken)
          setUser(me)
          localStorage.setItem(USER_KEY, JSON.stringify(me))
        }
      } catch {
        if (!cancelled && localStorage.getItem(TOKEN_KEY) === storedToken) {
          clearStoredSession()
          setToken(null)
          setUser(null)
        }
      } finally {
        if (!cancelled) {
          setReady(true)
        }
      }
    }

    void restoreSession()
    // Token hết hạn / bị thu hồi giữa ca: API trả 401 → đăng xuất giao diện ngay thay vì để mọi thao tác báo lỗi.
    function onUnauthorized() {
      if (cancelled) return
      setToken(null)
      setUser(null)
    }
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized)
    function onStorage(event: StorageEvent) {
      if (event.key === TOKEN_KEY || event.key === null) window.location.reload()
    }
    window.addEventListener('storage', onStorage)
    return () => {
      cancelled = true
      window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized)
      window.removeEventListener('storage', onStorage)
    }
  }, [])

  const value = useMemo<AuthContextValue>(() => ({
    user,
    token,
    ready,
    login: async (email: string, password: string) => {
      const result = await apiFetch<LoginResponse>('/api/auth/login', {
        method: 'POST',
        body: JSON.stringify({ email: email.trim(), password }),
      })
      storeSession(result)
      setToken(result.accessToken)
      setUser(result.user)
    },
    logout: async () => {
      try {
        await apiFetch('/api/auth/logout', { method: 'POST', signal: AbortSignal.timeout(4000) })
      } catch { /* Clear the local session even when the API is offline. */ }
      finally {
        clearStoredSession()
        setToken(null)
        setUser(null)
      }
    },
  }), [token, user, ready])

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext)
  if (!context) {
    throw new Error('useAuth must be used within AuthProvider')
  }
  return context
}
