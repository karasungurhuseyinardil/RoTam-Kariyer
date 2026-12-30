import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render } from '@testing-library/react'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { afterEach, vi } from 'vitest'
import { AuthProvider } from './auth'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); localStorage.clear() })

type Reply = unknown | ((body: unknown, url: URL) => unknown)
export type Call = { method: string; path: string; search: URLSearchParams; body: unknown }
/** Yalnızca ağı taklit eder; tanımlanmamış istek testi düşürür. Durum kodu için { $status, ... } döndürülür. */
export function mockApi(routes: Record<string, Reply>, session?: { features?: string[]; roles?: string[]; plan?: boolean; free?: boolean }) {
  const calls: Call[] = []
  const all: Record<string, Reply> = {
    'POST /auth/refresh': { accessToken: 't' },
    'GET /me/account': { userId: '1', email: 'uye@example.com', emailConfirmed: true, roles: session?.roles ?? [], features: session?.features ?? [], freeMembership: !!session?.free, activePlan: session?.plan === false ? null : { planId: 'p', code: 'starter', name: 'Başlangıç', status: 'Active', endDate: '2027-01-01' } },
    'GET /jobs/overview': { activeJobs: 0, turkeyJobs: 0, newToday: 0, publicJobs: 0, categories: [], companies: [], sources: [{ code: 'lever-tr', name: 'Lever', count: 3 }], popularSearches: [] },
    'GET /legal/seller': { complete: false, seller: null },
    'GET /jobs/categories': [], 'GET /me/saved-jobs': [], ...routes,
  }
  if (session) localStorage.setItem('rotam-session', '1')
  vi.stubGlobal('fetch', vi.fn(async (input: string, init: RequestInit = {}) => {
    const url = new URL(input, 'http://localhost'), method = init.method ?? 'GET', path = url.pathname.replace('/api/v1', '')
    const body = init.body ? JSON.parse(String(init.body)) : undefined
    calls.push({ method, path, search: url.searchParams, body })
    const key = `${method} ${path}`
    if (!(key in all)) throw new Error('Beklenmeyen istek: ' + key)
    const route = all[key]
    const reply = (typeof route === 'function' ? route(body, url) : route) as { $status?: number } | undefined
    if (reply === undefined) return new Response(null, { status: 204 })
    return new Response(JSON.stringify(reply), { status: reply?.$status ?? 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return calls
}
function Where() { const l = useLocation(); return <div data-testid="address">{l.pathname + l.search}</div> }
export function show(ui: ReactNode, at = '/') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={client}><MemoryRouter initialEntries={[at]}><AuthProvider>{ui}<Where /></AuthProvider></MemoryRouter></QueryClientProvider>)
}
export const address = () => new URL(document.querySelector('[data-testid=address]')!.textContent!, 'http://localhost')
