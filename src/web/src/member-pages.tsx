import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { ArrowRight, Bookmark, CheckCircle2, ChevronRight, ClipboardList, CreditCard, LayoutDashboard, LogOut, Map, Receipt, BellRing, Settings, Settings2, ShieldCheck, UserRound, Compass, Menu, X, GraduationCap, BriefcaseBusiness, FileText, Target, Sparkles, MessageCircle, Bell } from 'lucide-react'
import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { api, ApiError, type AccountSummary, type Profile, type Subscription } from './api'
import { useAuth, useMembership } from './auth'
import { Brand, ThemeToggle } from './components'
import { employmentTypes, workModels } from './features/jobs/filters'
import type { Draft } from './intelligence-pages'
import { MemberBenefits } from './membership'
import { PlansLink, useSalesOpen } from './sales'

async function getProfile() {
  try { return await api<Profile>('/me/profile') }
  catch (e) { if (e instanceof ApiError && e.status === 404) return null; throw e }
}
const profileKey = ['me', 'profile']
const subscriptionKey = ['me', 'subscription']
function useProfile() { return useQuery({ queryKey: profileKey, queryFn: getProfile }) }
function useSubscriptions() {
  return useQuery({ queryKey: subscriptionKey, queryFn: () => api<Subscription[]>('/me/subscription') })
}
/** Bağlı servisi olmayan özellikler menüde yer almaz. */
function useAvailable() {
  const features = useQuery({ queryKey: ['features'], queryFn: () => api<{ code: string; available?: boolean }[]>('/features') })
  return (...codes: string[]) => features.data ? codes.some(c => features.data.some(f => f.code === c && f.available !== false)) : features.isError
}
function currentSubscription(items: Subscription[] = []) {
  const now = Date.now()
  return items.find(s => ['Active', 'Cancelled'].includes(s.status) && Date.parse(s.startDate) <= now && now < Date.parse(s.endDate))
}
export function MemberLayout() {
  const { logout } = useAuth()
  const navigate = useNavigate()
  const [menu, setMenu] = useState(false)
  const account = useQuery({ queryKey: ['me', 'account'], queryFn: () => api<AccountSummary>('/me/account'), retry: false })
  const salesOpen = useSalesOpen(), available = useAvailable()
  const links = [
    { to: '/panel', label: 'Genel bakış', icon: LayoutDashboard, end: true },
    { to: '/panel/profil', label: 'Kariyer profilim', icon: UserRound },
    { to: '/panel/abonelik', label: 'Üyeliğim', icon: CreditCard },
    { to: '/panel/faturalar', label: 'Fatura geçmişi', icon: Receipt, hidden: !salesOpen },
    { to: '/panel/kpss', label: 'KPSS profilim', icon: GraduationCap },
    { to: '/panel/cv', label: 'CV ve analiz', icon: FileText, hidden: !available('cv_analysis') },
    { to: '/panel/eslesmeler', label: 'İş eşleşmelerim', icon: Target },
    { to: '/panel/kayitli-ilanlar', label: 'Favori ilanlar', icon: Bookmark },
    { to: '/panel/kayitli-aramalar', label: 'Kayıtlı aramalar', icon: BellRing },
    { to: '/panel/basvurular', label: 'Başvurularım', icon: ClipboardList },
    { to: '/panel/gelisim', label: 'Yol haritası & Mülakat', icon: Map, hidden: !available('roadmap', 'interview', 'career_report') },
    { to: '/panel/ai', label: 'AI kariyer asistanı', icon: Sparkles, hidden: !available('ai_chat') },
    { to: '/panel/whatsapp', label: 'WhatsApp', icon: MessageCircle, hidden: !available('whatsapp') },
    { to: '/panel/bildirimler', label: 'Bildirimler', icon: Bell },
    { to: '/panel/ayarlar', label: 'Hesap ve KVKK', icon: Settings },
  ]
  async function signOut() {
    try { await logout() } catch { /* Yerel oturum her durumda temizlenir. */ }
    navigate('/', { replace: true })
  }
  return <div className="member-shell">
    <aside className={'member-sidebar ' + (menu ? 'expanded' : '')}>
      <div className="sidebar-brand"><Brand /><div className="inline-actions"><ThemeToggle /><button className="menu-toggle" onClick={() => setMenu(!menu)} aria-label="Gezinmeyi aç veya kapat">{menu ? <X /> : <Menu />}</button></div></div>
      <div className="sidebar-content">
        <div className="sidebar-label">ÇALIŞMA ALANI</div>
        <nav className="member-nav" onClick={() => setMenu(false)}>{links.filter(l => !l.hidden).map(({ to, label, icon: Icon, end }) =>
          <NavLink end={end} key={to} to={to}><Icon size={20} /> {label}</NavLink>)}
          {account.data?.roles.includes('Admin') && <NavLink to="/admin"><ShieldCheck size={20} /> Yönetim paneli</NavLink>}</nav>
        <div className="sidebar-label">KEŞFET</div>
        <nav className="member-nav"><Link to="/ilanlar"><BriefcaseBusiness size={20} /> İlan keşfi</Link>{salesOpen && <Link to="/paketler"><Settings2 size={20} /> Paketler</Link>}<Link to="/"><Compass size={20} /> Ana sayfa</Link></nav>
        <button className="signout" onClick={signOut}><LogOut size={19} /> Çıkış yap</button>
      </div>
    </aside>
    <main className="member-main"><Outlet /></main>
  </div>
}
function LoadError({ retry }: { retry: () => void }) {
  return <div className="notice"><p>Sunucu yanıtı şu anda alınamadı. Bağlantıyı veya sunucu durumunu kontrol edip tekrar deneyin.</p><button className="button secondary" onClick={retry}>Tekrar dene</button></div>
}
export function Dashboard() {
  const profile = useProfile(), subscriptions = useSubscriptions()
  const { isPaidMember, isCheckingMembership, account } = useMembership()
  const notifications = useQuery({ queryKey: ['notifications', 1], queryFn: () => api<{ id: string; readAt: string | null }[]>('/me/notifications?page=1') })
  const hasAi = useAvailable()('ai_chat')
  const current = currentSubscription(subscriptions.data)
  const unreadCount = notifications.data?.filter(n => !n.readAt).length ?? 0
  const showFallback = !isPaidMember && !isCheckingMembership && (profile.isError || subscriptions.isError)
  return <>
    <div className="member-heading"><div className="kicker">ÖZET</div><h1>{profile.data?.fullName ? 'Merhaba, ' + profile.data.fullName : 'Kariyer özetin'}</h1><p>Profilini, üyelik durumunu ve kayıtlı başvurularını buradan takip edebilirsin.</p></div>
    <div className="member-banner"><span className="banner-icon"><Compass size={28} /></span><div><h2>Profil bilgilerini güncel tut</h2><p>Beceri, deneyim ve şehir tercihlerini doldurarak ilan eşleşmelerini iyileştir.</p></div><Link className="button primary" to="/panel/profil">Profili düzenle <ArrowRight size={17} /></Link></div>
    <div className="dashboard-grid">
      <article className="dashboard-card"><span className="feature-icon blue"><UserRound size={23} /></span><h2>Kariyer profilim</h2>
        {profile.isPending ? <div className="skeleton small" /> : profile.isError && !showFallback ? <LoadError retry={profile.refetch} /> :
          <><p>{profile.data ? `${profile.data.city || 'Şehir belirtilmedi'} · ${profile.data.experienceMonths ?? 0} ay deneyim` : 'Henüz bir kariyer profili oluşturmadın.'}</p><Link className="text-link" to="/panel/profil">Profili aç <ChevronRight size={17} /></Link></>}
      </article>
      <article className="dashboard-card"><span className="feature-icon teal"><CreditCard size={23} /></span><h2>Üyelik durumum</h2>
        {subscriptions.isPending ? <div className="skeleton small" /> : subscriptions.isError && !showFallback ? <LoadError retry={subscriptions.refetch} /> :
          <><p>{account?.activePlan ? `${account.activePlan.name} · Bitiş ${new Date(account.activePlan.endDate).toLocaleDateString('tr-TR')}` : current ? 'Aktif üyeliğin bulunuyor.' : account?.freeMembership ? 'Ücretsiz üyesin. İlanlar ve kişisel araçlar açık.' : 'Şu anda aktif bir üyeliğin bulunmuyor.'}</p><Link className="text-link" to="/panel/abonelik">Üyeliğimi gör <ChevronRight size={17} /></Link></>}
      </article>
      <article className="dashboard-card"><span className="feature-icon blue"><Bookmark size={23} /></span><h2>Takip ve başvurular</h2>
        <p>Kayıtlı ilanlarını ve başvuru aşamalarını tek listeden yönet.</p>
        <div className="inline-actions"><Link className="text-link" to="/panel/kayitli-ilanlar">Kayıtlı ilanlar</Link><Link className="text-link" to="/panel/basvurular">Başvurularım</Link></div>
      </article>
      <article className="dashboard-card"><span className="feature-icon teal"><Bell size={23} /></span><h2>{hasAi ? 'Bildirimler & RoTam AI' : 'Bildirimler'}</h2>
        <p>{unreadCount > 0 ? `${unreadCount} okunmamış ilanın veya duyurun var.` : 'Okunmamış bildirimin yok.'}</p>
        <div className="inline-actions"><Link className="text-link" to="/panel/bildirimler">Bildirimler</Link>{hasAi && <Link className="text-link" to="/panel/ai">RoTam AI</Link>}</div>
      </article>
    </div>
    <div className="notice subdued"><strong>İlan keşfi</strong><p>Kamu ve özel sektör ilanlarını kaynaklarıyla incele.</p><Link className="text-link" to="/ilanlar">İlanlara git <ArrowRight size={16} /></Link></div>
  </>
}

