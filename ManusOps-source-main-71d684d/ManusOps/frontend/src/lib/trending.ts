// Trang "Sản phẩm trending" (ZIK Analytics, spec 2026-10-10-zik-trending-design.md): kiểu dữ liệu, nhãn, link tra cứu tay.

export type TrendingStatus = 'New' | 'Shortlisted' | 'Dismissed' | 'Imported' | 'Proposed'
export type TrendingOrigin = 'ZikTrending' | 'ZikAutopilot' | 'ZikKeyword' | 'ZikSeller' | 'Agent' | 'ZikExplorer' | 'ZikBestSelling' | 'Terapeak'
export type TrendingSupplier = 'AmazonUS' | 'AmazonUK' | 'Walmart' | 'AliExpress' | 'Unknown'

export type TrendingItem = {
  id: string
  supplier: TrendingSupplier
  supplierItemId: string | null
  supplierUrl: string | null
  supplierTitle: string | null
  supplierPrice: number | null
  supplierImageUrl: string | null
  ebayItemId: string
  ebayUrl: string
  ebayTitle: string | null
  ebayPrice: number | null
  ebayImageUrl: string | null
  ebaySeller: string | null
  sales: number | null
  salesWindowDays: number | null
  totalSold: number | null
  competition: number | null
  profit: number | null
  roiPercent: number | null
  sellThroughPercent: number | null
  successRatePercent: number | null
  isFire: boolean
  origin: TrendingOrigin
  originRef: number | null
  originName: string | null
  firstSeenAt: string
  lastSeenAt: string
  timesSeen: number
  status: TrendingStatus
  statusChangedAt: string | null
  sourceProductId: string | null
  score: number | null
  previousSales: number | null
  sales7d: number | null
  rising: boolean
  upc: string | null
  researchKeywordId: string | null
  originKeyword: string | null
  proposedByAgent: string | null
  proposalReason: string | null
  evidenceJson: string | null
  supplierFoundBy: string | null
  supplierRating: number | null
  supplierReviews: number | null
  reviewedAt: string | null
  supplierPrime: boolean | null
  /** false = hàng Amazon đang hết (điểm bị trừ, chưa nên list). */
  supplierInStock: boolean | null
  /** Lần ZIK tìm hàng Amazon gần nhất (thấy hay không). */
  supplierCheckedAt: string | null
  /** Giá nguồn lấy lúc nào (máy chủ cập nhật hằng ngày cho hàng Amazon đã có ASIN). */
  supplierPriceAt: string | null
  /** Giá nguồn lần trước khi giá đổi. */
  supplierPreviousPrice: number | null
  /** Đã "Chọn" + có link nguồn: đang chờ extension của người chọn nhập vào Kho nguồn. */
  importQueued?: boolean
}

export type TrendingPage = {
  items: TrendingItem[]
  total: number
  page: number
  pageSize: number
  counts: { new: number; shortlisted: number; imported: number; dismissed: number; proposed: number }
  suppliers: { supplier: TrendingSupplier; count: number }[]
}

export type ZikFilters = {
  name: string
  saleRange: number
  priceFrom: number
  priceTo: number
  salesFrom: number
  competitionFrom: number
  numberOfProducts: number
}

export type ZikSettings = { enabled: boolean; everyDays: number; reserve: number; filters: ZikFilters }

export type ZikScan = { zikScanId: number; name: string; supplier: string; itemFound: number; itemsPulled: number; zikCreatedAt: string; startedByApp: boolean }

export type ZikStatus = {
  configured: boolean
  connected: boolean
  loginError: string | null
  loginBlocked: boolean
  lastLoginAt: string | null
  /** ZIK chỉ giữ 1 phiên: có người đăng nhập ZIK ở trình duyệt → máy chủ nhường tới mốc này (null = không nhường). */
  sessionYieldUntil: string | null
  sessionTakenAt: string | null
  lastSyncAt: string | null
  lastSyncError: string | null
  lastSyncErrorCode: string | null
  lastSyncStats: { created: number; updated: number; skipped: number; scansPulled: number } | null
  scansLeft: number | null
  scanLimit: number | null
  limitsCheckedAt: string | null
  settings: ZikSettings
  lastAutoScanAt: string | null
  nextAutoScanAt: string | null
  recentScans: ZikScan[]
  canManage: boolean
  canEditSettings: boolean
  canReview: boolean
}

// ---- Phần 2: nghiên cứu keyword / seller + AI agent (spec 2026-10-11-trending-research-agent-design.md) ----

export type ResearchHeat = 'New' | 'Hot' | 'Warm' | 'Cold'
export type ResearchStatus = 'Active' | 'Paused' | 'Rejected' | 'Proposed'
export type KeywordSource = 'Catalog' | 'ZikNiche' | 'ZikEvent' | 'ZikBestSeller' | 'Expansion' | 'Seller' | 'Manual' | 'Agent'

