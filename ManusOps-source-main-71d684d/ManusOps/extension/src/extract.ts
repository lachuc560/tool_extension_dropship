export type ExtractedProduct = {
  source: 'AliExpress' | 'Amazon' | 'Walmart' | 'Zoro' | 'Staples' | 'Etsy' | 'Ebay' | 'Website'
  sourceProductId: string
  sourceUrl: string
  title: string
  description?: string
  price: number
  currency: string
  images: string[]
  variants?: unknown
  itemSpecifics: Record<string, string>
  raw?: unknown
}

export const EXTRACTOR_VERSION = '0.9.2'

type VariantGroup = { name: string; values: string[] }
type Money = { price: number; currency: string }
type Json = Record<string, unknown>

function sourceFromHost(host: string): ExtractedProduct['source'] | null {
  const h = host.toLowerCase().replace(/\.$/, '')
  if (/(^|\.)aliexpress\.[a-z.]+$/.test(h)) return 'AliExpress'
  if (/(^|\.)amazon\.[a-z.]+$/.test(h)) return 'Amazon'
  if (/(^|\.)walmart\.[a-z.]+$/.test(h)) return 'Walmart'
  if (/(^|\.)zoro\.[a-z.]+$/.test(h)) return 'Zoro'
  if (/(^|\.)staples\.[a-z.]+$/.test(h)) return 'Staples'
  if (/(^|\.)etsy\.[a-z.]+$/.test(h)) return 'Etsy'
  if (/(^|\.)ebay\.[a-z.]+$/.test(h)) return 'Ebay'
  return null
}

