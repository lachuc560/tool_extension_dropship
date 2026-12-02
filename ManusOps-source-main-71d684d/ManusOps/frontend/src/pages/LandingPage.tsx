import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { useAuth } from '../auth/AuthContext'
import { useWorkspace } from '../auth/WorkspaceContext'
import { Icon } from '../components/Icon'
import { apiFetch } from '../api/client'
import { initials } from '../lib/format'
import type { Listing, SourceProduct } from '../types'
import './LandingPage.css'

function roleLabel(role: string): string {
  if (role === 'SystemAdmin') return 'Quản trị hệ thống'
  if (role === 'TeamAdmin') return 'Quản trị team'
  if (role === 'Accountant') return 'Kế toán'
  return 'Nhân viên'
}

export function LandingPage() {
  const { user, logout } = useAuth()
  const { setWorkspace } = useWorkspace()
  const dropshipSources = useQuery({ queryKey: ['source-products', 'Dropship'], queryFn: () => apiFetch<SourceProduct[]>('/api/source-products?channel=Dropship') })
  const podSources = useQuery({ queryKey: ['source-products', 'Pod'], queryFn: () => apiFetch<SourceProduct[]>('/api/source-products?channel=Pod') })
  const dropshipListings = useQuery({ queryKey: ['listings', 'Dropship'], queryFn: () => apiFetch<Listing[]>('/api/listings?channel=Dropship') })
  const podListings = useQuery({ queryKey: ['listings', 'Pod'], queryFn: () => apiFetch<Listing[]>('/api/listings?channel=Pod') })
  const dsPending = (dropshipSources.data ?? []).filter((row) => !row.productId).length
  const podPending = (podSources.data ?? []).filter((row) => !row.productId).length
  const dsFailed = (dropshipListings.data ?? []).filter((row) => row.status === 'Failed').length
  const podFailed = (podListings.data ?? []).filter((row) => row.status === 'Failed').length

  return (
    <div className="switcher-page">
      <div className="switcher-top">
        <div className="brand-inline"><span className="brand-mark">eM</span> eBay Manager</div>
        <div className="top-user">
          <span className="avatar gradient g1">{initials(user?.displayName)}</span>
          <div><strong className="switcher-user__name">{user?.displayName}</strong> <span className="switcher-user__role">· {roleLabel(user?.role ?? '')}</span></div>
          <button type="button" className="tsw ui-btn ui-btn--plain" onClick={logout}>Đăng xuất</button>
        </div>
      </div>
      <section className="switcher-body enter">
        <div className="switcher-eyebrow"><span className="pulse" /> Đã đăng nhập · eBay_US</div>
        <h1 className="hero">Chọn không gian <em>làm việc hôm nay</em></h1>
        <p className="lede">POD và Dropship có nguồn, sản phẩm và listing riêng. Tin nhắn, đơn hàng và tài chính được dùng chung. Listing không bao giờ tự động đăng.</p>
        <div className="team-cards">
          <Link to="/pod" className="team-card pod" onClick={() => setWorkspace('pod')}>
            <div className="t-head">
              <div className="t-avatar"><Icon name="palette" size={26} /></div>
              <div className="t-title"><h2>POD Studio</h2><small>T-shirt 2D · 3D · Poster</small></div>
              <span className="t-role">POD</span>
            </div>
            <p className="t-desc">Crawl ảnh và nguồn in, áp dụng mẫu listing {'{{title}}'} {'{{kind}}'}, duyệt đề xuất AI rồi nhân viên quyết định lúc đăng. Chỉ hiển thị tiến trình xử lý thật.</p>
            <div className="team-stats">
              <div className="s"><span className="l">NGUỒN</span><span className="v">{podSources.data?.length ?? 0}</span></div>
              <div className="s"><span className="l">LISTINGS</span><span className="v">{podListings.data?.length ?? 0}</span></div>
              <div className="s"><span className="l">CHỜ XỬ LÝ</span><span className={`v ${podPending + podFailed > 0 ? 'hot' : ''}`}>{podPending + podFailed}</span></div>
            </div>
            <div className="team-tags"><span className="team-tag">T-shirt 2D</span><span className="team-tag">T-shirt 3D</span><span className="team-tag">Poster</span><span className="team-tag">Template</span></div>
            <div className="team-cta"><strong>Không gian POD</strong><span className="go">Mở POD <Icon name="arrow" size={16} /></span></div>
          </Link>
          <Link to="/dropship" className="team-card ds" onClick={() => setWorkspace('ds')}>
            <div className="t-head">
              <div className="t-avatar"><Icon name="scan" size={26} /></div>
              <div className="t-title"><h2>DS Ops</h2><small>AliExpress · Amazon · Walmart · Zoro</small></div>
              <span className="t-role">DROPSHIP</span>
            </div>
            <p className="t-desc">Crawl snapshot nguồn, chuyển vào kho sản phẩm, duyệt đề xuất AI SEO rồi tạo listing nháp. Nhân viên là người quyết định lúc đăng; hệ thống không tạo tiến trình crawl giả.</p>
            <div className="team-stats">
              <div className="s"><span className="l">NGUỒN</span><span className="v">{dropshipSources.data?.length ?? 0}</span></div>
              <div className="s"><span className="l">LISTINGS</span><span className="v">{dropshipListings.data?.length ?? 0}</span></div>
              <div className="s"><span className="l">CHỜ XỬ LÝ</span><span className={`v ${dsPending + dsFailed > 0 ? 'hot' : ''}`}>{dsPending + dsFailed}</span></div>
            </div>
            <div className="team-tags"><span className="team-tag">AliExpress</span><span className="team-tag">Amazon</span><span className="team-tag">Walmart</span><span className="team-tag">AI SEO</span></div>
            <div className="team-cta"><strong>Không gian Dropship</strong><span className="go">Mở DS Ops <Icon name="arrow" size={16} /></span></div>
          </Link>
        </div>
        <div className="footer-help">
          <span className="setting-icon"><Icon name="info" /></span>
          <span>Quản trị hệ thống xem được cả hai kho. Nhân viên làm việc trong phạm vi được giao. Token eBay, mật khẩu và API key không hiển thị tại trang này.</span>
          <Link to="/users" className="tlink">Thành viên</Link>
        </div>
      </section>
    </div>
  )
}
