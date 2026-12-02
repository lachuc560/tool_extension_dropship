// @ts-nocheck: dữ liệu mẫu cố ý thiếu trường, giống file crawl thật.
import { test } from 'vitest';
import assert from 'node:assert';
import Core from './core';
import demo from './demoData.fixture.json';

const cfg = Object.assign({}, Core.DEFAULT_CONFIG, {
  skuPrefix: 'DEMO', location: 'Dallas, TX', shippingProfile: 'SHIP', returnProfile: 'RET', paymentProfile: 'PAY',
  shippingCost: '5', fixedFee: '0.30', feePct: '15', marginPct: '15', quantity: '2',
  categoryRules: [
    { keyword: 'tops', categoryId: '111', categoryName: 'Tops' },
    { keyword: 'leggings', categoryId: '222', categoryName: 'Leggings' },
    { keyword: 'dress', categoryId: '333', categoryName: 'Dresses' },
    { keyword: 'shorts', categoryId: '444', categoryName: 'Shorts' },
  ],
});
const load = () => Core.parseImport(JSON.stringify(demo), 'demo.json').products;
const byUrl = (list, part) => list.find((p) => p.url.includes(part));
const headerIndex = (headers, name) => headers.findIndex((h) => h.toLowerCase() === name.toLowerCase());

test('price formula takes fee and margin as a share of the sell price', () => {
  // (38 + 5 + 0.30) / 0.70 = 61.857..., rounded up to .99
  assert.strictEqual(Core.sellPrice(38, cfg), '61.99');
  assert.strictEqual(Core.sellPrice(38, Object.assign({}, cfg, { rounding: '00' })), '62.00');
  assert.strictEqual(Core.sellPrice(38, Object.assign({}, cfg, { rounding: 'none' })), '61.86');
});

test('.99 rounding never lowers a price and is stable on an exact .99', () => {
  assert.strictEqual(Core.roundPrice(40, '99'), '40.99');
  assert.strictEqual(Core.roundPrice(40.99, '99'), '40.99');
  assert.strictEqual(Core.roundPrice(41.01, '99'), '41.99');
});

test('price is null rather than guessed when config or cost is missing', () => {
  assert.strictEqual(Core.sellPrice(38, Object.assign({}, cfg, { feePct: '' })), null);
  assert.strictEqual(Core.sellPrice(null, cfg), null);
  assert.strictEqual(Core.sellPrice(38, Object.assign({}, cfg, { feePct: '60', marginPct: '40' })), null);
});

test('config starts incomplete and reports each missing field', () => {
  const keys = Core.configIssues(Core.DEFAULT_CONFIG).map((i) => i.key);
  ['skuPrefix', 'location', 'shippingProfile', 'feePct', 'quantity'].forEach((k) => assert.ok(keys.includes(k), k));
  assert.deepStrictEqual(Core.configIssues(cfg), []);
});

test('variation listing writes Size and Color details and each colour photo once', () => {
  const p = byUrl(load(), 'ribbed-tank');
  const { rows } = Core.buildListing(p, cfg);
  assert.strictEqual(rows.length, 4); // parent + 3 in-stock variants; sold-out L is dropped
  assert.strictEqual(rows[0].relationshipDetails, 'Size=S;M|Color=Black;Sand');
  assert.strictEqual(rows[1].relationship, 'Variation');
  assert.strictEqual(rows[1].relationshipDetails, 'Size=S|Color=Black');
  assert.ok(rows[1].photo.startsWith('Black=https://'));
  assert.strictEqual(rows[2].photo, undefined);
  assert.ok(rows[3].photo.startsWith('Sand=https://'));
  assert.strictEqual(rows[3].upc, '012345678905');
  assert.strictEqual(rows[1].upc, 'Does not apply');
  assert.strictEqual(rows[3].price, Core.sellPrice(42, cfg));
});

test('single-variant product is a plain listing with size and colour as specifics', () => {
  const p = byUrl(load(), 'trail-short');
  const { rows } = Core.buildListing(p, cfg);
  assert.strictEqual(rows.length, 1);
  assert.strictEqual(rows[0].relationshipDetails, undefined);
  assert.strictEqual(rows[0].specifics['c:size'], '32');
  assert.strictEqual(rows[0].specifics['c:color'], 'Charcoal');
  assert.strictEqual(rows[0].quantity, '2');
});

