import { useState, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ArrowRight, ArrowUpRight, BriefcaseBusiness, Check, Compass, GraduationCap, Layers3, Sparkles, Target } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { api, type Plan } from './api'
import { HeroArtwork, SlowLoadingNotice } from './components'
import { useAuth, useMembership } from './auth'
import { DEMO_PLANS } from './demoData'
import { HeroSearch, HomeJobs } from './features/jobs/HomeJobs'
import { featureNames, quotaText } from './plan-features'
import { MemberBenefits } from './membership'
import { PlansLink, useSalesOpen, useSeller } from './sales'

const features = [
  { icon: BriefcaseBusiness, name: 'İlanlar tek listede', text: 'Özel sektör fırsatlarını ve kamu duyurularını kaynakları ve son kontrol tarihleriyle incele.', color: 'blue' },
  { icon: GraduationCap, name: 'KPSS koşul kontrolü', text: 'Puan türün, öğrenim düzeyin ve nitelik kodlarınla hangi kadrolara başvurabileceğini kılavuz karmaşası olmadan gör.', color: 'teal' },
  { icon: Sparkles, name: 'Profiline göre eşleşme', text: 'İlanlara neden uyduğunu ve eksik kalan koşulları gör, başvurularını düzenli takip et.', color: 'purple' },
]
export function Home() {
  const { state } = useAuth()
  const salesOpen = useSalesOpen()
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
          <div className="hero-note"><span className="note-icon"><Check size={13} /></span> {salesOpen ? 'Kayıt ücretsiz; ilanlar ve kişisel araçlar üyelik paketiyle açılır.' : 'Üyelik ücretsiz. Kart bilgisi istenmez.'}</div>
        </div>
        <HeroArtwork />
      </div>
      <div className="container"><HeroSearch /></div>
    </section>
    <HomeJobs />
    {!salesOpen && state !== 'member' && <section className="feature-section" id="uye-ol"><div className="container">
      <div className="section-heading"><div><div className="kicker">ÜYE OLUNCA</div><h2>Ücretsiz üyelikle neler açılır?</h2>
        <p className="muted">Üye olmadan yalnızca ilan sayılarını ve meslek gruplarını görürsün.</p></div>
        <Link className="button primary" to="/kayit">Ücretsiz üye ol <ArrowRight size={16} /></Link></div>
      <MemberBenefits />
    </div></section>}
    {(salesOpen || state === 'member') && <section className="feature-section" id="ozellikler">
      <div className="container">
        <div className="section-heading"><div><div className="kicker">NELER VAR?</div><h2>İhtiyacın olan araçlar sade bir düzende</h2></div>
          <PlansLink className="text-link">Paketleri karşılaştır <ArrowUpRight size={17} /></PlansLink></div>
        <div className="feature-grid">{features.map(({ icon: Icon, name, text, color }) =>
          <article className="feature-card" key={name}><span className={'feature-icon ' + color}><Icon size={23} strokeWidth={1.8} /></span>
            <h3>{name}</h3><p>{text}</p></article>)}</div>
      </div>
    </section>}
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
          {!salesOpen && <article className="feature-card">
            <h3>Site ücretli mi?</h3>
            <p>Hayır. Üyelik ücretsizdir ve kart bilgisi istenmez. E-postanı doğrulayınca bütün ilanlar ve kişisel araçlar açılır.</p>
          </article>}
          {salesOpen && <article className="feature-card">
            <h3>Üyelik otomatik yenilenir mi?</h3>
            <p>Hayır. Hiçbir pakette kartından kendiliğinden çekim yapılmaz. Süre bitince istersen yeniden satın alırsın; bitmeden alırsan yeni süre kalan günlerin üstüne eklenir.</p>
          </article>}
        </div>
      </div>
    </section>
  </>
}

const planMeta: Record<string, { badge: string; summary: string }> = {
  starter: {
    badge: 'Temel keşif',
    summary: 'İlanları keşfetmek, kaydetmek ve profiliyle eşleştirmek isteyenler için uygun giriş paketi.',
  },
  professional: {
    badge: 'Önerilen',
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
              <button className="button primary full" onClick={() => {
                if (state !== 'member') { navigate('/kayit'); return }
                if (isFallback) { plans.refetch(); return }
                navigate('/satin-al/' + activePrice.id)
              }}>
                {state === 'member' ? `${periodLabels[activePrice.period]?.split(' ')[0] || ''} seç ve başla` : 'Kayıt olup başla'} <ArrowRight size={15} />
              </button>
            </div>
          </div> : <span>Fiyat henüz tanımlanmadı</span>}</div>
          <ul>{plan.features.filter(f => f.available !== false).map(f =>
            <li key={f.feature}><Check size={16} />
              <span>{f.name || featureNames[f.feature] || f.feature}{quotaText(f.monthlyQuota, f.unit)}</span></li>)}</ul>
          <Link className="button secondary" to="/panel/abonelik">Abonelik alanına git <ArrowRight size={16} /></Link>
        </article>
      })}</div>}
  </main>
}

/** Satışla ilgili sayfalar satış kapalıyken yok sayılır. */
export function SalesOnly({ children }: { children: ReactNode }) {
  const seller = useSeller()
  if (seller.isPending) return <main className="container page-wrap"><div className="skeleton" /></main>
  if (seller.isError) return <main className="container page-wrap"><div className="notice"><p>Sayfa şu anda açılamadı.</p><button className="button secondary" onClick={() => seller.refetch()}>Tekrar dene</button></div></main>
  return seller.data.complete ? children : <NotFound />
}

export function NotFound() {
  return <main className="container page-wrap centered"><span className="feature-icon blue"><Compass /></span>
    <h1>Sayfa bulunamadı</h1><p>Aradığın sayfa taşınmış veya kaldırılmış olabilir.</p><Link to="/" className="button primary"><Target size={17} /> Ana sayfaya dön</Link></main>
}
