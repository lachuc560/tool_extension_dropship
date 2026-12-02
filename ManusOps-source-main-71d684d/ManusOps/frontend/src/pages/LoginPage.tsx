import { useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { envRibbon, useAppConfig } from '../lib/appConfig'
import { Navigate } from 'react-router-dom'
import { HttpError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { Icon } from '../components/Icon'
import { Banner, Button } from '../ui'
import './LoginPage.css'

export function LoginPage() {
  const cfg = useAppConfig()
  const { user, ready, login } = useAuth()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [searchParams] = useSearchParams()
  // Lỗi do callback OAuth eBay đẩy sang khi phiên đã hết (xem RequireAuth).
  const handoffError = searchParams.get('error')
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)

  if (!ready) {
    return (
      <div className="login-page">
        <div className={`sandbox-ribbon${cfg.isProduction ? ' is-production' : ''}`} role="status"><span className="environment-mark" aria-hidden="true" /><span>{envRibbon(cfg.isProduction, cfg.loaded)}</span></div>
        <p className="login-loading" role="status"><span className="login-loading-mark" />Đang kiểm tra phiên đăng nhập…</p>
      </div>
    )
  }

  if (user) {
    return <Navigate to="/" replace />
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setLoading(true)
    try {
      await login(email, password)
    } catch (err) {
      setError(err instanceof HttpError ? err.message : 'Đăng nhập không thành công. Vui lòng thử lại.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="login-page">
      <div className={`sandbox-ribbon${cfg.isProduction ? ' is-production' : ''}`} role="status" title={envRibbon(cfg.isProduction, cfg.loaded)}><span className="environment-mark" aria-hidden="true" /><span>{envRibbon(cfg.isProduction, cfg.loaded)}</span></div>
      <main className="login-shell">
        <form className="login-card" onSubmit={onSubmit}>
          <div className="login-brand">
            <span className="login-brand__mark" aria-hidden="true">M</span>
            <span><strong>Manus Hub</strong><small>Không gian vận hành eBay</small></span>
          </div>
          <h1>Đăng nhập</h1>
          <p className="muted">Tiếp tục tới các cửa hàng và công cụ theo đúng quyền của bạn.</p>
          {error ?? handoffError ? <Banner tone="critical">{error ?? handoffError}</Banner> : null}
          {!error && handoffError ? <p className="login-hint">Hãy đăng nhập lại rồi bấm Kết nối eBay để tạo liên kết mới.</p> : null}
          <div className="login-fields">
            <label>
              Email công việc
              <input
                type="email"
                autoComplete="username"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                placeholder="name@company.com"
                required
              />
            </label>
            <label>
              Mật khẩu
              <span className="login-password-field">
                <input
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  placeholder="Nhập mật khẩu"
                  required
                />
                <button
                  type="button"
                  className="icon-button login-password-toggle"
                  aria-label={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                  aria-pressed={showPassword}
                  title={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                  onClick={() => setShowPassword((value) => !value)}
                >
                  <Icon name={showPassword ? 'eyeOff' : 'eye'} size={17} />
                </button>
              </span>
            </label>
          </div>
          <Button type="submit" variant="primary" size="lg" fullWidth disabled={loading}>
            {loading ? 'Đang đăng nhập…' : 'Tiếp tục vào Manus Hub'}
          </Button>
          <p className="login-hint">Môi trường: <strong>{cfg.env}</strong>. Thông tin đăng nhập được giữ trên thiết bị này và không hiển thị lại sau khi đăng nhập.</p>
        </form>
      </main>
    </div>
  )
}
