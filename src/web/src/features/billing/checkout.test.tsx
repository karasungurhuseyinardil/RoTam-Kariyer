import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import { LegalPage, SalesContractPage } from '../../legal-pages'
import { mockApi, show } from '../../test-utils'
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
  it('satıcı bilgisi eksikken satın alma kapalıdır', async () => {
    mockApi({ 'GET /plans': plans, 'GET /legal/sales-contract': { complete: false, version: 'v1', documents: [] } }, {})
    page()
    expect(await screen.findByText('Satın alma henüz kapalı')).toBeTruthy()
    expect(screen.queryByRole('checkbox')).toBeNull()
  })
})
describe('yasal metinler', () => {
  it('KVKK metni veri sorumlusunu sunucudan gösterir', async () => {
    mockApi({ 'GET /legal/seller': { complete: true, seller: { name: 'Örnek Satıcı', taxId: '1', taxOffice: null, address: 'Adres', phone: '2', email: 'satici@example.com' } } })
    show(<LegalPage kind="kvkk" />)
    expect(await screen.findByText(/Örnek Satıcı/)).toBeTruthy()
    expect(screen.getByText(/satici@example.com adresine gönder/)).toBeTruthy()
  })
  it('eksik satıcı bilgisi gizlenmez', async () => {
    vi.stubGlobal('scrollTo', () => {})
    mockApi({ 'GET /legal/seller': { complete: false, seller: null }, 'GET /legal/sales-contract': { complete: false, version: 'v1', documents: [] } })
    show(<><LegalPage kind="refund" /><SalesContractPage /></>)
    expect(await screen.findByText(/henüz yayımlanmadı, bu bilgiler/)).toBeTruthy()
    expect(await screen.findByText(/Satıcı bilgileri henüz yayımlanmadı/)).toBeTruthy()
  })
})