export type ResearchKeyword = {
  id: string
  keyword: string
  source: KeywordSource
  sourceDetail: string | null
  reason: string | null
  status: ResearchStatus
  priority: number
  nextRunAt: string
  lastRunAt: string | null
  runCount: number
  lastError: string | null
  zikSales: number | null
  zikPreviousSales: number | null
  zikListingsWithSales: number | null
  zikListingsReturned: number | null
  zikTotalListings: number | null
  zikAveragePrice: number | null
  zikSellers: number | null
  zikAmazonDropshipListings: number | null
  terapeakAt: string | null
  terapeakSold: number | null
  terapeakPreviousSold: number | null
  terapeakSellThroughPercent: number | null
  terapeakSellers: number | null
  terapeakAveragePrice: number | null
  terapeakPriceChangePercent: number | null
  terapeakRevenue: number | null
  terapeakActiveListings: number | null
  score: number | null
  previousScore: number | null
  heat: ResearchHeat
  hotSince: string | null
  rising: boolean
  createdAt: string
  createdByAgent: string | null
}

export type ResearchKeywordPage = {
  items: ResearchKeyword[]
  total: number
  page: number
  pageSize: number
  counts: { hot: number; warm: number; cold: number; new: number; paused: number; rejected: number; proposed: number }
}

export type ResearchRun = {
  ranAt: string
  source: 'ZikKeyword' | 'ZikSeller' | 'Terapeak' | 'ZikExplorer'
  sales: number | null
  listingsWithSales: number | null
  listingsReturned: number | null
  totalListings: number | null
  sellers: number | null
  averagePrice: number | null
  sellThroughPercent: number | null
  revenue: number | null
  score: number | null
  itemsSaved: number
  reportedBy: string | null
}

export type ResearchKeywordDetail = { keyword: ResearchKeyword; runs: ResearchRun[]; topItems: TrendingItem[]; openTask: string | null }

export type ResearchSeller = {
  id: string
  sellerName: string
  source: 'ZikTrending' | 'Keyword' | 'Manual' | 'Agent' | 'Explorer'
  sourceDetail: string | null
  status: ResearchStatus
  nextRunAt: string
  lastRunAt: string | null
  runCount: number
  lastError: string | null
  activeListings: number | null
  sellThroughPercent: number | null
  quantitySold: number | null
  previousQuantitySold: number | null
  totalEarnings: number | null
  averagePrice: number | null
  feedback: number | null
  countryCode: string | null
  isAmazonDropship: boolean
  isWalmartDropship: boolean
  isAliDropship: boolean
  score: number | null
  heat: ResearchHeat
  itemCount: number
  createdAt: string
}

export type ResearchSellerPage = { items: ResearchSeller[]; total: number; page: number; pageSize: number }

export type ResearchEngine = {
  configured: boolean
  enabled: boolean
  intervalSeconds: number
  dailyCap: number
  callsToday: number
  lastCallAt: string | null
  pausedUntil: string | null
  yieldUntil: string | null
  lastError: string | null
  sourcesRefreshedAt: string | null
  catalogHarvestedAt: string | null
  dueKeywords: number
  dueSellers: number
}

export type ResearchDay = { day: string; keywordRuns: number; sellerRuns: number; terapeakRuns: number; itemsCreated: number; hotKeywords: number }

/** Product Explorer + tìm hàng Amazon của máy chủ hôm nay. */
export type ResearchCatalog = {
  explorerEnabled: boolean
  explorerError: string | null
  sweepRunning: boolean
  sweepFinishedAt: string | null
  categoryIndex: number
  categoryCount: number
  currentCategory: string | null
  callsToday: number
  explorerPagesToday: number
  explorerItemsToday: number
  amazonCheckedToday: number
  amazonFoundToday: number
  amazonQueue: number
  pricesUpdatedToday: number
  priceQueue: number
  dailyCap: number
  ratePerMinute: number
  rateMax: number
  rateCooldownUntil: string | null
  walmartFoundToday: number
  walmartQueue: number
}

export type ResearchOverview = {
  engine: ResearchEngine
  catalog: ResearchCatalog
  kpis: { keywords: number; hotKeywords: number; newHotThisWeek: number; scannedToday: number; products: number; productsThisWeek: number; sellers: number; terapeakToday: number; tasksQueued: number; proposalsWaiting: number }
  topKeywords: ResearchKeyword[]
  topProducts: TrendingItem[]
  risingKeywords: ResearchKeyword[]
  risingProducts: TrendingItem[]
  events: { name: string; date: string | null; keywords: number; hotKeywords: number; top: ResearchKeyword[] }[]
  topSellers: ResearchSeller[]
  days: ResearchDay[]
  canReview: boolean
  canManage: boolean
}

