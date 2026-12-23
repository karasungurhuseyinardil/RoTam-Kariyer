import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowRight, ArrowUpRight, BriefcaseBusiness, Check, Clock, Compass, GraduationCap, Layers3, Sparkles, Target } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { api, type Plan } from './api'
import { HeroArtwork, SlowLoadingNotice } from './components'
import { useAuth, useMembership } from './auth'
import { DEMO_PLANS } from './demoData'

const features = [
  { icon: BriefcaseBusiness, name: 'İlanlar tek listede', text: 'Özel sektör fırsatlarını ve kamu duyurularını kaynakları ve son kontrol tarihleriyle incele.', color: 'blue' },
  { icon: GraduationCap, name: 'KPSS koşul kontrolü', text: 'Puan türün, öğrenim düzeyin ve nitelik kodlarınla hangi kadrolara başvurabileceğini kılavuz karmaşası olmadan gör.', color: 'teal' },
  { icon: Sparkles, name: 'Profiline göre eşleşme', text: 'İlanlara neden uyduğunu ve eksik kalan koşulları gör, başvurularını düzenli takip et.', color: 'purple' },
]
export function Home() {
  const { state } = useAuth()
  return <>
    <section className="hero">
      <div className="container hero-grid">
        <div className="hero-copy">
          <div className="eyebrow">Türkiye iş piyasası için</div>
          <h1>Kamu ve özel sektör işlerini <span>tek yerden takip et.</span></h1>
          <p>KPSS puanına uygun kadroları gör, özel sektör ilanlarını profilinle karşılaştır ve başvurularını dağınık notlar yerine tek panelden yönet.</p>
          <div className="hero-actions">
            <Link className="button primary large" to={state === 'member' ? '/panel' : '/kayit'}>{state === 'member' ? 'Panelime geç' : 'Ücretsiz hesap aç'} <ArrowRight size={18} /></Link>
            <Link className="button secondary large" to="/ilanlar">İlanlara göz at</Link>
          </div>
          <p style={{ fontSize: 15 }}>Eleman mı arıyorsun? <Link className="text-link" to="/ilan-ver">Ücretsiz ilan ver <ArrowRight size={15} /></Link></p>
          <div className="hero-note"><span className="note-icon"><Check size={13} /></span> Kayıt ücretsiz; ilanlar ve kişisel araçlar üyelik paketiyle açılır.</div>
        </div>
        <HeroArtwork />
      </div>
    </section>
    <section className="feature-section" id="ozellikler">
      <div className="container">
        <div className="section-heading"><div><div className="kicker">NELER VAR?</div><h2>İhtiyacın olan araçlar sade bir düzende</h2></div>
          <Link className="text-link" to="/paketler">Paketleri karşılaştır <ArrowUpRight size={17} /></Link></div>
        <div className="feature-grid">{features.map(({ icon: Icon, name, text, color }) =>
          <article className="feature-card" key={name}><span className={'feature-icon ' + color}><Icon size={23} strokeWidth={1.8} /></span>
            <h3>{name}</h3><p>{text}</p></article>)}</div>
      </div>
    </section>
    <section className="steps-section" id="nasil-calisir"><div className="container">
      <div className="kicker">ADIM ADIM</div><h2>Nasıl kullanılır?</h2>
      <div className="steps-grid">{[
        ['1. Adım', 'Hesabını aç ve doğrula', 'E-postanı doğruladıktan sonra kariyer profilini oluştur.'],
        ['2. Adım', 'İlan ve KPSS koşullarını gör', 'Güncel ilanları filtrele, puan ve nitelik kodlarına göre ön değerlendirme al.'],
        ['3. Adım', 'Başvurularını takip et', 'Kaydettiğin ilanları, mülakat notlarını ve eksik beceri önerilerini tek yerden izle.'],
      ].map(([n, title, text]) => <div className="step" key={n}><span>{n}</span><h3>{title}</h3><p>{text}</p></div>)}</div>
    </div></section>
    <section className="feature-section faq-section">
      <div className="container">
        <div className="section-heading"><div><div className="kicker">MERAK EDİLENLER</div><h2>Sıkça sorulan sorular</h2></div></div>
        <div className="faq-grid">
          <article className="feature-card">
            <h3>İlanlar nereden geliyor, sahte ilan var mı?</h3>
            <p>İlanlar resmi kaynaklardan ve şirketlerin açık kariyer sayfalarından gelir, orijinal bağlantısını taşır. İşverenlerin doğrudan verdiği ilanlar yayından önce incelenir. Kapanan ilanlar geçmiş kayıtlara taşınır.</p>
          </article>
          <article className="feature-card">
            <h3>KPSS uygunluğu atanma garantisi verir mi?</h3>
            <p>Hayır. Minimum puan şartı ile geçmiş taban puan ayrı tutulur; eksik veya özel şart içeren kadrolarda kesin uygunluk iddia edilmez, resmi kılavuz esas alınır.</p>
          </article>
          <article className="feature-card">
            <h3>Tek seferlik paket otomatik yenilenir mi?</h3>
            <p>Hayır. Tek seferlik (30 gün) seçenek dönem sonunda otomatik çekim yapmaz. Yalnızca aylık veya yıllık aboneliklerde istersen tek tıkla yenilemeyi kapatabilirsin.</p>
          </article>
        </div>
      </div>
    </section>
  </>
}

