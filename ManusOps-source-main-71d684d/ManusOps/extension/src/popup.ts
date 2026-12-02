import Core from '../../frontend/src/features/ebayCsv/core.js'
import { safeBackendUrl } from './backendUrl'
import { currencyNotice } from './popupNotice'

type Channel = 'Dropship' | 'Pod' | 'Csv'
type PodKind = 'TShirt2D' | 'TShirt3D' | 'Poster'
type Settings = { backendUrl: string; apiKey: string; channel: Channel; podKind: PodKind }
type ExtractedProduct = {
  source: string
  sourceProductId: string
  sourceUrl: string
  title: string
  description?: string
  price: number
  currency: string
  images: string[]
  variants?: unknown
  itemSpecifics?: Record<string, string>
  raw?: unknown
}
type ExtractResponse = { ok?: boolean; error?: string; product?: ExtractedProduct }

const backendInput = document.getElementById('backendUrl') as HTMLInputElement
const apiKeyInput = document.getElementById('apiKey') as HTMLInputElement
const statusEl = document.getElementById('status') as HTMLDivElement
const importBtn = document.getElementById('import') as HTMLButtonElement
const importLabel = importBtn.querySelector('span') as HTMLSpanElement
const testBtn = document.getElementById('test') as HTMLButtonElement
const saveBtn = document.getElementById('save') as HTMLButtonElement
const refreshBtn = document.getElementById('refresh') as HTMLButtonElement
const settingsPanel = document.getElementById('settingsPanel') as HTMLDetailsElement
const openSettingsBtn = document.getElementById('openSettings') as HTMLButtonElement
const connectionDot = document.getElementById('connectionDot') as HTMLSpanElement
const connectionText = document.getElementById('connectionText') as HTMLSpanElement
const loadingPreview = document.getElementById('loadingPreview') as HTMLDivElement
const productPreview = document.getElementById('productPreview') as HTMLElement
const currencyNoticeEl = document.getElementById('currencyNotice') as HTMLDivElement
const currencyNoticeText = document.getElementById('currencyNoticeText') as HTMLSpanElement
const currencyNoticeHint = document.getElementById('currencyNoticeHint') as HTMLElement
const previewError = document.getElementById('previewError') as HTMLDivElement
const previewErrorText = document.getElementById('previewErrorText') as HTMLSpanElement
const sourceBadge = document.getElementById('sourceBadge') as HTMLSpanElement
const productImage = document.getElementById('productImage') as HTMLImageElement
const productTitle = document.getElementById('productTitle') as HTMLElement
const productPrice = document.getElementById('productPrice') as HTMLSpanElement
const imageCount = document.getElementById('imageCount') as HTMLElement
const specificCount = document.getElementById('specificCount') as HTMLElement
const variantCount = document.getElementById('variantCount') as HTMLElement
const variantStat = document.getElementById('variantStat') as HTMLElement
const podKindWrap = document.getElementById('podKindWrap') as HTMLDivElement
const openProduct = document.getElementById('openProduct') as HTMLAnchorElement
const terapeakEnabled = document.getElementById('terapeakEnabled') as HTMLInputElement
const terapeakStatus = document.getElementById('terapeakStatus') as HTMLSpanElement
const terapeakRun = document.getElementById('terapeakRun') as HTMLButtonElement
const importEnabled = document.getElementById('importEnabled') as HTMLInputElement
const importStatus = document.getElementById('importStatus') as HTMLSpanElement
const importRun = document.getElementById('importRun') as HTMLButtonElement

const processingTitle = document.getElementById('processingTitle') as HTMLElement
const processingText = document.getElementById('processingText') as HTMLElement
const openProductLabel = document.getElementById('openProductLabel') as HTMLElement

const SOURCES_BY_CHANNEL: Record<Channel, string[]> = {
  Csv: ['AliExpress', 'Amazon', 'Walmart', 'Zoro', 'Staples', 'Etsy', 'Ebay', 'Website'],
  Pod: ['Etsy', 'Amazon', 'Ebay', 'Website'],
  Dropship: ['AliExpress', 'Amazon', 'Walmart', 'Zoro', 'Staples', 'Ebay'],
}
const SOURCE_MARKS: Record<string, string> = {
  Amazon: 'a', AliExpress: 'A', Walmart: 'W', Ebay: 'e', Etsy: 'E', Zoro: 'Z', Staples: 'S', Website: 'W',
}

let settings: Settings = { backendUrl: 'https://manusops.com', apiKey: '', channel: 'Dropship', podKind: 'TShirt2D' }
let currentProduct: ExtractedProduct | null = null
let previewBusy = false
let importBusy = false

