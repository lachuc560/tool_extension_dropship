import { useSearchParams } from 'react-router-dom'
import { useCatalog } from '../lib/catalog'
import { Page, PageHeader, Tabs, type TabItem } from '../ui'
import { AiStudioLibrary } from './AiStudioLibrary'
import { AiStudioMockup } from './AiStudioMockup'
import { AiStudioSettingsPanel } from './AiStudioSettings'
import { AiStudioText } from './AiStudioText'
import './AiStudioPage.css'

type StudioTab = 'text' | 'mockup' | 'library' | 'settings'
const TABS: StudioTab[] = ['text', 'mockup', 'library', 'settings']

/** AI Studio (Dropship): AI viết lại title / mô tả — chỉ đề xuất, người dùng bấm "Dùng" mới lưu vào sản phẩm. */
export function AiStudioPage() {
  const { base, label } = useCatalog()
  const [params, setParams] = useSearchParams()
  const requested = params.get('tab') as StudioTab | null
  const tab: StudioTab = requested && TABS.includes(requested) ? requested : 'text'
  const tabs: TabItem<StudioTab>[] = [
    { id: 'text', label: 'Tiêu đề & mô tả', icon: 'sparkles' },
    { id: 'mockup', label: 'Ảnh main', icon: 'palette' },
    { id: 'library', label: 'Thư viện mẫu', icon: 'product' },
    { id: 'settings', label: 'Cài đặt AI', icon: 'settings' },
  ]

  return (
    <Page>
      <PageHeader
        breadcrumbs={[{ label: 'Tổng quan', to: base }, { label }, { label: 'AI Studio' }]}
        title="AI Studio"
        subtitle="AI viết lại title (3 phương án, dùng keyword nóng) và mô tả; dựng ảnh main nền trắng theo template. Chỉ lưu khi bạn bấm Dùng; đăng / sửa trên eBay vẫn do bạn bấm."
      />
      <Tabs variant="segmented" className="ai-studio__tabs" items={tabs} value={tab} ariaLabel="Màn trong AI Studio"
        onChange={(next) => setParams(next === 'text' ? {} : { tab: next }, { replace: true })} />
      {tab === 'text' ? <AiStudioText /> : tab === 'mockup' ? <AiStudioMockup /> : tab === 'library' ? <AiStudioLibrary /> : <AiStudioSettingsPanel />}
    </Page>
  )
}
