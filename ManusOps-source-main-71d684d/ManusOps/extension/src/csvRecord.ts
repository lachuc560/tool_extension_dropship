import { extractProductAsync, type ExtractedProduct } from './extract'

/**
 * Đọc đủ bảng biến thể (size, màu, tùy chọn khác, giá, còn hàng) cho trang Xuất CSV eBay.
 * Chỉ chạy khi seller bấm nút trên trang họ đang mở; gặp trang chặn thì báo lỗi, không tìm cách vượt.
 */

export type CsvVariant = {
  sku: string | null
  size: string | null
  color: string | null
  extra_options: Record<string, string> | null
  price: number | null
  compare_at_price: number | null
  currency: string | null
  in_stock: boolean | null
  stock_qty: null
  upc: string | null
  image: string | null
}

type Option = { name: string; value: string }
type RawVariant = { options: Option[]; price: number | null; compareAt?: number | null; currency?: string | null; inStock: boolean | null; sku?: string | null; image?: string | null; upc?: string | null }
type Read = { variants: RawVariant[]; optionNames: string[]; estimated?: boolean; truncated?: boolean; images?: string[]; brand?: string; description?: string; productId?: string; breadcrumb?: string[]; hints?: string }
type Json = Record<string, unknown>

const WALK_DELAY_MS = 450
const MAX_WALK_READS = 150

const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms))
const clean = (value: unknown) => String(value ?? '').replace(/\s+/g, ' ').trim()

function isColorName(name: string): boolean {
  return /colou?r/i.test(name)
}

function isSizeName(name: string): boolean {
  return /\bsize\b/i.test(name) && !/size\s*type/i.test(name)
}

/** Tách tùy chọn thành size, màu và phần còn lại. Hai cột size (áo, quần của bộ đồ) thì cột sau thành tùy chọn thêm. */
export function splitOptions(options: Option[]): Pick<CsvVariant, 'size' | 'color' | 'extra_options'> {
  let size: string | null = null
  let color: string | null = null
  const extra: Record<string, string> = {}
  options.forEach(({ name, value }) => {
    if (!value) return
    if (!color && isColorName(name)) color = value
    else if (!size && isSizeName(name)) size = value
    else extra[name] = value
  })
  return { size, color, extra_options: Object.keys(extra).length ? extra : null }
}

function toVariant(raw: RawVariant, fallbackCurrency: string): CsvVariant {
  return {
    sku: raw.sku ?? null,
    ...splitOptions(raw.options),
    price: raw.price,
    compare_at_price: raw.compareAt ?? null,
    currency: raw.currency ?? fallbackCurrency,
    in_stock: raw.inStock,
    stock_qty: null,
    upc: raw.upc ?? null,
    image: raw.image ?? null,
  }
}

/* ---------- Shopify ---------- */

type ShopifyProduct = {
  id: number
  title: string
  vendor?: string
  description?: string
  type?: string
  tags?: string[]
  options: { name: string }[] | string[]
  images: string[]
  variants: { sku?: string; barcode?: string; option1: string | null; option2: string | null; option3: string | null; price: number; compare_at_price: number | null; available: boolean; featured_image?: { src?: string } | null }[]
}

