import type { ExtractedProduct } from './extract'
import type { BatchResult, WorkerState } from './terapeakWorker'

// Vòng "tự nhập kho" của extension: nhận ≤2 việc "import" (sản phẩm trending người dùng đã bấm "Chọn" và đã có link Amazon /
// Walmart), mở trang trong tab nền, đọc sản phẩm như nút Import của popup, nhập vào Kho nguồn (Dropship) rồi báo máy chủ.
// Gặp trang kiểm tra người thật thì dừng, trả việc về hàng — không vượt qua. Phần gọi Chrome truyền vào qua deps để test được.

export const IMPORT_BATCH = 2
export const IMPORT_PACE_MS = 20_000

export type ImportDeps = {
  sleep: (ms: number) => Promise<void>
  /** POST tới máy chủ ManusOps bằng API key của extension. */
  backend: (path: string, body: unknown) => Promise<{ ok: boolean; status: number; data: unknown }>
  /**
   * Mở url trong tab nền, chờ tải, đọc sản phẩm; báo humanCheck khi trang là kiểm tra người thật. Luôn đóng tab.
   * Lỗi riêng của trang (chuyển sang host lạ, trang lỗi…) trả về error; chỉ ném lỗi khi không mở được tab (lỗi chung của trình duyệt).
   * deliverTo: dòng "Deliver to" của Amazon (vd "New York 10001", "Vietnam") — để biết giá / còn hàng đang tính cho địa chỉ Mỹ.
   */
  extractInTab: (url: string) => Promise<{ humanCheck: boolean; product?: ExtractedProduct; error?: string; deliverTo?: string }>
}

type ImportTask = { id: string; type: string; payload: { url?: string; supplier?: string; title?: string } }

const ALLOWED_HOSTS: Record<string, string> = { 'www.amazon.com': 'Amazon', 'www.walmart.com': 'Walmart' }

/** "Deliver to" của Amazon là địa chỉ Mỹ khi có mã zip 5 số (vd "New York 10001"); tên nước khác (vd "Vietnam") thì không. */
export function isUsDelivery(deliverTo: string | undefined): boolean {
  return !deliverTo || /\b\d{5}\b/.test(deliverTo)
}

/** Trang Amazon / Walmart hỏi kiểm tra người thật (captcha, "Robot Check", "Press & Hold"). */
export function isHumanCheckUrl(url: string | undefined): boolean {
  return !!url && /validateCaptcha|\/errors\/validate|captcha|\/blocked\b/i.test(url)
}

