import { TerapeakError, buildTerapeakRequest, parseTerapeakResponse } from './terapeak'

// Vòng tra Terapeak của extension: nhận ≤3 việc "terapeak" từ ManusOps, tra trong tab eBay đã đăng nhập, gửi kết quả về.
// Phần gọi Chrome (tab, storage) truyền vào qua deps để test được.

export const TERAPEAK_PACE_MS = 10_000
export const TERAPEAK_BATCH = 3

export type WorkerState = {
  enabled: boolean
  lastRunAt: string | null
  doneDay: string | null
  doneToday: number
  lastError: string | null
  /** Tạm nghỉ sau khi eBay chặn tốc độ / tab lỗi — không gọi eBay tới mốc này. */
  pausedUntil: string | null
}

export const EMPTY_STATE: WorkerState = { enabled: false, lastRunAt: null, doneDay: null, doneToday: 0, lastError: null, pausedUntil: null }

export type WorkerDeps = {
  backendUrl: string
  apiKey: string
  now: () => Date
  sleep: (ms: number) => Promise<void>
  /** fetch tới máy chủ ManusOps (service worker không bị CSP trang eBay chặn). */
  backend: (path: string, body: unknown) => Promise<{ ok: boolean; status: number; data: unknown }>
  /** Chạy POST /sh/research/graphql bên trong một tab www.ebay.com (cookie đăng nhập của tab). */
  runInEbayTab: (body: unknown) => Promise<{ status: number; text: string }>
}

type ClaimedTask = { id: string; type: string; payload: { keyword?: string } }

export type BatchResult = { done: number; failed: number; stoppedBecause: string | null; detail?: string }

export async function runTerapeakBatch(deps: WorkerDeps): Promise<BatchResult> {
  const claim = await deps.backend('/api/agent/tasks/claim', { types: ['terapeak'], limit: TERAPEAK_BATCH })
  if (!claim.ok) {
    return { done: 0, failed: 0, stoppedBecause: claim.status === 401 || claim.status === 403 ? 'api_key' : `backend_${claim.status}` }
  }

  const tasks = Array.isArray(claim.data) ? claim.data as ClaimedTask[] : []
  let done = 0
  let failed = 0
  let badInARow = 0
  // Trả các việc chưa làm về hàng, không tính lần thử — lỗi nằm ở eBay / tab, không phải ở việc.
  const releaseFrom = async (start: number) => {
    for (const rest of tasks.slice(start)) await deps.backend(`/api/agent/tasks/${rest.id}/release`, {})
  }
  for (let index = 0; index < tasks.length; index++) {
    const task = tasks[index]
    if (index > 0) await deps.sleep(TERAPEAK_PACE_MS)
    const keyword = task.payload?.keyword?.trim()
    if (!keyword) {
      await deps.backend(`/api/agent/tasks/${task.id}/fail`, { error: 'Việc thiếu keyword.', retryable: false })
      failed++
      continue
    }

    try {
      const response = await deps.runInEbayTab(buildTerapeakRequest(keyword, deps.now()))
      const result = parseTerapeakResponse(response.status, response.text)
      const sent = await deps.backend(`/api/agent/tasks/${task.id}/complete`, { terapeak: result })
      if (sent.ok) done++
      else failed++
      badInARow = 0
    } catch (error) {
      const message = error instanceof Error ? error.message : 'Không tra được Terapeak.'
      if (error instanceof TerapeakError && error.code === 'bad_response') {
        // Lỗi riêng của keyword này: tính một lần thử; hai lần liền thì nghi eBay đổi dạng → dừng lượt.
        await deps.backend(`/api/agent/tasks/${task.id}/fail`, { error: message, retryable: true })
        failed++
        if (++badInARow >= 2) {
          await releaseFrom(index + 1)
          return { done, failed, stoppedBecause: 'bad_response', detail: message }
        }

        continue
      }

      // Đăng xuất / bị chặn tốc độ / tab eBay không chạy được: dừng cả lượt, trả mọi việc chưa xong về hàng.
      await releaseFrom(index)
      return { done, failed, stoppedBecause: error instanceof TerapeakError ? error.code : 'tab_error', detail: message }
    }
  }

  return { done, failed, stoppedBecause: null }
}

const PAUSE_MINUTES: Record<string, number> = { blocked: 15, tab_error: 5, bad_response: 10, api_key: 10 }

/** Cập nhật trạng thái hiện trong popup (đếm theo ngày giờ máy). */
export function nextState(state: WorkerState, result: BatchResult, now: Date): WorkerState {
  const day = now.toISOString().slice(0, 10)
  const doneToday = (state.doneDay === day ? state.doneToday : 0) + result.done
  const errorText: Record<string, string> = {
    not_signed_in: 'eBay đã đăng xuất — đăng nhập lại Seller Hub trong Chrome này rồi bật lại.',
    blocked: 'eBay đang giới hạn tốc độ — tạm nghỉ 15 phút.',
    tab_error: `Không chạy được trong tab eBay${result.detail ? ` (${result.detail})` : ''} — thử lại sau 5 phút.`,
    bad_response: 'eBay trả dữ liệu Terapeak lạ — tạm nghỉ 10 phút.',
    api_key: 'API key không hợp lệ hoặc không được nhận việc Terapeak.',
  }
  const pause = result.stoppedBecause ? PAUSE_MINUTES[result.stoppedBecause] : undefined
  return {
    ...state,
    lastRunAt: now.toISOString(),
    doneDay: day,
    doneToday,
    lastError: result.stoppedBecause ? errorText[result.stoppedBecause] ?? `Máy chủ trả lỗi (${result.stoppedBecause}).` : null,
    pausedUntil: pause ? new Date(now.getTime() + pause * 60_000).toISOString() : null,
    // Hết đăng nhập thì tự tắt, không gọi eBay liên tục khi chưa có người xử lý.
    enabled: result.stoppedBecause === 'not_signed_in' ? false : state.enabled,
  }
}