export type ResearchSettings = {
  enabled: boolean
  intervalSeconds: number
  dailyCap: number
  minItemSales: number
  minPrice: number
  maxPrice: number
  agentKeywordsNeedReview: boolean
  explorerEnabled: boolean
  catalogDailyCap: number
  zikRateMax: number
}

export type AddResult = { added: number; existing: number; invalid: number; bumped: number; ids: string[] }

export type AgentKey = { id: string; name: string; keyPrefix: string; createdAt: string; lastUsedAt: string | null; ownerName: string | null; tasksDoneToday: number; tasksLeased: number; keywordsToday: number; productsToday: number; kind?: string }

export type AgentTaskRow = { id: string; type: 'terapeak' | 'amazon_match' | 'import'; status: 'Queued' | 'Leased' | 'Done' | 'Failed'; subject: string | null; createdAt: string; leasedBy: string | null; completedAt: string | null; attempts: number; error: string | null }

export type AgentOverview = { keys: AgentKey[]; terapeakQueued: number; amazonQueued: number; importQueued?: number; leased: number; doneToday: number; failedToday: number; recentTasks: AgentTaskRow[]; guideUrl: string }

export const HEAT_LABEL: Record<ResearchHeat, string> = { Hot: 'Nóng', Warm: 'Ấm', Cold: 'Nguội', New: 'Chưa quét' }
export const HEAT_TONE: Record<ResearchHeat, 'critical' | 'warning' | 'default' | 'info'> = { Hot: 'critical', Warm: 'warning', Cold: 'default', New: 'info' }
export const RESEARCH_STATUS_LABEL: Record<ResearchStatus, string> = { Active: 'Đang quét', Paused: 'Tạm dừng', Rejected: 'Đã bỏ', Proposed: 'Chờ duyệt' }

export const KEYWORD_SOURCE_LABEL: Record<KeywordSource, string> = {
  Catalog: 'Từ kho sản phẩm',
  ZikNiche: 'Ngách ZIK',
  ZikEvent: 'Sự kiện',
  ZikBestSeller: 'Bán chạy tuần',
  Expansion: 'Tự mở rộng',
  Seller: 'Từ seller',
  Manual: 'Thêm tay',
  Agent: 'Trợ lý AI',
}

export const SELLER_SOURCE_LABEL: Record<ResearchSeller['source'], string> = {
  ZikTrending: 'Seller nóng ZIK',
  Keyword: 'Từ keyword nóng',
  Manual: 'Thêm tay',
  Agent: 'Trợ lý AI',
  Explorer: 'Shop dropship (Explorer)',
}

/** Số bán nên hiện cho keyword: Terapeak 90 ngày nếu có, không thì tổng bán ZIK (cửa sổ của ZIK). */
export function keywordSales(k: Pick<ResearchKeyword, 'terapeakSold' | 'zikSales'>): { value: number | null; label: string } {
  if (k.terapeakSold != null) return { value: k.terapeakSold, label: '90 ngày (Terapeak)' }
  return { value: k.zikSales, label: 'ZIK' }
}

/** % thay đổi so lượt trước (null nếu thiếu nền). */
export function growth(now: number | null | undefined, before: number | null | undefined): number | null {
  if (now == null || before == null || before <= 0) return null
  return Math.round(((now - before) / before) * 100)
}

export const amazonSearchUrl = (keywords: string) => `https://www.amazon.com/s?k=${encodeURIComponent(keywords)}`
export const ebayStoreUrl = (seller: string) => `https://www.ebay.com/usr/${encodeURIComponent(seller)}`

export const STATUS_LABEL: Record<TrendingStatus, string> = {
  New: 'Mới',
  Shortlisted: 'Đã chọn',
  Imported: 'Đã nhập',
  Dismissed: 'Bỏ qua',
  Proposed: 'Agent đề xuất',
}

export const SUPPLIER_LABEL: Record<TrendingSupplier, string> = {
  AmazonUS: 'Amazon.com',
  AmazonUK: 'Amazon UK',
  Walmart: 'Walmart',
  AliExpress: 'AliExpress',
  Unknown: 'Khác',
}

// Từ không giúp tìm đúng sản phẩm trên eBay/PicClick/WatchCount.
const STOP_WORDS = new Set([
  'a', 'an', 'and', 'the', 'for', 'with', 'of', 'in', 'on', 'to', 'by', 'from', 'or', 'new', 'brand', 'free', 'fast', 'shipping',
  'ship', 'authentic', 'genuine', 'original', 'oem', 'us', 'usa', 'lot', 'pack', 'pcs', 'pc', 'set', 'item', 'items',
])

