export type UserRole = 'SystemAdmin' | 'TeamAdmin' | 'Employee' | 'Accountant'

export type WorkTask = {
  id: string
  teamId: string
  teamName?: string | null
  type: 'Manual' | 'ProcessOrder' | 'ReplyChat' | 'FixListing' | 'Alert' | 'OrderIssue' | 'AccountIssue'
  department: 'General' | 'Support' | 'Fulfillment' | 'Resources'
  priority: 'Low' | 'Normal' | 'High' | 'Urgent'
  title: string
  description?: string | null
  linkedEntityType?: string | null
  linkedEntityId?: string | null
  linkedEntityReference?: string | null
  createdByUserId?: string | null
  createdByName?: string | null
  assigneeUserId?: string | null
  assigneeName?: string | null
  deadline?: string | null
  status: 'Open' | 'InProgress' | 'Waiting' | 'Done' | 'Cancelled'
  resultNote?: string | null
  createdAt: string
  updatedAt: string
  completedAt?: string | null
}

export type StaffPerformance = {
  userId: string
  name: string
  role: string
  ordersAssigned: number
  ordersShipped: number
  avgProcessHours?: number | null
  chatsReplied: number
  avgReplyHours?: number | null
  revenueManaged: number
  /** Ghi công theo người làm listing (đơn → listing qua mã item eBay hoặc SKU) */
  listingsCreated: number
  listingOrders: number
  listingRevenue: number
}

export type StaffPerformanceReport = {
  rows: StaffPerformance[]
  orders: number
  /** Đơn không nối được về listing trong app (listing đăng ngoài app) */
  unattributedOrders: number
  unattributedRevenue: number
}

export type User = {
  id: string
  email: string
  displayName: string
  role: UserRole
  teamId: string | null
  isActive: boolean
  lastLoginAt?: string | null
  /** Nhân viên được Admin chỉ định duyệt đề xuất của AI agent (trang Sản phẩm trending). */
  canReviewAgentProposals?: boolean
}

export type Team = {
  id: string
  name: string
  isActive: boolean
  createdAt: string
  memberCount: number
}

export type PageAccessPage = {
  path: string
  label: string
  group: string
}

export type PageAccessRule = {
  role: UserRole
  path: string
  allowed: boolean
}

export type PageAccessResponse = {
  pages: PageAccessPage[]
  /** Quyền hiệu lực = mặc định + override từ DB */
  rules: PageAccessRule[]
  defaults: PageAccessRule[]
}

export type AlertChannel = 'InApp'

export type AlertEventOption = {
  key: string
  label: string
  description: string
  thresholdKind: 'None' | 'Hours' | 'Count'
  defaultThreshold?: number | null
  defaultTemplate: string
}

export type AlertChannelOption = {
  key: AlertChannel
  label: string
  description: string
}

export type AlertRuleOptions = {
  events: AlertEventOption[]
  channels: AlertChannelOption[]
}

export type AlertRule = {
  id: string
  teamId: string
  eventKey: string
  eventLabel: string
  eventDescription: string
  isEngineSupported: boolean
  thresholdKind: 'None' | 'Hours' | 'Count'
  thresholdHours?: number | null
  thresholdCount?: number | null
  channel: AlertChannel
  channelLabel: string
  template: string
  isActive: boolean
  createdAt: string
  updatedAt: string
}

export type AlertDelivery = {
  id: string
  teamId: string
  alertRuleId: string
  eventKey: string
  eventLabel: string
  channel: AlertChannel
  channelLabel: string
  title: string
  message: string
  targetUrl?: string | null
  status: 'Detected' | 'Sent' | 'Failed'
  statusLabel: string
  failureReason?: string | null
  attemptCount: number
  detectedAt: string
  sentAt?: string | null
}

export type AlertEvaluationResult = {
  rulesEvaluated: number
  signalsMatched: number
  deliveriesCreated: number
  unsupportedRules: number
  evaluatedAt: string
}

export type InAppAlert = {
  id: string
  eventKey: string
  eventLabel: string
  title: string
  message: string
  href?: string | null
  at: string
  isRead: boolean
  readAt?: string | null
}

export type InAppAlertList = {
  items: InAppAlert[]
  unreadCount: number
}

export type GlobalSearchResult = {
  key: string
  label: string
  meta: string
  to: string
  kind: 'store' | 'order' | 'product' | 'listing' | 'source'
}