export async function runImportBatch(deps: ImportDeps): Promise<BatchResult> {
  const claim = await deps.backend('/api/agent/tasks/claim', { types: ['import'], limit: IMPORT_BATCH })
  if (!claim.ok) {
    return { done: 0, failed: 0, stoppedBecause: claim.status === 401 || claim.status === 403 ? 'api_key' : `backend_${claim.status}` }
  }

  const tasks = Array.isArray(claim.data) ? claim.data as ImportTask[] : []
  let done = 0
  let failed = 0
  const releaseFrom = async (start: number) => {
    for (const rest of tasks.slice(start)) await deps.backend(`/api/agent/tasks/${rest.id}/release`, {})
  }
  const fail = async (task: ImportTask, error: string, retryable: boolean) => {
    await deps.backend(`/api/agent/tasks/${task.id}/fail`, { error, retryable })
    failed++
  }

  for (let index = 0; index < tasks.length; index++) {
    const task = tasks[index]
    if (index > 0) await deps.sleep(IMPORT_PACE_MS)
    const url = task.payload?.url ?? ''
    let host = ''
    try { host = new URL(url).host } catch { host = '' }
    const expected = ALLOWED_HOSTS[host]
    if (!expected || !url.startsWith('https://')) {
      await fail(task, 'Link nguồn không phải trang Amazon.com / Walmart.com.', false)
      continue
    }

    let page: Awaited<ReturnType<ImportDeps['extractInTab']>>
    try {
      page = await deps.extractInTab(url)
    } catch (error) {
      await releaseFrom(index)
      return { done, failed, stoppedBecause: 'tab_error', detail: error instanceof Error ? error.message : String(error) }
    }

    if (page.humanCheck) {
      await releaseFrom(index)
      return { done, failed, stoppedBecause: 'human_check', detail: expected }
    }

    // Amazon giao tới nước khác (vd Việt Nam): giá / còn hàng không phải của khách Mỹ → dừng, nhắc đặt zipcode US, trả việc về hàng.
    if (expected === 'Amazon' && !isUsDelivery(page.deliverTo)) {
      await releaseFrom(index)
      return { done, failed, stoppedBecause: 'amazon_location', detail: page.deliverTo?.trim() }
    }

    if (!page.product) {
      await fail(task, page.error || 'Không đọc được sản phẩm trên trang.', true)
      continue
    }

    if (page.product.source !== expected) {
      await fail(task, `Trang mở ra không phải sản phẩm ${expected}.`, false)
      continue
    }

    const imported = await deps.backend('/api/source-products/import', { ...page.product, channel: 'Dropship' })
    if (!imported.ok) {
      if (imported.status === 401 || imported.status === 403) {
        await releaseFrom(index)
        return { done, failed, stoppedBecause: 'api_key' }
      }

      const message = (imported.data as { message?: unknown } | null)?.message
      await fail(task, typeof message === 'string' ? message : `Máy chủ không nhận sản phẩm (${imported.status}).`, true)
      continue
    }

    const data = imported.data as { sourceProductId?: unknown; productId?: unknown } | null
    const sent = await deps.backend(`/api/agent/tasks/${task.id}/complete`, { import: { sourceProductId: data?.sourceProductId, productId: data?.productId } })
    if (sent.ok || sent.status === 409) {
      done++ // 409: máy chủ đã tự gắn sản phẩm (cùng mã) và đóng việc
    } else {
      // Sản phẩm ĐÃ vào kho — không cho thử lại (tránh nhập trùng); ghi lý do để xem ở tab AI agent.
      const message = (sent.data as { message?: unknown } | null)?.message
      await fail(task, typeof message === 'string' ? message : `Đã nhập nhưng không gắn được vào sản phẩm trending (${sent.status}).`, false)
    }
  }

  return { done, failed, stoppedBecause: null }
}

export const EMPTY_IMPORT: WorkerState = { enabled: true, lastRunAt: null, doneDay: null, doneToday: 0, lastError: null, pausedUntil: null }

const PAUSE_MINUTES: Record<string, number> = { human_check: 30, tab_error: 5, api_key: 10, amazon_location: 30 }

/** Trạng thái hiện trong popup cho vòng tự nhập kho. */
export function nextImportState(state: WorkerState, result: BatchResult, now: Date): WorkerState {
  const day = now.toISOString().slice(0, 10)
  const errorText: Record<string, string> = {
    human_check: `${result.detail ?? 'Trang nguồn'} đang hỏi kiểm tra người thật — mở một trang ${result.detail ?? ''} trong Chrome, tự xác minh, rồi bấm "Chạy ngay". Tạm nghỉ 30 phút.`,
    tab_error: `Không mở được tab nguồn${result.detail ? ` (${result.detail})` : ''} — thử lại sau 5 phút.`,
    api_key: 'API key không hợp lệ hoặc không được nhập kho.',
    amazon_location: `Amazon trong Chrome này đang giao tới "${result.detail ?? 'nước khác'}" — giá / còn hàng chưa đúng cho khách Mỹ. Mở amazon.com, bấm "Deliver to", nhập zipcode US (vd 10001), rồi bấm "Chạy ngay". Tạm nghỉ 30 phút.`,
  }
  const pause = result.stoppedBecause ? PAUSE_MINUTES[result.stoppedBecause] : undefined
  return {
    ...state,
    lastRunAt: now.toISOString(),
    doneDay: day,
    doneToday: (state.doneDay === day ? state.doneToday : 0) + result.done,
    lastError: result.stoppedBecause ? errorText[result.stoppedBecause] ?? `Máy chủ trả lỗi (${result.stoppedBecause}).` : null,
    pausedUntil: pause ? new Date(now.getTime() + pause * 60_000).toISOString() : null,
  }
}