const optionalNumber = z.string().refine(v => v === '' || /^\d+(\.\d+)?$/.test(v), 'Geçerli bir sayı girin.')
const schema = z.object({
  fullName: z.string().trim().min(1, 'Ad soyad gereklidir.').max(150),
  city: z.string().max(4000), phone: z.string().max(4000), educationLevel: z.string().max(4000),
  university: z.string().max(4000), department: z.string().max(4000), graduationYear: optionalNumber,
  experienceMonths: optionalNumber, salaryExpectation: optionalNumber, careerGoal: z.string().max(4000),
  workPreference: z.string().max(4000), skills: z.string().max(4000), languages: z.string().max(4000), workHistory: z.string().max(4000), sectorExperience: z.string().max(4000),
  occupation: z.string().max(4000), certifications: z.string().max(4000), employmentPreference: z.string().max(4000), preferredSectors: z.string().max(4000),
}).superRefine((v, ctx) => {
  if (v.graduationYear && (!Number.isInteger(+v.graduationYear) || +v.graduationYear < 1950 || +v.graduationYear > new Date().getFullYear() + 10))
    ctx.addIssue({ code: 'custom', path: ['graduationYear'], message: 'Geçerli bir mezuniyet yılı girin.' })
  if (v.experienceMonths && (!Number.isInteger(+v.experienceMonths) || +v.experienceMonths > 1200))
    ctx.addIssue({ code: 'custom', path: ['experienceMonths'], message: 'Deneyim 0–1200 ay arasında olmalıdır.' })
})
type ProfileForm = z.infer<typeof schema>
const empty: ProfileForm = { fullName: '', city: '', phone: '', educationLevel: '', university: '', department: '',
  graduationYear: '', experienceMonths: '', salaryExpectation: '', careerGoal: '', workPreference: '', skills: '', languages: '', workHistory: '', sectorExperience: '',
  occupation: '', certifications: '', employmentPreference: '', preferredSectors: '' }
