// tools/csv-studio/scripts/studio-server.mjs
// Dịch vụ nội bộ của Tool lấy dữ liệu (CSV Studio) khi tích hợp vào ManusOps.
// KHÔNG mở ra ngoài: chỉ nhận request đã xác thực JWT + phân quyền từ
// ASP.NET Core API (CsvStudioController) kèm header X-CsvStudio-Internal-Secret.
// Extension gọi qua ManusOps (/api/ingest/*), ASP.NET Core chuyển tiếp kèm
// Authorization: Bearer csvk_... và secret nội bộ.

import http from 'node:http';
import { createHmac, timingSafeEqual } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { handleRequest, MAX_BODY_BYTES, verifyApiKey } from '../server/api.mjs';
import { AiRuntime, defaultAiRuntime, applyEnvToRuntime } from '../server/ai-providers.mjs';
import { defaultEbayTaxonomyRuntime, applyEnvToEbayRuntime } from '../server/ebay-taxonomy.mjs';
import { defaultCloudflareImagesRuntime, applyEnvToImagesRuntime } from '../server/cloudflare-images.mjs';
import { LocalFileStore, resolveDataFilePath } from './local-store.mjs';

export const INTERNAL_SECRET_HEADER = 'x-csvstudio-internal-secret';
export const ROLE_HEADER = 'x-csvstudio-role';
export const VERIFIED_KEY_HEADER = 'x-csvstudio-verified-key-name-b64';
export const AI_KEY_HEADER = 'x-csvstudio-ai-key';
export const AI_MODEL_HEADER = 'x-csvstudio-ai-model';
export const AI_BASE_URL_HEADER = 'x-csvstudio-ai-base-url';
export const INTERNAL_SECRET_CONTEXT = 'csv-studio-internal-bridge';

// Các trường trong edits mà seller được đổi: chỉ phục vụ tra danh mục + xuất CSV.
export const SELLER_EDIT_KEYS = Object.freeze([
  'ebayCategoryId', 'ebayCategoryName', 'ebayCategoryPath', 'ebayRequiredAspects', 'ebayRecommendedAspects',
  'aiGroup', 'aiGroupLabel', 'draftCategorySuggestion',
]);

// Tuyến seller được phép gọi (phải khớp CsvStudioController.SellerRoutes ở C#).
const SELLER_ROUTES = [
  ['GET', /^api\/bootstrap$/],
  ['GET', /^api\/products$/],
  ['GET', /^api\/products\/[^/]+$/],
  ['PUT', /^api\/products\/[^/]+$/],
  ['GET', /^api\/config$/],
  ['GET', /^api\/crawl-errors$/],
  ['GET', /^api\/ai\/status$/],
  ['POST', /^api\/ai\/group$/],
  ['POST', /^api\/ai\/draft-categories$/],
  ['GET', /^api\/ebay\/status$/],
  ['GET', /^api\/ebay\/categories\/[^/]+$/],
  ['GET', /^api\/ebay\/category-suggestions$/],
  ['POST', /^api\/ebay\/resolve-groups$/],
];

export function isSellerRoute(method, rawPath) {
  const joined = splitPath(rawPath).join('/');
  const m = String(method ?? 'GET').toUpperCase();
  return SELLER_ROUTES.some(([routeMethod, re]) => routeMethod === m && re.test(joined));
}

export function sellerPatchViolation(patch, product) {
  if (!patch || typeof patch !== 'object' || Array.isArray(patch)) return null;
  for (const key of Object.keys(patch)) {
    if (key !== 'edits' && key !== 'version') return key;
  }
  const current = product?.edits ?? {};
  for (const [key, value] of Object.entries(patch.edits ?? {})) {
    if (SELLER_EDIT_KEYS.includes(key)) continue;
    if (key === 'ebayType' && !current.ebayType) continue;
    if (JSON.stringify(value ?? null) !== JSON.stringify(current[key] ?? null)) return `edits.${key}`;
  }
  return null;
}

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const STUDIO_ROOT = path.resolve(__dirname, '..');
const MANUSOPS_ROOT = path.resolve(STUDIO_ROOT, '..', '..');

