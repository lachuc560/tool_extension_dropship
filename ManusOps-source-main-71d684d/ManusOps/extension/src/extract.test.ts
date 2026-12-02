// @vitest-environment jsdom
import { beforeEach, describe, expect, it } from 'vitest'
import { detectCurrency, extractProduct, extractProductAsync, parsePrice } from './extract'

function loadFixture(url: string, body: string) {
  Object.defineProperty(globalThis, 'location', {
    configurable: true,
    value: new URL(url),
  })
  document.head.innerHTML = ''
  document.body.innerHTML = body
}

function productJsonLd(product: Record<string, unknown>) {
  return `<script type="application/ld+json">${JSON.stringify({ '@context': 'https://schema.org', '@type': 'Product', ...product })}</script>`
}

describe('extractProduct', () => {
  beforeEach(() => {
    document.title = ''
  })

  it('does not mistake an unrelated hostname containing amazon for Amazon', () => {
    loadFixture('https://notamazon.example/products/widget', `
      ${productJsonLd({
        name: 'Widget for testing',
        sku: 'WIDGET-01',
        image: ['https://cdn.example/widget.jpg'],
        offers: { price: '24.50', priceCurrency: 'USD' },
      })}
    `)

    const product = extractProduct()

    expect(product.source).toBe('Website')
    expect(product.sourceProductId).toBe('notamazon.example:WIDGET-01')
  })

  it('uses the stable Etsy listing id instead of a seller-defined SKU', () => {
    loadFixture('https://www.etsy.com/listing/1234567890/custom-shirt', `
      ${productJsonLd({
        name: 'Custom shirt',
        sku: 'SELLER-CAN-CHANGE-THIS',
        image: ['https://i.etsystatic.com/123/il_794xN.123.jpg'],
        offers: { price: '29.99', priceCurrency: 'USD' },
      })}
    `)

    const product = extractProduct()

    expect(product.source).toBe('Etsy')
    expect(product.sourceProductId).toBe('1234567890')
  })

  it('collects structured and visible item specifics plus Etsy variants', () => {
    loadFixture('https://www.etsy.com/listing/9876543210/poster', `
      ${productJsonLd({
        name: 'Gallery poster',
        brand: { name: 'Studio North' },
        material: 'Museum paper',
        image: ['https://i.etsystatic.com/123/il_794xN.456.jpg'],
        offers: { price: '18.00', priceCurrency: 'USD', availability: 'https://schema.org/InStock' },
        additionalProperty: [{ '@type': 'PropertyValue', name: 'Orientation', value: 'Portrait' }],
      })}
      <table class="product-specifications"><tr><th>Production method</th><td>Giclée print</td></tr></table>
      <label for="variation-selector-1">Size</label>
      <select id="variation-selector-1"><option>Select a size</option><option>8×10</option><option>12×16</option></select>
    `)

    const product = extractProduct()

    expect(product.itemSpecifics).toMatchObject({
      Brand: 'Studio North',
      Material: 'Museum paper',
      Orientation: 'Portrait',
      'Production method': 'Giclée print',
    })
    // Availability (InStock) không phải item specific của sản phẩm → cố ý bỏ từ 0.9.0.
    expect(product.itemSpecifics).not.toHaveProperty('Availability')
    expect(product.variants).toEqual([{ name: 'Size', values: ['8×10', '12×16'] }])
  })
})

describe('price and variant hygiene (review 2026-09-03)', () => {
  it('reads Canadian dollars from an ebay.ca listing instead of assuming USD', () => {
    loadFixture('https://www.ebay.ca/itm/123456789012', `
      <h1 class="x-item-title__mainTitle">Maple Syrup Bottle</h1>
      <div class="x-price-primary"><span class="ux-textspans">C $24.99</span></div>
      <img src="https://i.ebayimg.com/images/g/abc/s-l500.jpg" data-zoom-src="https://i.ebayimg.com/images/g/abc/s-l1600.jpg" />
    `)
    const product = extractProduct()
    expect(product.source).toBe('Ebay')
    expect(product.price).toBe(24.99)
    expect(product.currency).toBe('CAD')
  })

  it('does not invent a price from a random dollar amount elsewhere on the page', () => {
    loadFixture('https://www.ebay.com/itm/123456789013', `
      <h1 class="x-item-title__mainTitle">No Price Item</h1>
      <p>Shipping: $5.99 to United States</p>
      <img src="https://i.ebayimg.com/images/g/abc/s-l500.jpg" />
    `)
    expect(() => extractProduct()).toThrow(/title\/giá/)
  })

  it('ignores quantity and sort selects when collecting variants', () => {
    loadFixture('https://shop.example/products/tee', `
      ${productJsonLd({
        name: 'Plain Tee',
        sku: 'TEE-1',
        image: ['https://cdn.example/tee.jpg'],
        offers: { price: '12.00', priceCurrency: 'USD' },
      })}
      <label for="size">Size</label>
      <select id="size"><option>Choose</option><option>S</option><option>M</option></select>
      <label for="quantity">Quantity</label>
      <select id="quantity" name="quantity"><option>1</option><option>2</option><option>3</option></select>
      <select aria-label="Sort by"><option>Newest</option><option>Price</option></select>
    `)
    const product = extractProduct()
    expect(product.variants).toEqual([{ name: 'Size', values: ['S', 'M'] }])
  })

  it('rejects a price range instead of concatenating both numbers', () => {
    loadFixture('https://shop.example/products/range', `
      ${productJsonLd({
        name: 'Range Item',
        sku: 'RANGE-1',
        image: ['https://cdn.example/range.jpg'],
        offers: { price: '$10.99 - $15.99', priceCurrency: 'USD' },
      })}
    `)
    expect(() => extractProduct()).toThrow(/title\/giá/)
  })
})

