import { useEffect, useState } from 'react'
import { HttpError } from '../api/client'

// Hàm dùng chung cho các tab của trang Sản phẩm trending.

export type TrendingView = 'overview' | 'products' | 'keywords' | 'sellers' | 'agents'
export type GoTo = (view: TrendingView, params?: Record<string, string>) => void

export function errorText(error: unknown, fallback: string) {
  return error instanceof HttpError ? error.message : fallback
}

const pad = (value: number) => String(value).padStart(2, '0')

/** "10/10" theo giờ máy người xem (Intl vi-VN ra "10-10" trên Chrome nên tự ghép). */
export function dayMonth(iso: string) {
  const date = new Date(iso)
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}`
}

export function dayTime(iso: string) {
  const date = new Date(iso)
  return `${dayMonth(iso)} ${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** Mốc giờ cho "x phút trước" — không gọi Date.now() trong render; nhích mỗi phút để trang mở lâu vẫn đúng. */
export function useNow() {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60_000)
    return () => window.clearInterval(timer)
  }, [])
  return now
}

export function scoreTone(score: number | null | undefined): 'success' | 'warning' | 'default' {
  if (score == null) return 'default'
  if (score >= 70) return 'success'
  return score >= 40 ? 'warning' : 'default'
}

/** "+30%" / "−12%" cho thay đổi so lượt trước. */
export function signedPercent(value: number): string {
  return `${value > 0 ? '+' : value < 0 ? '−' : ''}${Math.abs(value)}%`
}