/** Dẫn xuất secret nội bộ từ JWT_SECRET của ManusOps (trùng công thức với C# CsvStudioOptions). */
export function deriveInternalSecret(jwtSecret) {
  if (typeof jwtSecret !== 'string' || !jwtSecret.trim()) return '';
  return createHmac('sha256', jwtSecret.trim()).update(INTERNAL_SECRET_CONTEXT, 'utf8').digest('hex');
}

export function resolveInternalSecret(env = process.env) {
  const explicit = typeof env?.CSV_STUDIO_INTERNAL_SECRET === 'string' ? env.CSV_STUDIO_INTERNAL_SECRET.trim() : '';
  if (explicit) return explicit;
  return deriveInternalSecret(env?.JWT_SECRET ?? '');
}

function safeEqual(a, b) {
  const bufA = Buffer.from(String(a ?? ''), 'utf8');
  const bufB = Buffer.from(String(b ?? ''), 'utf8');
  if (bufA.length === 0 || bufA.length !== bufB.length) return false;
  return timingSafeEqual(bufA, bufB);
}

/** Đọc file .env (chỉ nạp biến chưa có sẵn trong targetEnv). Không in giá trị. */
export async function loadDotEnvInto(envPath, targetEnv = process.env) {
  let text;
  try {
    text = await readFile(envPath, 'utf-8');
  } catch {
    return;
  }
  for (const line of text.split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith('#')) continue;
    const eq = trimmed.indexOf('=');
    if (eq === -1) continue;
    const key = trimmed.slice(0, eq).trim();
    let value = trimmed.slice(eq + 1).trim();
    if ((value.startsWith('"') && value.endsWith('"')) || (value.startsWith("'") && value.endsWith("'"))) {
      value = value.slice(1, -1);
    }
    if (!key || value === '') continue;
    if (targetEnv[key] === undefined || targetEnv[key] === '') targetEnv[key] = value;
  }
}

/** Nối các biến môi trường chung của ManusOps sang tên biến mà CSV Studio đọc. */
export function buildEffectiveEnv(env = process.env) {
  const out = { ...env };
  if (!out.EBAY_APP_ID && out.EBAY_CLIENT_ID) out.EBAY_APP_ID = out.EBAY_CLIENT_ID;
  if (!out.EBAY_CERT_ID && out.EBAY_CLIENT_SECRET) out.EBAY_CERT_ID = out.EBAY_CLIENT_SECRET;
  if (typeof out.EBAY_ENVIRONMENT === 'string' && out.EBAY_ENVIRONMENT.trim()) {
    out.EBAY_ENVIRONMENT = out.EBAY_ENVIRONMENT.trim().toLowerCase();
  }
  return out;
}

function getHeader(headers, name) {
  if (!headers) return '';
  const target = name.toLowerCase();
  for (const [k, v] of Object.entries(headers)) {
    if (k.toLowerCase() === target) return Array.isArray(v) ? String(v[0] ?? '') : String(v ?? '');
  }
  return '';
}

function splitPath(rawPath) {
  const clean = String(rawPath ?? '/').split('?')[0].split('#')[0];
  return clean.split('/').filter(Boolean).map((s) => {
    try { return decodeURIComponent(s); } catch { return s; }
  });
}

