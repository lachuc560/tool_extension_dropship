import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode, useState } from 'react'
import { createRoot } from 'react-dom/client'
// Font và CSS nền nạp TRƯỚC mọi component: CSS riêng của AppLayout/trang phải đè được rule nền khi cùng specificity.
import '@fontsource-variable/inter'
import './index.css'
import { BrowserRouter } from 'react-router-dom'
import App from './App.tsx'
import { AuthProvider, useAuth } from './auth/AuthContext'
import { ToastProvider } from './components/Toast'
import { DesignSystemProvider } from './components/DesignSystemProvider'
import { initTheme } from './lib/theme'

initTheme()

function SessionApp() {
  const [queryClient] = useState(() => new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
  }))
  return <QueryClientProvider client={queryClient}><ToastProvider><App /></ToastProvider></QueryClientProvider>
}

function AccountApp() {
  const { user } = useAuth()
  return <SessionApp key={user ? [user.id, user.role, user.teamId].join('.') : 'login'} />
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <DesignSystemProvider>
        <BrowserRouter>
          <AuthProvider>
            <AccountApp />
          </AuthProvider>
        </BrowserRouter>
    </DesignSystemProvider>
  </StrictMode>,
)