export type AuditLogRow = {
  id: string
  actorUserId?: string | null
  actorName: string
  action: string
  actionLabel: string
  entityType: string
  entityId?: string | null
  targetUrl?: string | null
  metadataJson?: string | null
  createdAt: string
}

export type AuditLogPage = {
  items: AuditLogRow[]
  total: number
  page: number
  pageSize: number
}

export type AccountHealthRow = {
  id: string
  teamId: string
  storeName: string
  status: EbayAccountStatus
  riskLevel: 'Healthy' | 'Warning' | 'Critical'
  reasons: string[]
  accessTokenExpiresAt: string
  refreshTokenExpiresAt?: string | null
  lastSyncedAt?: string | null
  lastError?: string | null
  onHoldFunds?: number | null
  fundsCurrency?: string | null
  fundsSyncedAt?: string | null
  holdOrders: number
  orders30Days: number
}

export type AccountHealthReport = {
  total: number
  healthy: number
  warning: number
  critical: number
  tokenExpiring30Days: number
  staleSync: number
  holdsByCurrency: { currency: string; amount: number }[]
  accounts: AccountHealthRow[]
  generatedAt: string
}

export type LoginResponse = {
  accessToken: string
  expiresAt: string
  user: User
}

export type ApiError = {
  error?: string
  message: string
  fieldErrors?: Record<string, string[]>
}

export type EbayAccountStatus = 'Active' | 'Expired' | 'NeedsReconnect' | 'Disconnected'

export type EbayAccount = {
  listingStyleHint?: string | null
  id: string
  teamId: string
  teamName?: string | null
  environment: string
  ebayUserId: string
  username?: string | null
  storeName?: string | null
  /** Tên nội bộ team tự đặt (UI-10) - ưu tiên hiện thay storeName */
  displayName?: string | null
  status: EbayAccountStatus
  accessTokenExpiresAt: string
  lastSyncedAt?: string | null
  lastError?: string | null
  connectedAt: string
  assignedUsers: User[]
  /** Chỉ có ở GET list - null = không tải */
  listingCount?: number | null
  orderCount30d?: number | null
  /** Sức khỏe từng job đồng bộ (orders/inbox/finance/listings) — chỉ có ở GET list */
  syncHealth?: SyncHealth[] | null
}

export type SyncHealth = {
  job: string
  cursorTime?: string | null
  lastSucceededAt?: string | null
  lastFailedAt?: string | null
  consecutiveFailures: number
  lastError?: string | null
}

/** Kết quả "Đồng bộ ngay" một cửa hàng: đơn hàng + tài chính, lỗi theo job */
export type AccountSyncNowResult = {
  ebayAccountId: string
  syncedAt: string
  orders: number
  newOrders: number
  payouts: number
  transactions: number
  matched: number
  inboxSynced: boolean
  errors: Record<string, string>
}

export type ConnectEbayResponse = {
  authorizationUrl: string
  environment: string
  allowOtherBrowser: boolean
  expiresInMinutes: number
}

export type EbayNamedOption = {
  id: string
  name: string
  enabled: boolean
  detail?: string | null
}

export type EbayCategorySuggestion = { categoryId: string; name: string; path: string; leaf: boolean }

export type EbayListingSetup = {
  marketplaceId: string
  locations: EbayNamedOption[]
  fulfillmentPolicies: EbayNamedOption[]
  paymentPolicies: EbayNamedOption[]
  returnPolicies: EbayNamedOption[]
}

export type SourceProduct = {
  id: string
  source: string
  sourceProductId: string
  sourceUrl: string
  title: string
  description?: string | null
  price: number
  currency: string
  images: string[]
  imageCount?: number
  hasVariants?: boolean
  variants?: unknown
  itemSpecifics?: Record<string, string>
  raw?: unknown
  createdAt: string
  updatedAt: string
  productId?: string | null
  importedByUserId: string
  importedByName?: string | null
  channel?: 'Dropship' | 'Pod'
  podKind?: string | null
  fingerprint?: string
}

export type ProductTag = { tag: string; count: number }

export type CategoryAspectMeta = {
  name: string
  required: boolean
  recommended: boolean
  usage: string
  mode: 'FREE_TEXT' | 'SELECTION_ONLY'
  cardinality: 'SINGLE' | 'MULTI'
  dataType: string
  maxLength?: number | null
  enabledForVariations: boolean
  values: string[]
  valuesTruncated: boolean
}

