// @vitest-environment jsdom
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { compositionFrom, extractCsvRecord, moneyFromText, sliceJsonObject, splitOptions } from './csvRecord'

type Rec = { source_site: string; source_product_id: string; brand: string; department: string; images: string[]; flags: { price_estimated: boolean }; breadcrumb: string[]; variants: { size: string | null; color: string | null; extra_options: Record<string, string> | null; price: number | null; in_stock: boolean | null; compare_at_price: number | null; currency: string | null; sku: string | null }[] }

function load(url: string, body: string) {
  Object.defineProperty(globalThis, 'location', { configurable: true, value: new URL(url) })
  document.head.innerHTML = ''
  document.body.innerHTML = body
  document.title = ''
}

const ld = (price = '79.00') => `<script type="application/ld+json">${JSON.stringify({ '@type': 'Product', name: 'Breezy Wide Leg Pant', sku: 'S1', image: ['https://cdn.example/a.jpg'], brand: { name: 'Acme' }, offers: { price, priceCurrency: 'USD' } })}</script>`
const noFetch = vi.fn(async () => new Response('', { status: 404 })) as unknown as typeof fetch

describe('splitOptions', () => {
  it('keeps a third option instead of losing it', () => {
    expect(splitOptions([{ name: 'Height', value: 'Petite' }, { name: 'Color', value: 'Navy' }, { name: 'Size', value: 'S' }]))
      .toEqual({ size: 'S', color: 'Navy', extra_options: { Height: 'Petite' } })
  })

  it('keeps both sizes of a two piece set', () => {
    expect(splitOptions([{ name: 'Color', value: 'Navy' }, { name: 'Size-Top', value: 'XS' }, { name: 'Size-Bottom', value: 'M' }]))
      .toEqual({ size: 'XS', color: 'Navy', extra_options: { 'Size-Bottom': 'M' } })
  })

  it('treats Size Type as its own option', () => {
    expect(splitOptions([{ name: 'Size Type', value: 'Plus' }, { name: 'Size', value: '1X' }]))
      .toEqual({ size: '1X', color: null, extra_options: { 'Size Type': 'Plus' } })
  })
})

describe('moneyFromText', () => {
  it('reads VND thousands correctly and USD decimals', () => {
    expect(moneyFromText('30.704 ₫')).toEqual({ price: 30704, currency: 'VND' })
    expect(moneyFromText('US $1,015.99')).toEqual({ price: 1015.99, currency: 'USD' })
  })
})

describe('compositionFrom', () => {
  it('finds the fabric mix and does not guess without percentages', () => {
    expect(compositionFrom('Soft jersey in 69% Bamboo, 26% Polyamide, 5% Spandex for all day wear.')).toBe('69% Bamboo, 26% Polyamide, 5% Spandex')
    expect(compositionFrom('A soft cotton feel.')).toBeNull()
  })
})

describe('sliceJsonObject', () => {
  it('handles braces inside strings', () => {
    expect(sliceJsonObject('x={"MSKU":{"a":"}{","b":{"c":1}},"z":2}', 'MSKU')).toEqual({ a: '}{', b: { c: 1 } })
  })
})