// Every lookup (including bulk, AI and ingest) uses the same view over the persistent store.
function workspaceStore(store, ownerUserId, ownerTeamId, scope = 'own') {
  const visible = (row) => scope === 'all'
    || (scope === 'team' && ownerTeamId && row.ownerTeamId === ownerTeamId)
    || ((row.ownerUserId ?? '') === ownerUserId && (row.ownerTeamId ?? '') === ownerTeamId);
  const owned = (row) => ({ ...row, ownerUserId, ownerTeamId });
  const metaKey = (key) => ownerUserId && scope !== 'all' ? JSON.stringify([ownerTeamId, ownerUserId, key]) : key;
  return {
    importId(id) { return ownerUserId ? ownerUserId + '_' + id : id; },
    getProduct(id) {
      const row = store.getProduct(id);
      return row && visible(row) ? row : null;
    },
    putProduct(row, expectedVersion) {
      const previous = store.getProduct(row.id);
      if (previous && !visible(previous)) throw new Error('outside_workspace');
      return store.putProduct(previous
        ? { ...row, ownerUserId: previous.ownerUserId, ownerTeamId: previous.ownerTeamId }
        : owned(row), expectedVersion);
    },
    listProducts() { return store.listProducts().filter(visible); },
    listCrawlErrors() { return store.listCrawlErrors().filter(visible); },
    pushCrawlError(row) { return store.pushCrawlError(owned(row)); },
    listKeys() { return store.listKeys().filter(visible); },
    createApiKeyRecord(row) { return store.createApiKeyRecord(owned(row)); },
    deleteKey(id) { return this.listKeys().some((k) => k.id === id) && store.deleteKey(id); },
    getMeta(key) { return store.getMeta(metaKey(key)); },
    putMeta(key, value) { return store.putMeta(metaKey(key), value); },
    clearData() {
      for (const row of this.listProducts()) store.products.delete(row.id);
      store.crawlErrors = store.crawlErrors.filter((row) => !visible(row));
      store.meta.delete(metaKey('config'));
      store.persist?.();
    },
  };
}

/**
 * Pure request handler (dùng chung cho HTTP server và unit test):
 * - GET /health -> 200 { ok: true, service: 'csv-studio' }
 * - Mọi /api/* bắt buộc có X-CsvStudio-Internal-Secret hợp lệ.
 * - /api/ingest/* chuyển thẳng cho handleRequest (xác thực Bearer csvk_...).
 * - Các /api/* khác kiểm tra X-CsvStudio-Role: 'admin' được toàn quyền;
 *   mặc định (fail-closed) là 'seller' — chỉ xem dữ liệu và xuất CSV.
 */
