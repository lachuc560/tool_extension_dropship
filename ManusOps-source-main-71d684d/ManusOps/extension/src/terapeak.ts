// Tra Terapeak (eBay Seller Hub → Research) cho việc "terapeak" của ManusOps.
// Truy vấn UnifiedSearch NGUYÊN VĂN như trang Seller Hub gửi (chụp 2026-10-11) — eBay chỉ nhận đúng văn bản truy vấn của trang
// (sửa/rút gọn là 502), chỉ được đổi biến. Cùng truy vấn với /api/agent/guide của máy chủ.

export const TERAPEAK_QUERY = "query UnifiedSearch(\n  $terapeakResearchInput: TerapeakResearchInput!,\n  $terapeakListingInput: TerapeakListingInput!,\n  $activeResearchInput: ActiveListingsResearchInput!,\n  $activeSearchInput: SearchListingsInput!,\n  $includeSoldAggregates: Boolean!,\n  $includeActiveListingCount: Boolean!,\n  $includeActiveAggregates: Boolean!,\n  $includeSoldSearchResults: Boolean!,\n  $includeActiveSearchResults: Boolean!,\n  $includeActiveSearch: Boolean!\n) {\n  terapeakResearch(input: $terapeakResearchInput) @include(if: $includeSoldAggregates) {\n    summary {\n      dataQuality {\n        resultsTruncated {\n          truncationLimit\n        }\n      }\n      soldPrice {\n        avgPrice { amount currency }\n        percentage\n        priorAvgPrice { amount currency }\n      }\n      priceRange {\n        minPrice { amount currency }\n        maxPrice { amount currency }\n      }\n      avgShipping { amount currency }\n      freeShippingPercent\n      itemSoldCount\n      unsoldListingsCount\n      soldListingsCount\n      sellerCount\n      totalRevenue { amount currency }\n    }\n  }\n  activeListingsResearch(input: $activeResearchInput) @include(if: $includeActiveListingCount) {\n    summary {\n      uniqueListingCount\n    }\n  }\n  soldSearchResults: terapeakResearch(input: $terapeakResearchInput) @include(if: $includeSoldSearchResults) {\n    listingMetrics(input: $terapeakListingInput) {\n      nextPageAvailable\n      listings {\n        bidCount\n        buyingFormat\n        itemSoldCount\n        itemOnHold\n        lastSoldDateTime\n        listing {\n          id\n          title\n          image { url }\n        }\n        listingReference {\n          listing {\n            listingLifecycle {\n              actualEndAt\n            }\n          }\n        }\n        avgSoldPrice { amount currency }\n        avgShipping { amount currency }\n        totalSales { amount currency }\n        freeShippingPercent\n        emsShippingPercent\n      }\n    }\n  }\n  activeTabAggregates: activeListingsResearch(input: $activeResearchInput) @include(if: $includeActiveAggregates) {\n    summary {\n      listingCount\n      uniqueListingCount\n      averageListingPrice { amount currency }\n      averageShippingPrice { amount currency }\n      freeShippingPercentage\n      promotedListingsPercentage\n    }\n  }\n  activeSearchResults: searchListings(listingInput: $activeSearchInput) @include(if: $includeActiveSearch) {\n    searchListingsMetrics @include(if: $includeActiveAggregates) {\n      itemsPriceRange {\n        minPrice {\n          converted { value currency }\n        }\n        maxPrice {\n          converted { value currency }\n        }\n      }\n    }\n    diagnostic @include(if: $includeActiveSearchResults) {\n      key\n      message\n    }\n    paginationOutput @include(if: $includeActiveSearchResults) {\n      nextCursor\n      previousCursor\n    }\n    listings @include(if: $includeActiveSearchResults) {\n      listingId\n      searchIndexData {\n        fullCalculatedShipping {\n          shipCost {\n            amount\n            currency\n          }\n        }\n        zoomGuid\n        title\n        currentPrice { amount currency }\n        buyerFixedShippingCost { amount currency }\n        listingFormat\n        bids\n        watchCount\n        isPromotedListing\n        startTime\n      }\n    }\n  }\n}"

export type TerapeakResult = {
  sold: number
  soldListings: number | null
  unsoldListings: number | null
  sellers: number | null
  averagePrice: number | null
  priceChangePercent: number | null
  averageShipping: number | null
  freeShippingPercent: number | null
  revenue: number | null
  activeListings: number | null
  /** Bảng listing bán chạy 90 ngày của keyword (máy chủ lưu thành sản phẩm trending rồi tự tìm hàng Amazon / Walmart). */
  listings: TerapeakListing[]
}

export type TerapeakListing = { itemId: string; title: string | null; imageUrl: string | null; sold: number; price: number | null }

export class TerapeakError extends Error {
  constructor(public code: 'not_signed_in' | 'bad_response' | 'blocked', message: string) {
    super(message)
  }
}

