import test from 'node:test';
import assert from 'node:assert/strict';
import { MemoryStore, createApiKey } from '../server/api.mjs';
import Core from '../public/core.js';
import {
  deriveInternalSecret,
  handleBridgedRequest,
  INTERNAL_SECRET_HEADER,
  ROLE_HEADER,
  VERIFIED_KEY_HEADER,
  AI_KEY_HEADER,
  AI_MODEL_HEADER,
  AI_BASE_URL_HEADER,
  buildEffectiveEnv,
} from '../scripts/studio-server.mjs';
import { AiRuntime } from '../server/ai-providers.mjs';

const SECRET = deriveInternalSecret('TEST_ONLY_SECRET_MUST_BE_AT_LEAST_32_CHARS!!');

function makeStore() {
  const store = new MemoryStore();
  const { product } = Core.normalizeRecord({
    source_site: 'sohohome.com',
    source_product_id: 'lamp-1',
    title: 'Remi Table Lamp',
    price: 350,
    images: ['https://assets.sohohome.com/a.jpg'],
    variants: [{ sku: 'REMI-1', options: {}, price: 350, in_stock: true }],
  });
  product.ownerUserId = 'seller1';
  product.ownerTeamId = 'alpha';
  store.putProduct(product);
  return { store, product };
}

test('health endpoint trả 200 không cần secret nội bộ', async () => {
  const { store } = makeStore();
  const res = await handleBridgedRequest(store, { method: 'GET', path: '/health' }, { internalSecret: SECRET });
  assert.equal(res.status, 200);
  assert.equal(res.json.ok, true);
  assert.equal(res.json.service, 'csv-studio');
});

test('mọi /api/* thiếu hoặc sai X-CsvStudio-Internal-Secret đều bị chặn 403', async () => {
  const { store } = makeStore();
  for (const headers of [{}, { [INTERNAL_SECRET_HEADER]: 'wrong' }]) {
    const res = await handleBridgedRequest(store, { method: 'GET', path: '/api/bootstrap', headers }, { internalSecret: SECRET });
    assert.equal(res.status, 403);
    assert.equal(res.json.error, 'forbidden_proxy');
  }
});

test('seller chỉ xem được dữ liệu + xuất CSV, không thấy keys, không sửa cấu hình/tiêu đề/giá', async () => {
  const { store, product } = makeStore();
  await createApiKey(store, 'ext-key');
  const sellerHeaders = { [INTERNAL_SECRET_HEADER]: SECRET, [ROLE_HEADER]: 'seller', 'x-csvstudio-owner': 'seller1', 'x-csvstudio-team': 'alpha' };

  const boot = await handleBridgedRequest(store, { method: 'GET', path: '/api/bootstrap', headers: sellerHeaders }, { internalSecret: SECRET });
  assert.equal(boot.status, 200);
  assert.equal(boot.json.products.length, 1);
  assert.equal(boot.json.keys, undefined, 'seller không được thấy danh sách khóa crawl');

  for (const [method, p, body] of [
    ['PUT', '/api/config', { markupPct: 0.9 }],
    ['GET', '/api/keys'],
    ['POST', '/api/keys', { name: 'new' }],
    ['POST', '/api/ai/config', { apiKey: 'sk-x' }],
    ['POST', '/api/ebay/config', { appId: 'a', certId: 'b' }],
    ['POST', '/api/reset', {}],
    ['POST', '/api/ai/suggest', { productId: product.id }],
    ['POST', '/api/ebay/enrich-all', {}],
  ]) {
    const res = await handleBridgedRequest(store, {
      method, path: p, headers: sellerHeaders, bodyText: body ? JSON.stringify(body) : '',
    }, { internalSecret: SECRET });
    assert.equal(res.status, 403, `${method} ${p} phải trả 403 với seller`);
  }

  // Seller không sửa được tiêu đề/giá sản phẩm
  const badEdit = await handleBridgedRequest(store, {
    method: 'PUT',
    path: `/api/products/${product.id}`,
    headers: sellerHeaders,
    bodyText: JSON.stringify({ version: product.version, edits: { title: 'Hacked' } }),
  }, { internalSecret: SECRET });
  assert.equal(badEdit.status, 403);

  // Seller được lưu mã danh mục để xuất CSV
  const catEdit = await handleBridgedRequest(store, {
    method: 'PUT',
    path: `/api/products/${product.id}`,
    headers: sellerHeaders,
    bodyText: JSON.stringify({ version: product.version, edits: { ebayCategoryId: '112581', ebayCategoryName: 'Lamps' } }),
  }, { internalSecret: SECRET });
  assert.equal(catEdit.status, 200);
  assert.equal(store.getProduct(product.id).edits.ebayCategoryId, '112581');
});

