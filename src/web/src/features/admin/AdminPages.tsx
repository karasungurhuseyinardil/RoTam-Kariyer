import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Activity, BarChart3, Building2, Copy, History, Link2, ListChecks, Radio, Tags, TriangleAlert, Bell, BriefcaseBusiness, CheckCircle2, CreditCard, Database, LayoutDashboard, Lock, Menu, Plus, RefreshCw, ShieldCheck, Sliders, Users, X } from 'lucide-react'
import { Link, NavLink, Navigate, Outlet } from 'react-router-dom'
import { api, type AccountSummary } from '../../api'
import { ThemeToggle } from '../../components'
import { JobSubmissions } from './JobSubmissions'
import { PlanFeatures } from './PlanFeatures'
import { MembershipControl, type Membership } from './MembershipControl'

type DashboardStats = {
  users: number; activeSubscriptions: number; activePrivateJobs: number; activePublicJobs: number
  enabledSources: number; aiRequestsThisMonth: number; failedPayments: number; uncertainWhatsApp: number
}
type AdminUser = { id: string; email: string; emailConfirmed: boolean; locked: boolean; isSelf?: boolean; isAdmin?: boolean; memberships: Membership[] }
type AdminPlan = {
  id: string; code: string; name: string; isActive: boolean
  prices: { id: string; period: string; amount: number; currency: string; isActive: boolean }[]
  features: { feature: string; monthlyQuota: number | null }[]
}
type JobSource = { id: string; code: string; name: string; allowedHost: string; feedUrl: string | null; targetKind: string; mode: string; isEnabled: boolean; hubManaged: boolean; lastSyncAt: string | null; lastSyncStatus: string | null }
type MatchingConfig = { version: number; skills: number; experience: number; description: number; location: number; sector: number; expectations: number }
type AiConfig = { providerId: string; providerName: string; configured: boolean; model: string | null; embeddingModel: string | null; monthlyRequestLimit: number }

/** Resmî iş ortağı erişimi olmadan veri getiremez; API de açılmasını reddeder. */
const partnerSources = ['linkedin', 'kariyer-net', 'iskur']

export function AdminGuard() {
  const account = useQuery({ queryKey: ['me', 'account'], queryFn: () => api<AccountSummary>('/me/account'), retry: false })
  if (account.isPending) return <div className="container page-wrap"><div className="skeleton" /></div>
  if (account.isError || !account.data.roles.includes('Admin')) return <Navigate to="/panel" replace />
  return <AdminLayout />
}

function AdminLayout() {
  const [menu, setMenu] = useState(false)
  const links = [
    { to: '/admin', label: 'Özet', icon: LayoutDashboard, end: true },
    { to: '/admin/kullanicilar', label: 'Kullanıcılar', icon: Users },
    { to: '/admin/paketler', label: 'Paket & Fiyatlar', icon: CreditCard },
    { to: '/admin/ilanlar', label: 'Kamu, başvuru & manuel ilan', icon: BriefcaseBusiness },
    { to: '/admin/yapilandirma', label: 'AI, Eşleştirme & Loglar', icon: Sliders },
  ]
  const jobLinks = [
    { to: '/admin/is-ilanlari/ilanlar', label: 'İlan Yönetimi', icon: ListChecks },
    { to: '/admin/is-ilanlari/kaynaklar', label: 'İlan Kaynakları', icon: Radio },
    { to: '/admin/is-ilanlari/gecmis', label: 'Veri Toplama Geçmişi', icon: History },
    { to: '/admin/is-ilanlari/entegrasyonlar', label: 'Entegrasyon Durumları', icon: Link2 },
    { to: '/admin/is-ilanlari/duplicate', label: 'Duplicate İlanlar', icon: Copy },
    { to: '/admin/is-ilanlari/sirketler', label: 'Şirket Yönetimi', icon: Building2 },
    { to: '/admin/is-ilanlari/kategoriler', label: 'İlan Kategorileri', icon: Tags },
    { to: '/admin/is-ilanlari/hatalar', label: 'Sistem Hata Kayıtları', icon: TriangleAlert },
    { to: '/admin/is-ilanlari/istatistikler', label: 'İlan İstatistikleri', icon: BarChart3 },
  ]
  return <div className="member-shell">
    <aside className={'member-sidebar ' + (menu ? 'expanded' : '')}>
      <div className="sidebar-brand">
        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}><ShieldCheck size={22} /> <strong>RoTam Admin</strong></span>
        <div className="inline-actions"><ThemeToggle /><button className="menu-toggle" onClick={() => setMenu(!menu)} aria-label="Menü">{menu ? <X /> : <Menu />}</button></div>
      </div>
      <div className="sidebar-content">
        <div className="sidebar-label">YÖNETİM</div>
        <nav className="member-nav" onClick={() => setMenu(false)}>{links.map(({ to, label, icon: Icon, end }) =>
          <NavLink end={end} key={to} to={to}><Icon size={19} /> {label}</NavLink>)}</nav>
        <div className="sidebar-label">İŞ İLANLARI YÖNETİMİ</div>
        <nav className="member-nav" onClick={() => setMenu(false)}>{jobLinks.map(({ to, label, icon: Icon }) =>
          <NavLink key={to} to={to}><Icon size={19} /> {label}</NavLink>)}</nav>
        <div className="sidebar-label">GEÇİŞ</div>
        <nav className="member-nav"><Link to="/panel">Üye paneline dön</Link></nav>
      </div>
    </aside>
    <main className="member-main"><Outlet /></main>
  </div>
}

