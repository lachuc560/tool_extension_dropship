// @ts-nocheck: dữ liệu mẫu cố ý thiếu trường, giống file crawl thật.
/* Cases taken from the first real Muse crawl of the four priority sites. */
import { test } from 'vitest'
import assert from 'node:assert'
import Core from './core'

const CLOTHING = '/Clothing, Shoes & Accessories/Women';
const aspect = (name, over = {}) => ({ name, required: false, usage: 'OPTIONAL', mode: 'FREE_TEXT', variation: false, values: [], ...over });
const SIZE = aspect('Size', {
  required: true,
  mode: 'SELECTION_ONLY',
  values: ['2XS', 'XS', 'S', 'M', 'One Size', '1X', '2X'],
  sizesByType: { Regular: ['2XS', 'XS', 'S', 'M', 'One Size'], Plus: ['1X', '2X'] },
});
const clothes = (id, leaf) => ({
  id,
  path: `${CLOTHING}/Women's Clothing/${leaf}`,
  aspects: [
    aspect('Brand', { required: true }), SIZE, aspect('Color', { required: true }),
    aspect('Size Type', { required: true, mode: 'SELECTION_ONLY', values: ['Regular', 'Plus'] }),
    aspect('Material'), aspect('Fit'),
    aspect('Country of Origin', { mode: 'SELECTION_ONLY', values: ['China', 'United States', 'Vietnam'] }),
  ],
});
const catalog = {
  templates: ['t.xlsx'],
  headers: [],
  policies: null,
  categories: {
    1: clothes('1', 'Tops'),
    2: clothes('2', 'Dresses'),
    3: clothes('3', 'Shorts'),
    4: clothes('4', 'Outfits & Sets'),
    5: clothes('5', 'Pants'),
    6: {
      id: '6',
      path: `${CLOTHING}/Women's Bags & Handbags`,
      aspects: [aspect('Brand', { required: true }), aspect('Exterior Color', { required: true }), aspect('Exterior Material', { required: true })],
    },
  },
};
const cfg = Object.assign({}, Core.DEFAULT_CONFIG, {
  catalog, location: 'X', postal: '1', shippingProfile: 'S', returnProfile: 'R', paymentProfile: 'P',
  shippingCost: '0', fixedFee: '0', feePct: '10', marginPct: '10', quantity: '1', skuPrefix: 'T',
});
const record = (over = {}) => ({
  source_site: 'example.com',
  source_url: 'https://example.com/p/1',
  source_product_id: 'P1',
  brand: 'Brand',
  title: 'Soft Top',
  department: 'Women',
  breadcrumb: ['Women', 'Tops'],
  description_text: 'Soft and light.',
  attributes: {},
  images: ['https://cdn.example.com/1.jpg'],
  variants: [{ size: 'S', color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: 'M', color: 'Black', price: 50, currency: 'USD', in_stock: true }],
  ...over,
});
const parse = (records) => Core.parseImport(JSON.stringify(records), 'muse.json');
const one = (over) => parse([record(over)]).products[0];
const inCategory = (p, categoryId) => Object.assign({}, p, { edits: { categoryId } });
const suggested = (over) => {
  const hit = Core.suggestFromCatalog(one(over), cfg);
  return hit ? hit.categoryId : null;
};

test('Muse: the same product crawled from colour links folds into one listing', () => {
  const result = parse([
    record({ source_url: 'https://example.com/p/1?color=black', images: ['https://cdn.example.com/1.jpg'] }),
    record({
      source_url: 'https://example.com/p/1?color=red',
      images: ['https://cdn.example.com/2.jpg'],
      variants: [{ size: 'S', color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: 'S', color: 'Red', price: 50, currency: 'USD', in_stock: true }],
    }),
  ]);
  assert.strictEqual(result.products.length, 1);
  assert.strictEqual(result.mergedDuplicates, 1);
  assert.strictEqual(result.products[0].variants.length, 3);
  assert.strictEqual(result.products[0].images.length, 2);
});

test('Muse: its crawl notes never reach the description or specifics', () => {
  const p = one({
    description_text: 'Soft and light. NOTE: the Blue color in the source URL no longer appears on the live page.',
    attributes: { fit: 'Easy Fit. NOTE: price shown in VND on the page.' },
  });
  assert.strictEqual(p.description, 'Soft and light.');
  assert.strictEqual(p.attributes.fit, 'Easy Fit.');
  const kept = one({ description_text: 'Please note: only the pants come in Petite.' });
  assert.match(kept.description, /Please note/);
});

test('Muse: title decides the category, and what follows "with" does not count', () => {
  assert.strictEqual(suggested({ title: 'Stretch Mini Skirt with Built-in Shorts', breadcrumb: ['Women', 'Bottoms', 'Skirts'] }), null);
  assert.strictEqual(suggested({ title: 'Washable Flared Mini Skirt', breadcrumb: ['Women', 'Dresses + Skirts', 'Skirts'] }), null);
  assert.strictEqual(suggested({ title: 'Cross Strappy Heels', breadcrumb: ['Women', 'Shoes'] }), null);
  assert.strictEqual(suggested({ title: 'Band Collar Shirtdress' }), '2');
  assert.strictEqual(suggested({ title: '2Pcs Set Wide Leg Pant with Pockets & Crewneck Top' }), '4');
  assert.strictEqual(suggested({ title: 'Breezy Wide Leg Pant with Pockets' }), '5');
});

