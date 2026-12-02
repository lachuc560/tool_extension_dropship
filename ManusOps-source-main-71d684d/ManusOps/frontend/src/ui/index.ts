/**
 * Bộ component nền Aven (CODEX-TASKS-20260925-AVEN-UI.md).
 * Trang mới chỉ import từ đây; không tạo lớp CSS riêng trừ bố cục đặc thù có tiền tố theo trang.
 */
export { Page, PageHeader, type Crumb } from './Page'
export { Card, CardHeader, CardSection } from './Card'
export { KpiStrip, type KpiItem } from './KpiStrip'
export { Money } from './Money'
export { DataTable, type TableColumn } from './DataTable'
export { Badge, badgeToneFromLegacy, type BadgeTone } from './Badge'
export { Button, LinkButton, AnchorButton, type ButtonVariant, type ButtonSize } from './Button'
export { Filters } from './Filters'
export { Tabs, type TabItem, type TabsVariant } from './Tabs'
export { EmptyState } from './EmptyState'
export { ErrorBanner } from './ErrorBanner'
export { SkeletonRows, SkeletonValue, SkeletonText } from './Skeleton'
export { Banner, type BannerTone } from './Banner'
export { BulkBar } from './BulkBar'
export { AppShell } from './AppShell'
export { Drawer, type DrawerApi } from '../components/Drawer'
export { ConfirmDialog } from '../components/ConfirmDialog'
export { FilterChip, type FilterOption } from '../components/FilterChip'
