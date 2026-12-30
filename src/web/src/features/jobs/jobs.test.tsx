import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { address, mockApi, show } from '../../test-utils'
import { JobDetailPage, JobDiscover } from '../../job-pages'
import { MatchesPage } from '../../intelligence-pages'
import { HeroSearch } from './HomeJobs'
import { EmailPreferencePage, SavedSearchesPage } from './SavedSearches'

const job = { id: 'j1', title: 'Backend Developer', company: 'Örnek A.Ş.', source: 'Lever', sourceCount: 2, location: 'İstanbul', workModel: 'Hibrit', employmentType: 'Tam zamanlı', publishedAt: '2026-12-20', originalUrl: 'https://x.co/1', lastVerifiedAt: new Date().toISOString() }
const page = { items: [job], total: 41, page: 1, size: 20 }

describe('ilan keşfi', () => {
  it('üyeliği olmayana ilan istemez, paket duvarı gösterir', async () => {
    const calls = mockApi({})
    show(<JobDiscover />)
    expect(await screen.findByText('İlanları görmek için ücretsiz üye ol')).toBeTruthy()
    expect(screen.getByRole('link', { name: /Ücretsiz üye ol/ }).getAttribute('href')).toBe('/kayit')
    expect(calls.some(c => c.path === '/jobs')).toBe(false)
  })
  it('satış kapalıyken paketi olmayan üye ilanları görür', async () => {
    mockApi({ 'GET /jobs': page }, { plan: false, free: true })
    show(<JobDiscover />)
    expect(await screen.findByText('Backend Developer')).toBeTruthy()
  })
  it('satış açıkken paketi olmayan üye ilanları göremez', async () => {
    const calls = mockApi({ 'GET /legal/seller': { complete: true, seller: { name: 'S', email: 's@example.com' } } }, { plan: false })
    show(<JobDiscover />)
    expect(await screen.findByText('İlanlar üyelere özel')).toBeTruthy()
    expect(await screen.findByText(/Paketleri incele/)).toBeTruthy()
    expect(calls.some(c => c.path === '/jobs')).toBe(false)
  })
  it('filtre, sıralama ve sayfa adrese yazılır; filtre değişince ilk sayfaya döner', async () => {
    const calls = mockApi({ 'GET /jobs': page }, {})
    show(<JobDiscover />, '/ilanlar?page=2')
    await screen.findByText('Backend Developer')
    expect(screen.getByText(/Lever \+ 1 kaynak/)).toBeTruthy()
    await userEvent.type(screen.getByLabelText('Şehir'), 'İzmir')
    await userEvent.selectOptions(screen.getByLabelText('Çalışma modeli'), 'Uzaktan')
    await userEvent.click(screen.getByRole('button', { name: 'Ara' }))
    await waitFor(() => expect(calls.at(-1)?.search.get('city')).toBe('İzmir'))
    expect(Object.fromEntries(address().searchParams)).toEqual({ city: 'İzmir', workModel: 'Uzaktan' })
    await userEvent.selectOptions(await screen.findByLabelText('Sıralama'), 'oldest')
    await waitFor(() => expect(calls.at(-1)?.search.get('sort')).toBe('oldest'))
    await userEvent.click(screen.getByRole('button', { name: 'Şehir filtresini kaldır' }))
    await waitFor(() => expect(address().searchParams.has('city')).toBe(false))
    expect((screen.getByLabelText('Şehir') as HTMLInputElement).value).toBe('')
  })
  it('gelişmiş filtreler pakette yoksa kilitli, varsa açıktır', async () => {
    mockApi({ 'GET /jobs': page }, {})
    const first = show(<JobDiscover />)
    await userEvent.click(await screen.findByRole('button', { name: 'Tüm filtreler' }))
    expect((screen.getByLabelText('Deneyim seviyesi') as HTMLSelectElement).disabled).toBe(true)
    first.unmount()
    const calls = mockApi({ 'GET /jobs': page, 'GET /jobs/advanced': page }, { features: ['advanced_filters'] })
    show(<JobDiscover />)
    await userEvent.click(await screen.findByRole('button', { name: 'Tüm filtreler' }))
    await waitFor(() => expect((screen.getByLabelText('Deneyim seviyesi') as HTMLSelectElement).disabled).toBe(false))
    await userEvent.type(screen.getByLabelText('En az maaş'), '900')
    await userEvent.type(screen.getByLabelText('En çok maaş'), '100')
    await userEvent.click(screen.getByRole('button', { name: 'Ara' }))
    expect(screen.getByRole('alert').textContent).toContain('büyük olamaz')
    await userEvent.type(screen.getByLabelText('En çok maaş'), '0')
    await userEvent.click(screen.getByRole('button', { name: 'Ara' }))
    await waitFor(() => expect(calls.at(-1)?.path).toBe('/jobs/advanced'))
  })
  it('favoriye ekler, sınır hatasını gösterir', async () => {
    let saved: object[] = [], full = false
    const calls = mockApi({
      'GET /jobs': page, 'GET /me/saved-jobs': () => saved,
      'POST /me/saved-jobs': () => full ? { $status: 403, detail: 'Paketinle en fazla 1 ilan' } : (saved = [{ id: 's1', kind: 'Private', jobId: 'j1' }], { $status: 201 }),
      'DELETE /me/saved-jobs/s1': () => { saved = []; return undefined },
    }, {})
    show(<JobDiscover />)
    await userEvent.click(await screen.findByRole('button', { name: /Favorilere ekle/ }))
    expect(calls.find(c => c.method === 'POST' && c.path === '/me/saved-jobs')?.body).toEqual({ kind: 'Private', jobId: 'j1' })
    await userEvent.click(await screen.findByRole('button', { name: /Favorilerden çıkar/ }))
    full = true
    await userEvent.click(await screen.findByRole('button', { name: /Favorilere ekle/ }))
    expect(await screen.findByText('Paketinle en fazla 1 ilan')).toBeTruthy()
  })
  it('aramayı seçilen sıklıkla kaydeder', async () => {
    const calls = mockApi({ 'GET /jobs': page, 'GET /me/saved-searches': { items: [], limit: 3, frequencies: ['None', 'Weekly'] }, 'POST /me/saved-searches': { $status: 201 } }, { features: ['saved_searches'] })
    show(<JobDiscover />, '/ilanlar?city=Ankara')
    await userEvent.click(await screen.findByRole('button', { name: 'Bu aramayı kaydet' }))
    await screen.findByRole('option', { name: 'Haftalık özet' })
    await userEvent.selectOptions(screen.getByLabelText('E-posta sıklığı'), 'Weekly')
    await userEvent.click(screen.getByRole('button', { name: 'Kaydet' }))
    await screen.findByText(/Arama kaydedildi/)
    expect(calls.find(c => c.method === 'POST' && c.path === '/me/saved-searches')?.body).toEqual({ name: 'Ankara', criteria: { city: 'Ankara', inTurkey: true }, emailFrequency: 'Weekly' })
  })
})

