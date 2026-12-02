import { lazy, Suspense, type ReactNode } from 'react'
import { Navigate, Outlet, Route, Routes, useLocation } from 'react-router-dom'
import { useAuth } from './auth/AuthContext'
import { canOpenPage, roleHome } from './auth/pageAccess'
import { WorkspaceProvider } from './auth/WorkspaceContext'
import { AppLayout } from './components/AppLayout'

const LoginPage = lazy(() => import('./pages/LoginPage').then((module) => ({ default: module.LoginPage })))
const TeamsPage = lazy(() => import('./pages/TeamsPage').then((module) => ({ default: module.TeamsPage })))
const UsersPage = lazy(() => import('./pages/UsersPage').then((module) => ({ default: module.UsersPage })))
const StaffAccessPage = lazy(() => import('./pages/StaffAccessPage').then((module) => ({ default: module.StaffAccessPage })))
const EbayAccountsPage = lazy(() => import('./pages/EbayAccountsPage').then((module) => ({ default: module.EbayAccountsPage })))
const AccountHealthPage = lazy(() => import('./pages/AccountHealthPage').then((module) => ({ default: module.AccountHealthPage })))
const SourceProductsPage = lazy(() => import('./pages/SourceProductsPage').then((module) => ({ default: module.SourceProductsPage })))
const SourceProductDetailPage = lazy(() => import('./pages/SourceProductDetailPage').then((module) => ({ default: module.SourceProductDetailPage })))
const TrendingPage = lazy(() => import('./pages/TrendingPage').then((module) => ({ default: module.TrendingPage })))
const ProductsPage = lazy(() => import('./pages/ProductsPage').then((module) => ({ default: module.ProductsPage })))
const ProductDetailPage = lazy(() => import('./pages/ProductDetailPage').then((module) => ({ default: module.ProductDetailPage })))
const SettingsPage = lazy(() => import('./pages/SettingsPage').then((module) => ({ default: module.SettingsPage })))
const NotificationsPage = lazy(() => import('./pages/NotificationsPage').then((module) => ({ default: module.NotificationsPage })))
const AuditLogsPage = lazy(() => import('./pages/AuditLogsPage').then((module) => ({ default: module.AuditLogsPage })))
const ListingsPage = lazy(() => import('./pages/ListingsPage').then((module) => ({ default: module.ListingsPage })))
const ListingDetailPage = lazy(() => import('./pages/ListingDetailPage').then((module) => ({ default: module.ListingDetailPage })))
const OrdersPage = lazy(() => import('./pages/OrdersPage').then((module) => ({ default: module.OrdersPage })))
const OrderDetailPage = lazy(() => import('./pages/OrderDetailPage').then((module) => ({ default: module.OrderDetailPage })))
const MyWorkPage = lazy(() => import('./pages/MyWorkPage').then((module) => ({ default: module.MyWorkPage })))
const InboxPage = lazy(() => import('./pages/InboxPage').then((module) => ({ default: module.InboxPage })))
const CatalogHubPage = lazy(() => import('./pages/CatalogHubPage').then((module) => ({ default: module.CatalogHubPage })))
const TemplatesPage = lazy(() => import('./pages/TemplatesPage').then((module) => ({ default: module.TemplatesPage })))
const EbayCsvPage = lazy(() => import('./pages/EbayCsvPage').then((module) => ({ default: module.EbayCsvPage })))
const CrawlerPage = lazy(() => import('./pages/CrawlerPage').then((module) => ({ default: module.CrawlerPage })))
const AiJobsPage = lazy(() => import('./pages/AiJobsPage').then((module) => ({ default: module.AiJobsPage })))
const AiStudioPage = lazy(() => import('./pages/AiStudioPage').then((module) => ({ default: module.AiStudioPage })))
const FinancePage = lazy(() => import('./pages/FinancePage').then((module) => ({ default: module.FinancePage })))
const PnlPage = lazy(() => import('./pages/FinancePage').then((module) => ({ default: module.PnlPage })))
const CogsPage = lazy(() => import('./pages/FinancePage').then((module) => ({ default: module.CogsPage })))
const PayoutsPage = lazy(() => import('./pages/FinancePage').then((module) => ({ default: module.PayoutsPage })))
const AnalyticsPage = lazy(() => import('./pages/AnalyticsPage').then((module) => ({ default: module.AnalyticsPage })))

function RequireAuth({ children }: { children: ReactNode }) {
  const { user, ready } = useAuth()
  const location = useLocation()
  if (!ready) {
    return <div className="login-page"><p>Đang tải phiên làm việc…</p></div>
  }
  if (!user) {
    // Callback OAuth eBay quay về /ebay-accounts?error=… Nếu phiên đã hết, đừng vứt thông báo đi:
    // mang sang màn đăng nhập, nếu không người dùng chỉ thấy màn trắng và không biết vì sao hỏng.
    const oauthError = new URLSearchParams(location.search).get('error')
    return <Navigate to={oauthError ? `/login?error=${encodeURIComponent(oauthError)}` : '/login'} replace />
  }
  return children
}

