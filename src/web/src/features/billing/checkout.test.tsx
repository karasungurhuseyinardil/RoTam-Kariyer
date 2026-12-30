import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { Footer, Header } from '../../components'
import { LegalPage } from '../../legal-pages'
import { MemberLayout } from '../../member-pages'
import { Home, Pricing, SalesOnly } from '../../public-pages'
import { mockApi, show } from '../../test-utils'
import { FeaturesPage } from './BillingAndAccountPages'
import { CheckoutPage } from './CheckoutPage'

const plans = [{ id: 'p1', code: 'starter', name: 'Başlangıç', prices: [{ id: 'fiyat1', period: 'monthly', amount: 79, currency: 'TRY' }], features: [] }]
const contract = { complete: true, version: 'v1', documents: [
  { title: 'Ön bilgilendirme formu', sections: [{ title: 'Satıcı', text: 'Örnek Satıcı' }] },
  { title: 'Mesafeli satış sözleşmesi', sections: [{ title: '1. Taraflar', text: 'Taraf metni' }] },
] }
const page = () => show(<Routes><Route path="/satin-al/:priceId" element={<CheckoutPage />} /></Routes>, '/satin-al/fiyat1')

describe('satın alma onayı', () => {
  it('sözleşme onaylanmadan ödeme başlatılmaz, onaylanan sürüm gönderilir', async () => {
    const calls = mockApi({ 'GET /plans': plans, 'GET /legal/sales-contract': contract, 'POST /billing/checkout': { redirectUrl: null } }, {})
    page()
    const pay = await screen.findByRole('button', { name: /Siparişi onayla ve .*79,00.* öde/ }) as HTMLButtonElement
    expect(screen.getByText('Örnek Satıcı')).toBeTruthy()
    expect(pay.disabled).toBe(true)
    await userEvent.click(screen.getByRole('checkbox'))
    await userEvent.click(pay)
    await waitFor(() => expect(calls.find(c => c.path === '/billing/checkout')?.body).toMatchObject({ planPriceId: 'fiyat1', acceptedContractVersion: 'v1' }))
  })
  it('sunucu hatasını gösterir', async () => {
    mockApi({ 'GET /plans': plans, 'GET /legal/sales-contract': contract, 'POST /billing/checkout': { $status: 409, detail: 'Sayfayı yenile' } }, {})
    page()
    await userEvent.click(await screen.findByRole('checkbox'))
    await userEvent.click(screen.getByRole('button', { name: /Siparişi onayla/ }))
    expect((await screen.findByRole('alert')).textContent).toContain('Sayfayı yenile')
  })
  it('satış açılmadan satın alma kapalıdır', async () => {
    mockApi({ 'GET /plans': plans, 'GET /legal/sales-contract': { complete: false, version: 'v1', documents: [] } }, {})
    page()
    expect(await screen.findByText('Satın alma kapalı')).toBeTruthy()
    expect(screen.queryByRole('checkbox')).toBeNull()
  })
})
describe('yasal metinler', () => {
  it('KVKK metni veri sorumlusunu sunucudan gösterir', async () => {
    mockApi({ 'GET /legal/seller': { complete: true, seller: { name: 'Örnek Satıcı', email: 'satici@example.com' } } })
    show(<LegalPage kind="kvkk" />)
    expect(await screen.findByText(/Örnek Satıcı/)).toBeTruthy()
    expect(screen.getByText(/satici@example.com adresine gönder/)).toBeTruthy()
  })
  it('satış kapalıyken ödeme bölümü yerine kapalı olduğu yazılır', async () => {
    mockApi({})
    show(<><LegalPage kind="terms" /><LegalPage kind="privacy" /></>)
    expect(await screen.findByText(/ücretli üyelik satışı yapılmaz/)).toBeTruthy()
    expect(screen.queryByText('Ödeme bilgileri')).toBeNull()
  })
})
describe('satış anahtarı', () => {
  const open = { complete: true, seller: { name: 'Örnek Satıcı', email: 'satici@example.com' } }
  const site = <><Header /><Home /><FeaturesPage /><SalesOnly><Pricing /></SalesOnly><Footer /></>
  const features = [{ code: 'career_matching', name: 'Eşleştirme', category: 'AI', description: '', available: true }, { code: 'whatsapp', name: 'WhatsApp', category: 'İletişim', description: '', available: false }]
  const salesLinks = () => [...document.querySelectorAll('a')].map(a => a.getAttribute('href')).filter(h => /paketler|satin-al|mesafeli|iade/.test(h ?? ''))
  it('kapalıyken paket, fiyat ve satış bağlantısı görünmez', async () => {
    const calls = mockApi({ 'GET /features': features, 'GET /plans': plans })
    show(site)
    expect(await screen.findByText('Sayfa bulunamadı')).toBeTruthy()
    expect(await screen.findByText('AI İş Eşleştirme & Filtreleme')).toBeTruthy()
    expect(salesLinks()).toEqual([])
    expect(document.body.textContent).not.toMatch(/yakında|₺|paket/i)
    expect(screen.queryByText(/WhatsApp Asistanı/)).toBeNull()
    expect(calls.some(c => c.path === '/plans')).toBe(false)
  })
  it('açılınca paketler geri gelir, çalışmayan özellik yazılmaz', async () => {
    const plan = { ...plans[0], features: [{ feature: 'career_matching', name: 'Eşleştirme', monthlyQuota: null, available: true }, { feature: 'whatsapp', name: 'WhatsApp asistanı', monthlyQuota: null, available: false }] }
    mockApi({ 'GET /legal/seller': open, 'GET /features': features, 'GET /plans': [plan] })
    show(site)
    expect(await screen.findByText(/79,00/)).toBeTruthy()
    expect(salesLinks()).toContain('/paketler')
    expect(screen.queryByText('WhatsApp asistanı')).toBeNull()
    expect(document.body.textContent).not.toMatch(/yakında/i)
  })
  it('kapalıyken üye menüsünde satış ve çalışmayan özellik yoktur', async () => {
    mockApi({ 'GET /features': features }, { plan: false })
    show(<MemberLayout />)
    await screen.findByText('Üyeliğim')
    expect(salesLinks()).toEqual([])
    for (const text of ['Fatura geçmişi', 'WhatsApp', 'AI kariyer asistanı', 'CV ve analiz']) expect(screen.queryByText(text)).toBeNull()
  })
})