// Trang Shopify/WooCommerce bất kỳ — nhận diện bằng dấu vết platform hoặc dữ liệu Product chuẩn.
function looksLikeGenericProductPage(hasJsonLd: boolean): boolean {
  if (hasJsonLd) return true
  if (meta('og:type').toLowerCase() === 'product') return true
  if (document.querySelector('link[href*="cdn.shopify.com"], script[src*="cdn.shopify.com"]') && /\/products\//.test(location.pathname)) return true
  if (document.body.classList.contains('single-product') || document.querySelector('.woocommerce-product-gallery')) return true
  return false
}

function jsonLdProducts(): Json[] {
  return [...document.querySelectorAll('script[type="application/ld+json"]')]
    .flatMap((node) => {
      try {
        const parsed = JSON.parse(node.textContent || 'null')
        return Array.isArray(parsed) ? parsed : [parsed]
      } catch {
        return []
      }
    })
    .flatMap((item) => {
      if (!item || typeof item !== 'object') return []
      const graph = (item as { '@graph'?: unknown })['@graph']
      if (Array.isArray(graph)) return graph as Json[]
      return [item as Json]
    })
    .filter((item) => {
      const type = item['@type']
      const text = Array.isArray(type) ? type.join(',') : String(type ?? '')
      // "Product" và "ProductGroup" (Shopify có biến thể) đều là trang sản phẩm.
      return text.toLowerCase().includes('product')
    })
}

function textContent(selector: string): string {
  return document.querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim() || ''
}

// Phần tử đầu tiên KHÔNG rỗng — Amazon để một `.a-offscreen` trống trước ô giá thật.
function firstText(selector: string): string {
  for (const node of document.querySelectorAll(selector)) {
    const text = node.textContent?.replace(/\s+/g, ' ').trim() || ''
    if (text) return text
  }
  return ''
}

function meta(name: string): string {
  return document.querySelector(`meta[property="${name}"], meta[name="${name}"]`)?.getAttribute('content') || ''
}

// Nhận diện tiền tệ từ ký hiệu/mã trên trang. "$" trần là USD; "C $"/"CA$" là CAD, "AU $" là AUD.
// Amazon/Etsy/AliExpress quy đổi giá theo IP người xem (ở VN thành VND/₫) — phải nhận ra để không lưu
// 1.173.262 "USD" làm giá vốn; popup sẽ cảnh báo khi tiền tệ khác USD.
export function detectCurrency(value: string): string | null {
  const v = value.toUpperCase()
  const code = (name: string) => new RegExp(`(^|[^A-Z])${name}(?![A-Z])`).test(v)
  if (/₫/.test(v) || code('VND')) return 'VND'
  if (/(^|[^A-Z])(CA|C)\s?\$/.test(v) || code('CAD')) return 'CAD'
  if (/(^|[^A-Z])(AU|A)\s?\$/.test(v) || code('AUD')) return 'AUD'
  if (/(^|[^A-Z])NZ\s?\$/.test(v) || code('NZD')) return 'NZD'
  if (/(^|[^A-Z])MX\s?\$/.test(v) || code('MXN')) return 'MXN'
  if (/(^|[^A-Z])US\s?\$|\$/.test(v) || code('USD')) return 'USD'
  if (/€/.test(v) || code('EUR')) return 'EUR'
  if (/£/.test(v) || code('GBP')) return 'GBP'
  if (/¥/.test(v) || code('JPY')) return 'JPY'
  if (/₹/.test(v) || code('INR')) return 'INR'
  if (/₩/.test(v) || code('KRW')) return 'KRW'
  const iso = v.match(/(?:^|[^A-Z])(CHF|SEK|NOK|DKK|PLN|CZK|HUF|SGD|HKD|TWD|THB|MYR|PHP|IDR|BRL|ZAR|TRY|ILS|AED|SAR)(?![A-Z])/)
  return iso?.[1] ?? null
}

export function parsePrice(value: unknown): Money | null {
  if (typeof value === 'number' && value > 0) return { price: value, currency: 'USD' }
  if (typeof value === 'string') {
    // Khoảng giá ("$10 - $15") hoặc hai số → không đoán, để bước sau xử lý.
    const numbers = value.replace(/,/g, '').match(/\d+(?:\.\d{1,2})?/g) || []
    if (numbers.length !== 1) return null
    const n = Number(numbers[0])
    if (n > 0) {
      return { price: n, currency: detectCurrency(value) ?? 'USD' }
    }
  }
  if (value && typeof value === 'object') {
    const offer = value as Json
    const nested = parsePrice(offer.price ?? offer.lowPrice)
    if (nested) {
      // Etsy để priceCurrency trong priceSpecification[], không ở offer.
      const spec = Array.isArray(offer.priceSpecification) ? (offer.priceSpecification[0] as Json | undefined) : (offer.priceSpecification as Json | undefined)
      const currency = offer.priceCurrency ?? spec?.priceCurrency ?? nested.currency
      return { price: nested.price, currency: String(currency) }
    }
  }
  return null
}

function pushUrl(urls: string[], value: unknown) {
  if (typeof value === 'string' && /^(?:https?:)?\/\//i.test(value)) {
    const absolute = value.startsWith('//') ? `https:${value}` : value
    const clean = absolute.split('?')[0]
    // Ảnh giữ chỗ, pixel theo dõi và poster video Shopify (…thumbnail.0000000000.jpg) không phải ảnh sản phẩm.
    if (/grey-pixel|transparent-pixel|\/spacer\.|\.gif$|\.thumbnail\.\d{6,}\./i.test(clean)) return
    if (clean.startsWith('http')) urls.push(clean.replace(/^http:\/\//i, 'https://'))
  }
  if (value && typeof value === 'object' && !Array.isArray(value)) {
    const record = value as Json
    // schema.org ImageObject: `url`, `contentUrl` (Zoro) hoặc `contentURL` (Etsy).
    pushUrl(urls, record.url ?? record.contentUrl ?? record.contentURL)
  }
  if (Array.isArray(value)) value.forEach((item) => pushUrl(urls, item))
}

/* ---------- Amazon ---------- */

function upgradeAmazonImage(url: string): string {
  return url.replace(/\._[A-Z0-9,_-]+_\./, '.').replace(/\._[A-Z0-9,_-]+$/i, '')
}

function collectAmazonImages(): string[] {
  const urls: string[] = []
  const landing = document.querySelector('#landingImage, #imgBlkFront, #main-image') as HTMLImageElement | null
  pushUrl(urls, landing?.getAttribute('data-old-hires') || landing?.getAttribute('data-a-hires') || landing?.src)
  // data-a-dynamic-image = {url: [w, h]} các cỡ của ảnh chính.
  try {
    const dynamic = JSON.parse(landing?.getAttribute('data-a-dynamic-image') || '{}') as Record<string, unknown>
    Object.keys(dynamic).forEach((url) => pushUrl(urls, url))
  } catch {
    /* ignore */
  }
  document.querySelectorAll('#altImages img, #imageBlock img, li.item img').forEach((img) => {
    const el = img as HTMLImageElement
    const src = el.getAttribute('data-old-hires') || el.dataset.oldHires || el.src
    // Thumbnail video không phải ảnh sản phẩm: "PKplay-button" (cũ), "PKdp-play-icon-overlay" (trang sách/2025).
    if (src && !/PK[a-z-]*play|play-icon-overlay|\.SS\d+_PK/i.test(src)) pushUrl(urls, src)
  })
  return urls.map(upgradeAmazonImage)
}

function amazonSpecifics(target: Record<string, string>) {
  document.querySelectorAll('#productOverview_feature_div tr, #poExpander tr, #prodDetails table tr, #productDetails_techSpec_section_1 tr, #productDetails_detailBullets_sections1 tr').forEach((row) => {
    const cells = [...row.querySelectorAll(':scope > th, :scope > td')]
    if (cells.length >= 2) addSpecific(target, cells[0].textContent, cells.slice(1).map((cell) => cell.textContent).join(' '))
  })
  document.querySelectorAll('#detailBullets_feature_div li, #detailBulletsWrapper_feature_div li').forEach((item) => {
    const spans = [...item.querySelectorAll('span > span')]
    if (spans.length >= 2) addSpecific(target, spans[0].textContent?.replace(/[\u200e\u200f:]/g, ''), spans[1].textContent)
  })
  // Trang quần áo 2024+ ("Product facts"): Fabric type / Care instructions / Origin / Closure type nằm trong
  // #productFactsDesktopExpander dạng hai cột, không có #productOverview_feature_div.
  document.querySelectorAll('#productFactsDesktopExpander .product-facts-detail').forEach((row) => {
    addSpecific(target, row.querySelector('.a-col-left')?.textContent, row.querySelector('.a-col-right')?.textContent)
  })
}

function amazonVariants(): VariantGroup[] | undefined {
  const groups: VariantGroup[] = []
  // Twister kiểu cũ: #variation_color_name > .a-form-label + li img[alt]
  document.querySelectorAll('#twister [id^="variation_"]').forEach((dimension) => {
    const name = dimension.querySelector('.a-form-label')?.textContent?.replace(/[:：]\s*$/, '').trim()
    const values = [...dimension.querySelectorAll('li')]
      .map((li) => li.querySelector('img')?.getAttribute('alt') || li.querySelector('.a-button-text, .swatch-title-text')?.textContent || li.getAttribute('title')?.replace(/^Click to select\s*/i, '') || '')
      .map((v) => v.replace(/\s+/g, ' ').trim())
      .filter(Boolean)
    if (name && values.length > 0) groups.push({ name, values: [...new Set(values)].slice(0, 100) })
  })
  // Inline twister (2024+): mỗi chiều là một row, chỉ chiều đang mở mới có danh sách giá trị đầy đủ.
  document.querySelectorAll('[id^="inline-twister-row-"]').forEach((row) => {
    const name = row.querySelector('[id^="inline-twister-dim-title-"]')?.textContent?.split(/[:：]/)[0]?.replace(/\s+/g, ' ').trim()
    if (!name || groups.some((g) => g.name === name)) return
    const values = [...row.querySelectorAll('li')]
      .map((li) => li.querySelector('img')?.getAttribute('alt') || li.querySelector('.swatch-title-text-display, .swatch-title-text')?.textContent || '')
      .map((v) => v.replace(/\s+/g, ' ').trim())
      .filter(Boolean)
    const selected = row.querySelector('[id^="inline-twister-expanded-dimension-text-"]')?.textContent?.replace(/\s+/g, ' ').trim()
    const all = values.length > 0 ? values : selected ? [selected] : []
    if (all.length > 0) groups.push({ name, values: [...new Set(all)].slice(0, 100) })
  })
  return groups.length ? groups : undefined
}

/* ---------- AliExpress ---------- */

// Thumbnail dạng "…fk.jpg_220x220q75.jpg_.avif" → ảnh gốc "…fk.jpg".
function upgradeAliImage(url: string): string {
  return url.replace(/_\d+x\d+(?:q\d+)?(?:\.(?:jpg|jpeg|png|webp))?_?(?:\.(?:avif|webp))?$/i, '')
}

function collectAliExpressImages(): string[] {
  const urls: string[] = []
  document.querySelectorAll('img').forEach((img) => {
    const src = img.currentSrc || img.src
    if (/alicdn\.com|ae-pic|aliexpress-media\.com/i.test(src) && (img.naturalWidth >= 120 || img.closest('[class*="slider"], [class*="image-view"], [class*="magnifier"]'))) pushUrl(urls, src)
  })
  document.querySelectorAll('script:not([src])').forEach((script) => {
    const json = script.textContent || ''
    if (!json.includes('imagePathList')) return
    const matches = json.match(/https?:(?:\\\/\\\/|\/\/)[^"'\\\s]+(?:alicdn\.com|aliexpress-media\.com)[^"'\\\s]+/g) || []
    matches.forEach((m) => pushUrl(urls, m.replace(/\\\//g, '/')))
  })
  return urls.map(upgradeAliImage)
}

function aliExpressVariants(): VariantGroup[] | undefined {
  const groups: VariantGroup[] = []
  document.querySelectorAll('[class*="sku-item--title"], [class*="sku-item-title"]').forEach((title) => {
    const name = (title.textContent || '').split(/[:：]/)[0].replace(/\s+/g, ' ').trim()
    const block = title.parentElement
    if (!name || !block) return
    const values = [...block.querySelectorAll('img[alt], [class*="sku-item--text"], [class*="sku-item-text"], [class*="sku-item--skus"] > div, [class*="sku-item--skus"] > span')]
      .map((node) => (node.getAttribute('alt') || node.textContent || '').replace(/\s+/g, ' ').trim())
      .filter((v) => v && v.length <= 80)
    if (values.length > 0) groups.push({ name, values: [...new Set(values)].slice(0, 100) })
  })
  return groups.length ? groups : undefined
}

function aliExpressSpecifics(target: Record<string, string>) {
  document.querySelectorAll('[class*="specification--prop"], [class*="specification--property"], [class*="specification-item"]').forEach((row) => {
    const name = row.querySelector('[class*="specification--title"], [class*="specification-title"]')?.textContent
    const value = row.querySelector('[class*="specification--desc"], [class*="specification-desc"]')?.textContent
    if (name && value) addSpecific(target, name, value)
    else {
      const pieces = [...row.querySelectorAll(':scope > span, :scope > div')]
        .map((node) => node.textContent?.replace(/\s+/g, ' ').trim() || '')
        .filter(Boolean)
      if (pieces.length >= 2) addSpecific(target, pieces[0], pieces.slice(1).join(' '))
    }
  })
}

/* ---------- Walmart ---------- */

type WalmartData = {
  product?: Json & {
    name?: string
    usItemId?: string
    brand?: string
    upc?: string
    model?: string
    manufacturerProductId?: string
    priceInfo?: { currentPrice?: { price?: number; currencyUnit?: string } }
    imageInfo?: { allImages?: { url?: string }[] }
    variantCriteria?: { name?: string; variantList?: { name?: string }[] }[]
  }
  idml?: Json & {
    shortDescription?: string
    longDescription?: string
    specifications?: { name?: string; value?: string }[]
  }
}

// Walmart không có Product JSON-LD; dữ liệu trang nằm trong #__NEXT_DATA__ (Next.js).
function walmartData(root: ParentNode = document): WalmartData | null {
  try {
    const raw = root.querySelector('#__NEXT_DATA__')?.textContent
    if (!raw) return null
    const parsed = JSON.parse(raw) as { props?: { pageProps?: { initialData?: { data?: WalmartData } } } }
    return parsed.props?.pageProps?.initialData?.data ?? null
  } catch {
    return null
  }
}

export const WALMART_RELOAD_MESSAGE = 'Walmart chưa tải dữ liệu của sản phẩm này (thường do mở từ trang tìm kiếm). Bấm F5 để tải lại trang rồi bấm Đọc lại trong popup.'

// Mở sản phẩm từ trang tìm kiếm, Walmart chuyển trang kiểu SPA nên thẻ #__NEXT_DATA__ vẫn là dữ liệu trang cũ
// (trang tìm kiếm hoặc sản phẩm trước). Nhập tiếp khi đó sẽ ra mô tả quảng cáo, 0 thuộc tính và ảnh icon — phải nhận ra.
function isWalmartDataForCurrentItem(data: WalmartData | null): data is WalmartData {
  if (!data?.product) return false
  const urlId = location.pathname.match(/\/(\d{5,})(?:\/|$)/)?.[1]
  const dataId = data.product.usItemId ? String(data.product.usItemId) : ''
  return !urlId || !dataId || dataId === urlId
}

async function fetchCurrentPageHtml(href: string): Promise<string> {
  // Content script cùng origin với trang nên cookie đã qua kiểm tra bot của nhân viên được gửi kèm.
  const response = await fetch(href, { credentials: 'include', headers: { Accept: 'text/html' } })
  if (!response.ok) throw new Error(`HTTP ${response.status}`)
  return response.text()
}

/** Như extractProduct, nhưng Walmart có #__NEXT_DATA__ cũ thì đọc lại chính URL hiện tại trước khi bỏ cuộc. */
export async function extractProductAsync(fetchHtml: (href: string) => Promise<string> = fetchCurrentPageHtml): Promise<ExtractedProduct> {
  if (sourceFromHost(location.hostname) !== 'Walmart') return extractProduct()
  const current = walmartData()
  if (isWalmartDataForCurrentItem(current)) return extractProduct({ walmart: current })

  let fetched: WalmartData | null = null
  try {
    const html = await fetchHtml(location.href)
    fetched = walmartData(new DOMParser().parseFromString(html, 'text/html'))
  } catch {
    fetched = null
  }
  // Trang kiểm tra bot, lỗi mạng hoặc dữ liệu của sản phẩm khác đều không được nhập — nhờ nhân viên tải lại trang.
  if (!isWalmartDataForCurrentItem(fetched)) throw new Error(WALMART_RELOAD_MESSAGE)
  return extractProduct({ walmart: fetched })
}

function collectWalmartImages(data: WalmartData | null): string[] {
  const urls: string[] = []
  data?.product?.imageInfo?.allImages?.forEach((image) => pushUrl(urls, image.url))
  if (urls.length === 0) {
    document.querySelectorAll('img').forEach((img) => {
      const src = img.currentSrc || img.src
      // /dfw/…svg là icon giao diện của Walmart (spark-icon.svg), không phải ảnh sản phẩm và eBay không nhận svg.
      if (/walmartimages/i.test(src) && !/\.svg(?:$|\?)|\/dfw\//i.test(src) && img.naturalWidth >= 120) pushUrl(urls, src)
    })
  }
  return urls
}

/* ---------- Zoro / Staples ---------- */

function collectZoroImages(): string[] {
  const urls: string[] = []
  document.querySelectorAll('img').forEach((img) => {
    const src = img.currentSrc || img.src
    if (/zoro\.com\/static\/cms\/product|scene7|cloudinary/i.test(src) && img.naturalWidth >= 120) pushUrl(urls, src)
  })
  return urls
}

// Zoro CDN phục vụ cùng một file ở nhiều thư mục cỡ (/thum/, /large/, /full/…); JSON-LD để tên file có dấu cách
// còn DOM đã mã hoá %20 nên không dedupe được. Giữ bản lớn nhất của mỗi file, không tự bịa URL /full/ chưa thấy.
const ZORO_SIZE_RANK: Record<string, number> = { full: 5, large: 4, medium: 3, small: 2, petit: 1, thum: 1, email: 0 }
function dedupeZoroSizes(urls: string[]): string[] {
  const best = new Map<string, { url: string; rank: number }>()
  const order: string[] = []
  urls.forEach((raw) => {
    const url = raw.replace(/ /g, '%20')
    const match = url.match(/\/static\/cms\/product\/([a-z]+)\/([^/]+)$/i)
    if (!match) {
      if (!best.has(url)) { best.set(url, { url, rank: 0 }); order.push(url) }
      return
    }
    const key = `zoro:${match[2].toLowerCase()}`
    const rank = ZORO_SIZE_RANK[match[1].toLowerCase()] ?? 0
    const current = best.get(key)
    if (!current) { best.set(key, { url, rank }); order.push(key) }
    else if (rank > current.rank) best.set(key, { url, rank })
  })
  return order.map((key) => best.get(key)!.url)
}

// Scene7 của Staples trả kích thước theo query; pushUrl đã bỏ query nên gắn lại cỡ lớn.
function upgradeStaplesImage(url: string): string {
  return /staples-3p\.com\/s7\/is\/image\//i.test(url) ? `${url.split('?')[0]}?wid=1200&hei=1200` : url
}

function collectStaplesImages(): string[] {
  const urls: string[] = []
  // Chỉ lấy trong gallery — ảnh sản phẩm gợi ý (.standard-tile) cùng host staples-3p.
  document.querySelectorAll('[class*="image-gallery"] img, [class*="imageGallery"] img, [class*="product-image"] img').forEach((img) => {
    const el = img as HTMLImageElement
    const src = el.getAttribute('data-zoom') || el.getAttribute('data-src') || el.currentSrc || el.src
    // Khối product-image của Staples có lúc chứa logo/banner khuyến mãi (home-banners/…logo2.png) — không phải ảnh sản phẩm.
    if (src && !/logo|banner|\/dfw\//i.test(src)) pushUrl(urls, src)
  })
  return urls
}

/* ---------- Etsy / eBay / Website ---------- */

function upgradeEtsyImage(url: string): string {
  return url.replace(/il_(?:\d+x\d+|\d+xN)\./, 'il_fullxfull.')
}

function collectEtsyImages(): string[] {
  const urls: string[] = []
  // Ảnh carousel lazy-load có naturalWidth=0 nhưng src là ảnh listing thật — lấy thẳng.
  document.querySelectorAll('.image-carousel-container img, ul.carousel-pane-list img, [data-carousel-pane] img').forEach((img) => {
    const el = img as HTMLImageElement
    pushUrl(urls, el.getAttribute('data-src') || el.currentSrc || el.src)
  })
  document.querySelectorAll('img').forEach((img) => {
    const src = img.currentSrc || img.src
    if (/etsystatic\.com\/\d+\/r\/il\//i.test(src) && img.naturalWidth >= 120) pushUrl(urls, src)
  })
  return urls.map(upgradeEtsyImage)
}

function upgradeEbayImage(url: string): string {
  // Đổi cả .webp về .jpg — cùng một ảnh xuất hiện hai đuôi file, không dedupe được.
  return url.replace(/s-l\d+/g, 's-l1600').replace(/\.webp$/i, '.jpg')
}

function collectEbayImages(): string[] {
  const urls: string[] = []
  document.querySelectorAll('.ux-image-carousel-item img, .ux-image-grid img, img').forEach((img) => {
    const el = img as HTMLImageElement
    const src = el.getAttribute('data-zoom-src') || el.getAttribute('data-src') || el.currentSrc || el.src
    // Ảnh listing còn dùng đường dẫn /thumbs/images/g/; giữ để nâng kích thước như /images/g/.
    if (src && /ebayimg\.com\/(?:thumbs\/)?images\/g\//i.test(src) && (el.naturalWidth >= 120 || /data-zoom-src|s-l\d{3,}/.test(src))) {
      pushUrl(urls, src)
    }
  })
  return urls.map(upgradeEbayImage)
}

function upgradeShopifyImage(url: string): string {
  return url.replace(/_(?:\d+x\d*|x\d+|pico|icon|thumb|small|compact|medium|large|grande|master)(?=\.(?:jpe?g|png|webp|gif))/i, '')
}

// Ảnh nằm trong thẻ <a> trỏ sang trang sản phẩm khác là ô gợi ý ("You may also like"), không phải ảnh của sản phẩm này.
function isOtherProductTile(img: Element): boolean {
  const link = img.closest('a[href]')
  if (!link) return false
  try {
    const target = new URL(link.getAttribute('href') || '', location.origin)
    const here = location.pathname.replace(/\/$/, '')
    return /\/products?\/|\/itm\/|\/dp\/|\/ip\/|\/listing\//i.test(target.pathname) && target.pathname.replace(/\/$/, '') !== here
  } catch {
    return false
  }
}

function collectWebsiteImages(): string[] {
  const urls: string[] = []
  document.querySelectorAll('.woocommerce-product-gallery__image img, .product__media img, .product-gallery img, [data-product-media-type-image] img').forEach((img) => {
    const el = img as HTMLImageElement
    pushUrl(urls, el.getAttribute('data-large_image') || el.getAttribute('data-src') || el.currentSrc || el.src)
  })
  document.querySelectorAll('img').forEach((img) => {
    const src = img.currentSrc || img.src
    // Shopify có thể phục vụ CDN qua domain của shop: /cdn/shop/files/ hoặc /cdn/shop/products/
    if (/cdn\.shopify\.com|\/cdn\/shop\/(?:files|products)\/|\/wp-content\/uploads\//i.test(src) && img.naturalWidth >= 160 && !isOtherProductTile(img)) pushUrl(urls, src)
  })
  return urls.map(upgradeShopifyImage)
}

function collectImages(source: ExtractedProduct['source'], fromLd: unknown, walmart: WalmartData | null): string[] {
  const urls: string[] = []
  pushUrl(urls, fromLd)
  document.querySelectorAll('meta[property="og:image"]').forEach((el) => pushUrl(urls, el.getAttribute('content')))
  if (source === 'Amazon') urls.push(...collectAmazonImages())
  if (source === 'AliExpress') urls.push(...collectAliExpressImages())
  if (source === 'Zoro') urls.push(...collectZoroImages())
  if (source === 'Walmart') urls.push(...collectWalmartImages(walmart))
  if (source === 'Staples') urls.push(...collectStaplesImages())
  if (source === 'Etsy') urls.push(...collectEtsyImages())
  if (source === 'Ebay') urls.push(...collectEbayImages())
  if (source === 'Website') urls.push(...collectWebsiteImages())
  // Quét ảnh chung toàn trang chỉ khi các nguồn tin cậy (JSON-LD/OG/collector theo site) cho quá ít ảnh;
  // nếu không, ảnh sản phẩm gợi ý/banner sẽ chiếm hết 12 slot và bị đẩy lên Cloudflare/eBay.
  if (new Set(urls).size < 4) {
    document.querySelectorAll('img').forEach((img) => {
      const src = img.currentSrc || img.src
      // Banner cookie/consent (OneTrust #onetrust-consent-sdk) chứa logo site cỡ lớn — không phải ảnh sản phẩm.
      if (src.startsWith('https://') && img.naturalWidth >= 400 && !isOtherProductTile(img) && !img.closest('nav, header, footer, aside, [class*="recommend"], [class*="related"], [class*="carousel-recs"], [id*="sponsored"], [class*="standard-tile"], [id*="onetrust"], [id*="cookie"], [class*="cookie"], [class*="consent"]')) {
        pushUrl(urls, src)
      }
    })
  }
  // Nâng size cả URL đến từ JSON-LD/OG trước khi dedupe — không thì cùng một ảnh
  // xuất hiện 3 kích cỡ và chiếm hết 12 slot.
  const normalized = urls.map((u) => {
    if (source === 'Etsy') return upgradeEtsyImage(u)
    if (source === 'Ebay') return upgradeEbayImage(u)
    if (source === 'Website') return upgradeShopifyImage(u)
    if (source === 'Amazon') return upgradeAmazonImage(u)
    if (source === 'AliExpress') return upgradeAliImage(u)
    return u
  })
  let unique = [...new Set(normalized.filter((u) => u.startsWith('https://')))]
  if (source === 'Zoro') unique = dedupeZoroSizes(unique)
  // Staples: og:image của trang là logo (home-banners/…logo2.png) nên lọc logo/banner trên cả danh sách,
  // rồi gắn cỡ lớn sau khi dedupe (dedupe theo URL không query).
  if (source === 'Staples') unique = unique.filter((u) => !/logo|banner|\/dfw\//i.test(u)).map(upgradeStaplesImage)
  return unique.slice(0, 12)
}

/* ---------- Source product id ---------- */

function amazonAsin(): string {
  return location.pathname.match(/\/(?:dp|gp\/product)\/([A-Z0-9]{10})/i)?.[1]
    || document.querySelector('#ASIN, input[name="ASIN"]')?.getAttribute('value')
    || document.querySelector('[data-asin]')?.getAttribute('data-asin')
    || ''
}

function aliItemId(): string {
  return location.pathname.match(/\/item\/(\d+)/)?.[1]
    || new URLSearchParams(location.search).get('itemId')
    || ''
}

function zoroId(): string {
  return location.pathname.match(/\/i\/(G\d+)/i)?.[1]
    || location.pathname.match(/\/(\d{4,})(?:\/|$)/)?.[1]
    || textContent('[data-za="product-sku"]').replace(/^Zoro\s*#\s*/i, '')
    || ''
}

function walmartId(data: WalmartData | null): string {
  return data?.product?.usItemId
    || location.pathname.match(/\/(\d{5,})(?:\/|$)/)?.[1]
    || new URLSearchParams(location.search).get('itemId')
    || ''
}

function staplesId(): string {
  return location.pathname.match(/\/product[_-](\d+)/i)?.[1]
    || new URLSearchParams(location.search).get('productId')
    || textContent('[data-product-id], [itemprop="sku"]')
    || location.pathname.match(/\/(\d{5,})(?:\/|$)/)?.[1]
    || ''
}

function etsyListingId(): string {
  return location.pathname.match(/\/listing\/(\d+)/)?.[1] || ''
}

function ebayItemId(): string {
  return location.pathname.match(/\/itm\/(?:[^/]+\/)?(\d{9,})/)?.[1]
    || new URLSearchParams(location.search).get('item')
    || ''
}

// Luôn prefix domain: hai website khác nhau có thể trùng SKU/handle,
// mà unique key phía server chỉ là (Team, Source, SourceProductId, Channel).
function websiteId(sku: string): string {
  const handle = sku
    || location.pathname.match(/\/products?\/([^/?#]+)/i)?.[1]
    || location.pathname.split('/').filter(Boolean).at(-1)
    || 'trang-chu'
  const host = location.hostname.replace(/^www\./i, '')
  return `${host}:${handle}`.slice(0, 120)
}

function canonicalSourceProductId(source: ExtractedProduct['source'], sku: string, walmart: WalmartData | null): string {
  if (source === 'Website') return websiteId(sku)
  if (source === 'Amazon') return amazonAsin() || sku
  if (source === 'AliExpress') return aliItemId() || sku
  if (source === 'Zoro') return zoroId() || sku
  if (source === 'Walmart') return walmartId(walmart) || sku
  if (source === 'Staples') return staplesId() || sku
  if (source === 'Etsy') return etsyListingId() || sku
  if (source === 'Ebay') return ebayItemId() || sku
  return sku
}

/* ---------- Variants ---------- */

function etsyVariants(): VariantGroup[] | undefined {
  const groups = [...document.querySelectorAll('select[id^="variation-selector"]')]
    .map((sel) => ({
      name: document.querySelector(`label[for="${sel.id}"]`)?.textContent?.replace(/\s+/g, ' ').trim()
        || sel.getAttribute('aria-label')?.trim()
        || sel.closest('div')?.querySelector('label')?.textContent?.replace(/\s+/g, ' ').trim()
        || 'Option',
      values: [...sel.querySelectorAll('option')]
        .map((o) => o.textContent?.replace(/\s+/g, ' ').trim() || '')
        // Etsy nối giá vào tên tùy chọn: "White (454,270₫ - 711,846₫)", "M ($12.00)" — bỏ phần giá trong ngoặc.
        .map((v) => v.replace(/\s*\((?=[^)]*\d)[^)]*(?:₫|\$|€|£|¥|\b(?:USD|VND|EUR|GBP|CAD|AUD)\b)[^)]*\)\s*$/i, '').trim())
        .filter((v) => v && !/^(select|chọn)/i.test(v)),
    }))
    .filter((g) => g.values.length > 0)
  return groups.length ? groups : undefined
}

// jsdom (test) không có CSS.escape; trình duyệt thật có.
function cssEscape(value: string): string {
  return typeof CSS !== 'undefined' && typeof CSS.escape === 'function' ? CSS.escape(value) : value.replace(/["\\]/g, '\\$&')
}

// Select không phải biến thể sản phẩm: số lượng, sắp xếp, ngôn ngữ, quốc gia, tiền tệ, phân trang,
// ô chọn danh mục của thanh tìm kiếm (eBay `gh-cat`, Amazon `searchDropdownBox`).
const NON_VARIANT_SELECT = /quantity|qty|sort|per[-_ ]?page|page[-_ ]?size|language|lang\b|currency|country|region|ship[-_ ]?to|zip|postal|search|category|\bcat\b|gh-cat|locale|dropdownbox/i

// eBay 2025: mỗi chiều biến thể là một `.x-sku` với nút `.btn__label` ("Color:") và listbox `[role=option][data-sku-value-name]`;
// `select` native bên trong không có name/label và option rỗng nên bộ thu select chung không thấy gì.
function ebayVariants(): VariantGroup[] | undefined {
  const groups: VariantGroup[] = []
  document.querySelectorAll('.x-sku, .x-msku__box-cont').forEach((box) => {
    const name = box.querySelector('.btn__label, .x-msku__label, label')?.textContent?.replace(/[:：]\s*$/, '').replace(/\s+/g, ' ').trim()
    if (!name || NON_VARIANT_SELECT.test(name)) return
    const values = [...box.querySelectorAll('[role="option"]')]
      .map((option) => option.getAttribute('data-sku-value-name') || option.querySelector('.listbox__value')?.textContent || '')
      .map((value) => value.replace(/\s+/g, ' ').trim())
      .filter((value) => value && !/^select(ed)?$/i.test(value) && !/^select\s*selected$/i.test(value))
    if (values.length > 0) groups.push({ name, values: [...new Set(values)].slice(0, 100) })
  })
  return groups.length ? groups : undefined
}

// Shopify JSON-LD ProductGroup: hasVariant là 80+ Product con; Allbirds chỉ cho url "?size=8", shop khác cho name/size/color.
// Gom thành nhóm {name, values} thay vì đẩy nguyên mảng object (trước đây 83 object chỉ có url về server).
function productGroupVariants(variants: unknown[]): VariantGroup[] | undefined {
  const groups = new Map<string, Set<string>>()
  const add = (name: string, value: unknown) => {
    const text = compact(value)
    if (!name || !text || NON_VARIANT_SELECT.test(name)) return
    const key = name.charAt(0).toUpperCase() + name.slice(1)
    if (!groups.has(key)) groups.set(key, new Set())
    groups.get(key)!.add(text)
  }
  variants.slice(0, 200).forEach((variant) => {
    if (!variant || typeof variant !== 'object') return
    const item = variant as Json
    add('Size', item.size)
    add('Color', item.color)
    add('Material', item.material)
    add('Pattern', item.pattern)
    if (typeof item.url === 'string') {
      try {
        new URL(item.url, location.origin).searchParams.forEach((value, key) => {
          if (!/^(variant|utm_|ref|_)/i.test(key)) add(key.replace(/[-_]+/g, ' '), value)
        })
      } catch { /* url lỗi thì bỏ */ }
    }
  })
  const result = [...groups.entries()]
    .map(([name, values]) => ({ name, values: [...values].slice(0, 100) }))
    .filter((group) => group.values.length > 0)
  return result.length ? result : undefined
}

function collectVariants(ld: Json, source: ExtractedProduct['source'], walmart: WalmartData | null): unknown {
  if (source === 'Etsy') return etsyVariants()
  if (source === 'Ebay') {
    const fromSku = ebayVariants()
    if (fromSku) return fromSku
  }
  if (source === 'Amazon') return amazonVariants()
  if (source === 'AliExpress') return aliExpressVariants()
  if (source === 'Walmart' && walmart?.product?.variantCriteria?.length) {
    const groups = walmart.product.variantCriteria
      .map((criteria) => ({ name: criteria.name || 'Option', values: (criteria.variantList || []).map((v) => v.name || '').filter(Boolean).slice(0, 100) }))
      .filter((g) => g.values.length > 0)
    if (groups.length) return groups
  }
  if (Array.isArray(ld.hasVariant) && ld.hasVariant.length > 0) {
    const grouped = productGroupVariants(ld.hasVariant)
    if (grouped) return grouped
  }
  const groups = [...document.querySelectorAll('select')]
    .filter((select) => !NON_VARIANT_SELECT.test(`${select.id} ${select.name} ${select.getAttribute('aria-label') || ''}`))
    .map((select) => ({
      name: select.getAttribute('aria-label')
        || (select.id ? document.querySelector(`label[for="${cssEscape(select.id)}"]`)?.textContent : null)
        || select.name,
      values: [...select.querySelectorAll('option')]
        .map((option) => option.textContent?.replace(/\s+/g, ' ').trim() || '')
        .filter((value) => value && !/^(select|choose|chọn)/i.test(value)),
    }))
    .filter((group) => group.name && !NON_VARIANT_SELECT.test(group.name) && group.values.length > 1 && group.values.length <= 100)
  return groups.length ? groups.slice(0, 12) : undefined
}

/* ---------- Item specifics ---------- */

function compact(value: unknown): string {
  if (Array.isArray(value)) return value.map(compact).filter(Boolean).join(', ')
  if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') {
    return String(value).replace(/\s+/g, ' ').trim()
  }
  if (value && typeof value === 'object') {
    const record = value as Json
    return compact(record.name ?? record.value ?? record.text ?? record['@id'])
  }
  return ''
}

// Nhãn không phải item specific: thao tác mua, vận chuyển/thanh toán/hoàn trả của eBay, thông tin người bán.
// "Customer Reviews"/"Best Sellers Rank" nằm trong detail bullets của Amazon nhưng là số liệu bán hàng, không phải thuộc tính sản phẩm.
const NON_SPECIFIC_NAME = /^(add to|buy now|quantity|qty|shipping|shipping cost|returns?|payments?|delivery|import charges|located in|item location|sold by|ships from|seller|seller notes|estimated|ship to|feedback|availability|price|sale price|see all|customer reviews|best sellers rank|list price|item price|estimated total|you save|next day delivery)$/i
const NON_SPECIFIC_VALUE = /opens in a new window|see details|learn more|estimated between|amount confirmed at checkout/i

function addSpecific(target: Record<string, string>, rawName: unknown, rawValue: unknown) {
  const name = compact(rawName).replace(/[:：]\s*$/, '').slice(0, 100)
  let value = compact(rawValue).slice(0, 400)
  // schema.org enum ("https://schema.org/NewCondition") → "NewCondition".
  value = value.replace(/^https?:\/\/schema\.org\//i, '')
  if (!name || !value || name.length < 2 || target[name]) return
  if (NON_SPECIFIC_NAME.test(name) || NON_SPECIFIC_VALUE.test(value)) return
  target[name] = value
}

function specificationRows(value: unknown): { name: unknown; value: unknown }[] {
  // Staples: { productAttributes: [{name, value}] }; Walmart idml: [{name, value}]; JSON-LD additionalProperty: [{name, value}].
  const list = Array.isArray(value) ? value : value && typeof value === 'object' ? Object.values(value as Json).find(Array.isArray) : null
  if (!Array.isArray(list)) return []
  return list.flatMap((item) => {
    if (!item || typeof item !== 'object') return []
    const record = item as Json
    const name = record.name ?? record.propertyID ?? record.attributeName ?? record.label ?? record.key
    const val = record.value ?? record.valueReference ?? record.attributeValue ?? record.values
    return name !== undefined && val !== undefined ? [{ name, value: val }] : []
  })
}

function collectItemSpecifics(source: ExtractedProduct['source'], ld: Json, walmart: WalmartData | null): Record<string, string> {
  const result: Record<string, string> = {}
  addSpecific(result, 'Brand', ld.brand)
  addSpecific(result, 'MPN', ld.mpn)
  addSpecific(result, 'Model', ld.model)
  addSpecific(result, 'SKU nguồn', ld.sku)
  addSpecific(result, 'UPC', ld.gtin12 ?? ld.upc)
  addSpecific(result, 'EAN', ld.gtin13 ?? ld.ean)
  addSpecific(result, 'GTIN', ld.gtin ?? ld.gtin8 ?? ld.gtin14)
  addSpecific(result, 'Color', ld.color)
  addSpecific(result, 'Material', ld.material)
  addSpecific(result, 'Size', ld.size)
  addSpecific(result, 'Condition', ld.itemCondition)
  specificationRows(ld.additionalProperty).forEach((row) => addSpecific(result, row.name, row.value))
  specificationRows(ld.specifications).forEach((row) => addSpecific(result, row.name, row.value))

  if (source === 'Walmart' && walmart) {
    addSpecific(result, 'Brand', walmart.product?.brand)
    addSpecific(result, 'UPC', walmart.product?.upc)
    addSpecific(result, 'Model', walmart.product?.model ?? walmart.product?.manufacturerProductId)
    specificationRows(walmart.idml?.specifications).forEach((row) => addSpecific(result, row.name, row.value))
  }
  if (source === 'Amazon') amazonSpecifics(result)
  if (source === 'AliExpress') aliExpressSpecifics(result)

  const rowSelectors = [
    '[data-testid="product-specifications"] tr',
    '[data-testid="item-details"] tr',
    '.product-specifications tr',
    '.specifications tr',
    '.product-specs tr',
    '#specifications tr',
  ].join(',')
  document.querySelectorAll(rowSelectors).forEach((row) => {
    const cells = [...row.querySelectorAll(':scope > th, :scope > td')]
    if (cells.length >= 2) addSpecific(result, cells[0].textContent, cells.slice(1).map((cell) => cell.textContent).join(' '))
  })

  // <dl> chỉ tin khi nằm trong vùng thông số (Zoro #specifications, Woo/Shopify product info); eBay dùng <dl>
  // cho vận chuyển/thanh toán nên bỏ qua ở eBay.
  if (source !== 'Ebay') {
    document.querySelectorAll('dl').forEach((list) => {
      if (list.closest('footer, nav, header, [class*="footer"], [id*="footer"]')) return
      // Zoro bọc từng cặp dt/dd trong <div class="attribute-group"> nên dt không phải con trực tiếp của dl.
      list.querySelectorAll('dt').forEach((term) => {
        const value = term.nextElementSibling
        if (value?.tagName === 'DD') addSpecific(result, term.textContent, value.textContent)
      })
    })
  }

  // eBay 2025: khối Item specifics là <dl class="ux-layout-section-evo__item"> với dt.ux-labels-values__labels / dd.ux-labels-values__values,
  // không còn phần tử bọc .ux-labels-values; giá trị lấy span chữ đầu để bỏ "Read more about the condition".
  if (source === 'Ebay') {
    document.querySelectorAll('.ux-layout-section--features dt.ux-labels-values__labels, [data-testid="ux-layout-section-evo"] dt.ux-labels-values__labels').forEach((term) => {
      const value = term.nextElementSibling
      if (value?.tagName !== 'DD') return
      addSpecific(result, term.textContent, value.querySelector('[data-testid="text"] .ux-textspans, .ux-textspans')?.textContent ?? value.textContent)
    })
  }

  // eBay item specifics (layout cũ) — chỉ trong khối "Item specifics", không lấy bảng shipping/returns cùng class.
  document.querySelectorAll('.ux-layout-section--features .ux-labels-values, .ux-layout-section-evo__item .ux-labels-values, [data-testid="ux-layout-section-evo"] .ux-labels-values, .x-about-this-item .ux-labels-values').forEach((row) => {
    addSpecific(
      result,
      row.querySelector('.ux-labels-values__labels-content, .ux-labels-values__labels')?.textContent,
      row.querySelector('.ux-labels-values__values-content, .ux-labels-values__values')?.textContent,
    )
  })
  if (source === 'Ebay' && Object.keys(result).length < 3) {
    document.querySelectorAll('.ux-labels-values').forEach((row) => {
      addSpecific(
        result,
        row.querySelector('.ux-labels-values__labels-content, .ux-labels-values__labels')?.textContent,
        row.querySelector('.ux-labels-values__values-content, .ux-labels-values__values')?.textContent,
      )
    })
  }

  return Object.fromEntries(Object.entries(result).slice(0, 100))
}

/* ---------- Title / price per site ---------- */

// Title/giá lấy từ selector riêng khi JSON-LD/OG của site đó không đáng tin.
function siteTitle(source: ExtractedProduct['source'], walmart: WalmartData | null): string {
  if (source === 'Ebay') {
    return textContent('h1.x-item-title__mainTitle').replace(/^Details about\s*/i, '')
  }
  if (source === 'Amazon') return textContent('#productTitle')
  if (source === 'Walmart') return walmart?.product?.name || textContent('h1')
  if (source === 'Website') {
    return textContent('h1.product_title, .product__title h1, h1[itemprop="name"]')
  }
  return ''
}

function sitePrice(source: ExtractedProduct['source'], walmart: WalmartData | null): Money | null {
  if (source === 'Ebay') {
    const text = firstText('.x-price-primary .ux-textspans')
    // Listing nhiều biến thể hiển thị "X to Y": lấy giá thấp nhất, không đổi bộ đọc giá chung.
    return parsePrice(text.split(/\s+to\s+/i)[0])
  }
  if (source === 'Amazon') {
    // Ô giá thật nằm trong corePrice/apex; `.a-price .a-offscreen` đầu trang có thể rỗng hoặc là giá gợi ý.
    return parsePrice(firstText('#corePrice_feature_div .priceToPay .a-offscreen, #corePriceDisplay_desktop_feature_div .priceToPay .a-offscreen, #apex_desktop .priceToPay .a-offscreen, .apexPriceToPay .a-offscreen, #corePrice_feature_div .a-offscreen, #corePriceDisplay_desktop_feature_div .a-offscreen, #apex_desktop .a-offscreen, #priceblock_ourprice, #priceblock_dealprice'))
      || parsePrice(firstText('.a-price .a-offscreen'))
  }
  if (source === 'Walmart') {
    const current = walmart?.product?.priceInfo?.currentPrice
    if (current?.price && current.price > 0) return { price: current.price, currency: current.currencyUnit || 'USD' }
    return parsePrice(firstText('[data-seo-id="hero-price"], [itemprop="price"]'))
  }
  if (source === 'Etsy') {
    return parsePrice(firstText('[data-buy-box-region="price"] .wt-text-title-larger, [data-buy-box-region="price"] p.wt-text-title-larger'))
  }
  if (source === 'Website') {
    // Woo: giá sale nằm trong <ins>; hỏi <ins> trước để không dính giá gạch ngang.
    return parsePrice(textContent('.summary .price ins .woocommerce-Price-amount'))
      || parsePrice(textContent('.summary .price .woocommerce-Price-amount'))
      || parsePrice(textContent('.price__sale .price-item--sale, .price .price-item--regular'))
  }
  return null
}

function siteDescription(source: ExtractedProduct['source'], walmart: WalmartData | null): string {
  if (source === 'Walmart') return walmart?.idml?.shortDescription || walmart?.idml?.longDescription || ''
  if (source === 'Amazon') {
    // Trang thường: "About this item" ở #feature-bullets; trang quần áo "Product facts" để danh sách này
    // trong #productFactsDesktopExpander (không có #feature-bullets).
    return [...document.querySelectorAll('#feature-bullets li:not(.aok-hidden) .a-list-item, #productFactsDesktopExpander ul li .a-list-item')]
      .map((li) => li.textContent?.replace(/\s+/g, ' ').trim() || '')
      .filter(Boolean)
      .join('\n')
  }
  return ''
}

function lowestVariantOffer(variants: unknown): Json | null {
  if (!Array.isArray(variants)) return null
  let best: { offer: Json; price: number } | null = null
  variants.slice(0, 200).forEach((variant) => {
    const offers = (variant as Json | null)?.offers
    const offer = (Array.isArray(offers) ? offers[0] : offers) as Json | undefined
    if (!offer) return
    const parsed = parsePrice(offer)
    if (parsed && (!best || parsed.price < best.price)) best = { offer, price: parsed.price }
  })
  return best ? (best as { offer: Json }).offer : null
}

export function extractProduct(options: { walmart?: WalmartData | null } = {}): ExtractedProduct {
  const ld = jsonLdProducts()[0] ?? {}
  let source = sourceFromHost(location.hostname)
  if (!source && looksLikeGenericProductPage(Object.keys(ld).length > 0)) {
    source = 'Website'
  }
  if (!source) {
    throw new Error('Trang này chưa được hỗ trợ. Mở trang sản phẩm của AliExpress, Amazon, Walmart, Zoro, Staples, Etsy, eBay hoặc website Shopify/Woo.')
  }
  const walmart = source === 'Walmart' ? (options.walmart ?? walmartData()) : null
  if (source === 'Walmart' && !isWalmartDataForCurrentItem(walmart)) {
    throw new Error(WALMART_RELOAD_MESSAGE)
  }
  const offers = ld.offers
  const offer = Array.isArray(offers) ? offers[0] : offers
  // Shopify headless (Gymshark): ProductGroup không có offers, giá nằm trong hasVariant[].offers — lấy giá thấp nhất.
  const variantOffer = !offer && source === 'Website' ? lowestVariantOffer(ld.hasVariant) : null
  // eBay/Amazon/Walmart: giá niêm yết đọc từ DOM/dữ liệu trang trước, JSON-LD (nếu có) chỉ là dự phòng.
  const preferSite = source === 'Ebay' || source === 'Amazon' || source === 'Walmart'
  const price = (preferSite ? sitePrice(source, walmart) : null)
    || parsePrice(offer)
    || (variantOffer ? parsePrice(variantOffer) : null)
    || sitePrice(source, walmart)
    || parsePrice(meta('product:price:amount'))
    || parsePrice(firstText('[itemprop="price"]'))
    || parsePrice(firstText('.product-price, [data-price]'))
  // Không còn lấy "số có $ đầu tiên trên trang" làm giá — đó có thể là phí ship hoặc sản phẩm gợi ý.
  const title = (siteTitle(source, walmart) || String(ld.name ?? meta('og:title') ?? document.title))
    .replace(/\s*\|\s*eBay\s*$/i, '')
    .replace(/^Amazon\.com\s*:\s*/i, '')
    .replace(/\s+/g, ' ')
    .trim()
  // Walmart/Amazon: og:description chỉ là câu quảng cáo ("Buy X at Walmart.") — mô tả thật nằm trong dữ liệu trang, ưu tiên nó.
  const preferSiteDescription = source === 'Walmart' || source === 'Amazon'
  const description = String((preferSiteDescription ? siteDescription(source, walmart) : '') || ld.description || meta('og:description') || siteDescription(source, walmart) || '').trim()
  const sku = String(ld.sku ?? ld.mpn ?? ld.productID ?? ld.gtin13 ?? '').trim()
  const sourceProductId = canonicalSourceProductId(source, sku, walmart)
    || location.pathname.split('/').filter(Boolean).at(-1)
    || location.pathname

  if (!title || !price) {
    throw new Error('Không đọc được title/giá. Reload trang sản phẩm rồi thử lại.')
  }

  const images = collectImages(source, ld.image, walmart)
  if (images.length === 0) {
    throw new Error('Không lấy được ảnh sản phẩm.')
  }

  const itemSpecifics = collectItemSpecifics(source, ld, walmart)

  return {
    source,
    sourceProductId,
    sourceUrl: location.href.split('#')[0],
    title,
    description: description || undefined,
    price: price.price,
    currency: price.currency || 'USD',
    images,
    variants: collectVariants(ld, source, walmart),
    itemSpecifics,
    raw: {
      jsonLd: ld,
      url: location.href,
      host: location.hostname,
      extractorVersion: EXTRACTOR_VERSION,
      capturedAt: new Date().toISOString(),
    },
  }
}
