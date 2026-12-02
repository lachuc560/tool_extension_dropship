import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'

export type AppConfig = {
  ebayEnvironment: string
  isProduction: boolean
}

/**
 * Môi trường eBay đang chạy. Dùng để hiện đúng cảnh báo.
 * KHÔNG được nói "tiền không có thực" khi đang chạy Production.
 */
export function useAppConfig() {
  const query = useQuery({
    queryKey: ['app-config'],
    queryFn: () => apiFetch<AppConfig>('/api/config'),
    staleTime: 10 * 60 * 1000,
    retry: 1,
  })
  return {
    env: query.data?.ebayEnvironment ?? '…',
    isProduction: query.data?.isProduction ?? false,
    loaded: query.isSuccess,
  }
}

/** Nhãn dải băng theo môi trường. */
export function envRibbon(isProduction: boolean, loaded: boolean): string {
  if (!loaded) return 'Đang kiểm tra môi trường eBay…'
  return isProduction
    ? 'Môi trường Production. Dữ liệu, đơn hàng và số tiền là dữ liệu thật.'
    : 'Môi trường Sandbox. Đơn hàng và số tiền chỉ là dữ liệu thử nghiệm.'
}
