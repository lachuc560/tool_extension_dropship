import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'

/**
 * Bộ lọc danh sách phản ánh vào URL (handoff UI/UX 5.3, 7): Back/Forward khôi phục được,
 * ghi bằng `replace: true` nên mỗi lần đổi chip không tạo thêm entry lịch sử.
 * State ở page giữ nguyên tên; chỉ đổi nguồn khởi tạo và ghi lại khi đổi.
 *
 * Cơ chế: state cục bộ là nguồn cập nhật tức thì (react-router commit URL trong transition nên
 * control có kiểm soát sẽ không đổi đồng bộ nếu đọc thẳng từ URL); mỗi lần đổi ghi ngay vào URL;
 * URL đổi từ ngoài (Back/Forward, `patch`) thì đồng bộ ngược vào state.
 *
 * Lưu ý: `setSearchParams` của react-router đọc params từ closure, nên khi một handler đổi
 * nhiều key cùng lúc phải dùng một lần `patch({...})` thay vì gọi nhiều setter liên tiếp.
 */

type ParamValue = string | string[] | null | undefined
type Updater<T> = T | ((prev: T) => T)

export function useListParams() {
  const [params, setParams] = useSearchParams()
  const patch = useCallback((next: Record<string, ParamValue>) => {
    setParams((prev) => {
      const out = new URLSearchParams(prev)
      for (const [key, value] of Object.entries(next)) {
        const text = Array.isArray(value) ? value.join(',') : value ?? ''
        if (text) out.set(key, text)
        else out.delete(key)
      }
      return out
    }, { replace: true })
  }, [setParams])
  return { params, patch }
}

function useMirroredParam<T>(
  key: string,
  fromUrl: (raw: string | null) => T,
  toUrl: (value: T) => string,
  delay = 0,
): [T, (next: Updater<T>) => void] {
  const [params, setParams] = useSearchParams()
  const raw = params.get(key)
  const [value, setValue] = useState(() => fromUrl(raw))
  const [seenRaw, setSeenRaw] = useState(raw)
  // Giá trị hook vừa ghi: URL đổi mà khác giá trị này nghĩa là đổi từ ngoài → đồng bộ vào state.
  const [writtenRaw, setWrittenRaw] = useState(raw)
  if (raw !== seenRaw) {
    setSeenRaw(raw)
    if (raw !== writtenRaw) setValue(fromUrl(raw))
  }
  const valueRef = useRef(value)
  useEffect(() => { valueRef.current = value }, [value])
  const timer = useRef<number | null>(null)
  useEffect(() => () => { if (timer.current) window.clearTimeout(timer.current) }, [])

  const set = useCallback((next: Updater<T>) => {
    const resolved = typeof next === 'function' ? (next as (prev: T) => T)(valueRef.current) : next
    const nextRaw = toUrl(resolved) || null
    setValue(resolved)
    const commit = () => {
      timer.current = null
      setWrittenRaw(nextRaw)
      setParams((prev) => {
        const out = new URLSearchParams(prev)
        if (nextRaw) out.set(key, nextRaw)
        else out.delete(key)
        return out
      }, { replace: true })
    }
    if (timer.current) window.clearTimeout(timer.current)
    if (delay > 0) timer.current = window.setTimeout(commit, delay)
    else commit()
  }, [key, delay, toUrl, setParams])
  return [value, set]
}

const identity = (value: string) => value
const listFromUrl = (raw: string | null) => (raw ? raw.split(',').filter(Boolean) : [])
const listToUrl = (value: string[]) => value.join(',')

/** Một giá trị chuỗi trong URL; bằng `fallback` thì xóa khỏi URL. */
export function useParamState(key: string, fallback = ''): [string, (next: Updater<string>) => void] {
  const fromUrl = useCallback((raw: string | null) => raw ?? fallback, [fallback])
  const toUrl = useCallback((value: string) => (value === fallback ? '' : value), [fallback])
  return useMirroredParam(key, fromUrl, toUrl)
}

/** Danh sách phẩy trong URL (chip lọc nhiều lựa chọn). */
export function useParamListState(key: string): [string[], (next: Updater<string[]>) => void] {
  return useMirroredParam(key, listFromUrl, listToUrl)
}

/** Ô tìm kiếm: phản hồi ngay khi gõ, ghi vào URL sau khi ngừng gõ. */
export function useParamSearch(key = 'q', delay = 250): [string, (next: string) => void] {
  return useMirroredParam(key, (raw) => raw ?? '', identity, delay)
}