test('admin có toàn quyền quản trị và sửa sản phẩm', async () => {
  const { store, product } = makeStore();
  const adminHeaders = { [INTERNAL_SECRET_HEADER]: SECRET, [ROLE_HEADER]: 'admin', 'x-csvstudio-owner': 'admin1', 'x-csvstudio-scope': 'all' };

  const keyRes = await handleBridgedRequest(store, {
    method: 'POST', path: '/api/keys', headers: adminHeaders, bodyText: JSON.stringify({ name: 'seller-1' }),
  }, { internalSecret: SECRET });
  assert.equal(keyRes.status, 201);
  assert.match(keyRes.json.key, /^csvk_/);

  const boot = await handleBridgedRequest(store, { method: 'GET', path: '/api/bootstrap', headers: adminHeaders }, { internalSecret: SECRET });
  assert.equal(boot.status, 200);
  assert.equal(boot.json.keys.length, 1);

  const cfgRes = await handleBridgedRequest(store, {
    method: 'PUT', path: '/api/config', headers: adminHeaders, bodyText: JSON.stringify({ markupPct: 0.4 }),
  }, { internalSecret: SECRET });
  assert.equal(cfgRes.status, 200);

  const editRes = await handleBridgedRequest(store, {
    method: 'PUT', path: `/api/products/${product.id}`, headers: adminHeaders,
    bodyText: JSON.stringify({ version: product.version, edits: { title: 'Updated by Admin', price: 499 } }),
  }, { internalSecret: SECRET });
  assert.equal(editRes.status, 200);
  assert.equal(store.getProduct(product.id).edits.title, 'Updated by Admin');
});

test('/api/ingest/ping dùng khóa crawl Bearer csvk_... qua bridge nội bộ', async () => {
  const { store } = makeStore();
  const { key, id } = await createApiKey(store, 'chrome-ext');
  const unassigned = await handleBridgedRequest(store, { method: 'GET', path: '/internal/crawl-owner',
    headers: { [INTERNAL_SECRET_HEADER]: SECRET, authorization: 'Bearer ' + key } }, { internalSecret: SECRET });
  assert.equal(unassigned.status, 401);
  Object.assign(store.apiKeys.get(id), { ownerUserId: 'seller1', ownerTeamId: 'alpha' });

  const ok = await handleBridgedRequest(store, {
    method: 'GET', path: '/api/ingest/ping',
    headers: { [INTERNAL_SECRET_HEADER]: SECRET, 'x-csvstudio-owner': 'seller1', 'x-csvstudio-team': 'alpha', authorization: 'Bearer ' + key },
  }, { internalSecret: SECRET });
  assert.equal(ok.status, 200);
  assert.equal(ok.json.name, 'chrome-ext');
  assert.equal(ok.json.toolPath, '/dropship/csv-studio');

  const bad = await handleBridgedRequest(store, {
    method: 'GET', path: '/api/ingest/ping',
    headers: { [INTERNAL_SECRET_HEADER]: SECRET, authorization: 'Bearer csvk_wrong' },
  }, { internalSecret: SECRET });
  assert.equal(bad.status, 401);

  // Key emk_live_ đã được C# xác thực -> gửi kèm VERIFIED_KEY_HEADER (base64 UTF-8) + secret nội bộ
  const b64 = Buffer.from('Chrome extension (Cửa hàng chính)', 'utf8').toString('base64');
  const verified = await handleBridgedRequest(store, {
    method: 'GET', path: '/api/ingest/ping',
    headers: { [INTERNAL_SECRET_HEADER]: SECRET, [VERIFIED_KEY_HEADER]: b64, 'x-csvstudio-owner': 'seller1' },
  }, { internalSecret: SECRET });
  assert.equal(verified.status, 200);
  assert.equal(verified.json.name, 'Chrome extension (Cửa hàng chính)');
  assert.equal(verified.json.toolPath, '/dropship/csv-studio');

  // Thiếu secret nội bộ dù có VERIFIED_KEY_HEADER -> vẫn bị chặn 403
  const forged = await handleBridgedRequest(store, {
    method: 'GET', path: '/api/ingest/ping',
    headers: { [VERIFIED_KEY_HEADER]: b64, 'x-csvstudio-owner': 'seller1' },
  }, { internalSecret: SECRET });
  assert.equal(forged.status, 403);
});