describe('eBay listing layout (real page 2026-09-04)', () => {
  it('reads item specifics and listing images without shipping details or search variants', () => {
    loadFixture('https://www.ebay.com/itm/123456789012', `
      <h1 class="x-item-title__mainTitle">Details about  Cordless Drill 20V</h1>
      <div class="x-price-original">US $59.99</div>
      <div class="x-price-approx"><span class="ux-textspans">Approximately VND 1,150,000</span></div>
      <div class="x-price-primary"><span class="ux-textspans"></span><span class="ux-textspans">US $45.99</span></div>
      <select id="gh-cat"><option>All Categories</option><option>Tools</option></select>
      <dl class="ux-labels-values"><dt>Shipping:</dt><dd>US $8.00 Standard</dd></dl>
      <div class="ux-layout-section-evo__item">
        <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Brand</div><div class="ux-labels-values__values-content">DeWalt</div></div>
        <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Voltage</div><div class="ux-labels-values__values-content">20 V</div></div>
        <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Type</div><div class="ux-labels-values__values-content">Cordless Drill</div></div>
        <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Shipping</div><div class="ux-labels-values__values-content">See details</div></div>
      </div>
      <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Returns</div><div class="ux-labels-values__values-content">30 days returns. Buyer pays return shipping.</div></div>
      <div class="ux-image-carousel-item"><img data-zoom-src="https://i.ebayimg.com/images/g/AbC/s-l1600.jpg" /></div>
      <img src="https://i.ebayimg.com/images/g/AbC/s-l500.webp" />
      <img src="https://i.ebayimg.com/images/g/XyZ/s-l140.jpg" />
      <img src="https://i.ebayimg.com/thumbs/images/g/QQQ/s-l225.jpg" />
      <img src="https://ir.ebaystatic.com/rs/v/logo.png" />
      <div class="x-recommendation"><img src="https://i.ebayimg.com/images/g/RRR/s-l64.jpg" /></div>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Ebay')
    expect(product.sourceProductId).toBe('123456789012')
    expect(product.title).toBe('Cordless Drill 20V')
    expect(product.price).toBe(45.99)
    expect(product.currency).toBe('USD')
    expect(product.images).toEqual([
      'https://i.ebayimg.com/images/g/AbC/s-l1600.jpg',
      'https://i.ebayimg.com/images/g/XyZ/s-l1600.jpg',
      'https://i.ebayimg.com/thumbs/images/g/QQQ/s-l1600.jpg',
    ])
    expect(product.itemSpecifics).toEqual({ Brand: 'DeWalt', Voltage: '20 V', Type: 'Cordless Drill' })
    expect(product.variants).toBeUndefined()
  })

  it('uses the lower end of an msku price range and collects only color and size', () => {
    loadFixture('https://www.ebay.com/itm/234567890123?var=0', `
      <h1 class="x-item-title__mainTitle">Running Shoes</h1>
      <div class="x-price-primary"><span class="ux-textspans">US $30.00 to US $45.00</span></div>
      <img src="https://i.ebayimg.com/images/g/SHOES/s-l500.jpg" />
      <select id="msku-sel-1" name="Color"><option>Select</option><option>Black</option><option>White</option></select>
      <select id="msku-sel-2" name="Size"><option>Select</option><option>8</option><option>9</option><option>10</option></select>
      <select id="gh-cat"><option>All Categories</option><option>Clothing, Shoes & Accessories</option></select>
      <select name="quantity"><option>1</option><option>2</option></select>
    `)

    const product = extractProduct()

    expect(product.price).toBe(30)
    expect(product.currency).toBe('USD')
    expect(product.variants).toEqual([
      { name: 'Color', values: ['Black', 'White'] },
      { name: 'Size', values: ['8', '9', '10'] },
    ])
  })

  it('reads 2025 item specifics from the dl layout and variants from x-sku listboxes (adidas 158206788369)', () => {
    loadFixture('https://www.ebay.com/itm/158206788369', `
      <h1 class="x-item-title__mainTitle">adidas men Purechill</h1>
      <div class="x-price-primary"><span class="ux-textspans">US $28.00</span></div>
      <img src="https://i.ebayimg.com/images/g/Vlo/s-l1600.jpg" />
      <div class="x-msku-evo">
        <div class="vim x-sku"><span class="listbox-button"><button type="button"><span class="btn__label">US Shoe Size:</span><span class="btn__text">Select</span></button>
          <div role="listbox"><div role="option" class="listbox__option--active"><span class="listbox__value">Select<span class="clipped">selected</span></span></div>
          <div role="option" data-sku-value-name="8"><span class="listbox__value">8 </span></div><div role="option" data-sku-value-name="9"><span class="listbox__value">9 (Out of stock)</span></div></div>
          <select class="listbox__native"><option value="-1"></option><option value="0"></option><option value="1"></option></select></span></div>
        <div class="vim x-sku"><span class="listbox-button"><button type="button"><span class="btn__label">Color:</span></button>
          <div role="listbox"><div role="option"><span class="listbox__value">Select</span></div><div role="option" data-sku-value-name="Hi-Res Yellow / Core Black"><span class="listbox__value">Hi-Res Yellow / Core Black</span></div></div></span></div>
      </div>
      <div class="ux-labels-values"><div class="ux-labels-values__labels-content">List price</div><div class="ux-labels-values__values-content">US $75.00</div></div>
      <div class="ux-labels-values"><div class="ux-labels-values__labels-content">Estimated total</div><div class="ux-labels-values__values-content">730,744.00 VND</div></div>
      <div class="section-title"><h2><span class="ux-textspans">Item specifics</span></h2></div>
      <div data-testid="ux-layout-section-evo" class="ux-layout-section-evo ux-layout-section--features">
        <dl class="ux-layout-section-evo__item"><div class="ux-layout-section-evo__col">
          <dt class="ux-labels-values__labels"><div class="ux-labels-values__labels-content"><span class="ux-textspans">Condition</span></div></dt>
          <dd class="ux-labels-values__values"><div class="ux-labels-values__values-content"><span data-testid="text"><span class="ux-textspans">New with box: This item is brand new</span></span><span><span class="ux-textspans">Read more about the condition</span></span></div></dd>
          <dt class="ux-labels-values__labels"><div class="ux-labels-values__labels-content"><span class="ux-textspans">Brand</span></div></dt>
          <dd class="ux-labels-values__values"><div class="ux-labels-values__values-content"><span class="ux-textspans">adidas</span></div></dd>
          <dt class="ux-labels-values__labels"><div class="ux-labels-values__labels-content"><span class="ux-textspans">Department</span></div></dt>
          <dd class="ux-labels-values__values"><div class="ux-labels-values__values-content"><span class="ux-textspans">Men</span></div></dd>
        </div></dl>
      </div>
      <dl><dt class="ux-labels-values__labels">Shipping:</dt><dd class="ux-labels-values__values">May not ship to Vietnam</dd></dl>
    `)

    const product = extractProduct()

    expect(product.price).toBe(28)
    expect(product.variants).toEqual([
      { name: 'US Shoe Size', values: ['8', '9'] },
      { name: 'Color', values: ['Hi-Res Yellow / Core Black'] },
    ])
    expect(product.itemSpecifics).toEqual({ Condition: 'New with box: This item is brand new', Brand: 'adidas', Department: 'Men' })
  })

  it('prefers the UK listing DOM price over JSON-LD and upgrades the JSON-LD image', () => {
    loadFixture('https://www.ebay.co.uk/itm/345678901234', `
      ${productJsonLd({
        name: 'Vintage Mug',
        offers: { price: '12.50', priceCurrency: 'GBP' },
        image: 'https://i.ebayimg.com/images/g/MMM/s-l300.jpg',
      })}
      <h1 class="x-item-title__mainTitle">Vintage Mug</h1>
      <div class="x-price-primary"><span class="ux-textspans">£11.99</span></div>
    `)

    const product = extractProduct()

    expect(product.price).toBe(11.99)
    expect(product.currency).toBe('GBP')
    expect(product.images).toEqual(['https://i.ebayimg.com/images/g/MMM/s-l1600.jpg'])
  })
})

describe('Walmart __NEXT_DATA__ (real page 18256507800, 2026-09-05)', () => {
  it('reads price, images, specifics, variants and the real description from __NEXT_DATA__', () => {
    const nextData = {
      props: { pageProps: { initialData: { data: {
        product: {
          name: 'Stanley Quencher Flowstate 30oz Hibiscus Stainless Steel Tumbler',
          usItemId: '18256507800', brand: 'Stanley', upc: '041604419843', model: '10-10827-512',
          priceInfo: { currentPrice: { currencyUnit: 'USD', price: 24.97, priceString: '$24.97' } },
          imageInfo: { allImages: [
            { id: 'a', url: 'https://i5.walmartimages.com/seo/The-Quencher_2c58f9f9.jpeg' },
            { id: 'b', url: 'https://i5.walmartimages.com/asr/709c863e.jpeg' },
          ] },
          variantCriteria: [
            { name: 'Volume Capacity', variantList: [{ id: 'v30', name: '30 oz' }, { id: 'v40', name: '40 oz' }] },
            { name: 'Actual Color', variantList: [{ id: 'c1', name: 'Chili' }, { id: 'c2', name: 'Hibiscus' }] },
          ],
        },
        idml: {
          shortDescription: 'The Stanley Quencher Flowstate 30oz tumbler has a comfy handle.',
          longDescription: '<ul><li>Stanley</li></ul>',
          specifications: [{ name: 'Volume capacity', value: '30 oz' }, { name: 'Material', value: 'Stainless Steel' }],
        },
      } } } },
    }
    loadFixture('https://www.walmart.com/ip/Stanley-Quencher/18256507800', `
      <meta property="og:description" content="Buy Stanley Quencher Flowstate 30oz Hibiscus Stainless Steel Tumbler at Walmart." />
      <script type="application/ld+json">${JSON.stringify({ '@context': 'https://schema.org', '@type': 'WebPage', name: 'x' })}</script>
      <h1>Stanley Quencher</h1>
      <span itemprop="price">USD</span>
      <script id="__NEXT_DATA__" type="application/json">${JSON.stringify(nextData)}</script>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Walmart')
    expect(product.sourceProductId).toBe('18256507800')
    expect(product.title).toBe('Stanley Quencher Flowstate 30oz Hibiscus Stainless Steel Tumbler')
    expect(product.price).toBe(24.97)
    expect(product.currency).toBe('USD')
    expect(product.images).toEqual([
      'https://i5.walmartimages.com/seo/The-Quencher_2c58f9f9.jpeg',
      'https://i5.walmartimages.com/asr/709c863e.jpeg',
    ])
    expect(product.itemSpecifics).toMatchObject({ Brand: 'Stanley', UPC: '041604419843', Model: '10-10827-512', 'Volume capacity': '30 oz', Material: 'Stainless Steel' })
    expect(product.variants).toEqual([
      { name: 'Volume Capacity', values: ['30 oz', '40 oz'] },
      { name: 'Actual Color', values: ['Chili', 'Hibiscus'] },
    ])
    // og:description chỉ là "Buy X at Walmart." — phải lấy mô tả thật từ idml.
    expect(product.description).toBe('The Stanley Quencher Flowstate 30oz tumbler has a comfy handle.')
  })
})

describe('AliExpress item page (real page 1005013091034052, 2026-09-05)', () => {
  it('reads VND from JSON-LD, upgrades thumbnails, keeps sku groups and drops the footer dl', () => {
    loadFixture('https://vi.aliexpress.com/item/1005013091034052.html', `
      ${productJsonLd({
        name: 'Stanley Quencher H2.0 40oz Tumbler',
        brand: { name: 'STANLEY' },
        image: ['https://ae-pic-a1.aliexpress-media.com/kf/Saf714ecf.jpg'],
        offers: { price: '555571', priceCurrency: 'VND' },
      })}
      <span class="price-default--current--F8OlYIo">₫555,571</span>
      <div class="slider--wrap--x"><img src="https://ae-pic-a1.aliexpress-media.com/kf/S803ead42.jpg_220x220q75.jpg_.avif" /><img src="https://ae-pic-a1.aliexpress-media.com/kf/Saf714ecf.jpg_220x220q75.jpg_.avif" /></div>
      <div class="sku-item--property--HuasaIz"><div class="sku-item--title--Z0HLO87"><span>Capacity:&nbsp;<span>1.18L</span></span></div>
        <div class="sku-item--box--Lrl6ZXB"><div class="sku-item--skus--StEhULs"><div class="sku-item--selected--ITGY_EO sku-item--text--hYfAukP" title="1.18L"><span>1.18L</span></div></div></div></div>
      <div class="sku-item--property--HuasaIz"><div class="sku-item--title--Z0HLO87"><span>Color:&nbsp;<span>Storm Sea</span></span></div>
        <div class="sku-item--box--Lrl6ZXB"><div class="sku-item--skus--StEhULs"><div class="sku-item--image--jMUnnGA"><img alt="Storm Sea" src="https://ae-pic-a1.aliexpress-media.com/kf/S1.jpg_80x80.jpg" /></div><div class="sku-item--image--jMUnnGA"><img alt="Frost white" src="https://ae-pic-a1.aliexpress-media.com/kf/S2.jpg_80x80.jpg" /></div></div></div></div>
      <div class="specification--list--GZuXzRX">
        <div class="specification--prop--Jh28bKu"><div class="specification--title--SfH3sA8"><span>High-concerned chemical</span></div><div class="specification--desc--Dxx6W0W" title="none"><span>none</span></div></div>
        <div class="specification--prop--Jh28bKu"><div class="specification--title--SfH3sA8"><span>Thermos Material</span></div><div class="specification--desc--Dxx6W0W"><span>Stainless Steel</span></div></div>
      </div>
      <footer><div class="sf-siteIntro"><dl><dt>Help</dt><dd>Customer Service, Disputes &amp; Reports</dd></dl></div></footer>
    `)

    const product = extractProduct()

    expect(product.source).toBe('AliExpress')
    expect(product.sourceProductId).toBe('1005013091034052')
    expect(product.price).toBe(555571)
    expect(product.currency).toBe('VND')
    // Thumb "…jpg_220x220q75.jpg_.avif" phải về ảnh gốc và trùng với ảnh JSON-LD thì gộp
    expect(product.images).toEqual([
      'https://ae-pic-a1.aliexpress-media.com/kf/Saf714ecf.jpg',
      'https://ae-pic-a1.aliexpress-media.com/kf/S803ead42.jpg',
    ])
    expect(product.variants).toEqual([
      { name: 'Capacity', values: ['1.18L'] },
      { name: 'Color', values: ['Storm Sea', 'Frost white'] },
    ])
    expect(product.itemSpecifics).toEqual({ Brand: 'STANLEY', 'High-concerned chemical': 'none', 'Thermos Material': 'Stainless Steel' })
  })
})

describe('Etsy listing (real page 4388993275, 2026-09-05)', () => {
  it('reads VND from priceSpecification, ImageObject contentURL and strips prices from variation options', () => {
    loadFixture('https://www.etsy.com/listing/4388993275/christmas-cat-shirt', `
      ${productJsonLd({
        name: 'Christmas Cat Comfort Colors Shirt',
        brand: { name: 'thesmalltowngiftco' },
        sku: '4388993275',
        image: [
          { '@type': 'ImageObject', contentURL: 'https://i.etsystatic.com/54799842/r/il/3ffd85/7348667479/il_794xN.7348667479_2yov.jpg' },
          { '@type': 'ImageObject', contentURL: 'https://i.etsystatic.com/54799842/r/il/7825cf/7348667571/il_fullxfull.7348667571_rb0s.jpg' },
        ],
        offers: { '@type': 'Offer', price: '454270', priceSpecification: [
          { '@type': 'UnitPriceSpecification', priceCurrency: 'VND', minPrice: '454270', maxPrice: '711846' },
          { '@type': 'UnitPriceSpecification', priceType: 'https://schema.org/StrikethroughPrice', price: '825895' },
        ] },
      })}
      <div data-buy-box-region="price"><p class="wt-text-title-larger">Now Price: 454,270₫+</p></div>
      <label for="variation-selector-0">Colors</label>
      <select id="variation-selector-0"><option>Select a color</option><option>White (454,270₫ - 711,846₫)</option><option>Crunchberry (605,785₫ - 711,846₫)</option></select>
      <label for="variation-selector-1">Sizes</label>
      <select id="variation-selector-1"><option>Select a size</option><option>S (454,270₫ - 605,785₫)</option><option>M (605,785₫)</option><option>2XL</option></select>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Etsy')
    expect(product.sourceProductId).toBe('4388993275')
    expect(product.price).toBe(454270)
    expect(product.currency).toBe('VND')
    expect(product.images).toEqual([
      'https://i.etsystatic.com/54799842/r/il/3ffd85/7348667479/il_fullxfull.7348667479_2yov.jpg',
      'https://i.etsystatic.com/54799842/r/il/7825cf/7348667571/il_fullxfull.7348667571_rb0s.jpg',
    ])
    expect(product.variants).toEqual([
      { name: 'Colors', values: ['White', 'Crunchberry'] },
      { name: 'Sizes', values: ['S', 'M', '2XL'] },
    ])
    expect(product.itemSpecifics).toEqual({ Brand: 'thesmalltowngiftco', 'SKU nguồn': '4388993275' })
  })
})

describe('Zoro product page (real page G8579697, 2026-09-05)', () => {
  it('reads ImageObject contentUrl images and dt/dd pairs wrapped in attribute-group divs', () => {
    loadFixture('https://www.zoro.com/dewalt-cordless-drill-kit-dcd771c2/i/G8579697/', `
      ${productJsonLd({
        name: '1/2 in, 20V DC Cordless Drill Kit, Battery Included',
        sku: 'G8579697', mpn: 'DCD771C2', brand: { '@type': 'Brand', name: 'Dewalt' },
        image: [
          { '@type': 'ImageObject', contentUrl: 'https://www.zoro.com/static/cms/product/large/Z0qOGyjcpEx_.JPG', thumbnailUrl: 'https://www.zoro.com/static/cms/product/petit/Z0qOGyjcpEx_.JPG' },
          { '@type': 'ImageObject', contentUrl: 'https://www.zoro.com/static/cms/product/large/Z0qOGyjcpEx1.JPG' },
        ],
        offers: { '@type': 'Offer', price: '141.99', priceCurrency: 'USD' },
      })}
      <span class="price">original price: $179.00</span><span class="price">new price: $141.99 /ea</span>
      <div id="specifications" class="product-specifications"><dl class="attributes-grid">
        <div class="attribute-group"><dt class="attribute-name"> MFR # </dt> <dd>DCD771C2</dd></div>
        <div class="attribute-group"><dt class="attribute-name"> Zoro # </dt> <dd>G8579697</dd></div>
        <div class="attribute-group"><dt class="attribute-name"> Chuck Size </dt> <dd>1/2 in</dd></div>
      </dl></div>
      <footer><dl><dt>Customer Service</dt><dd>Contact us</dd></dl></footer>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Zoro')
    expect(product.sourceProductId).toBe('G8579697')
    expect(product.price).toBe(141.99)
    expect(product.currency).toBe('USD')
    expect(product.images).toEqual([
      'https://www.zoro.com/static/cms/product/large/Z0qOGyjcpEx_.JPG',
      'https://www.zoro.com/static/cms/product/large/Z0qOGyjcpEx1.JPG',
    ])
    expect(product.itemSpecifics).toEqual({
      Brand: 'Dewalt', MPN: 'DCD771C2', 'SKU nguồn': 'G8579697',
      'MFR #': 'DCD771C2', 'Zoro #': 'G8579697', 'Chuck Size': '1/2 in',
    })
    expect(product.itemSpecifics).not.toHaveProperty('Customer Service')
  })
})

describe('Zoro single-photo page (real page G6125397, 2026-09-06)', () => {
  it('drops the OneTrust consent-banner logo and folds thum/large sizes into one full-size image', () => {
    // Trang chỉ có một ảnh: JSON-LD cho /full/, DOM cho /large/ và /thum/ của cùng file; bộ quét ảnh dự phòng
    // (dưới 4 ảnh) vớ luôn logo Zoro trong banner cookie OneTrust (cdn.cookielaw.org, 1405px).
    loadFixture('https://www.zoro.com/stanley-16-oz-straight-claw-hammer/i/G6125397/', `
      ${productJsonLd({
        name: '16 oz Straight Claw Hammer, 12 in L Fiberglass Handle, Steel Head',
        sku: 'G6125397', mpn: 'STHT51511', brand: { '@type': 'Brand', name: 'Stanley' },
        image: [{ '@type': 'ImageObject', contentUrl: 'https://www.zoro.com/static/cms/product/full/Z1xM3ymcpEx_.JPG' }],
        offers: { '@type': 'Offer', price: '17.49', priceCurrency: 'USD' },
      })}
      <img src="https://www.zoro.com/static/cms/product/thum/Z1xM3ymcpEx_.JPG" width="100" />
      <img src="https://www.zoro.com/static/cms/product/large/Z1xM3ymcpEx_.JPG" width="600" />
      <div id="onetrust-consent-sdk"><div id="onetrust-pc-sdk" class="otPcTab ot-hide"><div class="ot-pc-header"><div class="ot-pc-logo">
        <img src="https://cdn.cookielaw.org/logos/882a194b/zoro-logo-color-one-line-300dpi.png" width="1405" />
      </div></div></div></div>
    `)
    // jsdom không tải ảnh: naturalWidth luôn 0, giả lập theo width như trình duyệt thật.
    document.querySelectorAll('img').forEach((img) => Object.defineProperty(img, 'naturalWidth', { value: Number(img.getAttribute('width') || 0) }))

    const product = extractProduct()

    expect(product.source).toBe('Zoro')
    expect(product.images).toEqual(['https://www.zoro.com/static/cms/product/full/Z1xM3ymcpEx_.JPG'])
  })
})

describe('Staples product page (real page 2730291, 2026-09-05)', () => {
  it('reads productAttributes, upgrades 90px thumbs to 1200 and skips logo images', () => {
    loadFixture('https://www.staples.com/hp-64-black-ink-cartridge/product_2730291', `
      ${productJsonLd({
        name: 'HP 64 Black Standard Yield Ink Cartridge, Prints Up to 200 Pages (N9J90AN#140)',
        sku: '2730291', brand: { '@type': 'Brand', name: 'HP' },
        image: ['https://www.staples-3p.com/s7/is/image/Staples/C057A0FE_sc7?wid=512&hei=512'],
        offers: { '@type': 'Offer', priceCurrency: 'USD', price: 25.89 },
        specifications: { productAttributes: [
          { name: 'Next Day Delivery', value: 'Yes' },
          { name: 'Supply Type', value: 'Ink' },
          { name: 'Yield Type 1 Color', value: 'Black' },
        ] },
      })}
      <div class="image-gallery-ux2dot0__thumbs"><img src="https://www.staples-3p.com/s7/is/image/Staples/C057A0FE_sc7?wid=90&hei=90" /><img src="https://www.staples-3p.com/s7/is/image/Staples/A51168BD_sc7?wid=90&hei=90" /></div>
      <div class="image-gallery-ux2dot0__image_element_wrapper"><img src="https://www.staples-3p.com/s7/is/image/Staples/C057A0FE_sc7?wid=700&hei=700" /><img src="data:image/svg+xml,%3Csvg%3E" /></div>
      <div class="product-image-promo"><img src="https://www.staples-3p.com/s7/is/content/Staples/home-banners/nad_staples_logo2.png" /></div>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Staples')
    expect(product.sourceProductId).toBe('2730291')
    expect(product.price).toBe(25.89)
    expect(product.currency).toBe('USD')
    expect(product.images).toEqual([
      'https://www.staples-3p.com/s7/is/image/Staples/C057A0FE_sc7?wid=1200&hei=1200',
      'https://www.staples-3p.com/s7/is/image/Staples/A51168BD_sc7?wid=1200&hei=1200',
    ])
    expect(product.itemSpecifics).toEqual({ Brand: 'HP', 'SKU nguồn': '2730291', 'Supply Type': 'Ink', 'Yield Type 1 Color': 'Black' })
  })
})

describe('Staples product page with logo in og:image (real page 24665620, 2026-09-06)', () => {
  it('drops the Staples logo that og:image points to instead of a product photo', () => {
    // og:image của trang Staples là logo nad_staples_logo2.png (home-banners), lọt vào danh sách qua bộ đọc og:image chung.
    loadFixture('https://www.staples.com/bostitch-titan-heavy-duty-desktop-stapler/product_24665620', `
      <meta property="og:image" content="//assets.staples-static.com/sbd/cre/products/home-banners/20190414/images/nad_staples_logo2.png" />
      ${productJsonLd({
        name: 'Bostitch Titan Heavy Duty Desktop Stapler, 50-Sheet Capacity, Black (B615-BLK-VP)',
        sku: '24665620', mpn: 'B615-BLK-VP', brand: { '@type': 'Brand', name: 'Bostitch' },
        image: ['https://www.staples-3p.com/s7/is/image/Staples/D495E95A_sc7?wid=512&hei=512'],
        offers: { '@type': 'Offer', priceCurrency: 'USD', price: 11.99 },
      })}
      <div class="image-gallery-ux2dot0__thumbs"><img src="https://www.staples-3p.com/s7/is/image/Staples/954ABC5F_sc7?wid=90&hei=90" /></div>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Staples')
    expect(product.price).toBe(11.99)
    expect(product.images).toEqual([
      'https://www.staples-3p.com/s7/is/image/Staples/D495E95A_sc7?wid=1200&hei=1200',
      'https://www.staples-3p.com/s7/is/image/Staples/954ABC5F_sc7?wid=1200&hei=1200',
    ])
  })
})

describe('Shopify ProductGroup (real page allbirds.com, 2026-09-05)', () => {
  it('groups hasVariant into size/color values and dedupes width-variants of the same image', () => {
    loadFixture('https://www.allbirds.com/products/mens-tree-runner-nz-medium-grey', `
      <meta property="og:type" content="product" />
      <script type="application/ld+json">${JSON.stringify({
        '@context': 'https://schema.org', '@type': 'ProductGroup', name: "Men's Tree Runner NZ",
        productGroupID: 'MENS_TREE_RUNNER_NZ', sku: 'MENS_TREE_RUNNER_NZ', brand: { '@type': 'Brand', name: 'Allbirds' },
        variesBy: ['https://schema.org/size', 'https://schema.org/color'],
        image: [
          'https://www.allbirds.com/cdn/shop/files/A11959_Tree_Runner_LEFT-2000x2000.png?v=1&width=100',
          'https://www.allbirds.com/cdn/shop/files/A11959_Tree_Runner_LEFT-2000x2000.png?v=1&width=600',
          'https://www.allbirds.com/cdn/shop/files/preview_images/99ea42d721a54ab7.thumbnail.0000000000.jpg',
        ],
        offers: { '@type': 'Offer', priceCurrency: 'USD', price: 100 },
        hasVariant: [
          { '@type': 'Product', url: 'https://www.allbirds.com/products/mens-tree-runner-nz-blizzard-verdant-green?size=8' },
          { '@type': 'Product', url: 'https://www.allbirds.com/products/mens-tree-runner-nz-blizzard-verdant-green?size=8.5' },
          { '@type': 'Product', name: 'Tree Runner - Medium Grey / 9', size: '9', color: 'Medium Grey', url: 'https://www.allbirds.com/products/mens-tree-runner-nz-medium-grey?variant=123' },
        ],
      })}</script>
      <h1 class="font-serif">Men's Tree Runner NZ</h1>
      <select id="country-selector" aria-label="Select country"><option>Vietnam</option><option>United States</option></select>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Website')
    expect(product.sourceProductId).toBe('allbirds.com:MENS_TREE_RUNNER_NZ')
    expect(product.price).toBe(100)
    expect(product.images).toEqual(['https://www.allbirds.com/cdn/shop/files/A11959_Tree_Runner_LEFT-2000x2000.png'])
    expect(product.variants).toEqual([
      { name: 'Size', values: ['8', '8.5', '9'] },
      { name: 'Color', values: ['Medium Grey'] },
    ])
  })
})

describe('Shopify headless ProductGroup without group-level offers (real page gymshark.com, 2026-09-06)', () => {
  it('takes the lowest hasVariant offer as price when the ProductGroup itself has no offers', () => {
    // Gymshark (Shopify Hydrogen): ProductGroup có name/image/hasVariant nhưng không có offers; mỗi hasVariant Product mới có offers.
    loadFixture('https://www.gymshark.com/products/gymshark-crest-oversized-t-shirt-ss-tops-black-ss26', `
      <script src="https://cdn.shopify.com/s/files/1/0156/6146/t/1/assets/app.js"></script>
      ${productJsonLd({
        '@type': 'ProductGroup',
        name: 'Crest Oversized T-Shirt', productGroupID: 'A4C5A-BB2J', brand: { '@type': 'Brand', name: 'Gymshark' },
        image: ['https://cdn.shopify.com/s/files/1/0156/6146/files/images-CrestOversizedT_ShirtGSBlackA4C5A_BB2J_0484_V2.jpg?v=1'],
        hasVariant: [
          { '@type': 'Product', name: 'Crest Oversized T-Shirt', sku: 'A4C5A-BB2J', mpn: 'A4C5A-BB2J-XS', size: 'xs', offers: { '@type': 'Offer', price: 26, priceCurrency: 'USD' } },
          { '@type': 'Product', name: 'Crest Oversized T-Shirt', sku: 'A4C5A-BB2J', mpn: 'A4C5A-BB2J-S', size: 's', offers: { '@type': 'Offer', price: 26, priceCurrency: 'USD' } },
        ],
      })}
      <h1>Crest Oversized T-Shirt</h1>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Website')
    expect(product.title).toBe('Crest Oversized T-Shirt')
    expect(product.price).toBe(26)
    expect(product.currency).toBe('USD')
    expect(product.images).toEqual(['https://cdn.shopify.com/s/files/1/0156/6146/files/images-CrestOversizedT_ShirtGSBlackA4C5A_BB2J_0484_V2.jpg'])
    expect(product.variants).toEqual([{ name: 'Size', values: ['xs', 's'] }])
  })
})

describe('Amazon layout 2025 (real page 2026-09-04)', () => {
  it('reads VND, clean gallery images, specifics and inline variants without JSON-LD', () => {
    loadFixture('https://www.amazon.com/dp/B0DR9Q1Q6L', `
      <h1 id="productTitle">  Classic Cotton Shirt  </h1>
      <span class="a-price"><span class="a-offscreen"></span></span>
      <div id="corePrice_feature_div"><span class="priceToPay"><span class="a-offscreen">VND1,173,262</span></span></div>
      <img id="landingImage" src="https://m.media-amazon.com/images/I/shirt-front._AC_SX679_.jpg"
        data-a-dynamic-image='{"https://m.media-amazon.com/images/I/shirt-front._AC_SX679_.jpg":[679,679],"https://m.media-amazon.com/images/I/shirt-back.jpg":[1500,1500]}' />
      <ul id="altImages">
        <li><img src="https://m.media-amazon.com/images/I/shirt-front._AC_US40_.jpg" /></li>
        <li><img src="https://m.media-amazon.com/images/I/shirt-video._SS40_PKplay-button_.jpg" /></li>
        <li><img src="https://m.media-amazon.com/images/I/shirt-video2._SX35_SY46._CR0,0,35,46_BG85,85,85_BR-120_PKdp-play-icon-overlay__.jpg" /></li>
        <li><img src="https://m.media-amazon.com/images/G/01/x-locale/common/transparent-pixel._V_.gif" /></li>
      </ul>
      <div id="productOverview_feature_div"><table>
        <tr><td>Brand</td><td>Acme</td></tr><tr><td>Color</td><td>Black</td></tr>
      </table></div>
      <div id="detailBullets_feature_div"><ul>
        <li><span><span>Item model number\u200e :</span><span>SHIRT-01</span></span></li>
        <li><span><span>ASIN\u200e :</span><span>B0DR9Q1Q6L</span></span></li>
        <li><span><span>Customer Reviews\u200e :</span><span>4.8 out of 5 stars 12,345 ratings</span></span></li>
        <li><span><span>Best Sellers Rank\u200e :</span><span>#12 in Home & Kitchen</span></span></li>
      </ul></div>
      <div id="inline-twister-row-color_name">
        <span id="inline-twister-dim-title-color_name">Color: Black</span>
        <ul><li><img alt="Black" /></li><li><img alt="Blue" /></li><li><img alt="White" /></li></ul>
      </div>
      <div id="inline-twister-row-size_name">
        <span id="inline-twister-dim-title-size_name">Size: Large</span>
        <span id="inline-twister-expanded-dimension-text-size_name">Large</span>
      </div>
      <div id="feature-bullets"><ul><li><span class="a-list-item">Soft cotton fabric.</span></li><li><span class="a-list-item">Machine washable.</span></li></ul></div>
      <footer><dl><dt>Help</dt><dd>Contact customer service</dd></dl></footer>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Amazon')
    expect(product.sourceProductId).toBe('B0DR9Q1Q6L')
    expect(product.title).toBe('Classic Cotton Shirt')
    expect(product.price).toBe(1173262)
    expect(product.currency).toBe('VND')
    expect(product.images).toEqual([
      'https://m.media-amazon.com/images/I/shirt-front.jpg',
      'https://m.media-amazon.com/images/I/shirt-back.jpg',
    ])
    expect(product.images.every((url) => !/PKplay-button|play-icon-overlay|\.gif|\._AC_(?:SX679|US40)_/.test(url))).toBe(true)
    expect(new Set(product.images).size).toBe(product.images.length)
    expect(product.itemSpecifics).toMatchObject({ Brand: 'Acme', Color: 'Black', 'Item model number': 'SHIRT-01', ASIN: 'B0DR9Q1Q6L' })
    expect(product.itemSpecifics).not.toHaveProperty('Help')
    expect(product.itemSpecifics).not.toHaveProperty('Customer Reviews')
    expect(product.itemSpecifics).not.toHaveProperty('Best Sellers Rank')
    expect(product.variants).toEqual([
      { name: 'Color', values: ['Black', 'Blue', 'White'] },
      { name: 'Size', values: ['Large'] },
    ])
    expect(product.description).toBe('Soft cotton fabric.\nMachine washable.')
  })

  it('prefers the current core price over an earlier struck-through GBP price', () => {
    loadFixture('https://www.amazon.co.uk/dp/B0EXAMPLE1', `
      <h1 id="productTitle">Cotton Shirt</h1>
      <span class="a-price a-text-price"><span class="a-offscreen">£19.99</span></span>
      <div id="corePriceDisplay_desktop_feature_div"><span class="priceToPay"><span class="a-offscreen">£12.99</span></span></div>
      <img id="landingImage" src="https://m.media-amazon.com/images/I/shirt.jpg" />
    `)

    const product = extractProduct()

    expect(product.price).toBe(12.99)
    expect(product.currency).toBe('GBP')
  })

  it('still reads the legacy USD price and color twister', () => {
    loadFixture('https://www.amazon.com/dp/B0EXAMPLE2', `
      <h1 id="productTitle">Legacy Cotton Shirt</h1>
      <span id="priceblock_ourprice">$9.99</span>
      <img id="landingImage" src="https://m.media-amazon.com/images/I/legacy-shirt.jpg" />
      <div id="twister"><div id="variation_color_name">
        <span class="a-form-label">Color:</span>
        <ul><li><span class="a-button-text">Black</span></li><li><span class="a-button-text">White</span></li></ul>
      </div></div>
    `)

    const product = extractProduct()

    expect(product.price).toBe(9.99)
    expect(product.currency).toBe('USD')
    expect(product.variants).toEqual([{ name: 'Color', values: ['Black', 'White'] }])
  })
})

describe('Amazon apparel "Product facts" layout (real pages B0D3VHRVDC and B078LD1SMG, 2026-09-06)', () => {
  it('reads About this item bullets and product-facts rows when feature-bullets and overview are absent', () => {
    // Trang quần áo Amazon 2024+ không có #feature-bullets / #productOverview_feature_div: mô tả và thuộc tính
    // (Fabric type, Care instructions, Origin, Closure type) nằm trong #productFactsDesktopExpander.
    loadFixture('https://www.amazon.com/dp/B0D3VHRVDC', `
      <h1 id="productTitle">Mens Oversized Acid Wash T Shirt</h1>
      <div id="corePriceDisplay_desktop_feature_div"><span class="priceToPay"><span class="a-offscreen">$25.99</span></span></div>
      <img id="landingImage" src="https://m.media-amazon.com/images/I/tee-front._AC_SX679_.jpg" />
      <div id="productFactsDesktopExpander" class="a-expander-content">
        <div class="a-fixed-left-grid product-facts-detail"><div class="a-fixed-left-grid-inner">
          <div class="a-fixed-left-grid-col a-col-left"><span style="font-weight: 600;"><span class="a-color-base">Fabric type</span></span></div>
          <div class="a-fixed-left-grid-col a-col-right"><span style="font-weight: 400;"><span class="a-color-base">100% Cotton</span></span></div>
        </div></div>
        <div class="a-fixed-left-grid product-facts-detail"><div class="a-fixed-left-grid-inner">
          <div class="a-fixed-left-grid-col a-col-left"><span><span class="a-color-base">Care instructions</span></span></div>
          <div class="a-fixed-left-grid-col a-col-right"><span><span class="a-color-base">Machine Wash</span></span></div>
        </div></div>
        <div class="a-fixed-left-grid product-facts-detail"><div class="a-fixed-left-grid-inner">
          <div class="a-fixed-left-grid-col a-col-left"><span><span class="a-color-base">Origin</span></span></div>
          <div class="a-fixed-left-grid-col a-col-right"><span><span class="a-color-base">Imported</span></span></div>
        </div></div>
        <div class="a-expander-content a-expander-partial-collapse-content">
          <h3 class="product-facts-title"> About this item </h3>
          <ul class="a-unordered-list a-vertical a-spacing-small">
            <li><span class="a-list-item a-size-base a-color-base">【Material】Made of 100% pure cotton, soft and breathable.</span></li>
            <li><span class="a-list-item a-size-base a-color-base">【Fit】Oversized loose fit, drop shoulder.</span></li>
          </ul>
        </div>
      </div>
      <div id="detailBullets_feature_div"><ul>
        <li><span><span>Department‎ :</span><span>mens</span></span></li>
        <li><span><span>ASIN‎ :</span><span>B0D3VRD52M</span></span></li>
      </ul></div>
    `)

    const product = extractProduct()

    expect(product.source).toBe('Amazon')
    expect(product.price).toBe(25.99)
    expect(product.description).toBe('【Material】Made of 100% pure cotton, soft and breathable.\n【Fit】Oversized loose fit, drop shoulder.')
    expect(product.itemSpecifics).toMatchObject({
      'Fabric type': '100% Cotton',
      'Care instructions': 'Machine Wash',
      Origin: 'Imported',
      Department: 'mens',
      ASIN: 'B0D3VRD52M',
    })
    expect(product.itemSpecifics).not.toHaveProperty('About this item')
  })
})

describe('currency from IP-converted prices (real-page review 2026-09-04)', () => {
  it('reads VND when the code is glued to the number (Amazon shows VND1,173,262 to Vietnamese IPs)', () => {
    expect(parsePrice('VND1,173,262')).toEqual({ price: 1173262, currency: 'VND' })
    expect(parsePrice('₫555,404')).toEqual({ price: 555404, currency: 'VND' })
    expect(detectCurrency('GBP 1.45')).toBe('GBP')
    expect(detectCurrency('USD1.45')).toBe('USD')
  })

  it('takes priceCurrency from priceSpecification when the offer omits it (Etsy)', () => {
    expect(parsePrice({ price: '454270', priceSpecification: [{ '@type': 'UnitPriceSpecification', priceCurrency: 'VND' }] })).toEqual({ price: 454270, currency: 'VND' })
  })
})

describe('Walmart mở từ trang tìm kiếm (real page 17296107899, 2026-09-14)', () => {
  // Nhân viên bấm từ kết quả tìm kiếm: Walmart chuyển trang kiểu SPA nên #__NEXT_DATA__ vẫn là dữ liệu trang cũ.
  // Snapshot thật trên production khi đó: title lấy h1, mô tả "Buy … at Walmart.com", 0 thuộc tính, ảnh #2 là spark-icon.svg.
  const url = 'https://www.walmart.com/ip/Crescent-City-Crescent-City-Paperback-Box-Set-Paperback-9781639736386/17296107899?classType=REGULAR&athbdg=L1102&from=/search'
  const productNextData = (usItemId: string, name: string, images = [
    'https://i5.walmartimages.com/seo/Crescent-City-Paperback-Box-Set_2a329df5.jpeg',
    'https://i5.walmartimages.com/asr/63878b34-716e.jpeg',
  ]) => ({ props: { pageProps: { initialData: { data: {
    product: {
      name, usItemId, brand: 'Bloomsbury Publishing',
      priceInfo: { currentPrice: { currencyUnit: 'USD', price: 36.99 } },
      imageInfo: { allImages: images.map((image) => ({ url: image })) },
    },
    idml: {
      shortDescription: 'With this beautiful 3 -book box set, discover the #1 bestselling Crescent City series by Sarah J. Maas.',
      specifications: [{ name: 'Author', value: 'Sarah J. Maas' }, { name: 'Book Format', value: 'Paperback' }],
    },
  } } } } })
  const searchNextData = { page: '/search', props: { pageProps: { initialData: { searchResult: { itemStacks: [] } } } } }
  const pageBody = (nextData: unknown) => `
    <meta property="og:description" content="Buy Crescent City Paperback Box Set (Paperback) at Walmart.com" />
    <meta property="og:image" content="https://i5.walmartimages.com/seo/Crescent-City-Paperback-Box-Set_2a329df5.jpeg" />
    <h1>Crescent City Paperback Box Set (Paperback)</h1>
    <span itemprop="price">$36.99</span>
    <img src="https://i5.walmartimages.com/dfw/63fd9f59-14e2/9d304ce6/v1/spark-icon.svg" width="200" />
    <img src="https://i5.walmartimages.com/asr/63878b34-716e.jpeg" width="600" />
    <script id="__NEXT_DATA__" type="application/json">${JSON.stringify(nextData)}</script>
  `
  const productHtml = (nextData: unknown) => `<!doctype html><html><head><title>Walmart.com</title></head><body><script id="__NEXT_DATA__" type="application/json">${JSON.stringify(nextData)}</script></body></html>`
  // jsdom không tải ảnh: naturalWidth luôn 0, giả lập theo width như trình duyệt thật.
  const fakeImageWidths = () => document.querySelectorAll('img').forEach((img) => Object.defineProperty(img, 'naturalWidth', { value: Number(img.getAttribute('width') || 0) }))

  it('refuses stale search-page __NEXT_DATA__ instead of importing og:description, no specifics and an svg icon', () => {
    loadFixture(url, pageBody(searchNextData))
    fakeImageWidths()
    expect(() => extractProduct()).toThrow(/F5/)
  })

  it('refuses __NEXT_DATA__ that belongs to another item after client-side navigation', () => {
    loadFixture(url, pageBody(productNextData('999999999', 'Another Walmart Item')))
    fakeImageWidths()
    expect(() => extractProduct()).toThrow(/F5/)
  })

  it('re-reads the current URL when __NEXT_DATA__ is stale and uses that product data', async () => {
    loadFixture(url, pageBody(searchNextData))
    fakeImageWidths()
    const calls: string[] = []
    const product = await extractProductAsync(async (href) => {
      calls.push(href)
      return productHtml(productNextData('17296107899', 'Sarah J. Maas, Crescent City Paperback Box Set, 3 Book Collection'))
    })

    expect(calls).toEqual([url])
    expect(product.source).toBe('Walmart')
    expect(product.sourceProductId).toBe('17296107899')
    expect(product.title).toBe('Sarah J. Maas, Crescent City Paperback Box Set, 3 Book Collection')
    expect(product.price).toBe(36.99)
    expect(product.description).toBe('With this beautiful 3 -book box set, discover the #1 bestselling Crescent City series by Sarah J. Maas.')
    expect(product.itemSpecifics).toMatchObject({ Brand: 'Bloomsbury Publishing', Author: 'Sarah J. Maas', 'Book Format': 'Paperback' })
    expect(product.images).toEqual([
      'https://i5.walmartimages.com/seo/Crescent-City-Paperback-Box-Set_2a329df5.jpeg',
      'https://i5.walmartimages.com/asr/63878b34-716e.jpeg',
    ])
  })

  it('asks to reload with F5 when the re-read page is a bot check or has no matching product', async () => {
    loadFixture(url, pageBody(searchNextData))
    fakeImageWidths()
    await expect(extractProductAsync(async () => '<html><head><title>Robot or human?</title></head><body><h1>Robot or human?</h1></body></html>')).rejects.toThrow(/F5/)
    await expect(extractProductAsync(async () => productHtml(productNextData('999999999', 'Another Walmart Item')))).rejects.toThrow(/F5/)
    await expect(extractProductAsync(async () => { throw new TypeError('Failed to fetch') })).rejects.toThrow(/F5/)
  })

  it('keeps the fast path without fetching when __NEXT_DATA__ already matches the URL', async () => {
    loadFixture(url, pageBody(productNextData('17296107899', 'Sarah J. Maas, Crescent City Paperback Box Set, 3 Book Collection')))
    fakeImageWidths()
    const product = await extractProductAsync(async () => { throw new Error('không được gọi fetch khi dữ liệu trang đã đúng') })

    expect(product.itemSpecifics).toMatchObject({ Author: 'Sarah J. Maas' })
  })

  it('drops Walmart design-system svg icons from the DOM image fallback', () => {
    loadFixture(url, pageBody(productNextData('17296107899', 'Sarah J. Maas, Crescent City Paperback Box Set, 3 Book Collection', [])))
    fakeImageWidths()

    const product = extractProduct()

    expect(product.images.some((image) => /\.svg$|\/dfw\//i.test(image))).toBe(false)
    expect(product.images).toContain('https://i5.walmartimages.com/asr/63878b34-716e.jpeg')
  })
})