function normalizeApiKey(raw: string): string {
  const match = raw.trim().match(/emk_live_[a-z0-9]+/i)
  return match?.[0] ?? raw.trim()
}

async function loadSettings(): Promise<Settings> {
  const stored = await chrome.storage.local.get(['backendUrl', 'apiKey', 'channel', 'podKind'])
  const storedBackend = /127\.0\.0\.1|localhost/.test(stored.backendUrl || '') ? '' : stored.backendUrl
  return {
    backendUrl: safeBackendUrl(storedBackend),
    apiKey: stored.apiKey || '',
    channel: stored.channel === 'Pod' || stored.channel === 'Csv' ? stored.channel : 'Dropship',
    podKind: ['TShirt2D', 'TShirt3D', 'Poster'].includes(stored.podKind) ? stored.podKind : 'TShirt2D',
  }
}

async function saveSettings(): Promise<Settings> {
  settings = {
    ...settings,
    backendUrl: safeBackendUrl(backendInput.value),
    apiKey: normalizeApiKey(apiKeyInput.value),
  }
  backendInput.value = settings.backendUrl
  apiKeyInput.value = settings.apiKey
  await chrome.storage.local.set(settings)
  return settings
}

function showStatus(message: string, kind: 'ok' | 'error' | 'info' = 'info') {
  statusEl.textContent = message
  statusEl.className = `result-status ${kind}`
  statusEl.hidden = false
}

function hideStatus() {
  statusEl.hidden = true
  statusEl.textContent = ''
  openProduct.hidden = true
}

function setConnection(message: string, kind: 'ok' | 'error' | '' = '') {
  connectionText.textContent = message
  connectionDot.className = `status-dot${kind ? ` ${kind}` : ''}`
}

function renderControls() {
  document.querySelectorAll<HTMLButtonElement>('[data-channel]').forEach((button) => {
    button.setAttribute('aria-checked', String(button.dataset.channel === settings.channel))
  })
  document.querySelectorAll<HTMLButtonElement>('[data-pod-kind]').forEach((button) => {
    button.setAttribute('aria-checked', String(button.dataset.podKind === settings.podKind))
  })
  podKindWrap.hidden = settings.channel !== 'Pod'
  const csv = settings.channel === 'Csv'
  importLabel.textContent = csv ? 'Đọc biến thể và gửi vào Xuất CSV' : `Nhập vào kho ${settings.channel === 'Pod' ? 'POD' : 'Dropship'}`
  processingTitle.textContent = csv ? 'Không tốn phí AI' : 'Server sẽ xử lý tiếp'
  processingText.textContent = csv
    ? 'Sản phẩm vào trang Xuất CSV eBay để seller duyệt. Một số site cần vài chục giây để bấm qua từng lựa chọn, đừng đóng popup.'
    : 'Ảnh chuyển lên Cloudflare và AI chuẩn bị nội dung để nhân viên duyệt trong Kho sản phẩm.'
  updateImportState()
}

function sourceMismatch(): string | null {
  if (!currentProduct) return null
  const allowed = SOURCES_BY_CHANNEL[settings.channel]
  if (allowed.includes(currentProduct.source)) return null
  const current = settings.channel === 'Pod' ? 'POD' : 'Dropship'
  const other = settings.channel === 'Pod' ? 'Dropship' : 'POD'
  return `${current} không hỗ trợ nguồn ${currentProduct.source}. Hãy chuyển sang kho ${other}.`
}

function updateImportState() {
  importBtn.disabled = previewBusy || importBusy || !currentProduct || Boolean(sourceMismatch())
  if (currentProduct && sourceMismatch()) {
    previewErrorText.textContent = sourceMismatch()
    previewError.hidden = false
  } else if (currentProduct) {
    previewError.hidden = true
  }
}

function countVariants(value: unknown): number {
  if (Array.isArray(value)) return value.length
  if (value && typeof value === 'object') return Object.keys(value as object).length
  return 0
}

function formatMoney(value: number, currency: string): string {
  try {
    return new Intl.NumberFormat('en-US', { style: 'currency', currency: currency || 'USD' }).format(value)
  } catch {
    return `${value.toFixed(2)} ${currency || 'USD'}`
  }
}