export type ProductAspect = {
  name: string
  value: string
  // Snapshot cũ có thể chưa có nguồn; khi sửa mới gắn nhãn người nhập.
  source?: 'crawl' | 'map' | 'ai' | 'user'
  sortOrder?: number
}

export type Product = {
  importers?: { userId: string; displayName: string; importedAt: string }[]
  categoryId?: string | null
  marketplaceId?: string
  assigneeUserId?: string | null
  assigneeName?: string | null
  tags?: string[]
  id: string
  teamId: string
  sourceProductId?: string | null
  source?: string | null
  sourceUrl?: string | null
  sourceFingerprint?: string | null
  importedByUserId?: string | null
  importedAt?: string | null
  channel?: 'Dropship' | 'Pod'
  podKind?: string | null
  listingTemplateId?: string | null
  sku: string
  title: string
  description?: string | null
  costPrice?: number | null
  salePrice: number
  currency: string
  quantity: number
  status: 'Draft' | 'Ready' | 'Archived'
  hasUserEdits: boolean
  imageProcessingStatus: 'Pending' | 'Processing' | 'Ready' | 'Failed'
  aiProcessingStatus: 'Pending' | 'Processing' | 'Ready' | 'Failed'
  enrichmentStatus: 'Processing' | 'NeedsAttention' | 'NeedsReview' | 'ReadyToList'
  imageProcessingError?: string | null
  aiProcessingError?: string | null
  aiSuggestedTitle?: string | null
  aiSuggestedDescription?: string | null
  aiSuggestedAspects: Record<string, string>
  aiWarnings: string[]
  aiSuggestionSource?: string | null
  aiSuggestedAt?: string | null
  aiAppliedAt?: string | null
  contentReviewedAt?: string | null
  canCreateListing: boolean
  updatedAt: string
  images: { id: string; url: string; originalUrl?: string | null; processing?: string; sortOrder: number }[]
  aspects: ProductAspect[]
}

export type Listing = {
  title?: string | null
  description?: string | null
  imageOrder?: string[] | null
  variantSeed?: number
  variantSource?: 'ai' | 'heuristic' | 'user' | null
  effectiveTitle?: string
  effectiveDescription?: string | null
  effectiveImageUrls?: string[]
  titleDiffPercent?: number | null
  descriptionDiffPercent?: number | null
  listingStyleHint?: string | null
  variantWarning?: string | null
  id: string
  teamId: string
  productId: string
  channel?: 'Dropship' | 'Pod'
  listingTemplateId?: string | null
  ebayAccountId: string
  storeName?: string | null
  productTitle: string
  productImageUrl?: string | null
  marketplaceId: string
  categoryId: string
  sku: string
  quantity: number
  price: number
  currency: string
  itemLocation: string
  merchantLocationKey: string
  fulfillmentPolicyId: string
  paymentPolicyId: string
  returnPolicyId: string
  status: 'Draft' | 'Queued' | 'Publishing' | 'Published' | 'Failed' | 'Ended'
  ebayOfferId?: string | null
  ebayListingId?: string | null
  lastError?: string | null
  lastErrorCode?: string | null
  lastErrorRetryable: boolean
  attemptCount: number
  createdAt?: string
  updatedAt: string
  publishedAt?: string | null
  endedAt?: string | null
  lastSyncedAt?: string | null
  logs: { operation: string; httpStatus?: number | null; ebayErrorCode?: string | null; field?: string | null; attempt: number; message?: string | null; startedAt: string }[]
}

export type PipelineStatus =
  | 'Unprocessed' | 'Queued' | 'SentToSupplier' | 'InProduction'
  | 'Shipped' | 'Completed' | 'Failed' | 'Cancelled'

export type OrderFinance = {
  itemSubtotal?: number | null
  shippingPaidByBuyer?: number | null
  taxCollected?: number | null
  discount?: number | null
  totalReceived?: number | null
  marketplaceFee?: number | null
  marketplaceFeeSource: 'None' | 'Estimated' | 'Settled'
  productionCost?: number | null
  productionCostSource: 'None' | 'Actual' | 'Cogs' | 'EstimatedPercent'
  currency: string
}

export type OrderMoney = {
  totalSellerReceives: number
  buyerPaid: number
  tax?: number | null
  sellingFee?: number | null
  adFee?: number | null
  feeSource: 'None' | 'Estimated' | 'Settled'
  shippingCostMarketplace?: number | null
  net?: number | null
  netSource: 'None' | 'Estimated' | 'Settled'
  refundBySeller?: number | null
  productionCost?: number | null
  productionCostSource: 'None' | 'Actual' | 'Cogs' | 'EstimatedPercent'
  profit?: number | null
  margin?: number | null
}

