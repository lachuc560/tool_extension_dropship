import { safeBackendUrl } from './backendUrl'
import type { ExtractedProduct } from './extract'
import { EMPTY_IMPORT, isHumanCheckUrl, nextImportState, runImportBatch } from './importWorker'
import { TerapeakError } from './terapeak'
import { EMPTY_STATE, nextState, runTerapeakBatch, type WorkerState } from './terapeakWorker'

// Service worker: chạy vòng "tự tra Terapeak" và "tự nhập kho" (sản phẩm trending đã "Chọn") khi người dùng bật trong popup.
const ALARM = 'terapeak'
const TAB_KEY = 'terapeakTabId'
let running = false
let importing = false

chrome.runtime.onInstalled.addListener(() => { void ensureAlarm() })
chrome.runtime.onStartup.addListener(() => { void ensureAlarm() })
chrome.alarms.onAlarm.addListener((alarm) => { if (alarm.name === ALARM) { void tick(); void importTick() } })
chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type === 'TERAPEAK_RUN_NOW') {
    void ensureAlarm().then(() => tick(true)).then(() => sendResponse({ ok: true }))
    return true
  }

  if (message?.type === 'IMPORT_RUN_NOW') {
    void ensureAlarm().then(() => importTick(true)).then(() => sendResponse({ ok: true }))
    return true
  }

  return undefined
})

async function ensureAlarm() {
  if (!(await chrome.alarms.get(ALARM))) await chrome.alarms.create(ALARM, { periodInMinutes: 1 })
}

async function loadState(): Promise<WorkerState> {
  const stored = await chrome.storage.local.get(['terapeak'])
  return { ...EMPTY_STATE, ...(stored.terapeak ?? {}) }
}