function renderPreview(product: ExtractedProduct) {
  currentProduct = product
  loadingPreview.hidden = true
  previewError.hidden = true
  productPreview.hidden = false
  sourceBadge.hidden = false
  sourceBadge.dataset.source = product.source
  ;(sourceBadge.querySelector('.source-logo') as HTMLElement).textContent = SOURCE_MARKS[product.source] || product.source.slice(0, 1).toUpperCase()
  ;(sourceBadge.querySelector('.source-name') as HTMLElement).textContent = product.source
  productImage.src = product.images[0] || ''
  productTitle.textContent = product.title
  productPrice.textContent = formatMoney(product.price, product.currency)
  const notice = currencyNotice(product)
  currencyNoticeText.textContent = notice?.text ?? ''
  currencyNoticeHint.textContent = notice?.hint ?? ''
  currencyNoticeEl.hidden = notice === null
  imageCount.textContent = String(product.images.length)
  specificCount.textContent = String(Object.keys(product.itemSpecifics ?? {}).length)
  const variants = countVariants(product.variants)
  variantCount.textContent = String(variants)
  variantStat.hidden = variants === 0
  updateImportState()
}

function renderPreviewError(message: string) {
  currentProduct = null
  currencyNoticeEl.hidden = true
  loadingPreview.hidden = true
  productPreview.hidden = true
  sourceBadge.hidden = true
  previewErrorText.textContent = message
  previewError.hidden = false
  updateImportState()
}

async function extractActiveProduct(): Promise<ExtractedProduct> {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true })
  if (!tab?.id) throw new Error('Không thấy tab hiện tại.')
  let extracted: ExtractResponse | undefined
  try {
    extracted = await chrome.tabs.sendMessage(tab.id, { type: 'EXTRACT_PRODUCT' })
  } catch {
    await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['dist/content.js'] })
    extracted = await chrome.tabs.sendMessage(tab.id, { type: 'EXTRACT_PRODUCT' })
  }
  if (!extracted?.ok || !extracted.product) throw new Error(extracted?.error || 'Không đọc được sản phẩm trên trang này.')
  return extracted.product
}

async function refreshPreview() {
  if (previewBusy) return
  previewBusy = true
  currencyNoticeEl.hidden = true
  hideStatus()
  loadingPreview.hidden = false
  productPreview.hidden = true
  previewError.hidden = true
  sourceBadge.hidden = true
  updateImportState()
  try {
    renderPreview(await extractActiveProduct())
  } catch (error) {
    renderPreviewError(error instanceof Error ? error.message : 'Không đọc được sản phẩm trên trang này.')
  } finally {
    previewBusy = false
    updateImportState()
  }
}

async function api(path: string, init: RequestInit = {}) {
  await saveSettings()
  if (!settings.apiKey) throw new Error('Chưa có API key. Mở Cấu hình và dán API key cá nhân.')
  if (!settings.apiKey.startsWith('emk_live_')) throw new Error('API key phải bắt đầu bằng emk_live_.')
  const response = await fetch(`${settings.backendUrl}${path}`, {
    ...init,
    headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-Api-Key': settings.apiKey, ...(init.headers || {}) },
  })
  const text = await response.text()
  let data: Record<string, unknown> = {}
  try { data = text ? JSON.parse(text) as Record<string, unknown> : {} } catch { /* server returned no JSON */ }
  if (!response.ok) throw new Error(typeof data.message === 'string' ? data.message : `Hệ thống trả lỗi ${response.status}.`)
  return data
}

async function testConnection(showResult = true) {
  if (!settings.apiKey && !apiKeyInput.value.trim()) {
    setConnection('Chưa có API key', 'error')
    return
  }
  setConnection('Đang kiểm tra…')
  try {
    const result = await api('/api/extension/ping')
    const team = typeof result.teamName === 'string' ? result.teamName : 'team đã kết nối'
    setConnection(`Đã kết nối · ${team}`, 'ok')
    if (showResult) showStatus('Kết nối thành công. Bạn có thể nhập sản phẩm vào kho dùng chung.', 'ok')
  } catch (error) {
    setConnection('Kết nối thất bại', 'error')
    if (showResult) showStatus(error instanceof Error ? error.message : 'Không kết nối được.', 'error')
  }
}

document.querySelectorAll<HTMLButtonElement>('[data-channel]').forEach((button) => {
  button.addEventListener('click', async () => {
    settings.channel = button.dataset.channel === 'Pod' || button.dataset.channel === 'Csv' ? button.dataset.channel : 'Dropship'
    await chrome.storage.local.set({ channel: settings.channel })
    renderControls()
  })
})

document.querySelectorAll<HTMLButtonElement>('[data-pod-kind]').forEach((button) => {
  button.addEventListener('click', async () => {
    const kind = button.dataset.podKind as PodKind
    if (!['TShirt2D', 'TShirt3D', 'Poster'].includes(kind)) return
    settings.podKind = kind
    await chrome.storage.local.set({ podKind: kind })
    renderControls()
  })
})

