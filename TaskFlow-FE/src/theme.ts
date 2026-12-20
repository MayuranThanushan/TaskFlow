import { useSyncExternalStore } from 'react'

export type Theme = 'light' | 'dark' | 'system'
const key = 'taskflow.theme'
const listeners = new Set<() => void>()
let memory: Theme = 'system'

// A display preference only: no account data is stored in the browser.
export function readTheme(): Theme {
  try { const value = localStorage.getItem(key); return value === 'light' || value === 'dark' ? value : 'system' } catch { return memory }
}
export function setTheme(theme: Theme) {
  memory = theme
  try { if (theme === 'system') localStorage.removeItem(key); else localStorage.setItem(key, theme) } catch { /* The choice still applies to this visit. */ }
  if (theme === 'system') document.documentElement.removeAttribute('data-theme')
  else document.documentElement.setAttribute('data-theme', theme)
  listeners.forEach(listener => listener())
}
function subscribe(listener: () => void) { listeners.add(listener); return () => { listeners.delete(listener) } }
export function useTheme() { return useSyncExternalStore(subscribe, readTheme) }