export type ConversationKind = 'Member' | 'Ebay'

export type Order = {
  id: string
  teamId: string
  ebayAccountId: string
  storeName?: string | null
  ebayOrderId: string
  buyerUsername?: string | null
  total: number
  currency: string
  paymentStatus: string
  fulfillmentStatus: string
  shippingSummary?: string | null
  orderDate: string
  shipByDate?: string | null
  deliverByDate?: string | null
  pipelineStatus: PipelineStatus
  assigneeUserId?: string | null
  assigneeName?: string | null
  paymentHoldReason?: string | null
  paymentHoldAmount?: number | null
  paymentHoldExpectedRelease?: string | null
  paymentHoldState?: string | null
  salesRecordReference?: string | null
  adState?: 'Yes' | 'No' | 'Unknown'
  shipToPostalCode?: string | null
  shipToCity?: string | null
  shipToState?: string | null
  cancelState?: string | null
  /** Tên người nhận hàng (shipTo.fullName) — hiện cạnh username như Seller Hub */
  buyerName?: string | null
  /** Ngày thanh toán theo eBay */
  paidAt?: string | null
  /** Ghi chú người mua lúc thanh toán (dải vàng "Buyer's note") */
  buyerCheckoutNote?: string | null
  /** Fulfillment kéo đơn lúc nào / ai / ghi chú — null khi chưa ai kéo */
  pulledAt?: string | null
  pulledByName?: string | null
  fulfillmentNote?: string | null
  finance?: OrderFinance | null
  settlement?: OrderSettlement | null
  money?: OrderMoney | null
  lines: {
    lineItemId: string
    sku?: string | null
    title: string
    quantity: number
    price: number
    itemId?: string | null
    imageUrl?: string | null
    trackingNumber?: string | null
    shippingCarrier?: string | null
    soldViaAdCampaign?: boolean | null
    variationSummary?: string | null
  }[]
}

export type OrderSettlement = {
  saleAmount?: number | null
  saleFee?: number | null
  /** Riêng phí quảng cáo (AD_FEE) trong saleFee — null khi sàn không trả breakdown */
  adFee?: number | null
  saleNet?: number | null
  /** Ghi chú eBay trên giao dịch SALE, ví dụ "Funds on hold, Estimated release on Oct 22" */
  saleMemo?: string | null
  refundAmount: number
  refundFeeCredit: number
  payoutExternalId?: string | null
  payoutStatus?: string | null
  payoutDate?: string | null
  payoutAmount?: number | null
  currency: string
}

export type OrderTimelineEntry = {
  action: string
  actorName?: string | null
  metadataJson?: string | null
  createdAt: string
}

export type ConversationState = 'Open' | 'WaitingBuyer' | 'Done'

export type Conversation = {
  id: string
  teamId: string
  ebayAccountId: string
  storeName?: string | null
  buyerUsername: string
  itemId?: string | null
  kind: ConversationKind
  unread: boolean
  lastMessageAt: string
  state: ConversationState
  assigneeUserId?: string | null
  assigneeName?: string | null
  lastInboundAt?: string | null
  awaitingReply: boolean
  replyDueAt?: string | null
  lastMessagePreview?: string | null
  lastMessageHasMedia: boolean
  /** Thư hệ thống eBay: dòng tiêu đề của thư mới nhất — dùng làm tiêu đề mục thay cho tên cửa hàng */
  subject?: string | null
  /** Tin cuối do ai gửi: Inbound / Outbound / Note */
  lastMessageDirection?: string | null
  /** Sản phẩm và đơn gắn với hội thoại (như eBay Messages) */
  itemTitle?: string | null
  itemImageUrl?: string | null
  orderId?: string | null
  ebayOrderId?: string | null
  /** false = đơn gắn kèm chỉ là đơn gần nhất của người mua, không phải đúng listing đang hỏi */
  orderMatchesItem?: boolean
  messages: {
    id: string
    direction: string
    body: string
    sentAt: string
    senderName?: string | null
    isSystemEmail?: boolean
    media: { type: string; url: string; name?: string | null }[]
  }[]
}

export type Macro = {
  id: string
  teamId: string
  name: string
  body: string
  updatedAt: string
}

