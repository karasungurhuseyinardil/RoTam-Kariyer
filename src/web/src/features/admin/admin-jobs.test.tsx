import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { mockApi, show } from '../../test-utils'
import { JobDuplicatesPage, JobIntegrationsPage, JobSourcesPage, JobStatsPage } from './AdminJobPages'
import { PlanFeatures } from './PlanFeatures'

const source = (values: object) => ({ code: 'lever-tr', name: 'Lever', adapter: 'lever', allowedHosts: [], config: { companies: { a: 'A' } }, isEnabled: true, intervalMinutes: 480, priority: 60, staleAfterDays: 7, accessStatus: 'active', accessNote: 'Açık API', alternative: '', isRunning: false, nextSyncAt: null, lastSuccessAt: null, lastFailureAt: null, lastError: null, consecutiveFailures: 0, activeJobs: 5, ...values })
const admin = { roles: ['Admin'] }

it('servis bağlı değilken çalışıyormuş gibi görünmez', async () => {
  mockApi({ 'GET /admin/job-hub/sources': { $status: 503, detail: 'yok' } }, admin)
  show(<JobIntegrationsPage />)
  expect(await screen.findByText('İlan servisi bağlı değil')).toBeTruthy()
})
it('izni olmayan kaynak açılamaz, çalışan kaynak eşitlenebilir', async () => {
  const calls = mockApi({ 'GET /admin/job-hub/sources': [source({}), source({ code: 'linkedin', name: 'LinkedIn', adapter: 'partner', isEnabled: false, accessStatus: 'pending_access' })], 'POST /admin/job-hub/sources/lever-tr/sync': { $status: 202 } }, admin)
  show(<JobSourcesPage />)
  expect(await screen.findByText('Resmî erişim bekliyor')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Aç' })).toBeNull()
  await userEvent.click(screen.getByRole('button', { name: 'Eşitle' }))
  await waitFor(() => expect(calls.some(c => c.path.endsWith('/lever-tr/sync'))).toBe(true))
})
it('kaynak kapatma onay ister', async () => {
  const calls = mockApi({ 'GET /admin/job-hub/sources': [source({})] }, admin)
  vi.stubGlobal('confirm', () => false)
  show(<JobSourcesPage />)
  await userEvent.click(await screen.findByRole('button', { name: 'Kapat' }))
  expect(calls.some(c => c.method === 'PATCH')).toBe(false)
})
it('seçilen ilanı koruyarak birleştirir', async () => {
  const job = (id: string) => ({ id, title: 'İlan ' + id, state: 'active', company: null, location: 'İzmir', publishedAt: '2026-12-01', sources: [] })
  const calls = mockApi({ 'GET /admin/job-hub/duplicates': { items: [{ id: 'd', score: 0.81, status: 'pending', createdAt: '2026-12-01', jobA: job('a'), jobB: job('b') }], total: 1, page: 1, pageSize: 20 }, 'POST /admin/job-hub/duplicates/d/merge': {} }, admin)
  show(<JobDuplicatesPage />)
  await userEvent.click(await screen.findByRole('button', { name: /sağdakini koru/ }))
  await waitFor(() => expect(calls.find(c => c.method === 'POST' && c.path.endsWith('/merge'))?.body).toEqual({ keepId: 'b' }))
})
it('istatistikler servis yokken hub isteği atmaz', async () => {
  const calls = mockApi({ 'GET /admin/job-stats': { hubConfigured: false, totalJobs: 1234, activeJobs: 1, newToday: 0, multiSourceJobs: 0, users: 1, savedSearches: 0, savedJobs: 0, alertsToday: 0, daily: [{ day: '2026-12-24', count: 0 }], sources: [], topSearches: [] } }, admin)
  show(<JobStatsPage />)
  expect(await screen.findByText('1.234')).toBeTruthy()
  expect(calls.some(c => c.path.includes('job-hub'))).toBe(false)
})
it('paket sınırı: boş sınırsız, kapatılan özellik gönderilmez', async () => {
  const calls = mockApi({ 'GET /features': [{ code: 'job_views', name: 'İlan görüntüleme', category: '', unit: 'Daily' }, { code: 'saved_jobs', name: 'Favori', category: '', unit: 'Total' }, { code: 'profile', name: 'Profil', category: '', unit: 'None' }], 'PUT /admin/plans/p/features': undefined }, admin)
  show(<PlanFeatures planId="p" features={[{ feature: 'job_views', monthlyQuota: 5 }, { feature: 'profile', monthlyQuota: null }]} />)
  await userEvent.click(screen.getByRole('button', { name: /düzenle/ }))
  await userEvent.clear(await screen.findByLabelText('İlan görüntüleme sınırı'))
  await userEvent.click(screen.getByRole('checkbox', { name: 'Favori' }))
  await userEvent.type(screen.getByLabelText('Favori sınırı'), '20')
  await userEvent.click(screen.getByRole('checkbox', { name: 'Profil' }))
  await userEvent.click(screen.getByRole('button', { name: 'Sınırları kaydet' }))
  await screen.findByText('Paket güncellendi.')
  expect(calls.find(c => c.method === 'PUT')?.body).toEqual({ features: [{ feature: 'job_views', monthlyQuota: null }, { feature: 'saved_jobs', monthlyQuota: 20 }] })
})