export function AdminDashboardPage() {
  const stats = useQuery({ queryKey: ['admin', 'dashboard'], queryFn: () => api<DashboardStats>('/admin/dashboard'), retry: false })
  const usage = useQuery({ queryKey: ['admin', 'usage'], queryFn: () => api<{ period: string; byFeature: { feature: string; status: string; count: number }[] }>('/admin/usage'), retry: false })
  return <>
    <div className="member-heading"><div className="kicker">YÖNETİM PANELİ</div><h1>Sistem özeti</h1><p>Platform metrikleri ve güncel kullanım durumu.</p></div>
    {stats.isPending ? <div className="skeleton" /> : stats.isError ? <div className="error-box">{stats.error.message}</div> :
      <div className="dashboard-grid">
        {[
          ['Toplam kullanıcı', stats.data.users],
          ['Aktif abonelik', stats.data.activeSubscriptions],
          ['Aktif özel ilan', stats.data.activePrivateJobs],
          ['Aktif kamu ilanı', stats.data.activePublicJobs],
          ['Etkin kaynak', stats.data.enabledSources],
          ['Aylık AI çağrısı', stats.data.aiRequestsThisMonth],
          ['Başarısız ödeme', stats.data.failedPayments],
          ['Belirsiz WhatsApp', stats.data.uncertainWhatsApp],
        ].map(([label, val]) => <article className="dashboard-card" key={String(label)}>
          <small className="muted">{label}</small><h2>{val}</h2>
        </article>)}
      </div>}
    {usage.data && <section className="profile-form" style={{ marginTop: 18 }}>
      <h2><Activity size={18} /> Aylık AI kullanımı ({usage.data.period})</h2>
      {usage.data.byFeature.length === 0 ? <p className="muted">Bu dönem için kullanım kaydı yok.</p> :
        usage.data.byFeature.map((u, i) => <div className="history-row" key={i}><strong>{u.feature}</strong><span>{u.status}</span><span>{u.count}</span></div>)}
    </section>}
  </>
}

