import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { api, refreshSession, setAccessToken } from './api'

type AuthState = 'loading' | 'guest' | 'member'
type AuthContextValue = {
  state: AuthState
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
}
const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<AuthState>('loading')
  const query = useQueryClient()
  useEffect(() => {
    let active = true
    const expire = () => {
      setAccessToken(null); localStorage.removeItem('rotam-session'); query.clear(); setState('guest')
    }
    window.addEventListener('rotam-session-expired', expire)
    if (localStorage.getItem('rotam-session')) {
      refreshSession().then(ok => {
        if (!active) return
        if (!ok) localStorage.removeItem('rotam-session')
        setState(ok ? 'member' : 'guest')
      })
    } else setState('guest')
    return () => { active = false; window.removeEventListener('rotam-session-expired', expire) }
  }, [query])
  async function login(email: string, password: string) {
    const result = await api<{ accessToken: string }>('/auth/login', {
      method: 'POST', body: JSON.stringify({ email, password }),
    }, false)
    setAccessToken(result.accessToken)
    localStorage.setItem('rotam-session', '1')
    setState('member')
  }
  async function logout() {
    try {
      await api('/auth/logout', { method: 'POST', headers: { 'X-Requested-With': 'RoTam' } }, false)
    } finally {
      setAccessToken(null); localStorage.removeItem('rotam-session'); query.clear(); setState('guest')
    }
  }
  return <AuthContext.Provider value={{ state, login, logout }}>{children}</AuthContext.Provider>
}
export function useAuth() {
  const context = useContext(AuthContext)
  if (!context) throw new Error('AuthProvider gerekli')
  return context
}
