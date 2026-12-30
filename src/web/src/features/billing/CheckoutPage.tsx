import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowRight } from 'lucide-react'
import { Link, useParams } from 'react-router-dom'
import { api, type Plan } from '../../api'
import { DocumentView, type SalesContract } from '../../legal-pages'

const periods: Record<string, string> = { monthly: '1 ay', yearly: '1 yıl', one_time: '30 gün' }

export function CheckoutPage() {
  const { priceId = '' } = useParams()
  const [accepted, setAccepted] = useState(false)
  const plans = useQuery({ queryKey: ['plans'], queryFn: () => api<Plan[]>('/plans') })
  const contract = useQuery({ queryKey: ['legal', 'contract', priceId], queryFn: () => api<SalesContract>('/legal/sales-contract?planPriceId=' + encodeURIComponent(priceId)), retry: false })
  const checkout = useMutation({
    mutationFn: () => api<{ redirectUrl: string | null }>('/billing/checkout', {
      method: 'POST', body: JSON.stringify({ planPriceId: priceId, returnUrl: window.location.origin + '/panel/abonelik', acceptedContractVersion: contract.data?.version }),
    }),
    onSuccess: data => { if (data.redirectUrl) window.location.assign(data.redirectUrl) },
  })
  const plan = plans.data?.find(p => p.prices.some(x => x.id === priceId)), price = plan?.prices.find(x => x.id === priceId)
  const back = <p><Link className="text-link" to="/paketler">Paketlere dön</Link></p>
  if (plans.isPending || contract.isPending) return <main className="container page-wrap legal-page"><div className="skeleton" /></main>
  if (plans.isError || contract.isError) return <main className="container page-wrap legal-page"><h1>Siparişi onayla</h1>
    <div className="notice"><p>Sipariş bilgileri alınamadı.</p><button className="button secondary" onClick={() => { plans.refetch(); contract.refetch() }}>Tekrar dene</button></div>{back}</main>
  if (!plan || !price) return <main className="container page-wrap legal-page"><h1>Paket bulunamadı</h1>{back}</main>
  if (!contract.data.complete) return <main className="container page-wrap legal-page"><h1>Satın alma henüz kapalı</h1>
    <div className="notice">Satıcı bilgileri tamamlandığında üyelik satın alabileceksin.</div>{back}</main>
  const total = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: price.currency }).format(price.amount)
  const [info, ...rest] = contract.data.documents
  return <main className="container page-wrap legal-page">
    <div className="kicker">SATIN ALMA</div><h1>Siparişi onayla</h1>
    <p><strong>{plan.name} üyelik, {periods[price.period] ?? price.period}: {total}</strong><br />Vergiler dahil, tek seferlik. Otomatik yenilenmez.</p>
    <article><h2>{info.title}</h2><DocumentView document={info} /></article>
    {rest.map(d => <details key={d.title}><summary><strong>{d.title}</strong></summary><DocumentView document={d} /></details>)}
    <div className="form-stack" style={{ marginTop: 24 }}>
      <label className="check-label"><input type="checkbox" checked={accepted} onChange={e => setAccepted(e.target.checked)} />
        <span>Ön bilgilendirme formunu ve mesafeli satış sözleşmesini okudum, onaylıyorum.</span></label>
      <p>Siparişi onayladığında {total} ödeme yükümlülüğü altına girersin. Ödeme Shopier sayfasında tamamlanır.</p>
      {checkout.isError && <div role="alert" className="error-box">{checkout.error.message}</div>}
      <button className="button primary" disabled={!accepted || checkout.isPending || checkout.isSuccess} onClick={() => checkout.mutate()}>
        {checkout.isPending || checkout.isSuccess ? 'Ödeme sayfası açılıyor…' : `Siparişi onayla ve ${total} öde`} <ArrowRight size={17} /></button>
    </div>{back}
  </main>
}