it('AI sağlayıcısı bağlı değilken eşleşme sayfasında AI seçeneği ve uyarısı yoktur', async () => {
  mockApi({ 'GET /me/matches': [], 'GET /me/ai/consent': { providerId: 'x', providerName: 'x', configured: false, granted: false, updatedAt: null } }, { plan: false, free: true })
  show(<MatchesPage />)
  expect(await screen.findByText('Henüz eşleşme yok')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Eşleşmeleri hesapla' })).toBeTruthy()
  expect(document.body.textContent).not.toMatch(/yapılandırılmadı|Anlamsal|veri aktarımı/)
})
describe('ilan detayı', () => {
  const detail = (at: string) => show(<Routes><Route path="/ilanlar/:kind/:id" element={<JobDetailPage />} /></Routes>, at)
  it('bütün kaynak bağlantılarını gösterir, güvensiz adresi göstermez', async () => {
    const source = (sourceName: string, url: string) => ({ sourceCode: sourceName, sourceName, url, isActive: true })
    mockApi({ 'GET /jobs/j1': { job, source: 'Lever', isOpen: true, sources: [source('Lever', 'https://a.co/1'), source('Jobicy', 'https://b.co/1'), source('Kötü', 'javascript:alert(1)')] } }, {})
    detail('/ilanlar/ozel/j1')
    const section = (await screen.findByText('Bu ilanın yayınlandığı kaynaklar')).parentElement!
    expect(within(section).getAllByRole('link').map(a => a.getAttribute('href'))).toEqual(['https://a.co/1', 'https://b.co/1'])
  })
  it('günlük sınır dolunca sunucunun açıklamasını gösterir', async () => {
    mockApi({ 'GET /jobs/j1': { $status: 429, detail: 'Paketinle günde en fazla 5 ilan açabilirsin.' } }, {})
    detail('/ilanlar/ozel/j1')
    expect(await screen.findByText(/günde en fazla 5/)).toBeTruthy()
  })
})

it('ana sayfa araması ölçütleri ilan sayfasına taşır', async () => {
  mockApi({})
  show(<HeroSearch />)
  await userEvent.type(screen.getByLabelText('Pozisyon veya şirket'), 'aşçı')
  await userEvent.selectOptions(screen.getByLabelText('Çalışma modeli'), 'Yerinde')
  await userEvent.click(screen.getByRole('button', { name: 'İlan ara' }))
  expect(address().pathname).toBe('/ilanlar')
  expect(Object.fromEntries(address().searchParams)).toEqual({ q: 'aşçı', workModel: 'Yerinde' })
})
it('kayıtlı aramada sıklık değişince ölçütler korunur', async () => {
  const item = { id: 'a', name: 'İzmir', criteria: { city: 'İzmir' }, emailFrequency: 'None', createdAt: '2026-12-01', lastCheckedAt: '2026-12-01' }
  const calls = mockApi({ 'GET /me/saved-searches': { items: [item], limit: 3, frequencies: ['None', 'Weekly'] }, 'PUT /me/saved-searches/a': item }, { features: ['saved_searches'] })
  show(<SavedSearchesPage />)
  await userEvent.selectOptions(await screen.findByLabelText('E-posta sıklığı: İzmir'), 'Weekly')
  await waitFor(() => expect(calls.find(c => c.method === 'PUT')?.body).toEqual({ name: 'İzmir', criteria: { city: 'İzmir' }, emailFrequency: 'Weekly' }))
})
it('e-posta tercihi yalnızca düğmeye basınca değişir', async () => {
  const calls = mockApi({ 'POST /email/unsubscribe': undefined })
  show(<EmailPreferencePage />, '/e-posta-tercihi?token=abc')
  expect(calls).toHaveLength(0)
  await userEvent.click(screen.getByRole('button', { name: 'E-postaları kapat' }))
  await screen.findByRole('status')
  expect(calls[0].body).toEqual({ token: 'abc' })
})