test('validation blocks incomplete products and flags risky ones without blocking', () => {
  const list = load();
  const codes = (part) => Core.validate(byUrl(list, part), cfg);
  const errors = (part) => codes(part).filter((i) => i.level === 'error').map((i) => i.code);
  const warns = (part) => codes(part).filter((i) => i.level === 'warn').map((i) => i.code);
  ['brand', 'description', 'images', 'cost', 'category'].forEach((c) => assert.ok(errors('missing-data').includes(c), c));
  assert.ok(errors('sold-out').includes('stock'));
  assert.deepStrictEqual(errors('ribbed-tank'), []);
  assert.ok(warns('flared-legging').includes('title-cut'));
  assert.ok(warns('flared-legging').includes('final-sale'));
  assert.ok(warns('chiffon-dress').includes('made-to-order'));
  assert.ok(warns('linen-shirt').includes('hotlink'));
  assert.ok(warns('linen-shirt').includes('range'));
});

test('title over 80 is cut on a word boundary and never exceeds the limit', () => {
  const p = byUrl(load(), 'flared-legging');
  const t = Core.resolve(p, cfg).title;
  assert.ok(t.length <= 80);
  assert.ok(p.title.startsWith(t) && p.title[t.length] === ' ');
});

test('personalized products are excluded on import and never exported', () => {
  const list = load();
  const robe = byUrl(list, 'engraved-gift');
  assert.strictEqual(robe.excluded, true);
  assert.strictEqual(Core.statusOf(robe, Core.validate(robe, cfg)), 'excluded');
  assert.ok(!Core.exportable(list, cfg).includes(robe));
});

test('export holds only valid products, with stable and unique SKUs', () => {
  const out = Core.buildExport(load(), cfg);
  // Blocked: missing-data (no brand/images/cost), sold-out, and the excluded personalized robe.
  const urls = out.map.map((m) => m.url);
  ['ribbed-tank', 'flared-legging', 'chiffon-dress', 'trail-short', 'linen-shirt'].forEach((u) => assert.ok(urls.some((x) => x.includes(u)), u));
  ['missing-data', 'sold-out', 'engraved-gift'].forEach((u) => assert.ok(!urls.some((x) => x.includes(u)), u));
  assert.strictEqual(out.listingCount, 5);
  assert.deepStrictEqual(out.duplicates, []);
  assert.strictEqual(out.files.length, 1);
  const rows = Core.parseCsv(out.files[0]);
  assert.strictEqual(rows.length - 1, out.rowCount);
  rows.forEach((r) => assert.strictEqual(r.length, out.headers.length));
  const again = Core.buildExport(load(), cfg);
  assert.deepStrictEqual(again.map.map((m) => m.sku), out.map.map((m) => m.sku));
  out.map.forEach((m) => assert.ok(m.sku.length <= 50));
  assert.ok(out.map.every((m) => m.url && m.cost > 0 && m.sell));
});

test('CSV survives quotes, commas and newlines in scraped text', () => {
  const list = load();
  const p = byUrl(list, 'ribbed-tank');
  p.edits.description = 'Line "one", with comma\nLine two <b>raw</b>';
  const out = Core.buildExport([p], cfg);
  const rows = Core.parseCsv(out.files[0]);
  const d = rows[1][headerIndex(out.headers, 'Description')];
  assert.ok(d.includes('Line &quot;one&quot;, with comma'));
  assert.ok(d.includes('&lt;b&gt;raw&lt;/b&gt;'));
  assert.ok(!d.includes('<b>raw'));
  assert.ok(!/\n/.test(d));
});

test('batches split files by listing, never across a variation group', () => {
  const out = Core.buildExport(load(), Object.assign({}, cfg, { batchSize: '1' }));
  assert.strictEqual(out.files.length, 5);
  out.files.forEach((f) => {
    const rows = Core.parseCsv(f);
    assert.strictEqual(rows[1][0], 'Add');
  });
});

test('template headers are used verbatim, including old names and #INFO rows', () => {
  const csv = '#INFO,Version=1.0\n#INFO\n*Action(SiteID=US|Country=US|Currency=USD|Version=1193),CustomLabel,*Category,*Title,Relationship,RelationshipDetails,*StartPrice,*Quantity,PicURL,*ConditionID,*Description,*Format,*Duration,C:Brand,C:Sleeve Length\n';
  const { template, error } = Core.parseTemplate(csv, 'dress.csv');
  assert.strictEqual(error, undefined);
  const out = Core.buildExport(load(), Object.assign({}, cfg, { template }));
  const rows = Core.parseCsv(out.files[0]);
  assert.deepStrictEqual(rows[0], template.headers);
  assert.strictEqual(rows[1][0], 'Add');
  assert.strictEqual(rows[1][3].startsWith('Demo'), true);
  assert.strictEqual(rows[1][13], 'Demo Move');
  assert.strictEqual(rows[1][14], '');
});

test('template missing a required column is rejected by name', () => {
  const { error } = Core.parseTemplate('*Action(SiteID=US),Title\n', 'bad.csv');
  assert.ok(error.includes('Start price'));
  assert.ok(Core.parseTemplate('foo,bar\n', 'x.csv').error.includes('Action'));
});

