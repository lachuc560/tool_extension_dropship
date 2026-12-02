/* Luật CSV eBay: đọc dữ liệu crawl, tính giá, kiểm lỗi, tạo file. Không đụng DOM hay máy chủ. */
const Core = (function () {

  const TITLE_MAX = 80;
  const PHOTO_MAX = 12;
  const VARIATION_MAX = 250;
  const SKU_MAX = 50;
  const STALE_DAYS = 3;

  // Price windows Minsu gave per site. Outside the window is a warning, not an error.
  const SITE_RANGES = {
    'oglmove.com': [20, 500],
    'azazie.com': [30, 300],
    'prana.com': [30, 200],
    'eileenfisher.com': [50, 1000],
    'theory.com': [50, 500],
    'helmutlang.com': [50, 300],
    'sohohome.com': [100, 1000],
    'talbots.com': [50, 300],
    'personalcreations.com': [30, 300],
  };

  const ACTION_HEADER = '*Action(SiteID=US|Country=US|Currency=USD|Version=1193)';
  const DEFAULT_HEADERS = [
    ACTION_HEADER, 'Custom label (SKU)', 'Category ID', 'Category name', 'Title', 'Relationship',
    'Relationship details', 'P:UPC', 'Start price', 'Quantity', 'Item photo URL', 'Condition ID',
    'Description', 'Format', 'Duration', 'Best Offer Enabled', 'Location', 'Postal code',
    'Shipping profile name', 'Return profile name', 'Payment profile name',
    'C:Brand', 'C:Department', 'C:Size', 'C:Color', 'C:Material', 'C:Fit', 'C:Country of Origin',
  ];

  // eBay templates name the same column differently across versions.
  const HEADER_ALIASES = {
    action: [],
    sku: ['custom label (sku)', 'customlabel', 'custom label'],
    categoryId: ['category id', 'category'],
    categoryName: ['category name'],
    title: ['title'],
    relationship: ['relationship'],
    relationshipDetails: ['relationship details', 'relationshipdetails'],
    upc: ['p:upc', 'upc', 'product:upc'],
    price: ['start price', 'startprice'],
    quantity: ['quantity'],
    photo: ['item photo url', 'picurl', 'pic url'],
    condition: ['condition id', 'conditionid'],
    description: ['description'],
    format: ['format'],
    duration: ['duration'],
    bestOffer: ['best offer enabled', 'bestofferenabled'],
    location: ['location'],
    postal: ['postal code', 'postalcode'],
    shipping: ['shipping profile name', 'shippingprofilename'],
    returns: ['return profile name', 'returnprofilename'],
    payment: ['payment profile name', 'paymentprofilename'],
  };
  const REQUIRED_COLUMNS = ['action', 'sku', 'categoryId', 'title', 'relationship', 'relationshipDetails',
    'price', 'quantity', 'photo', 'condition', 'description', 'format', 'duration'];
  const COLUMN_LABELS = {
    action: 'Action', sku: 'Custom label (SKU)', categoryId: 'Category ID', title: 'Title',
    relationship: 'Relationship', relationshipDetails: 'Relationship details', price: 'Start price',
    quantity: 'Quantity', photo: 'Item photo URL', condition: 'Condition ID', description: 'Description',
    format: 'Format', duration: 'Duration',
  };

  const DEFAULT_CONFIG = {
    skuPrefix: '', location: '', postal: '', shippingProfile: '', returnProfile: '', paymentProfile: '',
    condition: '1000', shippingCost: '', fixedFee: '', feePct: '', marginPct: '', rounding: '99',
    quantity: '', batchSize: '200', categoryRules: [], template: null,
  };

  const CONFIG_FIELDS = [
    ['skuPrefix', 'Tiền tố SKU'], ['location', 'Location'], ['shippingProfile', 'Profile giao hàng'],
    ['returnProfile', 'Profile đổi trả'], ['paymentProfile', 'Profile thanh toán'],
    ['shippingCost', 'Phí mua và giao hàng'], ['fixedFee', 'Phí cố định'], ['feePct', 'Phí eBay (%)'],
    ['marginPct', 'Lợi nhuận (%)'], ['quantity', 'Số lượng mỗi biến thể'],
  ];

  /* ---------- small helpers ---------- */

  function text(v) {
    if (v === null || v === undefined) return null;
    const s = String(v).replace(/\s+/g, ' ').trim();
    return s === '' ? null : s;
  }

  function longText(v) {
    if (v === null || v === undefined) return null;
    const s = String(v).replace(/\r\n/g, '\n').trim();
    return s === '' ? null : s;
  }

  function num(v) {
    if (v === null || v === undefined || v === '') return null;
    const n = typeof v === 'number' ? v : Number(String(v).replace(/[$,\s]/g, ''));
    return Number.isFinite(n) ? n : null;
  }

  function truthy(v) {
    if (typeof v === 'boolean') return v;
    return /^(true|yes|1)$/i.test(String(v == null ? '' : v).trim());
  }

  function hash(s) {
    let h = 0x811c9dc5;
    for (let i = 0; i < s.length; i++) {
      h ^= s.charCodeAt(i);
      h = Math.imul(h, 0x01000193);
    }
    return (h >>> 0).toString(36).toUpperCase();
  }

  function hostOf(url) {
    try {
      return new URL(url).hostname.replace(/^www\./, '').toLowerCase();
    } catch (e) {
      return null;
    }
  }

  function isHttps(url) {
    try {
      return new URL(url).protocol === 'https:';
    } catch (e) {
      return false;
    }
  }

  function escapeHtml(s) {
    return String(s).replace(/[&<>"']/g, (c) => (
      { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]
    ));
  }

  function fitTitle(raw) {
    const clean = text(raw) || '';
    if (clean.length <= TITLE_MAX) return { text: clean, cut: false };
    const head = clean.slice(0, TITLE_MAX + 1);
    const space = head.lastIndexOf(' ');
    return { text: (space > 40 ? head.slice(0, space) : clean.slice(0, TITLE_MAX)).trim(), cut: true };
  }

  /* ---------- CSV ---------- */

  function parseCsv(input) {
    const src = String(input).replace(/^﻿/, '');
    const rows = [];
    let row = [];
    let cell = '';
    let quoted = false;
    for (let i = 0; i < src.length; i++) {
      const c = src[i];
      if (quoted) {
        if (c === '"' && src[i + 1] === '"') { cell += '"'; i++; }
        else if (c === '"') quoted = false;
        else cell += c;
      } else if (c === '"') quoted = true;
      else if (c === ',') { row.push(cell); cell = ''; }
      else if (c === '\n' || c === '\r') {
        if (c === '\r' && src[i + 1] === '\n') i++;
        row.push(cell); rows.push(row); row = []; cell = '';
      } else cell += c;
    }
    if (cell !== '' || row.length) { row.push(cell); rows.push(row); }
    return rows;
  }

  function csvCell(v) {
    const s = v === null || v === undefined ? '' : String(v);
    return /[",\r\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  }

  // The SKU map opens in Excel, so scraped text must not run as a formula there.
  function spreadsheetSafe(v) {
    const s = v === null || v === undefined ? '' : String(v);
    return /^[=+\-@\t\r]/.test(s) ? `'${s}` : s;
  }

  /* ---------- import ---------- */

  // Options beyond size and colour (Height, Size Type...), sorted so the same choice always has one key.
  function normalizeExtra(raw) {
    if (!raw || typeof raw !== 'object') return null;
    const out = {};
    Object.keys(raw).sort().forEach((name) => {
      const value = text(raw[name]);
      if (text(name) && value) out[text(name)] = value;
    });
    return Object.keys(out).length ? out : null;
  }

  function normalizeVariant(raw) {
    const v = raw && typeof raw === 'object' ? raw : {};
    return {
      sku: text(v.sku),
      size: text(v.size),
      color: text(v.color),
      extra: normalizeExtra(v.extra_options),
      price: num(v.price),
      compareAt: num(v.compare_at_price),
      currency: text(v.currency) ? text(v.currency).toUpperCase() : null,
      inStock: v.in_stock === undefined || v.in_stock === null ? null : truthy(v.in_stock),
      stockQty: num(v.stock_qty),
      upc: text(v.upc),
      image: text(v.image),
    };
  }

  // Muse appends its own crawl remarks as "NOTE: ..."; buyers must never see them.
  function withoutCrawlNote(value) {
    return typeof value === 'string' ? value.replace(/\s*\bNOTE:\s[\s\S]*$/, '') : value;
  }

  function normalizeProduct(raw) {
    const r = raw && typeof raw === 'object' ? raw : {};
    const url = text(r.source_url);
    const site = (text(r.source_site) || hostOf(url) || '').replace(/^www\./, '').toLowerCase() || null;
    const rawAttrs = r.attributes && typeof r.attributes === 'object' ? r.attributes : {};
    const attrs = {};
    Object.keys(rawAttrs).forEach((k) => { attrs[k] = withoutCrawlNote(rawAttrs[k]); });
    const flags = r.flags && typeof r.flags === 'object' ? r.flags : {};
    const title = text(r.title);
    const productId = text(r.source_product_id);
    const personalized = truthy(flags.personalized);
    return {
      // A site's product id names the product; its URL can differ per colour or size link.
      id: hash(site && productId ? `${site}|${productId}` : url || `${site}|${productId}|${title}`),
      site,
      url,
      productId,
      crawledAt: text(r.crawled_at),
      brand: text(r.brand),
      title,
      breadcrumb: (Array.isArray(r.breadcrumb) ? r.breadcrumb : []).map(text).filter(Boolean),
      department: text(r.department),
      description: longText(withoutCrawlNote(r.description_text)),
      attributes: {
        material: text(attrs.material),
        fit: text(attrs.fit),
        care: text(attrs.care),
        origin: text(attrs.country_of_origin),
        dimensions: text(attrs.dimensions),
      },
      images: (Array.isArray(r.images) ? r.images : []).map(text).filter(Boolean),
      variants: (Array.isArray(r.variants) ? r.variants : []).map(normalizeVariant),
      flags: {
        personalized,
        madeToOrder: truthy(flags.made_to_order),
        finalSale: truthy(flags.final_sale),
        priceEstimated: truthy(flags.price_estimated),
      },
      shippingNote: text(r.shipping_note),
      returnNote: text(r.return_note),
      excluded: personalized,
      excludeReason: personalized ? 'Hàng cá nhân hóa, tự loại khi nhập' : null,
      edits: {},
    };
  }

  function rowsFromFlatCsv(rows) {
    const headers = rows[0].map((h) => h.trim().toLowerCase());
    const groups = new Map();
    rows.slice(1).forEach((cells) => {
      if (!cells.some((c) => c.trim())) return;
      const rec = {};
      headers.forEach((h, i) => { rec[h] = cells[i]; });
      const key = rec.source_product_id || rec.source_url;
      if (!groups.has(key)) {
        groups.set(key, {
          source_site: rec.source_site,
          source_url: rec.source_url,
          source_product_id: rec.source_product_id,
          crawled_at: rec.crawled_at,
          brand: rec.brand,
          title: rec.title,
          breadcrumb: (rec.breadcrumb || '').split(/\s*[|>]\s*/).filter(Boolean),
          department: rec.department,
          description_text: rec.description_text,
          attributes: {
            material: rec.material, fit: rec.fit, care: rec.care,
            country_of_origin: rec.country_of_origin, dimensions: rec.dimensions,
          },
          images: (rec.images || '').split('|').map((s) => s.trim()).filter(Boolean),
          variants: [],
          flags: {
            personalized: rec.personalized, made_to_order: rec.made_to_order, final_sale: rec.final_sale,
          },
          shipping_note: rec.shipping_note,
          return_note: rec.return_note,
        });
      }
      groups.get(key).variants.push(rec);
    });
    return Array.from(groups.values());
  }

  // The same product crawled from several links must become one listing: eBay bans duplicates.
  function foldDuplicate(target, other) {
    const keys = new Set(target.variants.map(variantKey));
    other.variants.forEach((x) => {
      const key = variantKey(x);
      if (!keys.has(key)) {
        keys.add(key);
        target.variants.push(x);
      }
    });
    target.images = Array.from(new Set([...target.images, ...other.images]));
  }

  // Returns products, Muse's reported site errors, and a plain-language file error if unreadable.
  function parseImport(content, filename) {
    const name = String(filename || '');
    const result = { products: [], siteErrors: [], error: null, mergedDuplicates: 0 };
    const body = String(content).replace(/^﻿/, '').trim();
    if (!body) {
      result.error = 'File rỗng.';
      return result;
    }
    let records;
    if (/\.csv$/i.test(name)) {
      const rows = parseCsv(body);
      const head = (rows[0] || []).map((h) => h.trim().toLowerCase());
      if (!head.includes('source_url') && !head.includes('source_product_id')) {
        result.error = 'CSV thiếu cột source_url hoặc source_product_id.';
        return result;
      }
      records = rowsFromFlatCsv(rows);
    } else {
      let data;
      try {
        data = JSON.parse(body);
      } catch (e) {
        result.error = `Không đọc được JSON: ${e.message}`;
        return result;
      }
      records = Array.isArray(data) ? data : [data];
    }
    records.forEach((rec) => {
      if (!rec || typeof rec !== 'object') return;
      if ('error' in rec && !('source_url' in rec) && !('title' in rec)) {
        result.siteErrors.push({ site: text(rec.site) || 'Không rõ site', error: text(rec.error) || '', at: text(rec.at || rec.time || rec.timestamp) });
      } else {
        const product = normalizeProduct(rec);
        const earlier = result.products.find((x) => x.id === product.id);
        if (earlier) {
          foldDuplicate(earlier, product);
          result.mergedDuplicates++;
        } else {
          result.products.push(product);
        }
      }
    });
    if (!result.products.length && !result.siteErrors.length) {
      result.error = 'File không có sản phẩm nào đúng mẫu.';
    }
    return result;
  }

  function mergeProducts(existing, incoming) {
    const byId = new Map(existing.map((p) => [p.id, p]));
    let added = 0;
    let updated = 0;
    incoming.forEach((p) => {
      const prev = byId.get(p.id);
      if (prev) {
        // Fresh source data wins; the operator's edits and exclusion choice are kept.
        byId.set(p.id, Object.assign({}, p, {
          edits: prev.edits, excluded: prev.excluded, excludeReason: prev.excludeReason,
        }));
        updated++;
      } else {
        byId.set(p.id, p);
        added++;
      }
    });
    return { products: Array.from(byId.values()), added, updated };
  }

  /* ---------- template ---------- */

  function canonicalColumn(header) {
    const h = String(header).replace(/^\*/, '').trim().toLowerCase();
    if (/^action\(/.test(h) || h === 'action') return 'action';
    return Object.keys(HEADER_ALIASES).find((k) => HEADER_ALIASES[k].includes(h)) || null;
  }

  function parseTemplate(content, filename) {
    const rows = parseCsv(content);
    const headerRow = rows.find((r) => r[0] && /action\(/i.test(r[0]));
    if (!headerRow) {
      return { error: 'Không thấy dòng tiêu đề bắt đầu bằng Action(...). File này có thể không phải template eBay.' };
    }
    const headers = headerRow.map((h) => h.trim()).filter(Boolean);
    const found = new Set(headers.map(canonicalColumn));
    const missing = REQUIRED_COLUMNS.filter((c) => !found.has(c)).map((c) => COLUMN_LABELS[c]);
    if (missing.length) return { error: `Template thiếu cột: ${missing.join(', ')}.` };
    return { template: { name: String(filename || 'template.csv'), headers } };
  }

  function activeHeaders(cfg) {
    if (cfg.catalog && cfg.catalog.headers && cfg.catalog.headers.length) return cfg.catalog.headers;
    return cfg.template && cfg.template.headers ? cfg.template.headers : DEFAULT_HEADERS;
  }

  /* ---------- catalog: what the eBay .xlsx templates say about each category ---------- */

  // New item specifics columns go before the compliance columns, which keep their place at the end.
  function mergeHeaders(current, incoming) {
    const out = current.slice();
    const seen = new Set(out.map((x) => x.toLowerCase()));
    const tail = () => {
      const i = out.findIndex((x) => /^product safety/i.test(x));
      return i < 0 ? out.length : i;
    };
    incoming.forEach((x) => {
      if (seen.has(x.toLowerCase())) return;
      seen.add(x.toLowerCase());
      if (/^C:/i.test(x)) out.splice(tail(), 0, x);
      else out.push(x);
    });
    return out;
  }

  function mergeCatalog(current, fragment) {
    const found = new Set(fragment.headers.map(canonicalColumn));
    const missing = REQUIRED_COLUMNS.filter((c) => !found.has(c)).map((c) => COLUMN_LABELS[c]);
    if (missing.length) return { error: `Template thiếu cột: ${missing.join(', ')}.` };
    const base = current || { templates: [], headers: [], categories: {}, policies: null };
    return {
      catalog: {
        templates: Array.from(new Set([...base.templates, fragment.name])),
        headers: mergeHeaders(base.headers, fragment.headers),
        categories: Object.assign({}, base.categories, fragment.categories),
        // Each template carries the account's full policy list, so the newest one is the truth.
        policies: fragment.policies || base.policies,
      },
    };
  }

  function catalogCategory(cfg, id) {
    return (cfg.catalog && cfg.catalog.categories && cfg.catalog.categories[String(id)]) || null;
  }

  function catalogCategories(cfg) {
    const all = cfg.catalog && cfg.catalog.categories ? Object.values(cfg.catalog.categories) : [];
    return all.map((c) => ({ categoryId: c.id, categoryName: c.path, label: categoryLabel(c.path) }))
      .sort((a, b) => a.label.localeCompare(b.label));
  }

  function categoryLabel(path) {
    return String(path || '').split('/').filter(Boolean).slice(-2).join(' / ');
  }

  // English puts the head noun last, so the last keyword in a title names the product:
  // "Shirt Dress" is a dress, "Dress Pants" are pants, "Jean Jacket" is a jacket.
  const CATEGORY_WORDS = [
    ['Dresses', /\b(dress|dresses|shirtdress|shirtdresses|gown|gowns)\b/g],
    ['Jeans', /\b(jean|jeans)\b/g],
    ['Shorts', /\b(shorts|short)$|\bshorts\b/g],
    // Types with no template yet still count, so a skirt is never guessed as a dress from its breadcrumb.
    ['Skirts', /\b(skirt|skirts|skort|skorts)\b/g],
    ['Shoes', /\b(shoe|shoes|sandal|sandals|heel|heels|sneaker|sneakers|boot|boots|bootie|booties|mule|mules|clog|clogs|flats|loafer|loafers)\b/g],
    ['Hats', /\b(hat|hats|beanie|beanies|cap|caps|headband|headbands)\b/g],
    ['Hoodies & Sweatshirts', /\b(hoodie|hoodies|sweatshirt|sweatshirts)\b/g],
    ['Pants', /\b(pant|pants|trouser|trousers|legging|leggings|jogger|joggers|chino|chinos)\b/g],
    ['Sweaters', /\b(sweater|sweaters|cardigan|cardigans|pullover|pullovers)\b/g],
    ['Coats, Jackets & Vests', /\b(coat|coats|jacket|jackets|vest|vests|waistcoat|waistcoats|parka|parkas|blazer|blazers|anorak|anoraks)\b/g],
    ['Tops', /\b(top|tops|tee|tees|t-shirt|t-shirts|tank|tanks|blouse|blouses|shirt|shirts|camisole|camisoles)\b/g],
    ['Outfits & Sets', /\b(set|sets|outfit|outfits)\b/g],
    ['Suits & Suit Separates', /\b(suit|suits|tuxedo|tuxedos)\b/g],
    ["Women's Bags & Handbags", /\b(bag|bags|handbag|handbags|tote|totes|crossbody|clutch|clutches)\b/g],
  ];

  function departmentOf(p, view) {
    const hay = `${view.department || ''} ${p.breadcrumb.join(' ')} ${view.title || ''}`.toLowerCase();
    const women = /\b(women|womens|women's|woman|ladies)\b/.test(hay);
    const men = /\b(men|mens|men's|man)\b/.test(hay);
    if (women === men) return null;
    return women ? 'women' : 'men';
  }

  function lastWord(text) {
    let best = null;
    CATEGORY_WORDS.forEach(([leaf, re]) => {
      re.lastIndex = 0;
      let m;
      while ((m = re.exec(text))) {
        if (!best || m.index > best.at) best = { leaf, at: m.index };
        if (m[0] === '') re.lastIndex++;
      }
    });
    return best ? best.leaf : null;
  }

  // Only answers when the department and the product type are both clear.
  function suggestFromCatalog(p, cfg) {
    const view = resolve(p, cfg);
    const department = departmentOf(p, view);
    if (!department) return null;
    const title = (view.title || '').toLowerCase();
    // "Skirt with Built-in Shorts" is a skirt: what follows "with" only describes it.
    const named = /\b\d\s*-?\s*(pcs?|piece)\s+set\b/.test(title)
      ? 'Outfits & Sets'
      : lastWord(title.replace(/\s+(with|w\/)\s.*$/, ''));
    const leaf = named || lastWord(p.breadcrumb.join(' ').toLowerCase());
    if (!leaf) return null;
    const folder = department === 'women' ? '/women/' : '/men/';
    const hit = catalogCategories(cfg).find((c) => {
      const path = c.categoryName.toLowerCase();
      return path.includes(folder) && path.endsWith(`/${leaf.toLowerCase()}`);
    });
    return hit ? { categoryId: hit.categoryId, categoryName: hit.categoryName } : null;
  }

  /* ---------- config and pricing ---------- */

  function configIssues(cfg) {
    const issues = [];
    CONFIG_FIELDS.forEach(([key, label]) => {
      if (String(cfg[key] == null ? '' : cfg[key]).trim() === '') issues.push({ key, text: `Chưa điền ${label}` });
    });
    const numeric = ['shippingCost', 'fixedFee', 'feePct', 'marginPct', 'quantity'];
    numeric.forEach((key) => {
      const raw = String(cfg[key] == null ? '' : cfg[key]).trim();
      if (raw !== '' && (num(raw) === null || num(raw) < 0)) {
        issues.push({ key, text: `${CONFIG_FIELDS.find((f) => f[0] === key)[1]} phải là số không âm` });
      }
    });
    const fee = num(cfg.feePct);
    const margin = num(cfg.marginPct);
    if (fee !== null && margin !== null && fee + margin >= 100) {
      issues.push({ key: 'marginPct', text: 'Phí eBay cộng lợi nhuận phải dưới 100%' });
    }
    const qty = num(cfg.quantity);
    if (qty !== null && (!Number.isInteger(qty) || qty < 1)) {
      issues.push({ key: 'quantity', text: 'Số lượng mỗi biến thể phải là số nguyên từ 1' });
    }
    if (/[^A-Za-z0-9_-]/.test(String(cfg.skuPrefix || ''))) {
      issues.push({ key: 'skuPrefix', text: 'Tiền tố SKU chỉ dùng chữ, số, gạch nối' });
    }
    return issues;
  }

  function roundPrice(value, mode) {
    const cents = Math.ceil(value * 100 - 1e-6);
    let result;
    if (mode === '99') result = Math.floor(cents / 100) * 100 + 99;
    else if (mode === '00') result = Math.ceil(cents / 100) * 100;
    else result = cents;
    return (result / 100).toFixed(2);
  }

  // Sell price so that fee and margin are both taken as a share of the sell price.
  function sellPrice(cost, cfg) {
    const c = num(cost);
    const ship = num(cfg.shippingCost);
    const fixed = num(cfg.fixedFee);
    const fee = num(cfg.feePct);
    const margin = num(cfg.marginPct);
    if ([c, ship, fixed, fee, margin].some((n) => n === null)) return null;
    const share = 1 - fee / 100 - margin / 100;
    if (share <= 0 || c <= 0) return null;
    return roundPrice((c + ship + fixed) / share, cfg.rounding);
  }

  /* ---------- effective product view ---------- */

  function matchCategory(p, rules) {
    const haystack = `${p.breadcrumb.join(' ')} ${p.title || ''}`.toLowerCase();
    return (rules || []).find((r) => {
      const kw = (r.keyword || '').trim().toLowerCase();
      return kw && String(r.categoryId || '').trim() && haystack.includes(kw);
    }) || null;
  }

  function resolve(p, cfg) {
    const e = p.edits || {};
    const rule = matchCategory(p, cfg.categoryRules);
    const fit = fitTitle(e.title !== undefined ? e.title : p.title);
    const images = (e.images || p.images).slice();
    const view = {
      title: fit.text,
      titleCut: fit.cut,
      brand: e.brand !== undefined ? text(e.brand) : p.brand,
      department: e.department !== undefined ? text(e.department) : p.department,
      material: e.material !== undefined ? text(e.material) : p.attributes.material,
      description: e.description !== undefined ? longText(e.description) : p.description,
      categoryId: e.categoryId !== undefined ? text(e.categoryId) : (rule ? text(rule.categoryId) : null),
      categoryName: e.categoryName !== undefined ? text(e.categoryName) : (rule ? text(rule.categoryName) : null),
      aspectDefs: null,
      images,
      skippedVariants: e.skippedVariants || [],
      categorySource: e.categorySource || null,
      aspects: e.aspects || {},
      requiredAspects: e.requiredAspects || [],
    };
    const known = view.categoryId ? catalogCategory(cfg, view.categoryId) : null;
    if (known) {
      view.aspectDefs = known.aspects;
      view.categoryName = known.path;
      view.requiredAspects = known.aspects.filter((d) => d.required).map((d) => d.name);
    }
    return view;
  }

  function variantKey(v) {
    const base = `${v.size || ''}|${v.color || ''}`;
    return v.extra ? `${base}|${Object.keys(v.extra).map((k) => `${k}=${v.extra[k]}`).join('|')}` : base;
  }

  // In-stock variants the operator did not switch off. Unknown stock counts as not sellable.
  function sellableVariants(p, view) {
    const skip = new Set(view.skippedVariants);
    return p.variants.filter((v) => v.inStock === true && !skip.has(variantKey(v)));
  }

  /* ---------- item specifics from the eBay taxonomy ---------- */

  const VARIATION_ASPECTS = new Set(['size', 'color', 'colour', 'exterior color']);
  const ASPECT_VALUE_MAX = 65;
  // Aspects answered by a dedicated field, so the operator edits them in one place only.
  const FIELD_ASPECTS = new Set(['brand', 'department', 'material']);

  function isVariationAspect(name) {
    return VARIATION_ASPECTS.has(String(name).trim().toLowerCase());
  }

  function isFieldAspect(name) {
    return FIELD_ASPECTS.has(String(name).trim().toLowerCase());
  }

  function aspectDef(v, name) {
    const lower = String(name).trim().toLowerCase();
    return (v.aspectDefs || []).find((d) => d.name.toLowerCase() === lower) || null;
  }

  const DEPARTMENT_WORDS = { "women's": 'Women', womens: 'Women', woman: 'Women', ladies: 'Women', "men's": 'Men', mens: 'Men', man: 'Men', unisex: 'Unisex Adults' };

  // Closed lists are case-sensitive at eBay, so a value that differs only by case takes eBay's spelling.
  function closedSpelling(def, value) {
    if (!def || !def.values.length || value === null || value === undefined) return value;
    const lower = String(value).trim().toLowerCase();
    const hit = def.values.find((x) => x.toLowerCase() === lower);
    if (hit) return hit;
    if (def.name.toLowerCase() === 'department' && DEPARTMENT_WORDS[lower]) return DEPARTMENT_WORDS[lower];
    return value;
  }

  function defaultSizeType(p, v, def) {
    const title = (v.title || '').toLowerCase();
    const words = [['Plus', /\bplus\b/], ['Petites', /\bpetites?\b/], ['Tall', /\btall\b/], ['Maternity', /\bmaternity\b/]];
    const hit = words.find(([label, re]) => def.values.includes(label) && re.test(title));
    if (hit) return hit[0];
    const sizeDef = aspectDef(v, 'Size');
    const byType = (sizeDef && sizeDef.sizesByType) || {};
    const sizes = Array.from(new Set(sellableVariants(p, v).map((x) => x.size).filter(Boolean)));
    const fits = (label) => {
      const key = Object.keys(byType).find((k) => k.toLowerCase() === label.replace(/[^a-z]/gi, '').toLowerCase());
      return key && sizes.every((s) => byType[key].includes(spellSize(s, byType[key])));
    };
    const regular = def.values.includes('Regular') ? 'Regular' : null;
    if (sizes.length && !(regular && fits(regular))) {
      const only = def.values.find(fits);
      if (only) return only;
    }
    return regular;
  }

  const COUNTRY_WORDS = { usa: 'United States', 'u.s.a.': 'United States', us: 'United States', 'u.s.': 'United States', uk: 'United Kingdom' };

  // "Made in USA of imported materials" answers Country of Origin as "United States".
  function originCountry(raw, def) {
    if (!raw) return null;
    const plain = String(raw).replace(/\([^)]*\)/g, ' ').replace(/\s+/g, ' ').trim();
    const named = /\bin\s+(?:the\s+)?([A-Z][A-Za-z.' ]*?)(?:\s+of\b|\s+from\b|[,;]|\.?$)/.exec(plain);
    const name = (named ? named[1] : plain).trim();
    const country = COUNTRY_WORDS[name.toLowerCase()] || name;
    if (!def || !def.values.length) return country;
    const hit = def.values.find((x) => x.toLowerCase() === country.toLowerCase());
    if (hit) return hit;
    return def.mode === 'SELECTION_ONLY' ? null : country;
  }

  // eBay caps a specific at 65 characters: keep the first clause if it fits, otherwise leave it to the seller.
  function fitAspect(value) {
    const s = text(value);
    if (!s || s.length <= ASPECT_VALUE_MAX) return s;
    // "Bamboo Blend Jersey: 69% Bamboo, 26% Polyamide, 5% Spandex" keeps what follows the fabric name.
    const named = s.includes(':') ? s.slice(s.indexOf(':') + 1).trim() : '';
    if (named && named.length <= ASPECT_VALUE_MAX) return named;
    const first = s.replace(/\([^)]*\)/g, ' ').replace(/\s+/g, ' ').split(/[;.\n]/)[0].trim();
    return first && first.length <= ASPECT_VALUE_MAX ? first : null;
  }

  function aspectValue(p, v, name) {
    const def = aspectDef(v, name);
    const direct = v.aspects[name];
    if (direct !== undefined && String(direct).trim() !== '') return closedSpelling(def, String(direct).trim());
    const lower = String(name).trim().toLowerCase();
    const fromPath = () => {
      const path = (v.categoryName || '').toLowerCase();
      if (path.includes('/women/')) return 'Women';
      return path.includes('/men/') ? 'Men' : null;
    };
    const known = {
      brand: v.brand,
      department: v.department || fromPath(),
      material: fitAspect(v.material),
      'outer shell material': fitAspect(v.material),
      'exterior material': fitAspect(v.material),
      fit: fitAspect(p.attributes.fit),
      'country of origin': originCountry(p.attributes.origin, def),
      'country/region of manufacture': originCountry(p.attributes.origin, def),
      'size type': def ? defaultSizeType(p, v, def) : null,
    };
    return closedSpelling(def, known[lower] || null);
  }

  const SIZE_WORDS = {
    'extra small': 'XS', 'x-small': 'XS', xsmall: 'XS', small: 'S', medium: 'M', large: 'L',
    'extra large': 'XL', 'x-large': 'XL', xlarge: 'XL', 'xx-large': '2XL', xxlarge: '2XL', xxl: '2XL',
    'xxx-large': '3XL', xxxl: '3XL', 'one size': 'One Size', os: 'One Size', 'o/s': 'One Size',
    xxs: '2XS', xxxs: '3XS',
  };

  function spellSize(raw, allowed) {
    const lower = String(raw).trim().toLowerCase();
    const same = allowed.find((x) => x.toLowerCase() === lower);
    if (same) return same;
    const word = SIZE_WORDS[lower];
    return word && allowed.includes(word) ? word : raw;
  }

  // Sizes eBay accepts for this product's size type; null when the list is open or unknown.
  // A view lives for one read of one product, and this runs once per variant.
  const allowedCache = new WeakMap();

  function allowedSizes(p, v) {
    if (allowedCache.has(v)) return allowedCache.get(v);
    const def = aspectDef(v, 'Size');
    let result = null;
    if (def && def.mode === 'SELECTION_ONLY' && def.values.length) {
      const type = String(aspectValue(p, v, 'Size Type') || '').replace(/[^a-z]/gi, '').toLowerCase();
      const byType = def.sizesByType || {};
      const key = Object.keys(byType).find((k) => k.toLowerCase() === type);
      result = key ? byType[key] : def.values;
    }
    allowedCache.set(v, result);
    return result;
  }

  // The size written to eBay: the operator's choice first, then eBay's spelling of the source size.
  function ebaySize(p, v, raw) {
    if (!raw) return raw;
    const chosen = ((p.edits && p.edits.sizeMap) || {})[raw];
    if (chosen && String(chosen).trim()) return String(chosen).trim();
    const allowed = allowedSizes(p, v);
    return allowed ? spellSize(raw, allowed) : raw;
  }

  function ebayColor(p, raw) {
    if (!raw) return raw;
    const chosen = ((p.edits && p.edits.colorMap) || {})[raw];
    return chosen && String(chosen).trim() ? String(chosen).trim() : raw;
  }

  function variantSellPrice(p, x, cfg) {
    const own = ((p.edits && p.edits.priceMap) || {})[variantKey(x)];
    const n = num(own);
    return n !== null && n > 0 ? n.toFixed(2) : sellPrice(x.price, cfg);
  }

  // Which required aspects still have no answer. Size and Color are answered by the variants.
  function missingAspects(p, v) {
    const sellable = sellableVariants(p, v);
    return v.requiredAspects.filter((name) => {
      const lower = String(name).trim().toLowerCase();
      if (lower === 'size') return !sellable.some((x) => x.size);
      if (lower === 'color' || lower === 'colour' || lower === 'exterior color') return !sellable.some((x) => x.color);
      return !aspectValue(p, v, name);
    });
  }

  // Edits after choosing a category: keeps only answers that still apply to its aspect list.
  function editsForCategory(p, category, defs, source) {
    const previous = (p.edits && p.edits.aspects) || {};
    const names = new Set((defs || []).map((d) => d.name));
    const aspects = {};
    Object.keys(previous).forEach((k) => { if (names.has(k)) aspects[k] = previous[k]; });
    return Object.assign({}, p.edits, {
      categoryId: String(category.categoryId),
      categoryName: category.categoryName || '',
      categorySource: source,
      aspects,
      requiredAspects: (defs || []).filter((d) => d.required).map((d) => d.name),
    });
  }

  /* ---------- validation ---------- */

  const RESERVED_VALUE = /[;|=]/;

  function validate(p, cfg) {
    const v = resolve(p, cfg);
    const issues = [];
    const error = (code, msg) => issues.push({ level: 'error', code, text: msg });
    const warn = (code, msg) => issues.push({ level: 'warn', code, text: msg });

    if (!v.title) error('title', 'Thiếu tiêu đề');
    if (!p.url) error('url', 'Thiếu link nguồn');
    if (!v.brand) error('brand', 'Thiếu thương hiệu');
    if (!v.categoryId) error('category', 'Chưa có Category ID');
    if (!v.description) error('description', 'Thiếu mô tả');
    if (!v.images.length) error('images', 'Không có ảnh');
    if (v.images.some((u) => !isHttps(u))) error('https', 'Có link ảnh không phải https');

    const sellable = sellableVariants(p, v);
    if (!p.variants.length) error('variants', 'Không có biến thể');
    else if (!sellable.length) error('stock', 'Không còn biến thể nào có hàng');
    if (sellable.length > VARIATION_MAX) error('too-many', `Quá ${VARIATION_MAX} biến thể`);

    if (sellable.some((x) => (x.price === null || x.price <= 0) && !num(((p.edits && p.edits.priceMap) || {})[variantKey(x)]))) error('cost', 'Có biến thể thiếu giá gốc');
    if (sellable.some((x) => x.currency !== 'USD')) error('currency', 'Có biến thể không phải USD hoặc thiếu tiền tệ');
    if (sellable.some((x) => RESERVED_VALUE.test(ebaySize(p, v, x.size) || '') || RESERVED_VALUE.test(ebayColor(p, x.color) || ''))) {
      error('reserved', 'Size hoặc màu chứa ký tự eBay cấm (; | =)');
    }
    const keys = sellable.map(variantKey);
    if (new Set(keys).size !== keys.length) error('duplicate', 'Có biến thể trùng size và màu');
    if (sellable.length > 1 && sellable.some((x) => !x.size && !x.color)) {
      error('no-option', 'Có biến thể không có size và màu');
    }

    const missing = missingAspects(p, v);
    if (missing.length) error('aspect', `Thiếu item specifics bắt buộc: ${missing.join(', ')}`);
    (v.aspectDefs || []).forEach((d) => {
      if (d.mode !== 'SELECTION_ONLY' || !d.values.length || isVariationAspect(d.name)) return;
      const value = aspectValue(p, v, d.name);
      if (value && !d.values.includes(value)) error('aspect-value', `${d.name} "${value}" không có trong danh sách eBay cho phép`);
    });
    const allowedList = allowedSizes(p, v);
    if (allowedList) {
      const bad = uniqueInOrder(sellable.map((x) => x.size).filter((x) => x && !allowedList.includes(ebaySize(p, v, x))));
      if (bad.length) error('size-value', `Size chưa khớp danh sách eBay: ${bad.slice(0, 6).join(', ')}${bad.length > 6 ? '...' : ''}`);
    }
    if (cfg.catalog && v.categoryId && !v.aspectDefs) warn('category-unknown', 'Danh mục này chưa có trong template đã nạp, tool chưa kiểm được item specifics');
    if (v.categorySource === 'suggested') warn('category-suggested', 'Danh mục do tool tự gợi ý, nên kiểm tra lại');

    if (v.titleCut) warn('title-cut', `Tiêu đề đã bị cắt còn ${v.title.length} ký tự, nên đọc lại`);
    if (v.images.length > PHOTO_MAX) warn('photo-max', `Chỉ dùng ${PHOTO_MAX} ảnh đầu`);
    if (p.site && v.images.some((u) => (hostOf(u) || '').endsWith(p.site))) {
      warn('hotlink', 'Ảnh vẫn nằm trên site nguồn, cần chuyển sang nơi lưu ảnh của team');
    }
    if (!v.department) warn('department', 'Thiếu department');
    if (!v.material) warn('material', 'Thiếu chất liệu');
    if (p.flags.priceEstimated) warn('price-estimated', 'Giá và tồn kho chỉ chắc cho biến thể đang chọn lúc crawl, nên kiểm lại');
    if (p.flags.madeToOrder) warn('made-to-order', 'Hàng may theo đơn, kiểm tra thời gian xử lý đơn');
    if (p.flags.finalSale) warn('final-sale', 'Hàng final sale, không đổi trả được với nguồn');
    if (p.variants.some((x) => x.inStock === null)) warn('stock-unknown', 'Có biến thể không rõ tồn kho, đã bỏ qua');

    const range = SITE_RANGES[p.site];
    if (range && sellable.some((x) => x.price !== null && (x.price < range[0] || x.price > range[1]))) {
      warn('range', `Có giá gốc ngoài khoảng $${range[0]}-${range[1]} của site`);
    }
    if (p.crawledAt) {
      const age = (Date.now() - new Date(p.crawledAt).getTime()) / 86400000;
      if (age > STALE_DAYS) warn('stale', `Dữ liệu đã cũ ${Math.floor(age)} ngày, giá và tồn kho có thể đổi`);
    }
    return issues;
  }

  function statusOf(p, issues) {
    if (p.excluded) return 'excluded';
    if (issues.some((i) => i.level === 'error')) return 'error';
    if (issues.length) return 'warn';
    return 'ready';
  }

  /* ---------- CSV output ---------- */

  function buildDescription(p, v) {
    const clean = (v.description || '').replace(/https?:\/\/\S+/g, '').trim();
    const paragraphs = clean.split(/\n+/).map((t) => t.trim()).filter(Boolean)
      .map((t) => `<p>${escapeHtml(t)}</p>`).join('');
    const facts = [
      ['Brand', v.brand], ['Department', v.department], ['Material', v.material],
      ['Fit', p.attributes.fit], ['Care', p.attributes.care], ['Dimensions', p.attributes.dimensions],
    ].filter((f) => f[1]).map((f) => `<li><strong>${f[0]}:</strong> ${escapeHtml(f[1])}</li>`).join('');
    return `<div style="max-width:800px;margin:0 auto;font-family:Arial,sans-serif;color:#222">`
      + `<h2>${escapeHtml(v.title)}</h2>${paragraphs}${facts ? `<ul>${facts}</ul>` : ''}</div>`;
  }

  function uniqueInOrder(values) {
    return Array.from(new Set(values));
  }

  function buildListing(p, cfg) {
    const v = resolve(p, cfg);
    const sellable = sellableVariants(p, v);
    const sku = `${cfg.skuPrefix}-${(p.site || 'SRC').slice(0, 3).toUpperCase()}-${p.id}`.slice(0, SKU_MAX);
    const photos = v.images.slice(0, PHOTO_MAX).join('|');
    const isVariation = sellable.length > 1;
    const specifics = {
      'c:brand': v.brand, 'c:department': v.department, 'c:material': fitAspect(v.material),
      'c:fit': fitAspect(p.attributes.fit),
      'c:country of origin': aspectValue(p, v, 'Country of Origin') || (v.aspectDefs ? null : originCountry(p.attributes.origin)),
      'c:country/region of manufacture': aspectValue(p, v, 'Country/Region of Manufacture') || (v.aspectDefs ? null : originCountry(p.attributes.origin)),
    };
    // A category without Color names its variations by Exterior Color, as bags do.
    const colorAspect = aspectDef(v, 'Color') || !aspectDef(v, 'Exterior Color') ? 'Color' : 'Exterior Color';
    const parent = {
      action: 'Add', sku, categoryId: v.categoryId, categoryName: v.categoryName, title: v.title,
      photo: photos, condition: cfg.condition, description: buildDescription(p, v),
      format: 'FixedPrice', duration: 'GTC', bestOffer: '0', location: cfg.location, postal: cfg.postal,
      shipping: cfg.shippingProfile, returns: cfg.returnProfile, payment: cfg.paymentProfile,
      specifics,
    };
    Object.keys(v.aspects).forEach((name) => {
      const value = String(v.aspects[name] == null ? '' : v.aspects[name]).trim();
      if (value && !isVariationAspect(name)) specifics[`c:${name.toLowerCase()}`] = value;
    });
    (v.aspectDefs || []).forEach((d) => {
      if (isVariationAspect(d.name)) return;
      const value = aspectValue(p, v, d.name);
      if (value) specifics[`c:${d.name.toLowerCase()}`] = value;
    });
    const sizeOf = (x) => ebaySize(p, v, x.size);
    const colorOf = (x) => ebayColor(p, x.color);
    const map = [];
    const addMap = (rowSku, x) => map.push({
      sku: rowSku, parentSku: sku, site: p.site, url: p.url, brand: v.brand, title: v.title,
      size: x.size, color: x.color, cost: x.price, sell: variantSellPrice(p, x, cfg), crawledAt: p.crawledAt,
    });

    if (!isVariation) {
      const only = sellable[0];
      parent.price = variantSellPrice(p, only, cfg);
      parent.quantity = String(cfg.quantity);
      parent.upc = only.upc || 'Does not apply';
      specifics['c:size'] = sizeOf(only);
      specifics[`c:${colorAspect.toLowerCase()}`] = colorOf(only);
      addMap(sku, only);
      return { rows: [parent], map, parentSku: sku };
    }

    const sizes = uniqueInOrder(sellable.map(sizeOf).filter(Boolean));
    const colors = uniqueInOrder(sellable.map(colorOf).filter(Boolean));
    const extraNames = uniqueInOrder(sellable.flatMap((x) => Object.keys(x.extra || {})));
    const describe = (size, color, extras) => [
      size ? `Size=${size}` : null, color ? `${colorAspect}=${color}` : null,
      ...extraNames.map((name) => (extras[name] ? `${name}=${extras[name]}` : null)),
    ].filter(Boolean).join('|');
    const allExtras = {};
    extraNames.forEach((name) => {
      allExtras[name] = uniqueInOrder(sellable.map((x) => (x.extra || {})[name]).filter(Boolean)).join(';');
    });
    parent.relationshipDetails = describe(sizes.join(';'), colors.join(';'), allExtras);

    const seenColor = new Set();
    const children = sellable.map((x) => {
      const rowSku = `${sku}-${hash(variantKey(x)).slice(0, 5)}`.slice(0, SKU_MAX);
      const child = {
        sku: rowSku, relationship: 'Variation', relationshipDetails: describe(sizeOf(x), colorOf(x), x.extra || {}),
        upc: x.upc || 'Does not apply', price: variantSellPrice(p, x, cfg), quantity: String(cfg.quantity),
      };
      // eBay takes a colour's picture once, as Value=URL on one of its variation rows.
      const color = colorOf(x);
      if (color && x.image && isHttps(x.image) && !seenColor.has(color)) {
        child.photo = `${color}=${x.image}`;
        seenColor.add(color);
      }
      addMap(rowSku, x);
      return child;
    });
    return { rows: [parent, ...children], map, parentSku: sku };
  }

  function rowToCells(row, headers) {
    return headers.map((h, i) => {
      const key = canonicalColumn(h);
      if (key === 'action') return row.action || '';
      if (key) return row[key] == null ? '' : row[key];
      const lower = String(h).replace(/^\*/, '').trim().toLowerCase();
      if (row.specifics && lower in row.specifics) return row.specifics[lower] == null ? '' : row.specifics[lower];
      return i === -1 ? '' : '';
    });
  }

  // Only products that pass validation reach the file.
  function exportable(products, cfg) {
    return products.filter((p) => {
      const issues = validate(p, cfg);
      return !p.excluded && !issues.some((i) => i.level === 'error');
    });
  }

  function buildExport(products, cfg) {
    const list = exportable(products, cfg);
    const headers = activeHeaders(cfg).slice();
    // Aspects eBay asked for may not be in the template, so they get their own column.
    const present = new Set(headers.map((h) => h.replace(/^\*/, '').trim().toLowerCase()));
    list.forEach((p) => {
      Object.keys(resolve(p, cfg).aspects).forEach((name) => {
        const col = `c:${name.toLowerCase()}`;
        if (!isVariationAspect(name) && !present.has(col) && String(p.edits.aspects[name] || '').trim()) {
          present.add(col);
          headers.push(`C:${name}`);
        }
      });
    });
    const size = Math.max(1, Math.floor(num(cfg.batchSize) || 200));
    const files = [];
    const map = [];
    const preview = [];
    const seen = new Set();
    const duplicates = [];
    let rowCount = 0;
    for (let i = 0; i < list.length; i += size) {
      const lines = [headers.map(csvCell).join(',')];
      list.slice(i, i + size).forEach((p) => {
        const listing = buildListing(p, cfg);
        listing.rows.forEach((row) => {
          if (seen.has(row.sku)) duplicates.push(row.sku);
          seen.add(row.sku);
          const cells = rowToCells(row, headers);
          lines.push(cells.map(csvCell).join(','));
          if (preview.length < 8) preview.push(cells);
          rowCount++;
        });
        map.push(...listing.map);
      });
      files.push(lines.join('\r\n'));
    }
    return { headers, files, map, preview, rowCount, listingCount: list.length, duplicates };
  }

  function buildSkuMapCsv(map) {
    const cols = ['sku', 'parentSku', 'site', 'url', 'brand', 'title', 'size', 'color', 'cost', 'sell', 'crawledAt'];
    const lines = [cols.join(',')];
    map.forEach((m) => lines.push(cols.map((c) => csvCell(spreadsheetSafe(m[c]))).join(',')));
    return lines.join('\r\n');
  }

  return {
    TITLE_MAX, PHOTO_MAX, SITE_RANGES, DEFAULT_CONFIG, DEFAULT_HEADERS, CONFIG_FIELDS,
    parseCsv, parseImport, mergeProducts, parseTemplate, activeHeaders, configIssues, sellPrice, roundPrice,
    resolve, sellableVariants, variantKey, validate, statusOf, buildListing, buildExport, exportable,
    buildSkuMapCsv, fitTitle, hostOf, isHttps, escapeHtml, canonicalColumn,
    isVariationAspect, isFieldAspect, aspectValue, missingAspects, editsForCategory,
    mergeCatalog, catalogCategory, catalogCategories, categoryLabel, suggestFromCatalog, aspectDef,
    allowedSizes, ebaySize, ebayColor, variantSellPrice,
  };
})();

export default Core;