test('buildEffectiveEnv ánh xạ EBAY_CLIENT_ID/SECRET và EBAY_ENVIRONMENT từ ManusOps', () => {
  const mapped = buildEffectiveEnv({ EBAY_CLIENT_ID: 'cid', EBAY_CLIENT_SECRET: 'csec', EBAY_ENVIRONMENT: 'Sandbox' });
  assert.equal(mapped.EBAY_APP_ID, 'cid');
  assert.equal(mapped.EBAY_CERT_ID, 'csec');
  assert.equal(mapped.EBAY_ENVIRONMENT, 'sandbox');
});

test('identical items crawled by two sellers remain independent in lists, details, edits and admin views', async () => {
  const store = new MemoryStore();
  const request = (owner, team, role, scope, method, path, body, ingest = false) =>
    handleBridgedRequest(store, {
      method, path, body, headers: {
        [INTERNAL_SECRET_HEADER]: SECRET, [ROLE_HEADER]: role, 'x-csvstudio-owner': owner,
        'x-csvstudio-team': team, 'x-csvstudio-scope': scope,
        ...(ingest ? { [VERIFIED_KEY_HEADER]: Buffer.from('test key').toString('base64') } : {}),
      },
    }, { internalSecret: SECRET });
  const add = (owner, team, title) => request(owner, team, 'seller', 'own', 'POST', '/api/ingest/records',
    { records: [{ source_site: 'example.com', source_product_id: 'same', title, price: 25, images: [], variants: [] }] }, true);
  const a = await add('seller-a', 'one', 'First item');
  const b = await add('seller-b', 'one', 'Second item');
  const c = await add('seller-c', 'two', 'Third item');
  for (const response of [a, b, c]) assert.equal(response.status, 200);
  const [idA, idB] = [a, b].map((res) => res.json.products[0].id);
  assert.notEqual(idA, idB);
  const list = (owner, team, role, scope) => request(owner, team, role, scope, 'GET', '/api/bootstrap');
  assert.deepEqual((await list('seller-a', 'one', 'seller', 'all')).json.products.map((p) => p.id), [idA]);
  assert.equal((await request('seller-a', 'one', 'seller', 'own', 'GET', '/api/products/' + idB)).status, 404);
  assert.equal((await request('seller-a', 'one', 'seller', 'own', 'PUT', '/api/products/' + idB,
    { edits: { ebayCategoryId: '10' } })).status, 404);
  assert.equal((await list('lead', 'one', 'admin', 'team')).json.products.length, 2);
  assert.equal((await list('root', '', 'admin', 'all')).json.products.length, 3);
  for (const [owner, title] of [['seller-a', 'First item'], ['seller-b', 'Second item']]) {
    const result = await add(owner, 'one', title + ' revised');
    assert.equal(result.json.updated, true);
    assert.equal((await list(owner, 'one', 'seller', 'own')).json.products.length, 1);
  }
});