const featureNames: Record<string, string> = {
  career_matching: 'Kariyer eşleştirme', profile: 'Kariyer profili', cv_analysis: 'CV analizi',
  kpss_eligibility: 'KPSS uygunluk analizi', whatsapp: 'WhatsApp asistanı', notifications: 'Bildirimler',
  roadmap: 'Kariyer yol haritası', applications: 'Başvuru takibi', ai_chat: 'RoTam AI',
  interview: 'Mülakat simülasyonu', advanced_filters: 'Gelişmiş filtreler', career_report: 'Kariyer raporu',
}
const planMeta: Record<string, { badge: string; summary: string }> = {
  starter: {
    badge: 'Temel keşif',
    summary: 'İlanları keşfetmek, kaydetmek ve profiliyle eşleştirmek isteyenler için uygun giriş paketi.',
  },
  professional: {
    badge: 'En çok tercih edilen',
    summary: 'KPSS uygunluk analizi, ilan bildirimleri ve başvuru takibiyle aktif iş arayanlar için.',
  },
  premium: {
    badge: 'Tam kariyer koçluğu',
    summary: 'Gelişmiş filtreler ve en yüksek aylık eşleştirme kotasıyla en geniş paket.',
  },
}
const periodLabels: Record<string, string> = {
  monthly: 'Aylık',
  yearly: 'Yıllık (2 ay avantajlı)',
  one_time: 'Tek seferlik (30 gün)',
}
const periodSuffix: Record<string, string> = {
  monthly: 'ay',
  yearly: 'yıl',
  one_time: '30 gün · yenilemesiz',
}
export function Pricing() {
  const { state } = useAuth()
  const { isPaidMember, isCheckingMembership } = useMembership()
  const navigate = useNavigate()
  const [period, setPeriod] = useState<'monthly' | 'yearly' | 'one_time'>('monthly')
  const plans = useQuery({ queryKey: ['plans'], queryFn: () => api<Plan[]>('/plans') })
  const checkout = useMutation({
    mutationFn: (planPriceId: string) => api<{ redirectUrl: string | null }>('/billing/checkout', {
      method: 'POST', body: JSON.stringify({ planPriceId, returnUrl: window.location.origin + '/panel/abonelik' }),
    }),
    onSuccess: data => { if (data.redirectUrl) window.location.assign(data.redirectUrl) },
  })
  const showFallback = !isPaidMember && !isCheckingMembership && (plans.isError || (plans.isSuccess && !plans.data?.length))
  const visiblePlans = plans.data?.length ? plans.data : (showFallback ? DEMO_PLANS : [])
  return <main className="page-wrap container">
    <div className="page-heading centered"><div className="kicker">ÜYELİK</div><h1>Kariyerine uygun paket</h1>
      <p>Türkiye şartlarına uygun erişilebilir fiyatlarla ihtiyacın olan etki düzeyini seç.</p></div>
    <div className="job-tabs" style={{ justifyContent: 'center', marginBottom: 24 }} role="tablist" aria-label="Ödeme dönemi">
      {(['monthly', 'yearly', 'one_time'] as const).map(p => (
        <button key={p} role="tab" aria-selected={period === p} className={period === p ? 'selected' : ''} onClick={() => setPeriod(p)}>
          {periodLabels[p]}
        </button>
      ))}
    </div>
    {checkout.isError && <div className="error-box" style={{ marginBottom: 18 }}>{checkout.error.message}</div>}
    <SlowLoadingNotice active={plans.isPending && !visiblePlans.length} />
    {plans.isPending && !visiblePlans.length ? <div className="skeleton-grid">{[1, 2, 3].map(n => <div className="skeleton" key={n} />)}</div> :
      plans.isError && !showFallback ? <div className="notice"><p>Paket bilgileri şu anda alınamıyor. Sunucu bağlantısını kontrol edin.</p><button className="button secondary" onClick={() => plans.refetch()}>Tekrar dene</button></div> :
      !visiblePlans.length ? <div className="notice">Henüz etkin paket bulunmuyor.</div> :
      <div className="pricing-grid">{visiblePlans.map(plan => {
        const meta = planMeta[plan.code]
        const activePrice = plan.prices.find(p => p.period === period) || plan.prices[0]
        const isFallback = plan.id.startsWith('demo-')
        return <article className={'price-card ' + (plan.code === 'professional' ? 'highlight' : '')} key={plan.id}>
          <span className="feature-icon blue"><Layers3 size={22} /></span>
          {meta && <small className="muted" style={{ fontWeight: 700 }}>{meta.badge}</small>}
          <h2>{plan.name}</h2>
          {meta && <p className="muted" style={{ fontSize: 14, marginTop: 4 }}>{meta.summary}</p>}
          <div className="price-line">{activePrice ? <div>
            <strong>{new Intl.NumberFormat('tr-TR', { style: 'currency', currency: activePrice.currency }).format(activePrice.amount)}</strong> / {periodSuffix[activePrice.period] || activePrice.period}
            <div style={{ marginTop: 10 }}>
              <button className="button primary full" disabled={checkout.isPending} onClick={() => {
                if (state !== 'member') { navigate('/kayit'); return }
                if (isFallback) { plans.refetch(); return }
                checkout.mutate(activePrice.id)
              }}>
                {state === 'member' ? `${periodLabels[activePrice.period]?.split(' ')[0] || ''} seç ve başla` : 'Kayıt olup başla'} <ArrowRight size={15} />
              </button>
            </div>
          </div> : <span>Fiyat henüz tanımlanmadı</span>}</div>
          <ul>{[...plan.features].sort((a, b) => Number(a.available === false) - Number(b.available === false)).map(f => f.available === false ?
            <li key={f.feature}><Clock size={16} /><span>{featureNames[f.feature] || f.feature} <strong>· Yakında</strong></span></li> :
            <li key={f.feature}><Check size={16} />
              <span>{featureNames[f.feature] || f.feature}{f.monthlyQuota !== null ? ` (${f.monthlyQuota}/ay)` : ''}</span></li>)}</ul>
          {plan.features.some(f => f.available === false) && <p className="muted" style={{ fontSize: 13 }}>"Yakında" yazan özellikler henüz kullanılamaz.</p>}
          <Link className="button secondary" to="/panel/abonelik">Abonelik alanına git <ArrowRight size={16} /></Link>
        </article>
      })}</div>}
  </main>
}

export function NotFound() {
  return <main className="container page-wrap centered"><span className="feature-icon blue"><Compass /></span>
    <h1>Sayfa bulunamadı</h1><p>Aradığın sayfa taşınmış veya henüz açılmamış olabilir.</p><Link to="/" className="button primary"><Target size={17} /> Ana sayfaya dön</Link></main>
}