test('import reports unreadable files and reads Muse errors.json', () => {
  assert.ok(Core.parseImport('{nope', 'a.json').error);
  assert.ok(Core.parseImport('', 'a.json').error);
  const r = Core.parseImport(JSON.stringify([{ site: 'prana.com', error: 'blocked', at: 'now' }]), 'errors.json');
  assert.strictEqual(r.products.length, 0);
  assert.strictEqual(r.siteErrors[0].site, 'prana.com');
});

test('flat CSV import groups variants by product', () => {
  const csv = [
    'source_site,source_url,source_product_id,brand,title,images,size,color,price,currency,in_stock',
    'prana.com,https://prana.com/p/a,a,B,Shirt,https://x.com/1.jpg|https://x.com/2.jpg,S,Red,30,USD,true',
    'prana.com,https://prana.com/p/a,a,B,Shirt,https://x.com/1.jpg|https://x.com/2.jpg,M,Red,30,USD,false',
  ].join('\n');
  const { products } = Core.parseImport(csv, 'prana.csv');
  assert.strictEqual(products.length, 1);
  assert.strictEqual(products[0].images.length, 2);
  assert.strictEqual(products[0].variants.length, 2);
  assert.strictEqual(products[0].variants[1].inStock, false);
});

test('re-import refreshes source data but keeps edits and exclusion', () => {
  const first = load();
  const p = byUrl(first, 'ribbed-tank');
  p.edits.title = 'My title';
  p.excluded = true;
  const raw = JSON.parse(JSON.stringify(demo));
  raw[0].variants[0].price = 99;
  const merged = Core.mergeProducts(first, Core.parseImport(JSON.stringify(raw), 'x.json').products);
  assert.strictEqual(merged.added, 0);
  assert.strictEqual(merged.updated, demo.length);
  const q = byUrl(merged.products, 'ribbed-tank');
  assert.strictEqual(q.edits.title, 'My title');
  assert.strictEqual(q.excluded, true);
  assert.strictEqual(q.variants[0].price, 99);
});

test('SKU map neutralises spreadsheet formulas in scraped text', () => {
  const csv = Core.buildSkuMapCsv([{ sku: 'A', title: '=HYPERLINK("x")', cost: 1 }]);
  assert.ok(csv.includes(`'=HYPERLINK`));
});

test('required aspects block export until answered, and answers reach the CSV', () => {
  const list = load();
  const p = byUrl(list, 'ribbed-tank');
  const defs = [
    { name: 'Brand', required: true }, { name: 'Size', required: true }, { name: 'Color', required: true },
    { name: 'Style', required: true }, { name: 'Sleeve Length', required: false },
  ];
  p.edits = Core.editsForCategory(p, { categoryId: '999', categoryName: 'Tops' }, defs, 'suggested');
  const v = Core.resolve(p, cfg);
  assert.strictEqual(v.categoryId, '999');
  assert.deepStrictEqual(Core.missingAspects(p, v), ['Style']); // brand and variants already answer the rest
  assert.ok(Core.validate(p, cfg).some((i) => i.code === 'aspect'));
  assert.ok(Core.validate(p, cfg).some((i) => i.code === 'category-suggested'));
  assert.strictEqual(Core.buildExport([p], cfg).listingCount, 0);

  p.edits.aspects.Style = 'Tank, "Basic"';
  p.edits.aspects['Sleeve Length'] = 'Sleeveless';
  const out = Core.buildExport([p], cfg);
  assert.strictEqual(out.listingCount, 1);
  const rows = Core.parseCsv(out.files[0]);
  assert.strictEqual(rows[1][out.headers.indexOf('C:Style')], 'Tank, "Basic"');
  assert.strictEqual(rows[1][out.headers.indexOf('C:Sleeve Length')], 'Sleeveless');
  assert.strictEqual(rows[1][out.headers.indexOf('Category ID')], '999');
  assert.strictEqual(new Set(out.headers).size, out.headers.length);
});

test('changing category drops answers for aspects the new category does not have', () => {
  const p = byUrl(load(), 'ribbed-tank');
  p.edits = { aspects: { Style: 'Tank', Neckline: 'Crew' } };
  const next = Core.editsForCategory(p, { categoryId: '1' }, [{ name: 'Style', required: false }], 'manual');
  assert.deepStrictEqual(next.aspects, { Style: 'Tank' });
  assert.deepStrictEqual(next.requiredAspects, []);
});

test('required Size is missing when no sellable variant has a size', () => {
  const p = byUrl(load(), 'ribbed-tank');
  p.variants.forEach((x) => { x.size = null; });
  p.edits = Core.editsForCategory(p, { categoryId: '1' }, [{ name: 'Size', required: true }], 'manual');
  assert.deepStrictEqual(Core.missingAspects(p, Core.resolve(p, cfg)), ['Size']);
});