test('Amazon extract-page skips Soho Home parser, canonicalizes URL, and uses bridged AI Studio key', async () => {
  const store = new MemoryStore();
  let seenAuth = null;
  let seenUrl = null;
  const mockAi = new AiRuntime({ AI_API_KEY: 'stale-env-key', AI_PROVIDER: 'openai' });
  mockAi.fetchFn = async (url, init) => {
    seenUrl = url;
    seenAuth = init.headers.Authorization;
    return {
      ok: true,
      status: 200,
      json: async () => ({
        choices: [{
          message: {
            content: JSON.stringify({
              title: 'Logitech C920x HD Pro PC Webcam 1080p 30fps Dual Mic',
              price: 69.99,
              currency: 'USD',
              images: ['https://m.media-amazon.com/images/I/71YN85pLGcL.jpg'],
              description: 'Full HD 1080p webcam with dual stereo microphones.',
              material: null,
              dimensions: '3.7 x 2.8 x 1.7 inches',
              specs: { 'Video Capture Resolution': '1080p', 'Connectivity Technology': 'USB', 'UPC': '000000000000' },
              variants: [],
            }),
          },
        }],
      }),
    };
  };

  const res = await handleBridgedRequest(store, {
    method: 'POST',
    path: '/api/ingest/extract-page',
    headers: {
      [INTERNAL_SECRET_HEADER]: SECRET,
      [VERIFIED_KEY_HEADER]: Buffer.from('Chrome extension').toString('base64'),
      'x-csvstudio-owner': 'owner-1',
      'x-csvstudio-team': 'team-1',
      [AI_KEY_HEADER]: 'fresh-ai-studio-key',
      [AI_MODEL_HEADER]: 'gpt-4o-mini',
      [AI_BASE_URL_HEADER]: 'https://api.openai.com/v1/chat/completions',
    },
    body: {
      url: 'https://www.amazon.com/Logitech-C920x-Pro-HD-Webcam/dp/B085TFF7M1/ref=pd_sim_cpf?th=1',
      sourceSite: 'amazon.com',
      sourceProductId: 'B085TFF7M1',
      raw: {
        title: 'Logitech C920x HD Pro PC Webcam with Microphone',
        brand: 'Logitech',
        price: 69.99,
        currency: 'USD',
        images: ['https://m.media-amazon.com/images/I/71YN85pLGcL.jpg'],
        specs: { Brand: 'Logitech', Color: 'Black' },
        pageText: 'Logitech C920x Webcam. Compare similar items: Nintendo Switch 2 Compatible NexiGo N960E 4.3 out of 5 stars.',
      },
    },
  }, {
    internalSecret: SECRET,
    aiRuntime: mockAi,
    ebayRuntime: {
      getStatus: () => ({ configured: true }),
      getCategorySuggestions: async () => [{ id: '4616', name: 'Webcams', path: 'Computers > Webcams', leaf: null }],
      isLeafCategory: async (id) => id === '4616',
      getItemAspects: async () => ({ requiredAspects: [{ name: 'Brand', values: [] }], recommendedAspects: [] }),
    },
  });

  assert.equal(res.status, 200);
  assert.equal(seenAuth, 'Bearer fresh-ai-studio-key');
  assert.equal(seenUrl, 'https://api.openai.com/v1/chat/completions');
  assert.equal(res.json.provider, 'openai');
  assert.equal(res.json.product.source_url, 'https://www.amazon.com/dp/B085TFF7M1');
  assert.equal(res.json.product.edits.ebayCategoryId, '4616');
  assert.equal(res.json.product.edits.ebayCategoryName, 'Webcams');
  assert.equal(res.json.product.specs.Switch, undefined);
  assert.equal(res.json.product.specs.UPC, undefined);
  assert.equal(res.json.product.specs.Brand, 'Logitech');
  assert.equal(res.json.product.specs['Video Capture Resolution'], '1080p');
  assert.ok(!res.json.warnings.some((w) => w.includes('chất liệu (Material)')));
});