export type DashboardSummary = {
  products: number
  dropshipProducts?: number
  podProducts?: number
  activeListings: number
  dropshipListings?: number
  podListings?: number
  failedListings: number
  newOrders: number
  revenue30Days: number
  unreadMessages: number
  averageOrderValue: number
  fulfillmentRate: number
  pendingFulfillment: number
  syncedListings: number
  ordersChangePct?: number | null
  revenueChangePct?: number | null
  aovChangePct?: number | null
  listingsChangePct?: number | null
  profitChangePct?: number | null
  previousOrders?: number | null
  previousRevenue?: number | null
  previousProfit?: number | null
  /** null khi người xem không có quyền tài chính (Nhân viên) */
  netProfit: number | null
  profitMargin: number | null
  cogs: number | null
  financeVisible?: boolean
  missingCogsLines: number
  profitEstimated: boolean
  days: number
  stores: { id: string; name: string; status: string; lastSyncedAt?: string | null; lastError?: string | null }[]
  orderTrend: { date: string; orders: number; revenue: number; profit: number }[]
  recentOrders: {
    id: string
    ebayOrderId: string
    buyerUsername?: string | null
    title: string
    total: number
    currency: string
    fulfillmentStatus: string
    storeName?: string | null
    orderDate: string
    quantity: number
    sku?: string | null
  }[]
  shopBreakdown: { shopId: string; name: string; orders: number; revenue: number; sharePct: number }[]
  pipeline: { key: string; label: string; count: number }[]
  listingActivity: { id: string; title: string; sku: string; status: string; lastError?: string | null; updatedAt: string }[]
  staffRanking: { userId: string; name: string; listings: number; orders: number; revenue: number }[]
  alerts: { id: string; kind: string; title: string; href: string; at: string }[]
}

export type ApiKey = {
  id: string
  name: string
  keyPrefix: string
  teamId: string
  teamName?: string | null
  userId?: string
  ownerName?: string | null
  createdAt: string
  lastUsedAt?: string | null
  apiKey?: string
}

export type ProductVariant = {
  id?: string
  size: string
  color: string
  sku: string
  salePrice: number
  listPrice?: number | null
  costPrice?: number | null
  quantity: number
  imageUrl?: string | null
  sortOrder?: number
}

export type BulkRowResult = {
  productId: string
  sku: string
  outcome: 'Changed' | 'NoMatch' | 'Error'
  before?: string | null
  after?: string | null
  message?: string | null
}

export type BulkResult = {
  changed: number
  skipped: number
  failed: number
  applied: boolean
  items: BulkRowResult[]
}

export type BulkCreateResultItem = {
  variantTitle?: string | null
  variantSource?: string | null
  variantWarning?: string | null
  price?: number | null
  quantity?: number | null
  currency?: string | null
  categoryId?: string | null
  productId: string
  ebayAccountId: string
  storeName?: string | null
  sku: string
  outcome: 'Created' | 'SkippedDuplicate' | 'Error'
  listingId?: string | null
  message?: string | null
}

export type BulkCreateListingsResponse = {
  created: number
  skipped: number
  failed: number
  items: BulkCreateResultItem[]
}

export type ListingCheckItem = {
  listingId: string
  sku: string
  storeName?: string | null
  status: string
  ready: boolean
  errors: Record<string, string[]>
}

export type ListingCheckResponse = { ready: number; notReady: number; items: ListingCheckItem[] }

export type BulkPublishResultItem = {
  listingId: string
  sku: string
  storeName?: string | null
  outcome: 'Queued' | 'Skipped' | 'Error'
  message?: string | null
  errors: Record<string, string[]>
}

export type BulkPublishResponse = { queued: number; skipped: number; failed: number; items: BulkPublishResultItem[] }

export type BulkDeleteListingsResponse = { deleted: number; skipped: number }

export type ListingTemplate = {
  id: string
  teamId: string
  channel: 'Dropship' | 'Pod'
  podKind: string
  name: string
  titlePattern: string
  descriptionPattern: string
  marketplaceId: string
  defaultCategoryId?: string | null
  aspects: { name: string; value: string }[]
  isActive: boolean
  updatedAt: string
}

// ---- Phase 6: Tài chính (settlement + P&L + độ phủ) ----

export type SettlementSummary = {
  payoutTotal: number
  payoutCount: number
  settledFeeTotal: number
  settledOrders: number
  unmatchedCount: number
  currency: string
  /** Khoản eBay thu/trả ở cấp cửa hàng (phí thuê shop, điều chỉnh…) — không thuộc đơn nào */
  storeChargeTotal: number
  storeChargeCount: number
}