/** Thân lệnh GraphQL cho một keyword, 90 ngày tính tới bây giờ. */
export function buildTerapeakRequest(keyword: string, now: Date, dayRange = 90) {
  const start = new Date(now.getTime() - dayRange * 86_400_000)
  const input = {
    title: keyword,
    marketplaceId: 'EBAY-US',
    dateTimeRange: { startDateTime: start.toISOString(), endDateTime: now.toISOString() },
    checkoutStatus: ['COMPLETED'],
    refundStatus: ['NO_REFUND'],
    wackoTransaction: false,
  }
  return {
    query: TERAPEAK_QUERY,
    variables: {
      terapeakResearchInput: input,
      terapeakListingInput: { pagination: { limit: 50, offset: 0 } },
      activeResearchInput: { title: keyword },
      activeSearchInput: { limit: 20 },
      includeSoldAggregates: true,
      includeActiveListingCount: true,
      includeActiveAggregates: false,
      includeSoldSearchResults: true,
      includeActiveSearchResults: false,
      includeActiveSearch: false,
    },
  }
}

const num = (value: unknown): number | null => {
  if (value === null || value === undefined || value === '') return null
  const parsed = Number(value)
  return Number.isFinite(parsed) ? parsed : null
}

/** Đọc phản hồi GraphQL. Trang đăng nhập / HTML / lỗi quyền → TerapeakError để báo agent việc không làm được. */
export function parseTerapeakResponse(status: number, text: string): TerapeakResult {
  if (status === 401 || status === 403) throw new TerapeakError('not_signed_in', 'eBay yêu cầu đăng nhập lại (Seller Hub).')
  if (status === 429) throw new TerapeakError('blocked', 'eBay đang giới hạn tốc độ tra Terapeak.')
  const trimmed = text.trimStart()
  if (!trimmed.startsWith('{')) {
    throw new TerapeakError(/signin|sign in|đăng nhập/i.test(text) ? 'not_signed_in' : 'bad_response', 'eBay không trả dữ liệu Terapeak (có thể đã đăng xuất hoặc đang bị kiểm tra).')
  }
  let json: { data?: Record<string, unknown>; errors?: { message?: string }[] }
  try {
    json = JSON.parse(trimmed)
  } catch {
    throw new TerapeakError('bad_response', 'Phản hồi Terapeak không đọc được.')
  }
  const summary = (json.data?.terapeakResearch as { summary?: Record<string, unknown> } | null | undefined)?.summary
  if (!summary) {
    const message = json.errors?.[0]?.message ?? 'Terapeak không có phần tóm tắt.'
    throw new TerapeakError(/auth|login|sign/i.test(message) ? 'not_signed_in' : 'bad_response', `Terapeak báo lỗi: ${message}`)
  }
  const sold = num(summary.itemSoldCount)
  if (sold === null) throw new TerapeakError('bad_response', 'Terapeak không có số đã bán.')
  const price = summary.soldPrice as { avgPrice?: { amount?: unknown }; percentage?: unknown } | undefined
  const active = (json.data?.activeListingsResearch as { summary?: { uniqueListingCount?: unknown } } | null | undefined)?.summary
  return {
    sold,
    soldListings: num(summary.soldListingsCount),
    unsoldListings: num(summary.unsoldListingsCount),
    sellers: num(summary.sellerCount),
    averagePrice: num(price?.avgPrice?.amount),
    priceChangePercent: num(price?.percentage),
    averageShipping: num((summary.avgShipping as { amount?: unknown } | undefined)?.amount),
    freeShippingPercent: num(summary.freeShippingPercent),
    revenue: num((summary.totalRevenue as { amount?: unknown } | undefined)?.amount),
    activeListings: num(active?.uniqueListingCount),
    listings: soldListings(json.data?.soldSearchResults),
  }
}

type RawListing = { itemSoldCount?: unknown; listing?: { id?: unknown; title?: unknown; image?: { url?: unknown } | null } | null; avgSoldPrice?: { amount?: unknown } | null }

function soldListings(section: unknown): TerapeakListing[] {
  const rows = (section as { listingMetrics?: { listings?: RawListing[] | null } | null } | null | undefined)?.listingMetrics?.listings
  if (!Array.isArray(rows)) return []
  const out: TerapeakListing[] = []
  for (const row of rows) {
    const id = typeof row?.listing?.id === 'string' ? row.listing.id : null
    const sold = num(row?.itemSoldCount)
    if (!id || !/^\d{6,20}$/.test(id) || sold === null) continue
    out.push({
      itemId: id,
      title: typeof row.listing?.title === 'string' ? row.listing.title : null,
      imageUrl: typeof row.listing?.image?.url === 'string' ? row.listing.image.url : null,
      sold,
      price: num(row.avgSoldPrice?.amount),
    })
  }
  return out
}