function toForm(p: Profile | null): ProfileForm {
  if (!p) return empty
  return Object.fromEntries(Object.keys(empty).map(k => [k, String(p[k as keyof Profile] ?? '')])) as ProfileForm
}
export function ProfilePage() {
  const profile = useProfile(), query = useQueryClient()
  const [saved, setSaved] = useState(false)
  const [imported, setImported] = useState(false)
  const form = useForm<ProfileForm>({ resolver: zodResolver(schema), defaultValues: empty })
  useEffect(() => {
    if (!profile.isSuccess) return
    form.reset(toForm(profile.data))
    const draft = query.getQueryData<Draft>(['profile-import'])
    if (draft) {
      if (draft.skills.length) form.setValue('skills', draft.skills.join(', '))
      if (draft.experienceMonths !== null) form.setValue('experienceMonths', String(draft.experienceMonths))
      if (draft.goals.length) form.setValue('careerGoal', draft.goals.join('\n'))
      query.removeQueries({ queryKey: ['profile-import'] })
      setImported(true)
    }
  }, [profile.isSuccess, profile.data, form.reset, form.setValue, query])
  const mutation = useMutation({
    mutationFn: (data: ProfileForm) => {
      const payload = Object.fromEntries(Object.entries(data).map(([k, v]) => [k, v.trim() || null]))
      for (const k of ['graduationYear', 'experienceMonths', 'salaryExpectation']) if (payload[k] !== null) payload[k] = String(Number(payload[k]))
      const body = { ...payload, graduationYear: data.graduationYear ? Number(data.graduationYear) : null,
        experienceMonths: data.experienceMonths ? Number(data.experienceMonths) : null,
        salaryExpectation: data.salaryExpectation ? Number(data.salaryExpectation) : null,
        // Bu alanlarda null "değiştirme", boş metin "sil" demektir.
        ...Object.fromEntries((['occupation', 'certifications', 'employmentPreference', 'preferredSectors'] as const).map(k => [k, data[k].trim()])) }
      return api<Profile>('/me/profile', { method: 'PUT', body: JSON.stringify(body) })
    },
    onSuccess: data => { query.setQueryData(profileKey, data); setSaved(true) },
  })
  const fields: { key: keyof ProfileForm; label: string; type?: string; wide?: boolean; options?: string[] }[] = [
    { key: 'fullName', label: 'Ad soyad' }, { key: 'occupation', label: 'Meslek / hedef pozisyon' }, { key: 'city', label: 'Şehir' }, { key: 'phone', label: 'Telefon', type: 'tel' },
    { key: 'educationLevel', label: 'Eğitim düzeyi' }, { key: 'university', label: 'Üniversite' }, { key: 'department', label: 'Bölüm' },
    { key: 'graduationYear', label: 'Mezuniyet yılı', type: 'number' }, { key: 'experienceMonths', label: 'Deneyim (ay)', type: 'number' },
    { key: 'salaryExpectation', label: 'Maaş beklentisi', type: 'number' }, { key: 'workPreference', label: 'Çalışma modeli tercihi', options: workModels },
    { key: 'employmentPreference', label: 'Çalışma şekli tercihi', options: employmentTypes },
    { key: 'skills', label: 'Beceriler ve programlama dilleri (virgülle ayır)', wide: true }, { key: 'certifications', label: 'Sertifikalar (virgülle ayır)', wide: true }, { key: 'languages', label: 'Yabancı diller', wide: true },
    { key: 'careerGoal', label: 'Kariyer hedefi', wide: true }, { key: 'workHistory', label: 'Çalışma geçmişi', wide: true },
    { key: 'sectorExperience', label: 'Sektör deneyimi (virgülle ayır)', wide: true }, { key: 'preferredSectors', label: 'Tercih ettiğin sektörler (virgülle ayır)', wide: true },
  ]
  return <><div className="member-heading"><div className="kicker">PROFİL</div><h1>Kariyer profilim</h1><p>Eğitim, deneyim ve hedef bilgilerini yönet.</p></div>
    {imported && <div className="notice">Taslak alanları forma aktarıldı. Mevcut bilgilerini kontrol edip profili kaydet.</div>}
    {profile.isPending ? <div className="skeleton" /> : profile.isError ? <LoadError retry={profile.refetch} /> :
      <form className="profile-form" onChange={() => setSaved(false)} onSubmit={form.handleSubmit(data => mutation.mutate(data))}>
        <div className="form-grid">{fields.map(({ key, label, type, wide, options }) => <label className={wide ? 'wide' : ''} key={key}>{label}
          {wide ? <textarea rows={3} {...form.register(key)} /> : <input type={type || 'text'} list={options && 'secenek-' + key} min={type === 'number' ? '0' : undefined} step={type === 'number' ? 'any' : undefined} {...form.register(key)} />}
          {options && <datalist id={'secenek-' + key}>{options.map(o => <option key={o} value={o} />)}</datalist>}
          {form.formState.errors[key] && <span className="field-error">{form.formState.errors[key]?.message}</span>}</label>)}</div>
        {mutation.isError && <div className="error-box">{mutation.error.message}</div>}
        {saved && <div className="success-box"><CheckCircle2 size={19} /> Profilin kaydedildi.</div>}
        <button className="button primary" disabled={mutation.isPending}>{mutation.isPending ? 'Kaydediliyor…' : 'Profili kaydet'}</button>
      </form>}
  </>
}
export function SubscriptionPage() {
  const client = useQueryClient()
  const subscriptions = useSubscriptions()
  const salesOpen = useSalesOpen()
  const free = !!useMembership().account?.freeMembership
  const cancel = useMutation({
    mutationFn: () => api('/me/subscription/cancel', { method: 'POST' }),
    onSuccess: () => { client.invalidateQueries({ queryKey: subscriptionKey }); client.invalidateQueries({ queryKey: ['me', 'account'] }) },
  })
  const current = currentSubscription(subscriptions.data)
  return <><div className="member-heading"><div className="kicker">ÜYELİK</div><h1>Üyeliğim</h1><p>Üyelik durumunu ve geçmişini incele.</p></div>
    {subscriptions.isPending ? <div className="skeleton" /> : subscriptions.isError ? <LoadError retry={subscriptions.refetch} /> :
      <div className="dashboard-card"><span className="feature-icon teal"><CreditCard size={23} /></span>
        <h2>{current ? current.planName || 'Üyelik' : free ? 'Ücretsiz üyelik' : 'Aktif üyelik yok'}</h2>
        <p>{current ? 'Erişim bitişi ' + new Date(current.endDate).toLocaleDateString('tr-TR') + (current.autoRenew ? ' · Otomatik yenileme açık' : '') : free ? 'Süresi yok, ödeme istenmez.' : 'Hesabında tanımlı bir üyelik bulunmuyor.'}</p>
        <div className="inline-actions">
          <PlansLink className="text-link">Paketleri incele <ArrowRight size={17} /></PlansLink>
          {salesOpen && <Link className="text-link" to="/panel/faturalar">Fatura geçmişi <ArrowRight size={17} /></Link>}
          {current && current.status === 'Active' && current.autoRenew && <button className="button secondary" disabled={cancel.isPending}
            onClick={() => { if (window.confirm('Otomatik yenileme iptal edilsin mi? Mevcut dönem sonuna kadar erişimin devam eder.')) cancel.mutate() }}>
            Otomatik yenilemeyi iptal et</button>}
        </div>
        {cancel.isError && <div className="error-box">{cancel.error.message}</div>}
      </div>}
    {free && <section style={{ marginTop: 28 }}><h2 style={{ marginBottom: 14 }}>Üyeliğinde açık olanlar</h2><MemberBenefits /></section>}
    {subscriptions.data && subscriptions.data.length > 0 && <div className="history"><h2>Üyelik geçmişi</h2>
      {subscriptions.data.map(s => <div className="history-row" key={s.id}><strong>{s.planName || 'Üyelik'}</strong><span>{{ Active: 'Aktif', Cancelled: 'İptal edildi', Pending: 'Bekliyor', Expired: 'Süresi doldu', Refunded: 'İade edildi', PastDue: 'Ödeme gecikti' }[s.status] || s.status}</span><span>{new Date(s.endDate).toLocaleDateString('tr-TR')}</span></div>)}</div>}
  </>
}
