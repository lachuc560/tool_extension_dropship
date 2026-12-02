import { useEffect } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { HubConnectionBuilder } from '@microsoft/signalr'
import { getToken } from '../api/client'

export function useRealtime(): void {
  const queryClient = useQueryClient()

  useEffect(() => {
    const token = getToken()
    if (!token) return

    const connection = new HubConnectionBuilder()
      // Đọc token mới nhất mỗi lần (re)connect — token đổi sau khi đổi mật khẩu/đăng nhập lại.
      .withUrl('/hubs/app', { accessTokenFactory: () => getToken() ?? '' })
      .withAutomaticReconnect()
      .build()

    const invalidate = () => {
      void queryClient.invalidateQueries({ queryKey: ['listings'] })
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      void queryClient.invalidateQueries({ queryKey: ['inbox'] })
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['alerts'] })
      void queryClient.invalidateQueries({ queryKey: ['tasks'] })
    }

    connection.on('listingUpdated', invalidate)
    connection.on('orderUpdated', invalidate)
    connection.on('inboxUpdated', invalidate)
    connection.on('alertUpdated', invalidate)
    connection.on('taskUpdated', invalidate)
    // Hoãn start sang task sau: lần mount đầu bị StrictMode (dev) unmount ngay lập tức
    // sẽ clearTimeout trước khi kịp mở negotiation — hết lỗi "stopped during negotiation" trong console.
    const startTimer = window.setTimeout(() => {
      void connection.start().catch((error: unknown) => {
        console.warn('Realtime chưa kết nối được; giao diện dùng polling.', error)
      })
    }, 0)

    return () => {
      window.clearTimeout(startTimer)
      void connection.stop()
    }
  }, [queryClient])
}
