import { useEffect } from 'react'

/**
 * Trả focus về phần tử đã mở panel/dialog/menu khi nó đóng (WCAG 2.4.3 Focus Order).
 * Gọi với `open` = trạng thái hiển thị; hook tự ghi nhớ activeElement lúc mở.
 */
export function useFocusReturn(open: boolean): void {
  useEffect(() => {
    if (!open) return
    const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null
    return () => {
      if (previous && document.contains(previous)) previous.focus()
    }
  }, [open])
}
