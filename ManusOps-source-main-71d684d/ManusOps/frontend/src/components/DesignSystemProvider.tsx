import ConfigProvider from 'antd/es/config-provider'
import { useEffect, useState, type ReactNode } from 'react'
import { getTheme, type Theme } from '../lib/theme'
import { createAppThemeConfig } from './designSystemTheme'

export function DesignSystemProvider({ children }: { children: ReactNode }) {
  const [mode, setMode] = useState<Theme>(() => getTheme())

  useEffect(() => {
    const observer = new MutationObserver(() => setMode(getTheme()))
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
    return () => observer.disconnect()
  }, [])

  return <ConfigProvider theme={createAppThemeConfig(mode)}>{children}</ConfigProvider>
}