export type PayoutRow = {
  id: string
  ebayAccountId: string
  storeName: string
  externalPayoutId: string
  amount: number
  currency: string
  status: string
  payoutDate: string
  transactionCount: number
}

export type SettlementTx = {
  id: string
  ebayAccountId: string
  storeName: string
  externalTransactionId: string
  externalOrderId?: string | null
  orderId?: string | null
  orderEbayId?: string | null
  transactionType: string
  amount: number
  feeAmount?: number | null
  currency: string
  transactionDate: string
  memo?: string | null
  matchStatus: 'Unmatched' | 'Matched' | 'ManualMatched' | 'Ignored'
}

export type PnlRow = {
  key: string
  label: string
  unassigned: boolean
  orders: number
  revenue: number
  settledFees: number
  cogs: number
  shippingCost: number
  storeCharges: number
  netProfit: number
  marginPct?: number | null
}

export type PnlReport = {
  coverage: { orders: number; withCogs: number; withSettledFee: number; cogsPct: number; feePct: number }
  /** Strip tổng (UI-13) - backend cộng từ rows, biên qua FinanceMath */
  totals: { orders: number; revenue: number; cogs: number; settledFees: number; shippingCost: number; storeCharges: number; netProfit: number; marginPct?: number | null }
  rows: PnlRow[]
  currencies: string[]
  mixedCurrencies: boolean
}

export type AnalyticsCoverage = {
  orders: number
  withCogs: number
  withSettledFee: number
  cogsPct: number
  feePct: number
}

export type AnalyticsOverview = {
  days: number
  currencies: string[]
  mixedCurrencies: boolean
  cards: { revenue: number; netProfit: number; orders: number; netReceived: number }
  coverage: AnalyticsCoverage
  daily: { date: string; orders: number; revenue: number; profit: number }[]
}

export type AnalyticsTopProduct = {
  itemId?: string | null
  imageUrl?: string | null
  title: string
  sku?: string | null
  orders: number
  revenue: number
  netReceived: number
}

export type AnalyticsTopProducts = {
  days: number
  currencies: string[]
  mixedCurrencies: boolean
  items: AnalyticsTopProduct[]
}

export type AnalyticsRegion = {
  stateCode?: string | null
  stateName: string
  orders: number
  revenue: number
}

export type AnalyticsRegions = {
  days: number
  currencies: string[]
  mixedCurrencies: boolean
  items: AnalyticsRegion[]
}

export type BalanceStore = {
  ebayAccountId: string
  storeName: string
  paidOut: number
  processing: number
  holdAmount: number
  holdOrders: number
  lastPayoutDate?: string | null
  totalFunds?: number | null
  availableFunds?: number | null
  processingFunds?: number | null
  onHoldFunds?: number | null
  fundsCurrency?: string | null
  fundsSyncedAt?: string | null
}

export type BalanceReport = {
  currencies: string[]
  mixedCurrencies: boolean
  paidOut: number
  processing: number
  holdAmount: number
  holdOrders: number
  stores: BalanceStore[]
}

export type CogsMissingRow = {
  sku: string
  title: string
  productId?: string | null
  channel?: string | null
  revenue: number
  orders: number
}

export type CogsCoverage = {
  orders: number
  withCogs: number
  pct: number
  missing: CogsMissingRow[]
}

export type FinanceSyncResult = {
  payouts: number
  transactions: number
  matched: number
}

export type ListingVariantSuggestion = {
  title: string
  description: string
  source: 'ai' | 'heuristic'
  seed?: number
  titleDiffPercent: number
  descriptionDiffPercent: number
  usedTitles: string[]
  warnings: string[]
  label: string
}

export type PagedResult<T> = { items: T[]; total: number; page: number; pageSize: number }
export type BulkJobQueued = { jobId: string; kind: 'SuggestCategory' | 'MapAspects' | 'Reprocess'; status: 'Queued' | 'Running' | 'Done' | 'Failed'; total: number }
export type BulkJobItem = { productId: string; sku: string; outcome: 'Changed' | 'Skipped' | 'NeedsManual' | 'Failed'; before?: string | null; after?: string | null; message?: string | null }
export type BulkJob = BulkJobQueued & {
  processed: number; changed: number; skipped: number; failed: number; needsManual: number
  requestedByName: string; createdAt: string; startedAt?: string | null; finishedAt?: string | null
  items: BulkJobItem[]; error?: string | null
}