openSettingsBtn.addEventListener('click', () => { settingsPanel.open = true; settingsPanel.scrollIntoView({ behavior: 'smooth', block: 'nearest' }) })
refreshBtn.addEventListener('click', () => void refreshPreview())
testBtn.addEventListener('click', () => void testConnection())
saveBtn.addEventListener('click', async () => { await saveSettings(); showStatus('Đã lưu cấu hình kết nối.', 'ok'); void testConnection(false) })

async function sendToCsv() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true })
  if (!tab?.id) throw new Error('Không thấy tab hiện tại.')
  importLabel.textContent = 'Đang đọc biến thể trên trang…'
  const read = await chrome.tabs.sendMessage(tab.id, { type: 'EXTRACT_CSV' }) as { ok?: boolean; error?: string; record?: { crawl_truncated?: boolean } }
  if (!read?.ok || !read.record) throw new Error(read?.error || 'Không đọc được biến thể trên trang này.')
  const parsed = Core.parseImport(JSON.stringify([read.record]), 'extension.json')
  const product = parsed.products[0]
  if (parsed.error || !product) throw new Error(parsed.error || 'Dữ liệu trang không đúng mẫu.')
  importLabel.textContent = 'Đang gửi vào Xuất CSV…'
  const result = await api('/api/ebay-csv/extension/import', { method: 'POST', body: JSON.stringify({ products: [product] }) })
  const inStock = product.variants.filter((v) => v.inStock === true).length
  const verb = result.updated ? 'Đã cập nhật' : 'Đã thêm'
  const notes = [
    product.flags.priceEstimated ? 'Giá các biến thể khác lấy theo biến thể đang chọn, nên kiểm lại.' : '',
    read.record.crawl_truncated ? 'Sản phẩm quá nhiều lựa chọn nên chưa đọc hết.' : '',
    product.variants.some((v) => v.currency && v.currency !== 'USD') ? 'Giá không phải USD, hãy đổi tiền tệ trang về USD rồi gửi lại.' : '',
  ].filter(Boolean).join(' ')
  const warn = Boolean(product.flags.priceEstimated || read.record.crawl_truncated)
  showStatus(`${verb}: ${product.variants.length} biến thể, ${inStock} còn hàng, ${product.images.length} ảnh. ${notes}`.trim(), warn ? 'info' : 'ok')
  openProduct.href = `${settings.backendUrl}/dropship/csv`
  openProductLabel.textContent = 'Mở trang Xuất CSV eBay'
  openProduct.hidden = false
}

importBtn.addEventListener('click', async () => {
  if (!currentProduct || importBusy) return
  const mismatch = sourceMismatch()
  if (mismatch) { showStatus(mismatch, 'error'); return }
  if (settings.channel === 'Csv') {
    importBusy = true
    importBtn.classList.add('loading')
    openProduct.hidden = true
    updateImportState()
    try {
      await sendToCsv()
    } catch (error) {
      showStatus(error instanceof Error ? error.message : 'Không gửi được sản phẩm.', 'error')
    } finally {
      importBusy = false
      importBtn.classList.remove('loading')
      renderControls()
    }
    return
  }
  openProductLabel.textContent = 'Mở sản phẩm trong kho'
  importBusy = true
  importBtn.classList.add('loading')
  importLabel.textContent = 'Đang tạo sản phẩm trong kho…'
  openProduct.hidden = true
  updateImportState()
  try {
    const result = await api('/api/source-products/import', {
      method: 'POST',
      body: JSON.stringify({
        ...currentProduct,
        channel: settings.channel,
        podKind: settings.channel === 'Pod' ? settings.podKind : undefined,
      }),
    })
    const productId = typeof result.productId === 'string' ? result.productId : ''
    showStatus('Đã nhập vào kho. Cloudflare và AI đang xử lý nền; bạn có thể tiếp tục crawl sản phẩm khác.', 'ok')
    if (productId) {
      const base = settings.channel === 'Pod' ? '/pod' : '/dropship'
      openProduct.href = `${settings.backendUrl}${base}/products/${productId}`
      openProduct.hidden = false
    }
  } catch (error) {
    showStatus(error instanceof Error ? error.message : 'Không nhập được sản phẩm.', 'error')
  } finally {
    importBusy = false
    importBtn.classList.remove('loading')
    renderControls()
  }
})