test('Muse: Country of Origin takes the country out of the sentence', () => {
  const cases = [
    ['Made in Vietnam', 'Vietnam'],
    ['Made in USA of imported materials', 'United States'],
    ['Made in China (flax from France)', 'China'],
    ['Grown, spun, dyed and knit in Vietnam (per page FABRIC section)', 'Vietnam'],
  ];
  cases.forEach(([raw, want]) => {
    const p = inCategory(one({ attributes: { country_of_origin: raw } }), '1');
    assert.strictEqual(Core.aspectValue(p, Core.resolve(p, cfg), 'Country of Origin'), want);
    assert.ok(!Core.validate(p, cfg).some((i) => i.code === 'aspect-value'));
    assert.strictEqual(Core.buildListing(p, cfg).rows[0].specifics['c:country of origin'], want);
  });
  const unknown = inCategory(one({ attributes: { country_of_origin: 'Made in Atlantis' } }), '1');
  assert.ok(!Core.validate(unknown, cfg).some((i) => i.code === 'aspect-value'));
  assert.ok(!Core.buildListing(unknown, cfg).rows[0].specifics['c:country of origin']);
});

test('Muse: long fit and material text never go into a 65 character specific', () => {
  const p = inCategory(one({
    attributes: {
      material: 'Bamboo Blend Stretch Jersey: 69% Bamboo, 26% Polyamide, 5% Spandex',
      fit: `Easy Fit, Calf Length ${'and a long story about the silhouette '.repeat(4)}`,
    },
  }), '1');
  const { specifics } = Core.buildListing(p, cfg).rows[0];
  assert.strictEqual(specifics['c:material'], '69% Bamboo, 26% Polyamide, 5% Spandex');
  assert.ok(!specifics['c:fit']);
});

test('Muse: XXS and O/S take eBay spelling, and all plus sizes choose Plus', () => {
  const small = inCategory(one({ variants: [{ size: 'XXS', color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: 'O/S', color: 'Red', price: 50, currency: 'USD', in_stock: true }] }), '1');
  assert.ok(!Core.validate(small, cfg).some((i) => i.code === 'size-value'));
  assert.match(Core.buildListing(small, cfg).rows[0].relationshipDetails, /Size=2XS;One Size/);

  const plus = inCategory(one({ variants: [{ size: '1X', color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: '2X', color: 'Black', price: 50, currency: 'USD', in_stock: true }] }), '1');
  const view = Core.resolve(plus, cfg);
  assert.strictEqual(Core.aspectValue(plus, view, 'Size Type'), 'Plus');
  assert.ok(!Core.validate(plus, cfg).some((i) => i.code === 'size-value'));

  const mixed = inCategory(one({ variants: [{ size: 'M', color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: '1X', color: 'Black', price: 50, currency: 'USD', in_stock: true }] }), '1');
  assert.ok(Core.validate(mixed, cfg).some((i) => i.code === 'size-value'));
});

test('Muse: a category with Exterior Color names its variations by it', () => {
  const p = inCategory(one({
    title: 'Satin Clutch Bag',
    attributes: { material: 'Satin' },
    variants: [{ size: null, color: 'Black', price: 50, currency: 'USD', in_stock: true }, { size: null, color: 'Red', price: 50, currency: 'USD', in_stock: true }],
  }), '6');
  assert.ok(!Core.validate(p, cfg).some((i) => i.code === 'aspect'));
  const { rows } = Core.buildListing(p, cfg);
  assert.strictEqual(rows[0].relationshipDetails, 'Exterior Color=Black;Red');
  assert.strictEqual(rows[1].relationshipDetails, 'Exterior Color=Black');
});

test('Muse: a lost third option is still blocked as duplicate variants', () => {
  const p = inCategory(one({
    variants: [{ sku: 'A', size: 'S', color: 'Black', price: 79, currency: 'USD', in_stock: true }, { sku: 'A-P', size: 'S', color: 'Black', price: 79, currency: 'USD', in_stock: true }],
  }), '5');
  assert.ok(Core.validate(p, cfg).some((i) => i.code === 'duplicate'));
});

test('Extension: a third option keeps variants apart and reaches the CSV', () => {
  const v = (extra, size = 'S') => ({ size, color: 'Black', price: 79, currency: 'USD', in_stock: true, extra_options: extra });
  const p = inCategory(one({ variants: [v({ Height: 'Regular' }), v({ Height: 'Petite' })] }), '5');
  assert.ok(!Core.validate(p, cfg).some((i) => i.code === 'duplicate'));
  const { rows } = Core.buildListing(p, cfg);
  assert.strictEqual(rows[0].relationshipDetails, 'Size=S|Color=Black|Height=Regular;Petite');
  assert.strictEqual(rows[1].relationshipDetails, 'Size=S|Color=Black|Height=Regular');
  assert.strictEqual(rows[2].relationshipDetails, 'Size=S|Color=Black|Height=Petite');
  assert.notStrictEqual(rows[1].sku, rows[2].sku);
});

test('Extension: estimated prices warn but still export', () => {
  const p = inCategory(one({ flags: { price_estimated: true } }), '1');
  const issue = Core.validate(p, cfg).find((i) => i.code === 'price-estimated');
  assert.strictEqual(issue.level, 'warn');
});