async function tick(force = false) {
  if (running) return
  const state = await loadState()
  if (!state.enabled) return
  if (!force && state.pausedUntil && Date.parse(state.pausedUntil) > Date.now()) return
  const stored = await chrome.storage.local.get(['backendUrl', 'apiKey'])
  const backendUrl = safeBackendUrl(stored.backendUrl)
  const apiKey = String(stored.apiKey || '')
  if (!apiKey.startsWith('emk_live_')) {
    await chrome.storage.local.set({ terapeak: { ...state, lastError: 'Chưa có API key — mở Cấu hình kết nối.' } })
    return
  }

  running = true
  try {
    const result = await runTerapeakBatch({
      backendUrl,
      apiKey,
      now: () => new Date(),
      sleep: (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
      backend: async (path, body) => {
        const response = await fetch(`${backendUrl}${path}`, {
          method: 'POST',
          headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-Api-Key': apiKey },
          body: JSON.stringify(body),
        })
        const text = await response.text()
        let data: unknown = null
        try { data = text ? JSON.parse(text) : null } catch { data = null }
        return { ok: response.ok, status: response.status, data }
      },
      runInEbayTab,
    })
    // Đọc lại: người dùng có thể vừa tắt trong lúc đang chạy.
    const latest = await loadState()
    const next = nextState(latest, result, new Date())
    await chrome.storage.local.set({ terapeak: next })
    await refreshBadge()
  } catch (error) {
    const latest = await loadState()
    await chrome.storage.local.set({ terapeak: { ...latest, lastError: error instanceof Error ? error.message : 'Không chạy được vòng tra Terapeak.' } })
  } finally {
    running = false
  }
}

async function loadImportState(): Promise<WorkerState> {
  const stored = await chrome.storage.local.get(['autoImport'])
  return { ...EMPTY_IMPORT, ...(stored.autoImport ?? {}) }
}

async function importTick(force = false) {
  if (importing) return
  const state = await loadImportState()
  if (!state.enabled) return
  if (!force && state.pausedUntil && Date.parse(state.pausedUntil) > Date.now()) return
  const stored = await chrome.storage.local.get(['backendUrl', 'apiKey'])
  const backendUrl = safeBackendUrl(stored.backendUrl)
  const apiKey = String(stored.apiKey || '')
  if (!apiKey.startsWith('emk_live_')) return // chưa cấu hình kết nối: im lặng, popup đã nhắc

  importing = true
  try {
    await closeLeftoverTabs()
    const result = await runImportBatch({
      sleep: (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
      backend: async (path, body) => {
        const response = await fetch(`${backendUrl}${path}`, {
          method: 'POST',
          headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-Api-Key': apiKey },
          body: JSON.stringify(body),
        })
        const text = await response.text()
        let data: unknown = null
        try { data = text ? JSON.parse(text) : null } catch { data = null }
        return { ok: response.ok, status: response.status, data }
      },
      extractInTab,
    })
    if (result.done === 0 && result.failed === 0 && !result.stoppedBecause && !force) return // không có việc — khỏi ghi trạng thái
    const latest = await loadImportState()
    await chrome.storage.local.set({ autoImport: nextImportState(latest, result, new Date()) })
    await refreshBadge()
  } catch (error) {
    const latest = await loadImportState()
    await chrome.storage.local.set({ autoImport: { ...latest, lastError: error instanceof Error ? error.message : 'Không chạy được vòng tự nhập kho.' } })
  } finally {
    importing = false
  }
}

const IMPORT_TABS = 'importTabIds'

/** Service worker bị Chrome dừng giữa chừng thì tab chưa kịp đóng — lượt sau đóng nốt. */
async function closeLeftoverTabs() {
  const stored = await chrome.storage.session.get([IMPORT_TABS])
  const ids = Array.isArray(stored[IMPORT_TABS]) ? stored[IMPORT_TABS] as number[] : []
  for (const id of ids) await chrome.tabs.remove(id).catch(() => undefined)
  await chrome.storage.session.set({ [IMPORT_TABS]: [] })
}

async function trackTab(id: number, open: boolean) {
  const stored = await chrome.storage.session.get([IMPORT_TABS])
  const ids = Array.isArray(stored[IMPORT_TABS]) ? stored[IMPORT_TABS] as number[] : []
  await chrome.storage.session.set({ [IMPORT_TABS]: open ? [...ids, id] : ids.filter((x) => x !== id) })
}

/** Mở trang nguồn trong tab nền, đọc sản phẩm bằng content script, đóng tab. Trang kiểm tra người thật → báo humanCheck, không làm gì thêm. */
async function extractInTab(url: string): Promise<{ humanCheck: boolean; product?: ExtractedProduct; error?: string; deliverTo?: string }> {
  const created = await chrome.tabs.create({ url, active: false })
  if (created.id === undefined) throw new Error('Không mở được tab nguồn.')
  const tabId = created.id
  await trackTab(tabId, true)
  try {
    await waitForLoad(tabId)
    await new Promise((resolve) => setTimeout(resolve, 2_500)) // ảnh / dữ liệu biến thể nạp chậm sau khi trang "complete"
    const tab = await chrome.tabs.get(tabId)
    if (isHumanCheckUrl(tab.url)) return { humanCheck: true }
    const [probe] = await chrome.scripting.executeScript({
      target: { tabId },
      func: () => Boolean(document.querySelector('form[action*="validateCaptcha"], #px-captcha, iframe[src*="captcha"]'))
        || /robot check|press & hold|verify you are a human/i.test(document.title + ' ' + (document.body?.innerText ?? '').slice(0, 2000)),
    })
    if (probe?.result === true) return { humanCheck: true }
    const [location] = await chrome.scripting.executeScript({
      target: { tabId },
      func: () => document.querySelector('#glow-ingress-line2')?.textContent?.replace(/[\s\u200b-\u200d\ufeff]+/g, ' ').trim() || null,
    })
    const deliverTo = typeof location?.result === 'string' ? location.result : undefined

    let extracted: { ok?: boolean; product?: ExtractedProduct; error?: string } | undefined
    try {
      extracted = await chrome.tabs.sendMessage(tabId, { type: 'EXTRACT_PRODUCT' })
    } catch {
      await chrome.scripting.executeScript({ target: { tabId }, files: ['dist/content.js'] })
      extracted = await chrome.tabs.sendMessage(tabId, { type: 'EXTRACT_PRODUCT' })
    }

    return extracted?.ok && extracted.product ? { humanCheck: false, product: extracted.product, deliverTo } : { humanCheck: false, error: extracted?.error, deliverTo }
  } catch (error) {
    // Lỗi riêng của trang này (chuyển sang host không có quyền, trang lỗi…): tính một lần thử, không chặn cả hàng việc.
    return { humanCheck: false, error: error instanceof Error ? error.message : String(error) }
  } finally {
    await chrome.tabs.remove(tabId).catch(() => undefined)
    await trackTab(tabId, false)
  }
}

/** Dấu "!" trên biểu tượng: còn lỗi ở vòng Terapeak hoặc vòng nhập kho. */
async function refreshBadge() {
  const stored = await chrome.storage.local.get(['terapeak', 'autoImport'])
  const failing = Boolean(stored.terapeak?.enabled && stored.terapeak?.lastError) || Boolean((stored.autoImport?.enabled ?? true) && stored.autoImport?.lastError)
  await chrome.action.setBadgeText({ text: failing ? '!' : '' })
  await chrome.action.setBadgeBackgroundColor({ color: '#c0392b' })
}

/**
 * Tab www.ebay.com để gọi GraphQL bằng cookie đăng nhập của trang. Dùng lại tab extension đã mở (lưu id) hoặc một tab eBay sẵn có;
 * chưa có thì mở MỘT tab ghim chạy nền. Tab bị đẩy sang trang đăng nhập (signin.ebay.com — ngoài quyền host) → coi là đăng xuất.
 */
async function ebayTab(): Promise<number> {
  const stored = await chrome.storage.local.get([TAB_KEY])
  const savedId = typeof stored[TAB_KEY] === 'number' ? stored[TAB_KEY] as number : null
  let tab: chrome.tabs.Tab | null = null
  if (savedId !== null) tab = await chrome.tabs.get(savedId).catch(() => null)
  if (!tab) {
    const tabs = await chrome.tabs.query({ url: 'https://www.ebay.com/*' })
    tab = tabs.find((t) => t.id !== undefined && !t.discarded) ?? null
  }

  if (!tab) {
    const created = await chrome.tabs.create({ url: 'https://www.ebay.com/sh/research', active: false, pinned: true })
    if (created.id === undefined) throw new Error('Không mở được tab eBay.')
    await chrome.storage.local.set({ [TAB_KEY]: created.id })
    await waitForLoad(created.id)
    tab = await chrome.tabs.get(created.id)
  } else if (tab.status === 'loading' && tab.id !== undefined) {
    await waitForLoad(tab.id)
    tab = await chrome.tabs.get(tab.id)
  }

  if (tab.id === undefined) throw new Error('Không thấy tab eBay.')
  if (tab.discarded) await chrome.tabs.reload(tab.id)
  // Ngoài www.ebay.com (trang đăng nhập / kiểm tra) thì Chrome không cho đọc URL hoặc URL khác host → không tra được.
  const host = tab.url ? new URL(tab.url).host : ''
  if (host !== 'www.ebay.com') throw new TerapeakError('not_signed_in', 'Tab eBay đang ở trang đăng nhập / kiểm tra — cần đăng nhập lại.')
  return tab.id
}

function waitForLoad(tabId: number) {
  return new Promise<void>((resolve) => {
    const listener = (id: number, info: { status?: string }) => {
      if (id === tabId && info.status === 'complete') {
        chrome.tabs.onUpdated.removeListener(listener)
        resolve()
      }
    }
    chrome.tabs.onUpdated.addListener(listener)
    setTimeout(() => { chrome.tabs.onUpdated.removeListener(listener); resolve() }, 30_000)
  })
}

async function runInEbayTab(body: unknown): Promise<{ status: number; text: string }> {
  const tabId = await ebayTab()
  let injections: chrome.scripting.InjectionResult<unknown>[]
  try {
    injections = await chrome.scripting.executeScript({
    target: { tabId },
    world: 'MAIN',
    func: async (payload: unknown) => {
      const response = await fetch('/sh/research/graphql', {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify(payload),
      })
      return { status: response.status, text: await response.text() }
    },
    args: [body],
    })
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error)
    // Tab vừa bị chuyển sang trang ngoài quyền (đăng nhập / kiểm tra người thật).
    if (/cannot access|permission/i.test(message)) throw new TerapeakError('not_signed_in', 'Tab eBay đang ở trang đăng nhập / kiểm tra — cần đăng nhập lại.')
    throw error
  }

  const result = injections[0]?.result as { status: number; text: string } | undefined
  if (!result) throw new Error('Tab eBay không trả kết quả Terapeak.')
  return result
}