export function AdminUsersPage() {
  const client = useQueryClient()
  const [q, setQ] = useState('')
  const users = useQuery({ queryKey: ['admin', 'users', q], queryFn: () => api<{ items: AdminUser[]; total: number }>('/admin/users?q=' + encodeURIComponent(q)), retry: false })
  const toggleLock = useMutation({
    mutationFn: ({ id, locked }: { id: string; locked: boolean }) => api(`/admin/users/${id}/lockout`, { method: 'POST', body: JSON.stringify({ locked }) }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin', 'users'] }),
  })
  const toggleAdmin = useMutation({
    mutationFn: ({ id, isAdmin }: { id: string; isAdmin: boolean }) => api(`/admin/users/${id}/admin-role`, { method: 'POST', body: JSON.stringify({ isAdmin }) }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin', 'users'] }),
  })
  return <>
    <div className="member-heading"><div className="kicker">KULLANICILAR</div><h1>Kullanıcı yönetimi</h1></div>
    <div className="profile-form form-stack">
      <input placeholder="E-posta ile ara..." value={q} onChange={e => setQ(e.target.value)} />
      {(toggleLock.isError || toggleAdmin.isError) && <div className="error-box">{(toggleLock.error || toggleAdmin.error)?.message}</div>}
      {users.isPending ? <div className="skeleton small" /> : users.isError ? <div className="error-box">{users.error.message}</div> :
        users.data.items.map(u => <div className="history-row" key={u.id}>
          <strong>{u.email} {u.isAdmin && <span className="job-source">Admin</span>}</strong>
          <span>{u.emailConfirmed ? 'Doğrulandı' : 'Bekliyor'} · {u.memberships.map(m => `${m.plan}, ${new Date(m.endDate).toLocaleDateString('tr-TR')} tarihine kadar`).join(' · ') || 'Üyelik yok'}</span>
          <div className="inline-actions">
            {!u.isSelf && <><button className="button secondary" disabled={toggleAdmin.isPending || !u.emailConfirmed} onClick={() => toggleAdmin.mutate({ id: u.id, isAdmin: !u.isAdmin })}>
              <ShieldCheck size={15} /> {u.isAdmin ? 'Admin al' : 'Admin yap'}
            </button>
            <button className="button secondary" disabled={toggleLock.isPending} onClick={() => toggleLock.mutate({ id: u.id, locked: !u.locked })}>
              <Lock size={15} /> {u.locked ? 'Kilidi kaldır' : 'Kilitle'}
            </button></>}
            <MembershipControl userId={u.id} email={u.email} confirmed={u.emailConfirmed} memberships={u.memberships} />
          </div>
        </div>)}
    </div>
  </>
}

export function AdminPlansPage() {
  const client = useQueryClient()
  const plans = useQuery({ queryKey: ['admin', 'plans'], queryFn: () => api<AdminPlan[]>('/admin/plans'), retry: false })
  const subs = useQuery({ queryKey: ['admin', 'subscriptions'], queryFn: () => api<{ id: string; email: string; PlanName?: string; planName?: string; status: string; endDate: string }[]>('/admin/subscriptions'), retry: false })
  const [planId, setPlanId] = useState('')
  const [period, setPeriod] = useState('monthly')
  const [amount, setAmount] = useState('299')
  const [priceDrafts, setPriceDrafts] = useState<Record<string, string>>({})

  const addPrice = useMutation({
    mutationFn: () => api(`/admin/plans/${planId}/prices`, { method: 'POST', body: JSON.stringify({ period, amount: Number(amount), currency: 'TRY', isActive: true }) }),
    onSuccess: () => { client.invalidateQueries({ queryKey: ['admin', 'plans'] }); client.invalidateQueries({ queryKey: ['plans'] }) },
  })
  const updatePrice = useMutation({
    mutationFn: ({ id, val, active }: { id: string; val: number; active: boolean }) =>
      api(`/admin/prices/${id}`, { method: 'PUT', body: JSON.stringify({ amount: val, currency: 'TRY', isActive: active }) }),
    onSuccess: () => { client.invalidateQueries({ queryKey: ['admin', 'plans'] }); client.invalidateQueries({ queryKey: ['plans'] }) },
  })

  return <>
    <div className="member-heading"><div className="kicker">ABONELİK VE FİYATLAR</div><h1>Paket ve fiyat yönetimi</h1>
      <p>Paket fiyatlarını kod değişikliği olmadan yönetim panelinden belirleyin.</p></div>
    {plans.isPending ? <div className="skeleton" /> : plans.isError ? <div className="error-box">{plans.error.message}</div> :
      <div className="form-stack">
        {plans.data.map(p => <article className="dashboard-card" key={p.id}>
          <h2>{p.name} ({p.code})</h2>
          {p.prices.length === 0 ? <p className="muted">Fiyat tanımlanmadı.</p> : p.prices.map(pr => {
            const draftVal = priceDrafts[pr.id] ?? String(pr.amount)
            return <div className="history-row" key={pr.id}>
              <strong>{pr.period === 'yearly' ? 'Yıllık' : pr.period === 'one_time' ? 'Tek seferlik (30 gün)' : 'Aylık'} ({pr.isActive ? 'Aktif' : 'Pasif'})</strong>
              <div className="inline-actions">
                <input type="number" min="1" step="0.01" style={{ width: 110 }} value={draftVal}
                  onChange={e => setPriceDrafts(d => ({ ...d, [pr.id]: e.target.value }))} />
                <span>{pr.currency}</span>
                <button className="button secondary" disabled={updatePrice.isPending || !Number(draftVal)}
                  onClick={() => updatePrice.mutate({ id: pr.id, val: Number(draftVal), active: pr.isActive })}>Tutarı güncelle</button>
              </div>
              <button className="button secondary" disabled={updatePrice.isPending} onClick={() => updatePrice.mutate({ id: pr.id, val: pr.amount, active: !pr.isActive })}>
                {pr.isActive ? 'Pasifleştir' : 'Etkinleştir'}
              </button>
            </div>
          })}
          <PlanFeatures planId={p.id} features={p.features} />
        </article>)}
        {updatePrice.isError && <div className="error-box">{updatePrice.error.message}</div>}
        <section className="profile-form form-stack">
          <h3><Plus size={17} /> Yeni dönem fiyatı ekle</h3>
          <div className="form-grid">
            <label>Paket<select value={planId} onChange={e => setPlanId(e.target.value)}><option value="">Seçiniz</option>
              {plans.data.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
            <label>Dönem<select value={period} onChange={e => setPeriod(e.target.value)}><option value="monthly">Aylık</option><option value="yearly">Yıllık</option><option value="one_time">Tek seferlik (30 gün)</option></select></label>
            <label>Tutar (TRY)<input type="number" min="1" step="0.01" value={amount} onChange={e => setAmount(e.target.value)} /></label>
          </div>
          {addPrice.isError && <div className="error-box">{addPrice.error.message}</div>}
          <button className="button primary" disabled={!planId || addPrice.isPending} onClick={() => addPrice.mutate()}>Fiyat ekle</button>
        </section>
      </div>}
    {subs.data && <section className="profile-form" style={{ marginTop: 18 }}>
      <h2>Son abonelikler</h2>
      {subs.data.map(s => <div className="history-row" key={s.id}><strong>{s.email}</strong><span>{s.planName || s.PlanName} · {s.status}</span><span>{new Date(s.endDate).toLocaleDateString('tr-TR')}</span></div>)}
    </section>}
  </>
}

export function AdminJobsPage() {
  const client = useQueryClient()
  const sources = useQuery({ queryKey: ['admin', 'sources'], queryFn: () => api<JobSource[]>('/admin/sources'), retry: false })
  const jobs = useQuery({ queryKey: ['admin', 'jobs'], queryFn: () => api<{ id: string; title: string; company: string; isActive: boolean }[]>('/admin/jobs'), retry: false })
  const pubJobs = useQuery({ queryKey: ['admin', 'public-jobs'], queryFn: () => api<{ id: string; title: string; institution: string; isActive: boolean }[]>('/admin/public-jobs'), retry: false })

  const stats = useQuery({ queryKey: ['admin', 'job-stats'], queryFn: () => api<{ hubConfigured: boolean }>('/admin/job-stats'), retry: false })
  const hubConfigured = stats.data?.hubConfigured === true

  const [code, setCode] = useState('')
  const [name, setName] = useState('')
  const [host, setHost] = useState('')
  const [feedUrl, setFeedUrl] = useState('')
  const [targetKind, setTargetKind] = useState<'Private' | 'Public'>('Private')
  const [mode, setMode] = useState<'Manual' | 'AuthorizedApi'>('AuthorizedApi')

  const createSource = useMutation({
    mutationFn: () => api('/admin/sources', { method: 'POST', body: JSON.stringify({ code, name, allowedHost: host, feedUrl: feedUrl || null, targetKind, mode, isEnabled: true }) }),
    onSuccess: () => { setCode(''); setName(''); setHost(''); setFeedUrl(''); client.invalidateQueries({ queryKey: ['admin', 'sources'] }) },
  })
  const toggleSource = useMutation({
    mutationFn: ({ id, enabled }: { id: string; enabled: boolean }) => api(`/admin/sources/${id}/enabled?enabled=${enabled}`, { method: 'PATCH' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin', 'sources'] }),
  })
  const syncSource = useMutation({
    mutationFn: (id: string) => api(`/admin/sources/${id}/sync`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['admin', 'sources'] }),
  })
  const syncAll = useMutation({
    mutationFn: () => api<{ queued: number }>('/admin/sources/sync-all', { method: 'POST' }),
    onSuccess: () => {
      client.invalidateQueries({ queryKey: ['admin', 'sources'] })
      client.invalidateQueries({ queryKey: ['admin', 'jobs'] })
    },
  })
  const toggleJob = useMutation({
    mutationFn: ({ kind, id, isActive }: { kind: 'jobs' | 'public-jobs'; id: string; isActive: boolean }) =>
      api(`/admin/${kind}/${id}/active`, { method: 'PATCH', body: JSON.stringify({ isActive }) }),
    onSuccess: (_, v) => client.invalidateQueries({ queryKey: ['admin', v.kind] }),
  })

  const [jobSourceId, setJobSourceId] = useState('')
  const [jobExternalId, setJobExternalId] = useState('')
  const [jobTitle, setJobTitle] = useState('')
  const [jobCompany, setJobCompany] = useState('')
  const [jobLocation, setJobLocation] = useState('')
  const [jobUrl, setJobUrl] = useState('')
  const [jobDesc, setJobDesc] = useState('')
  const addManualJob = useMutation({
    mutationFn: () => api('/admin/jobs', {
      method: 'POST',
      body: JSON.stringify({
        sourceId: jobSourceId, externalId: jobExternalId, title: jobTitle, company: jobCompany,
        description: jobDesc, location: jobLocation, salaryRange: null, employmentType: 'Tam zamanlı',
        workModel: 'Hibrit', experienceLevel: null, requiredSkills: [], preferredSkills: [],
        originalUrl: jobUrl, publishedAt: new Date().toISOString(), applicationDeadline: null,
        lastVerifiedAt: new Date().toISOString(), isActive: true,
      }),
    }),
    onSuccess: () => {
      setJobExternalId(''); setJobTitle(''); setJobCompany(''); setJobLocation(''); setJobUrl(''); setJobDesc('')
      client.invalidateQueries({ queryKey: ['admin', 'jobs'] })
    },
  })

  const [pubSourceId, setPubSourceId] = useState('')
  const [pubExternalId, setPubExternalId] = useState('')
  const [pubInstitution, setPubInstitution] = useState('')
  const [pubTitle, setPubTitle] = useState('')
  const [pubCity, setPubCity] = useState('')
  const [pubScoreType, setPubScoreType] = useState('P3')
  const [pubMinScore, setPubMinScore] = useState('70')
  const [pubUrl, setPubUrl] = useState('')
  const [pubDeadlineDays, setPubDeadlineDays] = useState('14')
  const addManualPublicJob = useMutation({
    mutationFn: () => {
      const now = Date.now()
      const days = Math.max(1, Number(pubDeadlineDays) || 14)
      return api('/admin/public-jobs', {
        method: 'POST',
        body: JSON.stringify({
          sourceId: pubSourceId, externalId: pubExternalId, institution: pubInstitution,
          title: pubTitle, quota: 1, city: pubCity, district: null, educationLevel: 'Bachelor',
          department: null, scoreType: pubScoreType || null, examYear: new Date().getFullYear(),
          minimumScore: pubMinScore ? Number(pubMinScore) : null, historicalBaseScore: null,
          qualificationCodes: [], specialConditions: [], requirementsVerified: true,
          startDate: new Date(now).toISOString(),
          applicationDeadline: new Date(now + days * 86400000).toISOString(),
          originalUrl: pubUrl, lastVerifiedAt: new Date(now).toISOString(), isActive: true,
        }),
      })
    },
    onSuccess: () => {
      setPubExternalId(''); setPubInstitution(''); setPubTitle(''); setPubCity(''); setPubUrl('')
      client.invalidateQueries({ queryKey: ['admin', 'public-jobs'] })
    },
  })

  return <>
    <div className="member-heading"><div className="kicker">KAYNAKLAR VE İLANLAR</div><h1>İlan ve kaynak yönetimi</h1></div>
    <div className="form-stack">
      <JobSubmissions />
      <section className="profile-form form-stack">
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
          <h2><Database size={18} /> İlan kaynakları</h2>
          <button className="button secondary" disabled={syncAll.isPending} onClick={() => syncAll.mutate()}>
            <RefreshCw size={15} /> Tüm etkin kaynakları şimdi çek
          </button>
        </div>
        {syncAll.isSuccess && <div className="success-box"><CheckCircle2 size={17} /> {syncAll.data.queued} etkin kaynak senkronizasyon kuyruğuna alındı.</div>}
        {syncSource.isSuccess && <div className="success-box"><CheckCircle2 size={17} /> Kaynak senkronizasyon kuyruğuna alındı.</div>}
        {hubConfigured && <p className="muted">Özel sektör kaynakları ilan servisinden yönetiliyor. <Link className="text-link" to="/admin/is-ilanlari/kaynaklar">İlan Kaynakları</Link></p>}
        {toggleSource.isError && <div className="error-box" role="alert">{toggleSource.error.message}</div>}
        {sources.data?.filter(s => !(hubConfigured && s.hubManaged)).map(s => <div className="history-row" key={s.id}>
          <strong>{s.name} ({s.code})</strong>
          <span>{s.allowedHost} · {s.targetKind} · {s.mode} · {s.lastSyncStatus || 'Beklemede'}</span>
          <div className="inline-actions">
            {partnerSources.includes(s.code) && !s.isEnabled ? <span className="muted">Resmî API izni gerekli</span> : <>
            <button className="button secondary" onClick={() => toggleSource.mutate({ id: s.id, enabled: !s.isEnabled })}>{s.isEnabled ? 'Kapat' : 'Aç'}</button>
            {s.mode === 'AuthorizedApi' && <button className="button secondary" onClick={() => syncSource.mutate(s.id)}><RefreshCw size={15} /> Eşitle</button>}</>}
          </div>
        </div>)}
        <div className="form-grid">
          <label>Kod (a-z0-9-)<input value={code} onChange={e => setCode(e.target.value)} /></label>
          <label>Kaynak adı<input value={name} onChange={e => setName(e.target.value)} /></label>
          <label>İzinli alan adı<input placeholder="www.resmigazete.gov.tr" value={host} onChange={e => setHost(e.target.value)} /></label>
          <label>Besleme / API URL (HTTPS)<input placeholder="https://.../rss.xml" value={feedUrl} onChange={e => setFeedUrl(e.target.value)} /></label>
          <label>İlan türü<select value={targetKind} onChange={e => setTargetKind(e.target.value as 'Private' | 'Public')}><option value="Private">Özel sektör</option><option value="Public">Kamu / KPSS</option></select></label>
          <label>Mod<select value={mode} onChange={e => setMode(e.target.value as 'Manual' | 'AuthorizedApi')}><option value="AuthorizedApi">Otomatik (API / RSS)</option><option value="Manual">Manuel</option></select></label>
        </div>
        {createSource.isError && <div className="error-box">{createSource.error.message}</div>}
        {syncSource.isError && <div className="error-box">{syncSource.error.message}</div>}
        <button className="button primary" disabled={!code || !name || !host || createSource.isPending} onClick={() => createSource.mutate()}>Kaynak ekle</button>
      </section>
      <section className="profile-form form-stack">
        <h2><Plus size={18} /> Manuel özel sektör ilanı ekle</h2>
        <div className="form-grid">
          <label>Manuel kaynak<select value={jobSourceId} onChange={e => setJobSourceId(e.target.value)}><option value="">Seçiniz</option>
            {sources.data?.filter(s => s.mode === 'Manual').map(s => <option key={s.id} value={s.id}>{s.name} ({s.allowedHost})</option>)}</select></label>
          <label>Dış kimlik (ExternalId)<input value={jobExternalId} onChange={e => setJobExternalId(e.target.value)} /></label>
          <label>İlan başlığı<input value={jobTitle} onChange={e => setJobTitle(e.target.value)} /></label>
          <label>Şirket<input value={jobCompany} onChange={e => setJobCompany(e.target.value)} /></label>
          <label>Konum<input value={jobLocation} onChange={e => setJobLocation(e.target.value)} /></label>
          <label>Orijinal HTTPS bağlantı<input placeholder="https://..." value={jobUrl} onChange={e => setJobUrl(e.target.value)} /></label>
          <label className="wide">Açıklama<textarea rows={2} value={jobDesc} onChange={e => setJobDesc(e.target.value)} /></label>
        </div>
        {addManualJob.isError && <div className="error-box">{addManualJob.error.message}</div>}
        <button className="button primary" disabled={!jobSourceId || !jobExternalId || !jobTitle || !jobCompany || !jobLocation || !jobUrl || !jobDesc || addManualJob.isPending} onClick={() => addManualJob.mutate()}>İlanı kaydet</button>
      </section>
      <section className="profile-form form-stack">
        <h2><Plus size={18} /> Manuel kamu / KPSS ilanı ekle</h2>
        <div className="form-grid">
          <label>Manuel kaynak<select value={pubSourceId} onChange={e => setPubSourceId(e.target.value)}><option value="">Seçiniz</option>
            {sources.data?.filter(s => s.mode === 'Manual').map(s => <option key={s.id} value={s.id}>{s.name} ({s.allowedHost})</option>)}</select></label>
          <label>Dış kimlik (ExternalId)<input value={pubExternalId} onChange={e => setPubExternalId(e.target.value)} /></label>
          <label>Kurum adı<input value={pubInstitution} onChange={e => setPubInstitution(e.target.value)} /></label>
          <label>Kadro unvanı<input value={pubTitle} onChange={e => setPubTitle(e.target.value)} /></label>
          <label>Şehir<input value={pubCity} onChange={e => setPubCity(e.target.value)} /></label>
          <label>KPSS puan türü<input value={pubScoreType} onChange={e => setPubScoreType(e.target.value)} /></label>
          <label>Minimum puan<input type="number" min="0" max="100" step="0.01" value={pubMinScore} onChange={e => setPubMinScore(e.target.value)} /></label>
          <label>Başvuru süresi (gün)<input type="number" min="1" max="365" value={pubDeadlineDays} onChange={e => setPubDeadlineDays(e.target.value)} /></label>
          <label className="wide">Resmi HTTPS duyuru bağlantısı<input placeholder="https://..." value={pubUrl} onChange={e => setPubUrl(e.target.value)} /></label>
        </div>
        {addManualPublicJob.isError && <div className="error-box">{addManualPublicJob.error.message}</div>}
        <button className="button primary" disabled={!pubSourceId || !pubExternalId || !pubInstitution || !pubTitle || !pubCity || !pubUrl || addManualPublicJob.isPending} onClick={() => addManualPublicJob.mutate()}>Kamu ilanını kaydet</button>
      </section>
      <section className="profile-form"><h2>Özel sektör ilanları (Son 20)</h2>
        {jobs.data?.map(j => <div className="history-row" key={j.id}><strong>{j.title}</strong><span>{j.company}</span>
          <button className="button secondary" disabled={toggleJob.isPending} onClick={() => toggleJob.mutate({ kind: 'jobs', id: j.id, isActive: !j.isActive })}>{j.isActive ? 'Pasifleştir' : 'Aktifleştir'}</button>
        </div>)}
      </section>
      <section className="profile-form"><h2>Kamu ilanları (Son 20)</h2>
        {pubJobs.data?.map(j => <div className="history-row" key={j.id}><strong>{j.title}</strong><span>{j.institution}</span>
          <button className="button secondary" disabled={toggleJob.isPending} onClick={() => toggleJob.mutate({ kind: 'public-jobs', id: j.id, isActive: !j.isActive })}>{j.isActive ? 'Pasifleştir' : 'Aktifleştir'}</button>
        </div>)}
      </section>
    </div>
  </>
}

export function AdminConfigAndLogsPage() {
  const client = useQueryClient()
  const matching = useQuery({ queryKey: ['admin', 'matching'], queryFn: () => api<MatchingConfig>('/admin/matching'), retry: false })
  const ai = useQuery({ queryKey: ['admin', 'ai-config'], queryFn: () => api<AiConfig>('/admin/ai-config'), retry: false })
  const logs = useQuery({ queryKey: ['admin', 'audit-logs'], queryFn: () => api<{ id: string; action: string; targetType: string; summary: string; createdAt: string }[]>('/admin/audit-logs'), retry: false })
  const sysLogs = useQuery({ queryKey: ['admin', 'system-logs'], queryFn: () => api<{ category: string; id: string; detail: string; createdAt: string }[]>('/admin/system-logs'), retry: false })

  const [weights, setWeights] = useState<MatchingConfig | null>(null)
  const [limit, setLimit] = useState('')
  const [notifTitle, setNotifTitle] = useState('')
  const [notifBody, setNotifBody] = useState('')

  const saveWeights = useMutation({
    mutationFn: (w: MatchingConfig) => api('/admin/matching', { method: 'PUT', body: JSON.stringify(w) }),
    onSuccess: () => { setWeights(null); client.invalidateQueries({ queryKey: ['admin', 'matching'] }) },
  })
  const saveAi = useMutation({
    mutationFn: () => api('/admin/ai-config', { method: 'PUT', body: JSON.stringify({ monthlyRequestLimit: Number(limit) }) }),
    onSuccess: () => { setLimit(''); client.invalidateQueries({ queryKey: ['admin', 'ai-config'] }) },
  })
  const broadcast = useMutation({
    mutationFn: () => api<{ sent: number }>('/admin/notifications', { method: 'POST', body: JSON.stringify({ userId: null, title: notifTitle, body: notifBody }) }),
    onSuccess: () => { setNotifTitle(''); setNotifBody('') },
  })

  const w = weights ?? matching.data
  return <>
    <div className="member-heading"><div className="kicker">YAPILANDIRMA</div><h1>AI, eşleştirme ve günlükler</h1></div>
    <div className="form-stack">
      {w && <section className="profile-form form-stack">
        <h2>Eşleştirme ağırlıkları (Sürüm {w.version} · Toplam 100)</h2>
        <div className="form-grid">
          {([['skills', 'Beceriler'], ['experience', 'Deneyim'], ['description', 'İş tanımı'], ['location', 'Konum'], ['sector', 'Sektör'], ['expectations', 'Beklentiler']] as const)
            .map(([k, lbl]) => <label key={k}>{lbl}<input type="number" min="0" max="100" value={w[k]}
              onChange={e => setWeights({ ...w, [k]: Number(e.target.value) })} /></label>)}
        </div>
        {saveWeights.isError && <div className="error-box">{saveWeights.error.message}</div>}
        <button className="button primary" disabled={saveWeights.isPending} onClick={() => saveWeights.mutate(w)}>Ağırlıkları kaydet</button>
      </section>}

      {ai.data && <section className="profile-form form-stack">
        <h2>AI yapılandırması</h2>
        <p>Sağlayıcı: {ai.data.providerName} · Durum: {ai.data.configured ? 'Etkin' : 'Yapılandırılmadı'} · Model: {ai.data.model || 'Yok'}</p>
        <label>Aylık çağrı üst sınırı<input type="number" min="1" max="10000" value={limit || ai.data.monthlyRequestLimit} onChange={e => setLimit(e.target.value)} /></label>
        <button className="button secondary" disabled={!limit || saveAi.isPending} onClick={() => saveAi.mutate()}>Limiti güncelle</button>
      </section>}

      <section className="profile-form form-stack">
        <h2><Bell size={18} /> Duyuru bildirimi gönder</h2>
        <label>Başlık<input maxLength={150} value={notifTitle} onChange={e => setNotifTitle(e.target.value)} /></label>
        <label>İçerik<textarea rows={2} maxLength={500} value={notifBody} onChange={e => setNotifBody(e.target.value)} /></label>
        {broadcast.isSuccess && <div className="success-box"><CheckCircle2 size={17} /> {broadcast.data.sent} aktif üyeye gönderildi.</div>}
        <button className="button primary" disabled={!notifTitle || !notifBody || broadcast.isPending} onClick={() => broadcast.mutate()}>Aktif üyelere gönder</button>
      </section>

      <section className="profile-form"><h2>Denetim kayıtları (Audit Logs)</h2>
        {logs.data?.map(l => <div className="history-row" key={l.id}><strong>{l.action}</strong><span>{l.summary}</span><span>{new Date(l.createdAt).toLocaleString('tr-TR')}</span></div>)}
      </section>
      <section className="profile-form"><h2>Sistem hata özeti</h2>
        {sysLogs.data?.map(l => <div className="history-row" key={l.id}><strong>{l.category}</strong><span>{l.detail}</span><span>{new Date(l.createdAt).toLocaleString('tr-TR')}</span></div>)}
      </section>
    </div>
  </>
}