type TerapeakState = { enabled: boolean; lastRunAt: string | null; doneDay: string | null; doneToday: number; lastError: string | null; pausedUntil: string | null }
const EMPTY_TERAPEAK: TerapeakState = { enabled: false, lastRunAt: null, doneDay: null, doneToday: 0, lastError: null, pausedUntil: null }

async function loadTerapeak(): Promise<TerapeakState> {
  const stored = await chrome.storage.local.get(['terapeak'])
  return { ...EMPTY_TERAPEAK, ...(stored.terapeak ?? {}) }
}

function renderTerapeak(state: TerapeakState) {
  terapeakEnabled.checked = state.enabled
  terapeakRun.disabled = !state.enabled
  const today = new Date().toISOString().slice(0, 10)
  const done = state.doneDay === today ? state.doneToday : 0
  const last = state.lastRunAt ? new Date(state.lastRunAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : null
  const paused = state.pausedUntil && Date.parse(state.pausedUntil) > Date.now()
    ? new Date(state.pausedUntil).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
    : null
  if (state.lastError) {
    terapeakStatus.textContent = paused ? `${state.lastError} (nghỉ tới ${paused})` : state.lastError
    terapeakStatus.className = 'terapeak-status error'
  } else if (state.enabled) {
    terapeakStatus.textContent = `Đang bật · xong hôm nay ${done}${last ? ` · lần cuối ${last}` : ''}`
    terapeakStatus.className = 'terapeak-status on'
  } else {
    terapeakStatus.textContent = done ? `Đang tắt · hôm nay đã tra ${done}` : 'Đang tắt'
    terapeakStatus.className = 'terapeak-status'
  }
}

terapeakEnabled.addEventListener('change', async () => {
  const state = await loadTerapeak()
  const next = { ...state, enabled: terapeakEnabled.checked, lastError: null, pausedUntil: null }
  await chrome.storage.local.set({ terapeak: next })
  renderTerapeak(next)
  if (next.enabled) void chrome.runtime.sendMessage({ type: 'TERAPEAK_RUN_NOW' })
})

terapeakRun.addEventListener('click', async () => {
  terapeakRun.disabled = true
  terapeakStatus.textContent = 'Đang tra…'
  try {
    await chrome.runtime.sendMessage({ type: 'TERAPEAK_RUN_NOW' })
  } finally {
    renderTerapeak(await loadTerapeak())
  }
})

const EMPTY_IMPORT_STATE: TerapeakState = { ...EMPTY_TERAPEAK, enabled: true }

async function loadImport(): Promise<TerapeakState> {
  const stored = await chrome.storage.local.get(['autoImport'])
  return { ...EMPTY_IMPORT_STATE, ...(stored.autoImport ?? {}) }
}

function renderImport(state: TerapeakState) {
  importEnabled.checked = state.enabled
  importRun.disabled = !state.enabled
  const today = new Date().toISOString().slice(0, 10)
  const done = state.doneDay === today ? state.doneToday : 0
  const last = state.lastRunAt ? new Date(state.lastRunAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' }) : null
  if (state.enabled && state.lastError) {
    importStatus.textContent = state.lastError
    importStatus.className = 'terapeak-status error'
  } else if (state.enabled) {
    importStatus.textContent = `Đang bật · đã nhập hôm nay ${done}${last ? ` · lần cuối ${last}` : ''}`
    importStatus.className = 'terapeak-status on'
  } else {
    importStatus.textContent = 'Đang tắt'
    importStatus.className = 'terapeak-status'
  }
}

importEnabled.addEventListener('change', async () => {
  const state = await loadImport()
  await chrome.storage.local.set({ autoImport: { ...state, enabled: importEnabled.checked, lastError: null, pausedUntil: null } })
  renderImport(await loadImport())
})

importRun.addEventListener('click', async () => {
  importRun.disabled = true
  importStatus.textContent = 'Đang nhập…'
  try {
    await chrome.runtime.sendMessage({ type: 'IMPORT_RUN_NOW' })
  } finally {
    renderImport(await loadImport())
  }
})

chrome.storage.onChanged.addListener((changes) => {
  if (changes.terapeak) renderTerapeak({ ...EMPTY_TERAPEAK, ...changes.terapeak.newValue })
  if (changes.autoImport) renderImport({ ...EMPTY_IMPORT_STATE, ...changes.autoImport.newValue })
})

async function initialize() {
  renderTerapeak(await loadTerapeak())
  renderImport(await loadImport())
  settings = await loadSettings()
  backendInput.value = settings.backendUrl
  apiKeyInput.value = settings.apiKey
  renderControls()
  await Promise.all([refreshPreview(), settings.apiKey ? testConnection(false) : Promise.resolve()])
}

void initialize()