function RequirePageAccess({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const location = useLocation()
  if (!user) return null
  if (!canOpenPage(user.role, location.pathname)) return <Navigate to={roleHome(user.role)} replace />
  return children
}

function AuthedWorkspace() {
  const { user } = useAuth()
  return (
    <RequireAuth>
      <RequirePageAccess>
        <WorkspaceProvider key={user?.id}>
          <Outlet />
        </WorkspaceProvider>
      </RequirePageAccess>
    </RequireAuth>
  )
}

function HomeRedirect() {
  const { user } = useAuth()
  return <Navigate to={user ? roleHome(user.role) : '/login'} replace />
}

export default function App() {
  return (
    <Suspense fallback={<div className="route-loading" role="status"><span className="route-loading-mark" /><strong>Đang tải màn hình…</strong><small>Manus Hub đang chuẩn bị dữ liệu cần thiết.</small></div>}>
      <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route element={<AuthedWorkspace />}>
        <Route index element={<HomeRedirect />} />
        <Route element={<AppLayout />}>
        <Route path="dashboard/overview" element={<Navigate to="/dropship" replace />} />
        <Route path="teams" element={<TeamsPage />} />
        <Route path="users" element={<UsersPage />} />
        <Route path="staff-access" element={<StaffAccessPage />} />
        <Route path="ebay-accounts" element={<EbayAccountsPage />} />
        <Route path="account-health" element={<AccountHealthPage />} />
        <Route path="shops" element={<Navigate to="/ebay-accounts" replace />} />
        <Route path="source-products" element={<Navigate to="/dropship/source-products" replace />} />
        <Route path="source-products/:id" element={<SourceProductDetailPage />} />
        <Route path="products" element={<Navigate to="/dropship/products" replace />} />
        <Route path="products/:id" element={<ProductDetailPage />} />
        <Route path="listings" element={<Navigate to="/dropship/listings" replace />} />
        <Route path="listings/:id" element={<ListingDetailPage />} />
        <Route path="dropship" element={<CatalogHubPage />} />
        <Route path="dropship/crawler" element={<CrawlerPage />} />
        <Route path="dropship/ai" element={<AiStudioPage />} />
        <Route path="dropship/source-products" element={<SourceProductsPage />} />
        <Route path="dropship/source-products/:id" element={<SourceProductDetailPage />} />
        <Route path="dropship/trending" element={<TrendingPage />} />
        <Route path="dropship/products" element={<ProductsPage />} />
        <Route path="dropship/products/:id" element={<ProductDetailPage />} />
        <Route path="dropship/listings" element={<ListingsPage />} />
        <Route path="dropship/listings/:id" element={<ListingDetailPage />} />
        <Route path="pod" element={<CatalogHubPage />} />
        <Route path="pod/crawler" element={<CrawlerPage />} />
        <Route path="pod/ai" element={<AiJobsPage />} />
        <Route path="pod/templates" element={<TemplatesPage />} />
        <Route path="dropship/templates" element={<TemplatesPage />} />
        <Route path="dropship/csv" element={<EbayCsvPage />} />
        <Route path="dropship/csv-studio" element={<Navigate to="/dropship/products" replace />} />
        <Route path="pod/source-products" element={<SourceProductsPage />} />
        <Route path="pod/source-products/:id" element={<SourceProductDetailPage />} />
        <Route path="pod/products" element={<ProductsPage />} />
        <Route path="pod/products/:id" element={<ProductDetailPage />} />
        <Route path="pod/listings" element={<ListingsPage />} />
        <Route path="pod/listings/:id" element={<ListingDetailPage />} />
        <Route path="orders" element={<OrdersPage />} />
        <Route path="orders/:id" element={<OrderDetailPage />} />
        <Route path="my-work" element={<MyWorkPage />} />
        <Route path="inbox" element={<InboxPage />} />
        <Route path="messages" element={<Navigate to="/inbox" replace />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="inventory" element={<Navigate to="/dropship/products" replace />} />
        <Route path="templates" element={<Navigate to="/pod/templates" replace />} />
        <Route path="pod-drops" element={<Navigate to="/pod" replace />} />
        <Route path="product-groups" element={<Navigate to="/pod/products" replace />} />
        <Route path="calendar" element={<Navigate to="/my-work" replace />} />
        <Route path="finance" element={<FinancePage />} />
        <Route path="finance/settlements" element={<Navigate to="/finance" replace />} />
        <Route path="finance/pnl" element={<PnlPage />} />
        <Route path="finance/cogs" element={<CogsPage />} />
        <Route path="finance/payouts" element={<PayoutsPage />} />
        <Route path="reports/revenue" element={<Navigate to="/finance" replace />} />
        <Route path="analytics" element={<AnalyticsPage />} />
        <Route path="settings/integrations" element={<Navigate to="/ebay-accounts" replace />} />
        <Route path="settings/fulfillment" element={<Navigate to="/orders" replace />} />
        <Route path="settings/ai" element={<Navigate to="/dropship/ai" replace />} />
        <Route path="settings/notifications" element={<NotificationsPage />} />
        <Route path="audit-logs" element={<AuditLogsPage />} />
        <Route path="settings/general" element={<Navigate to="/settings" replace />} />
        <Route path="settings/crawlbot" element={<Navigate to="/dropship/crawler" replace />} />
        <Route path="developers/docs" element={<Navigate to="/settings" replace />} />
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Suspense>
  )
}
