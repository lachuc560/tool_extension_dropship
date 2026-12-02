const KEY = 'em.theme'

export type Theme = 'dark' | 'light'

/** v4 light-first: mặc định light, dark là lựa chọn (<html data-theme="dark">) */
export function getTheme(): Theme {
  return localStorage.getItem(KEY) === 'dark' ? 'dark' : 'light'
}

function apply(theme: Theme) {
  if (theme === 'dark') document.documentElement.dataset.theme = 'dark'
  else delete document.documentElement.dataset.theme
}

export function initTheme(): void {
  apply(getTheme())
}

export function toggleTheme(): Theme {
  const next: Theme = getTheme() === 'dark' ? 'light' : 'dark'
  localStorage.setItem(KEY, next)
  apply(next)
  return next
}