describe('extractCsvRecord', () => {
  beforeEach(() => vi.restoreAllMocks())

  it('Shopify: exact price and stock per variant, including the third option', async () => {
    load('https://oglmove.com/products/breezy-wide-leg?variant=9', `${ld()}<link href="https://cdn.shopify.com/x.css">`)
    const fetchJson = vi.fn(async () => new Response(JSON.stringify({
      id: 8979,
      vendor: 'OGLmove',
      description: '<p>Soft <b>pant</b></p>',
      options: [{ name: 'Height' }, { name: 'Color' }, { name: 'Size' }],
      images: ['//cdn.shopify.com/a.jpg?v=1'],
      variants: [
        { sku: 'A', option1: 'Regular', option2: 'Navy', option3: 'S', price: 7900, compare_at_price: 9900, available: true },
        { sku: 'A-P', option1: 'Petite', option2: 'Navy', option3: 'S', price: 7900, compare_at_price: null, available: false },
      ],
    }))) as unknown as typeof fetch
    const r = await extractCsvRecord(fetchJson) as unknown as Rec
    expect(fetchJson).toHaveBeenCalledWith('/products/breezy-wide-leg.js', expect.anything())
    expect(r.source_site).toBe('oglmove.com')
    expect(r.department).toBe('Women')
    expect(r.source_product_id).toBe('8979')
    expect(r.images).toEqual(['https://cdn.shopify.com/a.jpg'])
    expect(r.flags.price_estimated).toBe(false)
    expect(r.variants[0]).toMatchObject({ size: 'S', color: 'Navy', extra_options: { Height: 'Regular' }, price: 79, compare_at_price: 99, in_stock: true })
    expect(r.variants[1]).toMatchObject({ extra_options: { Height: 'Petite' }, in_stock: false })
  })

  it('Walmart: reads variantsMap with stock status and category', async () => {
    const data = { props: { pageProps: { initialData: { data: { product: {
      name: 'Fit and Flare Dress', usItemId: '19480474883', brand: 'Scenario',
      priceInfo: { currentPrice: { price: 4.87, currencyUnit: 'USD' } },
      imageInfo: { allImages: [{ url: 'https://i5.walmartimages.com/a.jpeg' }] },
      category: { path: [{ name: 'Clothing' }, { name: 'Womens Clothing' }] },
      variantCriteria: [
        { name: 'Color', variantList: [{ id: 'actual_color-blue', name: 'Blue' }] },
        { name: 'Clothing Size', variantList: [{ id: 'clothing_size-l', name: 'L' }, { id: 'clothing_size-s', name: 'S' }] },
      ],
      variantsMap: {
        X1: { variants: ['actual_color-blue', 'clothing_size-l'], availabilityStatus: 'IN_STOCK', usItemId: '1', priceInfo: { currentPrice: { price: 5.5, currencyUnit: 'USD' } } },
        X2: { variants: ['actual_color-blue', 'clothing_size-s'], availabilityStatus: 'OUT_OF_STOCK', usItemId: '2' },
      },
    } } } } } }
    load('https://www.walmart.com/ip/dress/19480474883', `<h1>x</h1><script id="__NEXT_DATA__" type="application/json">${JSON.stringify(data)}</script>`)
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    expect(r.brand).toBe('Scenario')
    expect(r.department).toBe('Women')
    expect(r.variants[0]).toMatchObject({ size: 'L', color: 'Blue', price: 5.5, in_stock: true })
    expect(r.variants[1]).toMatchObject({ size: 'S', price: 4.87, in_stock: false })
  })

  it('eBay: reads the MSKU model including Size Type', async () => {
    const msku = {
      selectMenus: [{ displayLabel: 'Size Type', menuItemValueIds: [1] }, { displayLabel: 'Size', menuItemValueIds: [3, 4] }, { displayLabel: 'Color', menuItemValueIds: [12] }],
      menuItemMap: { 1: { valueName: 'Plus' }, 3: { valueName: '1X' }, 4: { valueName: '2X' }, 12: { valueName: 'Black' } },
      variationCombinations: { '1_3_12': 111, '1_4_12': 222 },
      variationsMap: {
        111: { binModel: { price: { value: { value: 15.99, currency: 'USD' } } }, quantity: { outOfStock: false } },
        222: { binModel: { price: { value: { value: 17.99, currency: 'USD' } } }, quantity: { outOfStock: true } },
      },
    }
    load('https://www.ebay.com/itm/178046136451', `<h1 class="x-item-title__mainTitle">Women Midi Dress</h1><div class="x-price-primary"><span class="ux-textspans">US $15.99</span></div><img class="x" src="https://i.ebayimg.com/images/g/a/s-l500.jpg"><script>window.x={"w":[{"MSKU":${JSON.stringify(msku)}}]}</script>${ld('15.99')}`)
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    expect(r.source_product_id).toBe('178046136451')
    expect(r.variants).toHaveLength(2)
    expect(r.variants[0]).toMatchObject({ size: '1X', color: 'Black', extra_options: { 'Size Type': 'Plus' }, price: 15.99, in_stock: true })
    expect(r.variants[1]).toMatchObject({ size: '2X', price: 17.99, in_stock: false })
  })

  it('Amazon: lists combinations and flags prices as estimated', async () => {
    load('https://www.amazon.com/dp/B000000001', `<span id="productTitle">Women Casual Dress</span><div id="corePrice_feature_div"><span class="a-offscreen">$25.00</span></div><img id="landingImage" src="https://m.media-amazon.com/images/I/a._AC_US40_.jpg"><script>var d={"dimensionsDisplay":["Size","Color"],"dimensionValuesDisplayData":{"B1":["S","Red"],"B2":["M","Red"]}};</script>`)
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    expect(r.flags.price_estimated).toBe(true)
    expect(r.variants.map((v) => [v.size, v.color, v.price, v.sku])).toEqual([['S', 'Red', 25, 'B1'], ['M', 'Red', 25, 'B2']])
  })

  it('Salesforce sites: clicks each colour and reads sizes in place', async () => {
    const swatches = ['Red', 'Blue'].map((c) => `<span data-attr-value="${c}"></span>`).join('')
    load('https://www.prana.com/p/sweater/2163601.html', `${ld('98.00')}
      <div data-attr="color">${swatches}</div>
      <div data-attr="size"><span data-attr-value="S"></span><span data-attr-value="M" class="unselectable"></span></div>
      <div class="prices"><span class="sales"><span class="value" content="98.00"></span></span></div>`)
    vi.useFakeTimers({ shouldAdvanceTime: true, advanceTimeDelta: 200 })
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    vi.useRealTimers()
    expect(r.source_site).toBe('prana.com')
    expect(r.variants.map((v) => [v.color, v.size, v.in_stock, v.price])).toEqual([
      ['Red', 'S', true, 98], ['Red', 'M', false, 98], ['Blue', 'S', true, 98], ['Blue', 'M', false, 98],
    ])
    expect(r.flags.price_estimated).toBe(false)
  })

  it('AliExpress: clicks every combination and skips sold out sizes', async () => {
    load('https://www.aliexpress.us/item/1005006728760313.html', `${ld('12.00')}
      <div class="sku-item--property--A"><div class="sku-item--title--A">Color: black</div><div data-sku-col="14-1"><img alt="black"></div><div data-sku-col="14-2"><img alt="white"></div></div>
      <div class="sku-item--property--A"><div class="sku-item--title--A">Size: S</div><div data-sku-col="5-1">S UK Size 8-10</div><div data-sku-col="5-2" class="sku-item--soldOut--A">M</div></div>
      <div class="price-default--current--A">US $12.00</div>`)
    vi.useFakeTimers({ shouldAdvanceTime: true, advanceTimeDelta: 200 })
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    vi.useRealTimers()
    expect(r.variants.map((v) => [v.color, v.size, v.in_stock])).toEqual([['black', 'S', true], ['black', 'M', false], ['white', 'S', true], ['white', 'M', false]])
    expect(r.variants[0].price).toBe(12)
  })

  it('unknown page layout: one variant, flagged as estimated', async () => {
    load('https://www.azazie.com/products/bondi/241737', ld('99.00'))
    const r = await extractCsvRecord(noFetch) as unknown as Rec
    expect(r.variants).toHaveLength(1)
    expect(r.flags.price_estimated).toBe(true)
  })
})
