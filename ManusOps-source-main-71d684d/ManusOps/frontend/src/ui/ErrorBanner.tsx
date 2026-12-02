import { Banner } from './Banner'
import { Button } from './Button'

/** Lỗi tải dữ liệu của một vùng (handoff mục 2.8): banner đỏ + nút Thử lại; không thay nội dung bằng chữ trần. */
export function ErrorBanner({ title = 'Không tải được dữ liệu', message, onRetry, retryLabel = 'Thử lại', className }: {
  title?: string
  message?: string
  onRetry?: () => void
  retryLabel?: string
  className?: string
}) {
  return (
    <Banner tone="critical" title={title} className={className} action={onRetry ? <Button size="sm" onClick={onRetry}>{retryLabel}</Button> : undefined}>
      {message}
    </Banner>
  )
}