export async function handleBridgedRequest(store, req = {}, opts = {}) {
  const method = String(req.method ?? 'GET').toUpperCase();
  const rawPath = String(req.path ?? '/');
  const parts = splitPath(rawPath);
  const route = parts.join('/');

  if (method === 'GET' && route === 'health') {
    return { status: 200, json: { ok: true, service: 'csv-studio' } };
  }

  const expectedSecret = opts.internalSecret ?? '';
  const providedSecret = getHeader(req.headers, INTERNAL_SECRET_HEADER);
  if (!expectedSecret || !safeEqual(providedSecret, expectedSecret)) {
    return { status: 403, json: { error: 'forbidden_proxy', message: 'Chỉ chấp nhận yêu cầu từ API nội bộ ManusOps.' } };
  }

  // Nếu API ManusOps gửi kèm khóa AI đang cấu hình trong AI Studio, tạo runtime riêng cho request này
  // (không ghi file, không in log, không đè biến môi trường chung).
  let effectiveOpts = opts;
  const bridgedAiKey = getHeader(req.headers, AI_KEY_HEADER).trim();
  if (bridgedAiKey) {
    const bridgedAiModel = getHeader(req.headers, AI_MODEL_HEADER).trim();
    const bridgedAiBaseUrl = getHeader(req.headers, AI_BASE_URL_HEADER).trim();
    const reqAiRuntime = new AiRuntime({
      AI_API_KEY: bridgedAiKey,
      AI_PROVIDER: 'openai',
      ...(bridgedAiModel ? { AI_MODEL: bridgedAiModel } : {}),
      ...(bridgedAiBaseUrl ? { AI_BASE_URL: bridgedAiBaseUrl } : {}),
    });
    const baseRuntime = opts.aiRuntime ?? defaultAiRuntime;
    if (baseRuntime?.fetchFn) reqAiRuntime.fetchFn = baseRuntime.fetchFn;
    effectiveOpts = { ...opts, aiRuntime: reqAiRuntime };
  }

  if (method === 'GET' && route === 'internal/crawl-owner') {
    const key = await verifyApiKey(store, getHeader(req.headers, 'authorization').replace(/^Bearer\s+/i, ''));
    if (!key?.ownerUserId) return { status: 401, json: { error: 'unassigned_api_key' } };
    return { status: 200, json: { ownerUserId: key.ownerUserId, teamId: key.ownerTeamId || null } };
  }
  const owner = getHeader(req.headers, 'x-csvstudio-owner').trim();
  const team = getHeader(req.headers, 'x-csvstudio-team').trim();
  if (parts[0] === 'api' && parts[1] === 'ingest') {
    const encodedKeyName = getHeader(req.headers, VERIFIED_KEY_HEADER).trim();
    let verifiedIngestKey;
    if (encodedKeyName) {
      try {
        const decoded = Buffer.from(encodedKeyName, 'base64').toString('utf8').trim();
        if (decoded) verifiedIngestKey = { name: decoded };
      } catch { /* bỏ qua nếu base64 lỗi */ }
    }
    if (verifiedIngestKey && !owner) return { status: 403, json: { error: 'missing_owner' } };
    if (!verifiedIngestKey) {
      const authorization = getHeader(req.headers, 'authorization');
      const key = await verifyApiKey(store, authorization.replace(/^Bearer\s+/i, ''));
      if (!key?.ownerUserId || key.ownerUserId !== owner || (key.ownerTeamId ?? '') !== team) {
        return { status: 401, json: { error: 'invalid_api_key' } };
      }
      verifiedIngestKey = key;
      store = workspaceStore(store, key.ownerUserId ?? '', key.ownerTeamId ?? '');
    } else {
      store = workspaceStore(store, owner, team);
    }
    const result = await handleRequest(store, req, { ...effectiveOpts, verifiedIngestKey });
    if (method === 'GET' && parts[2] === 'ping' && result?.status === 200 && result?.json?.ok) {
      return { ...result, json: { ...result.json, toolPath: '/dropship/csv-studio' } };
    }
    return result;
  }

  // Mặc định là seller (fail-closed) trừ khi API ManusOps xác nhận admin.
  const role = getHeader(req.headers, ROLE_HEADER).trim().toLowerCase() === 'admin' ? 'admin' : 'seller';
  if (!owner) return { status: 403, json: { error: 'missing_owner' } };
  const scope = role === 'admin' ? getHeader(req.headers, 'x-csvstudio-scope') : 'own';
  // Integration credentials live in the process, across teams. Only a system administrator can change them.
  if (scope !== 'all' && method !== 'GET' && /^api\/(ai|ebay|images)\/config$/.test(route)) {
    return { status: 403, json: { error: 'forbidden' } };
  }
  store = workspaceStore(store, owner, team, scope);
  if (role !== 'admin') {
    if (!isSellerRoute(method, rawPath)) {
      return { status: 403, json: { error: 'forbidden', message: 'Tài khoản seller chỉ được kiểm tra dữ liệu và xuất CSV.' } };
    }
    if (method === 'PUT' && parts[0] === 'api' && parts[1] === 'products' && parts.length === 3) {
      let patch;
      try {
        patch = req.body && typeof req.body === 'object' ? req.body : (req.bodyText ? JSON.parse(req.bodyText) : {});
      } catch {
        return { status: 400, json: { error: 'invalid_records' } };
      }
      const product = await store.getProduct(parts[2]);
      const blocked = sellerPatchViolation(patch, product);
      if (blocked) {
        return { status: 403, json: { error: 'forbidden', field: blocked, message: `Tài khoản seller không được sửa "${blocked}" — chỉ quản trị viên.` } };
      }
    }
  }

  const result = await handleRequest(store, req, effectiveOpts);
  if (role !== 'admin' && route === 'api/bootstrap' && result?.json) {
    const { keys, ...rest } = result.json;
    return { ...result, json: rest };
  }
  return result;
}

export function parseRequestUrl(rawUrl) {
  let raw = typeof rawUrl === 'string' && rawUrl ? rawUrl : '/';
  if (!raw.startsWith('/')) raw = `/${raw}`;
  raw = `/${raw.replace(/^\/+/, '')}`;
  return new URL(raw, 'http://localhost');
}

function sendJson(res, status, json) {
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
  });
  res.end(JSON.stringify(json));
}

