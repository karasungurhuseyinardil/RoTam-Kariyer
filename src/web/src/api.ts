const API_BASE = (import.meta.env.VITE_API_BASE_URL || '/api/v1').replace(/\/$/, '')
const AUTH_CREDENTIALS: RequestCredentials = import.meta.env.VITE_API_BASE_URL ? 'include' : 'same-origin'

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message) }
}

let accessToken: string | null = null
let refreshPromise: Promise<boolean> | null = null
export function setAccessToken(token: string | null) { accessToken = token }

export function refreshSession(): Promise<boolean> {
  if (!refreshPromise) {
    refreshPromise = fetch(API_BASE + '/auth/refresh', {
      method: 'POST', credentials: AUTH_CREDENTIALS, headers: { 'X-Requested-With': 'RoTam' },
    }).then(async response => {
      if (!response.ok) { setAccessToken(null); return false }
      const data: { accessToken: string } = await response.json()
      setAccessToken(data.accessToken)
      return true
    }).catch(() => false).finally(() => { refreshPromise = null })
  }
  return refreshPromise
}

export async function api<T>(path: string, options: RequestInit = {}, retry = true): Promise<T> {
  const headers = new Headers(options.headers)
  if (options.body && !(options.body instanceof FormData)) headers.set('Content-Type', 'application/json')
  if (accessToken) headers.set('Authorization', 'Bearer ' + accessToken)
  let response: Response
  try {
    response = await fetch(API_BASE + path, { ...options, headers, credentials: AUTH_CREDENTIALS })
  } catch {
    throw new ApiError(0, 'Sunucuya ulaşılamıyor. Bağlantını kontrol edip tekrar dene.')
  }
  if (response.status === 401 && retry && accessToken) {
    if (await refreshSession()) return api<T>(path, options, false)
    window.dispatchEvent(new Event('rotam-session-expired'))
  }
  if (!response.ok) {
    const body = await response.json().catch(() => ({})) as { error?: string; detail?: string; errors?: string[] | Record<string, string[]> }
    const details = Array.isArray(body.errors) ? body.errors.join(' ') : undefined
    throw new ApiError(response.status, body.error || body.detail || (response.status === 401 ? 'E-posta veya parola doğrulanamadı.' : response.status === 403 ? 'Bu işlem için yetkin bulunmuyor.' : response.status === 429 ? 'Çok fazla istek gönderildi. Lütfen biraz bekle.' : response.status === 503 ? 'Hizmet şu anda yapılandırılmadı. Lütfen daha sonra tekrar dene.' : details ? 'Bilgileri kontrol et. Parola en az 12 karakter, büyük ve küçük harf, rakam ve özel karakter içermelidir.' : 'İşlem tamamlanamadı. Lütfen tekrar dene.'))
  }
  if (response.status === 204 || response.status === 202 || response.headers.get('content-length') === '0') return undefined as T
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export type Plan = {
  id: string; code: string; name: string
  prices: { id: string; period: string; amount: number; currency: string }[]
  features: { feature: string; name?: string; monthlyQuota: number | null; unit?: 'None' | 'Daily' | 'Monthly' | 'Total'; available?: boolean }[]
}
export type AccountSummary = {
  userId: string; email: string; emailConfirmed: boolean; roles: string[]
  activePlan: { planId: string; code: string; name: string; status: string; endDate: string } | null
  features: string[]; freeMembership?: boolean
}
export type Profile = {
  fullName: string; city: string | null; phone: string | null; educationLevel: string | null
  university: string | null; department: string | null; graduationYear: number | null
  experienceMonths: number | null; careerGoal: string | null; workPreference: string | null
  salaryExpectation: number | null; skills: string | null; languages: string | null; workHistory: string | null; sectorExperience: string | null
  occupation: string | null; certifications: string | null; employmentPreference: string | null; preferredSectors: string | null
}
export type Subscription = {
  id: string; planId: string; planName?: string | null; status: string; startDate: string; endDate: string
  renewalDate: string | null; autoRenew: boolean
}