async function readShopify(fetchJson: typeof fetch): Promise<Read | null> {
  const handle = location.pathname.match(/\/products\/([^/?#]+)/)?.[1]
  if (!handle) return null
  let product: ShopifyProduct
  try {
    const response = await fetchJson(`/products/${handle}.js`, { headers: { Accept: 'application/json' } })
    if (!response.ok) return null
    product = await response.json() as ShopifyProduct
  } catch {
    return null
  }
  if (!Array.isArray(product?.variants)) return null
  const names = product.options.map((o) => (typeof o === 'string' ? o : o.name))
  const https = (url: unknown) => (typeof url === 'string' ? url.replace(/^\/\//, 'https://').split('?')[0] : null)
  return {
    optionNames: names,
    productId: String(product.id),
    brand: product.vendor,
    description: product.description ? new DOMParser().parseFromString(product.description, 'text/html').body.textContent?.replace(/\s+/g, ' ').trim() || undefined : undefined,
    hints: [product.type, ...(product.tags ?? [])].filter(Boolean).join(' '),
    images: (product.images ?? []).map(https).filter((x): x is string => Boolean(x)),
    variants: product.variants.map((v) => ({
      options: [v.option1, v.option2, v.option3].flatMap((value, i) => (value && names[i] && !(names[i] === 'Title' && value === 'Default Title') ? [{ name: names[i], value }] : [])),
      // Shopify trả giá theo xu.
      price: v.price / 100,
      compareAt: v.compare_at_price ? v.compare_at_price / 100 : null,
      inStock: v.available,
      sku: v.sku || null,
      upc: v.barcode || null,
      image: https(v.featured_image?.src),
    })),
  }
}

/* ---------- Walmart ---------- */

export function readWalmart(): Read | null {
  let product: Json | undefined
  try {
    const raw = document.querySelector('#__NEXT_DATA__')?.textContent
    product = (JSON.parse(raw ?? 'null') as { props?: { pageProps?: { initialData?: { data?: { product?: Json } } } } })?.props?.pageProps?.initialData?.data?.product
  } catch {
    return null
  }
  const map = product?.variantsMap as Record<string, { variants?: string[]; availabilityStatus?: string; priceInfo?: { currentPrice?: { price?: number; currencyUnit?: string }; wasPrice?: { price?: number } }; usItemId?: string; imageInfo?: { allImages?: { url?: string }[] } }> | undefined
  const criteria = product?.variantCriteria as { name?: string; variantList?: { id?: string; name?: string }[] }[] | undefined
  if (!map || !criteria?.length) return null
  const names = new Map<string, Option>()
  criteria.forEach((c) => (c.variantList ?? []).forEach((v) => { if (v.id) names.set(v.id, { name: c.name ?? 'Option', value: clean(v.name) }) }))
  const fallback = (product?.priceInfo as { currentPrice?: { price?: number } } | undefined)?.currentPrice?.price ?? null
  const crumbs = ((product?.category as { path?: { name?: string }[] } | undefined)?.path ?? []).map((x) => clean(x.name)).filter(Boolean)
  return {
    optionNames: criteria.map((c) => c.name ?? 'Option'),
    brand: typeof product?.brand === 'string' ? product.brand : undefined,
    breadcrumb: crumbs,
    variants: Object.values(map).map((v) => ({
      options: (v.variants ?? []).flatMap((id) => (names.get(id) ? [names.get(id)!] : [])),
      price: v.priceInfo?.currentPrice?.price ?? fallback,
      compareAt: v.priceInfo?.wasPrice?.price ?? null,
      currency: v.priceInfo?.currentPrice?.currencyUnit ?? 'USD',
      inStock: v.availabilityStatus === 'IN_STOCK',
      sku: v.usItemId ?? null,
      image: v.imageInfo?.allImages?.[0]?.url ?? null,
    })),
  }
}

/* ---------- eBay ---------- */

/** Cắt khối JSON bắt đầu tại `"key":{` trong script nội tuyến. */
export function sliceJsonObject(text: string, key: string): Json | null {
  const marker = `"${key}":{`
  const start = text.indexOf(marker)
  if (start < 0) return null
  const open = start + marker.length - 1
  let depth = 0
  let inString = false
  for (let i = open; i < text.length; i++) {
    const c = text[i]
    if (inString) {
      if (c === '\\') i++
      else if (c === '"') inString = false
    } else if (c === '"') inString = true
    else if (c === '{') depth++
    else if (c === '}' && --depth === 0) {
      try {
        return JSON.parse(text.slice(open, i + 1)) as Json
      } catch {
        return null
      }
    }
  }
  return null
}

function inlineScriptWith(key: string): string | null {
  for (const script of document.querySelectorAll('script:not([src])')) {
    if (script.textContent?.includes(key)) return script.textContent
  }
  return null
}

type EbayMsku = {
  selectMenus?: { displayLabel?: string; menuItemValueIds?: number[] }[]
  menuItemMap?: Record<string, { valueName?: string; displayName?: string }>
  variationCombinations?: Record<string, number>
  variationsMap?: Record<string, { binModel?: { price?: { value?: { value?: number; currency?: string } } }; quantity?: { outOfStock?: boolean } }>
}

export function readEbay(): Read | null {
  const script = inlineScriptWith('variationCombinations')
  const msku = script ? sliceJsonObject(script, 'MSKU') as EbayMsku | null : null
  if (!msku?.variationCombinations || !msku.variationsMap || !msku.menuItemMap || !msku.selectMenus) return null
  const menuOf = new Map<number, string>()
  msku.selectMenus.forEach((menu) => (menu.menuItemValueIds ?? []).forEach((id) => menuOf.set(id, clean(menu.displayLabel))))
  const variants: RawVariant[] = []
  Object.entries(msku.variationCombinations).forEach(([combo, variationId]) => {
    const data = msku.variationsMap![String(variationId)]
    if (!data) return
    const options = combo.split('_').map(Number).flatMap((id) => {
      const item = msku.menuItemMap![String(id)]
      return item ? [{ name: menuOf.get(id) ?? 'Option', value: clean(item.valueName ?? item.displayName) }] : []
    })
    const money = data.binModel?.price?.value
    variants.push({ options, price: money?.value ?? null, currency: money?.currency ?? 'USD', inStock: data.quantity ? data.quantity.outOfStock !== true : null, sku: String(variationId) })
  })
  return { optionNames: msku.selectMenus.map((m) => clean(m.displayLabel)), variants }
}

/* ---------- Amazon ---------- */

function amazonInline(key: string): unknown {
  const script = inlineScriptWith(`"${key}"`)
  const start = script?.indexOf(`"${key}"`) ?? -1
  if (!script || start < 0) return null
  const open = script.slice(start).search(/[[{]/) + start
  const opener = script[open]
  const closer = opener === '{' ? '}' : ']'
  let depth = 0
  let inString = false
  for (let i = open; i < script.length; i++) {
    const c = script[i]
    if (inString) {
      if (c === '\\') i++
      else if (c === '"') inString = false
    } else if (c === '"') inString = true
    else if (c === opener) depth++
    else if (c === closer && --depth === 0) {
      try {
        return JSON.parse(script.slice(open, i + 1))
      } catch {
        return null
      }
    }
  }
  return null
}

/** Amazon chỉ trả giá của biến thể đang chọn nên giá các biến thể khác là ước tính, tool sẽ cảnh báo seller. */
function readAmazon(product: ExtractedProduct): Read | null {
  const names = amazonInline('dimensionsDisplay') as string[] | null
  const values = amazonInline('dimensionValuesDisplayData') as Record<string, string[]> | null
  if (!Array.isArray(names) || !values || !Object.keys(values).length) return null
  return {
    optionNames: names,
    estimated: true,
    variants: Object.entries(values).map(([asin, combo]) => ({
      options: combo.map((value, i) => ({ name: names[i] ?? 'Option', value: clean(value) })),
      price: product.price,
      currency: product.currency,
      inStock: true,
      sku: asin,
    })),
  }
}

/* ---------- Bấm lần lượt từng lựa chọn ---------- */

type Choice = { name: string; items: HTMLElement[]; label: (el: HTMLElement) => string; disabled: (el: HTMLElement) => boolean }

/**
 * Bấm tổ hợp các nhóm như người dùng rồi đọc giá; nhóm cuối đọc tại chỗ khi `readLastWithoutClick`
 * (site hiện sẵn size còn hay hết sau khi chọn màu).
 */
async function walkChoices(
  getChoices: () => Choice[],
  readPrice: () => { price: number; currency: string } | null,
  readImage: () => string | null,
  readLastWithoutClick: boolean,
): Promise<{ variants: RawVariant[]; truncated: boolean; names: string[] }> {
  const variants: RawVariant[] = []
  const names = getChoices().map((c) => c.name)
  let reads = 0
  let truncated = false

  const walk = async (depth: number, picked: Option[]) => {
    const groups = getChoices()
    const group = groups[depth]
    if (!group) return
    const isLast = depth === groups.length - 1
    for (let i = 0; i < group.items.length; i++) {
      if (reads >= MAX_WALK_READS) { truncated = true; return }
      // Trang vẽ lại sau mỗi lần bấm nên phải lấy lại phần tử theo vị trí.
      const fresh = getChoices()[depth]
      const element = fresh?.items[i]
      if (!element) continue
      const option = { name: group.name, value: fresh.label(element) }
      if (isLast && (readLastWithoutClick || fresh.disabled(element))) {
        const money = readPrice()
        variants.push({ options: [...picked, option], price: money?.price ?? null, currency: money?.currency ?? null, inStock: !fresh.disabled(element), image: readImage() })
        continue
      }
      element.click()
      reads++
      await sleep(WALK_DELAY_MS)
      if (isLast) {
        const money = readPrice()
        variants.push({ options: [...picked, option], price: money?.price ?? null, currency: money?.currency ?? null, inStock: true, image: readImage() })
      } else {
        await walk(depth + 1, [...picked, option])
      }
    }
  }
  await walk(0, [])
  return { variants, truncated, names }
}

// VND viết dấu chấm hàng nghìn: "30.704 ₫" là 30704, không phải 30,704.
export function moneyFromText(text: string): { price: number; currency: string } | null {
  const value = clean(text)
  if (!value) return null
  const vnd = /₫|VND/i.test(value)
  const digits = (vnd ? value.replace(/[.,]/g, '') : value.replace(/,/g, '')).match(/\d+(?:\.\d{1,2})?/)?.[0]
  if (!digits || Number(digits) <= 0) return null
  return { price: Number(digits), currency: vnd ? 'VND' : /US\s?\$|\$|USD/i.test(value) ? 'USD' : 'USD' }
}

async function readAliExpress(): Promise<Read | null> {
  const getChoices = (): Choice[] => [...document.querySelectorAll<HTMLElement>('[class*="sku-item--property"]')]
    .map((block) => ({
      name: clean(block.querySelector('[class*="sku-item--title"]')?.textContent).split(/[:：]/)[0] || 'Option',
      items: [...block.querySelectorAll<HTMLElement>('[data-sku-col]')],
      // "L UK Size 12-14" là size L kèm bảng quy đổi của người bán.
      label: (el: HTMLElement) => clean(el.querySelector('img')?.getAttribute('alt') || el.textContent).replace(/\s+(?:UK|US|EU|CN|AU)\s*Size\b.*$/i, ''),
      disabled: (el: HTMLElement) => /soldOut|disabled/i.test(el.className),
    }))
    .filter((group) => group.items.length > 0)
  if (!getChoices().length) return null
  const result = await walkChoices(
    getChoices,
    () => moneyFromText(document.querySelector('[class*="price-default--current"], [class*="price--current"]')?.textContent ?? ''),
    () => {
      const src = document.querySelector<HTMLImageElement>('[class*="magnifier--image"], [class*="image-view"] img')?.src
      return src ? src.replace(/_\d+x\d+[^/]*$/i, '') : null
    },
    false,
  )
  return { optionNames: result.names, variants: result.variants, truncated: result.truncated }
}

/** Salesforce Commerce (prAna, Eileen Fisher): các nhóm có data-attr, size còn/hết hiện ngay sau khi chọn màu. */
async function readSalesforce(): Promise<Read | null> {
  const getChoices = (): Choice[] => {
    const groups = [...document.querySelectorAll<HTMLElement>('[data-attr]')]
      .map((block) => ({
        name: (block.dataset.attr ?? 'Option').replace(/^./, (c) => c.toUpperCase()),
        items: [...block.querySelectorAll<HTMLElement>('[data-attr-value]')],
        label: (el: HTMLElement) => clean(el.dataset.attrValue),
        disabled: (el: HTMLElement) => /unselectable|disabled|out-of-stock/i.test(el.className) || el.getAttribute('aria-disabled') === 'true',
      }))
      .filter((group) => group.items.length > 0)
    // Size để cuối: đọc tại chỗ, không phải bấm từng size.
    return [...groups.filter((g) => !isSizeName(g.name)), ...groups.filter((g) => isSizeName(g.name))]
  }
  if (!getChoices().length) return null
  const result = await walkChoices(
    getChoices,
    () => {
      const node = document.querySelector('.prices .sales .value, .price .sales .value, [itemprop="price"]')
      return moneyFromText(node?.getAttribute('content') ? `$${node.getAttribute('content')}` : node?.textContent ?? '')
    },
    () => document.querySelector<HTMLImageElement>('.primary-images img, [class*="product-image"] img, [class*="gallery"] img')?.src ?? null,
    true,
  )
  return { optionNames: result.names, variants: result.variants, truncated: result.truncated }
}

/* ---------- Dữ liệu chung ---------- */

function usefulCrumbs(items: string[]): string[] {
  const title = clean(document.querySelector('h1')?.textContent).toLowerCase()
  return items.filter((text) => text && !/^home$/i.test(text) && text.toLowerCase() !== title).slice(0, 8)
}

function breadcrumbFromPage(): string[] {
  for (const node of document.querySelectorAll('script[type="application/ld+json"]')) {
    try {
      const parsed = JSON.parse(node.textContent || 'null') as Json | Json[]
      const list = (Array.isArray(parsed) ? parsed : [parsed, ...((parsed?.['@graph'] as Json[] | undefined) ?? [])]).find((x) => x?.['@type'] === 'BreadcrumbList')
      const items = list?.itemListElement as { name?: string; item?: { name?: string } }[] | undefined
      if (items?.length) return usefulCrumbs(items.map((x) => clean(x.name ?? x.item?.name)))
    } catch {
      /* JSON-LD lỗi thì bỏ qua */
    }
  }
  return usefulCrumbs([...document.querySelectorAll('nav[aria-label*="readcrumb" i] a, .breadcrumb a, [class*="breadcrumb"] a, #wayfinding-breadcrumbs_feature_div a')]
    .map((a) => clean(a.textContent)))
}

function findSpecific(specifics: Record<string, string>, pattern: RegExp): string | null {
  const key = Object.keys(specifics).find((name) => pattern.test(name))
  return key ? specifics[key] : null
}

// Site chỉ bán đồ nữ: trang không ghi Women ở đâu cả nhưng không có gì để nhầm.
const WOMEN_ONLY_SITES = /(^|\.)(oglmove|eileenfisher)\.com$/i

function departmentFrom(title: string, breadcrumb: string[], specifics: Record<string, string>, hints: string): string | null {
  const stated = findSpecific(specifics, /^department$/i)
  if (stated) return stated
  if (WOMEN_ONLY_SITES.test(location.hostname)) return 'Women'
  const text = `${breadcrumb.join(' ')} ${title} ${hints}`.toLowerCase()
  const women = /\b(women|womens|women's|ladies)\b/.test(text)
  const men = /\b(men|mens|men's)\b/.test(text)
  if (women === men) return null
  return women ? 'Women' : 'Men'
}

/** "69% Bamboo, 26% Polyamide, 5% Spandex" trong mô tả; không đoán khi không có tỉ lệ phần trăm. */
export function compositionFrom(text: string): string | null {
  return text.match(/\b\d{1,3}%\s+[A-Za-z][A-Za-z-]*(?:[ ,/&]+(?:and\s+)?\d{1,3}%\s+[A-Za-z][A-Za-z-]*)*/)?.[0] ?? null
}

export function buildCsvRecord(product: ExtractedProduct, read: Read | null): Json {
  const specifics = product.itemSpecifics ?? {}
  const breadcrumb = read?.breadcrumb?.length ? read.breadcrumb : breadcrumbFromPage()
  const single: RawVariant = { options: [], price: product.price, currency: product.currency, inStock: true }
  const variants = (read?.variants.length ? read.variants : [single]).map((v) => toVariant(v, product.currency))
  return {
    source_site: location.hostname.replace(/^www\./i, ''),
    source_url: location.href.split('#')[0],
    // Mã của site, để cùng sản phẩm mở từ link màu khác nhau chỉ thành một dòng.
    source_product_id: read?.productId ?? product.sourceProductId.replace(/^[^:]+:/, ''),
    crawled_at: new Date().toISOString(),
    brand: read?.brand ?? findSpecific(specifics, /^brand$/i),
    title: product.title,
    breadcrumb,
    department: departmentFrom(product.title, breadcrumb, specifics, read?.hints ?? ''),
    description_text: read?.description || product.description || null,
    attributes: {
      material: findSpecific(specifics, /^(material|fabric|fabric type|outer shell material|exterior material)$/i) ?? compositionFrom(read?.description || product.description || ''),
      fit: findSpecific(specifics, /^fit( type)?$/i),
      care: findSpecific(specifics, /^care( instructions)?$/i),
      country_of_origin: findSpecific(specifics, /country|origin/i),
      dimensions: findSpecific(specifics, /^dimensions?$/i),
    },
    images: read?.images?.length ? read.images : product.images,
    options: read?.optionNames ?? [],
    variants,
    flags: { price_estimated: read?.estimated === true || !read?.variants.length },
    crawl_truncated: read?.truncated === true,
  }
}

export async function extractCsvRecord(fetchJson: typeof fetch = fetch.bind(globalThis)): Promise<Json> {
  const product = await extractProductAsync()
  let read: Read | null = null
  if (product.source === 'Walmart') read = readWalmart()
  else if (product.source === 'Ebay') read = readEbay()
  else if (product.source === 'Amazon') read = readAmazon(product)
  else if (product.source === 'AliExpress') read = await readAliExpress()
  else read = await readShopify(fetchJson) ?? await readSalesforce()
  return buildCsvRecord(product, read)
}
