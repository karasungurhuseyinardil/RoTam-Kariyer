import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, refreshSession, setAccessToken, type AccountSummary } from './api'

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
      setAccessToken(null); localStorage.removeItem('rotam-session'); localStorage.removeItem('rotam-has-plan'); query.clear(); setState('guest')
    }
    window.addEventListener('rotam-session-expired', expire)
    if (localStorage.getItem('rotam-session')) {
      refreshSession().then(ok => {
        if (!active) return
        if (!ok) { localStorage.removeItem('rotam-session'); localStorage.removeItem('rotam-has-plan') }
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
      setAccessToken(null); localStorage.removeItem('rotam-session'); localStorage.removeItem('rotam-has-plan'); query.clear(); setState('guest')
    }
  }
  return <AuthContext.Provider value={{ state, login, logout }}>{children}</AuthContext.Provider>
}
export function useAuth() {
  const context = useContext(AuthContext)
  if (!context) throw new Error('AuthProvider gerekli')
  return context
}
/** Satış kapalıyken ilanlar her üyeye açıktır, açıkken paket gerekir; asıl denetim API tarafındadır. */
export function useJobAccess() {
  const { state } = useAuth()
  const { isPaidMember, isCheckingMembership, account } = useMembership()
  const canView = state === 'member' && (isPaidMember || !!account?.freeMembership || !!account?.roles.includes('Admin'))
  return { canView, isChecking: state === 'loading' || (state === 'member' && isCheckingMembership && !canView) }
}
export function useMembership() {
  const { state } = useAuth()
  const account = useQuery({
    queryKey: ['me', 'account'],
    queryFn: async () => {
      const data = await api<AccountSummary>('/me/account')
      localStorage.setItem('rotam-has-plan', data.activePlan ? '1' : '0')
      return data
    },
    enabled: state === 'member',
  })
  if (state === 'guest') return { isPaidMember: false, isCheckingMembership: false, account: null as AccountSummary | null }
  if (state === 'loading') return { isPaidMember: localStorage.getItem('rotam-has-plan') === '1', isCheckingMembership: true, account: null as AccountSummary | null }
  const rememberedPaid = localStorage.getItem('rotam-has-plan') === '1'
  const isPaidMember = account.data ? !!account.data.activePlan : rememberedPaid
  return { isPaidMember, isCheckingMembership: account.isPending, account: account.data ?? null }
}