/** Từ khóa tra tay: 6 từ đầu có nghĩa của tên eBay (tên ngắn và gần cách người mua tìm hơn tên Amazon). */
export function trendKeywords(title: string | null | undefined, max = 6): string {
  if (!title) return ''
  const words = title
    .replace(/[()[\]{}|,;:!?"“”'’*/\\]+/g, ' ')
    .split(/\s+/)
    .map((word) => word.replace(/^[-–.]+|[-–.]+$/g, ''))
    .filter((word) => word.length > 1 && !STOP_WORDS.has(word.toLowerCase()))
  return words.slice(0, max).join(' ')
}

const enc = (keywords: string) => encodeURIComponent(keywords)

export const lookupLinks = (keywords: string) => [
  { id: 'ebay-sold', label: 'eBay đã bán', url: `https://www.ebay.com/sch/i.html?_nkw=${enc(keywords)}&LH_Sold=1&LH_Complete=1` },
  { id: 'terapeak', label: 'Terapeak (Seller Hub)', url: `https://www.ebay.com/sh/research?marketplace=EBAY-US&keywords=${enc(keywords)}&dayRange=90&tabName=SOLD` },
  { id: 'picclick', label: 'PicClick', url: `https://picclick.com/?q=${enc(keywords)}` },
  { id: 'watchcount', label: 'WatchCount', url: `https://www.watchcount.com/live/${enc(keywords)}/-/all?site=EBAY_US` },
]

/** "ManusOps · ManusOps Amazon · 10/10" → "ManusOps Amazon · 10/10" cho gọn trong ô. */
export function scanLabel(name: string | null | undefined): string {
  if (!name) return ''
  return name.replace(/^ManusOps · /, '')
}

export const ORIGIN_SHORT: Record<TrendingOrigin, string> = {
  ZikTrending: 'Trending ZIK',
  ZikAutopilot: 'Autopilot',
  ZikKeyword: 'Keyword',
  ZikSeller: 'Người bán',
  Agent: 'Trợ lý AI',
  ZikExplorer: 'Product Explorer',
  ZikBestSelling: 'Bán chạy 48h',
  Terapeak: 'Terapeak 90 ngày',
}

/** "30 ngày" / "48 giờ" — Best Selling của ZIK đếm 48 giờ (salesWindowDays = 2). */
export function salesWindowLabel(days: number): string {
  return days === 2 ? '48 giờ' : `${days} ngày`
}

export function originLabel(item: Pick<TrendingItem, 'origin' | 'originName'> & Partial<Pick<TrendingItem, 'originKeyword' | 'ebaySeller' | 'proposedByAgent'>>): string {
  if (item.origin === 'ZikTrending') return 'Trending ZIK'
  if (item.origin === 'ZikKeyword') return item.originKeyword ? `Keyword "${item.originKeyword}"` : 'Keyword'
  if (item.origin === 'ZikSeller') return item.ebaySeller ? `Người bán ${item.ebaySeller}` : 'Người bán'
  if (item.origin === 'Agent') return item.proposedByAgent ? `${item.proposedByAgent} đề xuất` : 'Trợ lý AI đề xuất'
  if (item.origin === 'ZikExplorer') return 'Product Explorer ZIK (đang dropship từ Amazon)'
  if (item.origin === 'ZikBestSelling') return 'Bán chạy 48 giờ trên eBay (ZIK)'
  if (item.origin === 'Terapeak') return item.originKeyword ? `Terapeak 90 ngày · "${item.originKeyword}"` : 'Terapeak 90 ngày'
  const scan = scanLabel(item.originName)
  return scan ? `Autopilot · ${scan}` : 'Autopilot'
}

/** Lý do ngắn "vì sao nên bán" cho bảng xếp hạng. */
export function productReasons(item: TrendingItem): string[] {
  const reasons: string[] = []
  if (item.sales != null) reasons.push(`Bán ${whole(item.sales)}${item.salesWindowDays ? `/${salesWindowLabel(item.salesWindowDays)}` : ''}`)
  if (item.rising) reasons.push('Đang lên')
  if (item.roiPercent != null && item.roiPercent >= 20) reasons.push(`ROI ${whole(item.roiPercent)}%`)
  else if (item.profit != null && item.profit > 0) reasons.push(`Lãi ${item.profit.toFixed(2)}$`)
  if (item.isFire) reasons.push('ZIK gắn lửa')
  if (item.supplierPrime) reasons.push('Prime')
  return reasons
}

/** Tên hiển thị: tên nhà cung cấp (đầy đủ, đúng hàng cần mua) rồi mới tới tên eBay. */
export function itemTitle(item: Pick<TrendingItem, 'supplierTitle' | 'ebayTitle' | 'ebayItemId'>): string {
  return item.supplierTitle || item.ebayTitle || `Listing ${item.ebayItemId}`
}

/** Số nguyên kiểu "1.234" (ZIK trả sell-through dạng %, có thể vài trăm). */
export function whole(value: number): string {
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 }).format(value)
}