export function createStudioServer(store, opts = {}) {
  return http.createServer((req, res) => {
    let url;
    try {
      url = parseRequestUrl(req.url);
    } catch {
      sendJson(res, 400, { error: 'bad_request' });
      return;
    }

    const chunks = [];
    let bodyBytes = 0;
    let bodyTooLarge = false;
    req.on('data', (chunk) => {
      if (bodyTooLarge) return;
      bodyBytes += chunk.length;
      if (bodyBytes > MAX_BODY_BYTES) {
        bodyTooLarge = true;
        chunks.length = 0;
        res.setHeader('Connection', 'close');
        res.once('finish', () => req.destroy());
        sendJson(res, 413, { error: 'body_too_large' });
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', async () => {
      if (bodyTooLarge) return;
      const bodyText = Buffer.concat(chunks).toString('utf8');
      try {
        const { status, json } = await handleBridgedRequest(store, {
          method: req.method,
          path: url.pathname + url.search,
          headers: req.headers,
          bodyText,
        }, opts);
        sendJson(res, status, json);
      } catch (e) {
        console.error('[csv-studio] request error:', e);
        sendJson(res, 500, { error: 'server_error' });
      }
    });
    req.on('error', (e) => {
      if (bodyTooLarge) return;
      console.error('[csv-studio] stream error:', e);
      if (!res.headersSent) sendJson(res, 500, { error: 'server_error' });
    });
  });
}

async function main() {
  if (process.env.CSV_STUDIO_ENV_FILE) {
    await loadDotEnvInto(path.resolve(process.env.CSV_STUDIO_ENV_FILE), process.env);
  }
  await loadDotEnvInto(path.join(MANUSOPS_ROOT, '.env'), process.env);

  const effectiveEnv = buildEffectiveEnv(process.env);
  applyEnvToRuntime(defaultAiRuntime, effectiveEnv);
  applyEnvToEbayRuntime(defaultEbayTaxonomyRuntime, effectiveEnv);
  applyEnvToImagesRuntime(defaultCloudflareImagesRuntime, effectiveEnv);

  const internalSecret = resolveInternalSecret(effectiveEnv);
  if (!internalSecret) {
    console.error('[csv-studio] Thiếu JWT_SECRET hoặc CSV_STUDIO_INTERNAL_SECRET trong môi trường / .env của ManusOps.');
    process.exit(1);
  }

  const host = (process.env.CSV_STUDIO_HOST ?? '').trim() || '127.0.0.1';
  const port = Number(process.env.CSV_STUDIO_PORT ?? 8790);
  const dataFile = resolveDataFilePath(process.env);
  const store = new LocalFileStore(dataFile, { debounceMs: 250 });
  process.on('exit', () => store.flush());
  for (const signal of ['SIGINT', 'SIGTERM', 'SIGBREAK', 'SIGHUP']) {
    try {
      process.on(signal, () => { store.flush(); process.exit(0); });
    } catch { /* bỏ qua tín hiệu không hỗ trợ */ }
  }

  const server = createStudioServer(store, { internalSecret });
  server.on('error', (error) => {
    if (error.code === 'EADDRINUSE') {
      console.error(`[csv-studio] Cổng ${port} đang được sử dụng.`);
      process.exitCode = 1;
      return;
    }
    throw error;
  });

  server.listen(port, host, () => {
    const ai = defaultAiRuntime.getStatus();
    const ebay = defaultEbayTaxonomyRuntime.getStatus();
    const images = defaultCloudflareImagesRuntime.getStatus();
    console.log(`[csv-studio] internal service listening on http://${host}:${port} (data: ${dataFile})`);
    console.log(`[csv-studio] products loaded: ${store.listProducts().length} | AI: ${ai.configured ? `${ai.provider}/${ai.model}` : 'rule-based'} | eBay: ${ebay.configured ? ebay.environment : 'not-configured'} | R2: ${images.configured ? images.bucket : 'off'}`);
  });
}

if (process.argv[1] && path.resolve(process.argv[1]) === __filename) {
  main().catch((err) => {
    console.error('[csv-studio] startup failed:', err);
    process.exit(1);
  });
}
