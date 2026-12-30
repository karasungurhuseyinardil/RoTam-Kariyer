import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, ArrowRight, BadgeCheck, Banknote, BriefcaseBusiness, CalendarDays, ClipboardList, Clock3, ExternalLink, Globe2, GraduationCap, Heart, History, LockKeyhole, MapPin, Search, ShieldCheck, TrendingUp } from 'lucide-react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { api, ApiError } from './api'
import { useAuth, useJobAccess } from './auth'
import { SlowLoadingNotice } from './components'
import { BenefitList } from './membership'
import { PlansLink, useSalesOpen } from './sales'
import { JobCard } from './features/jobs/JobCard'
import { JobFilters } from './features/jobs/JobFilters'
import { SaveSearchButton } from './features/jobs/SavedSearches'
import { activeFilters, advancedKeys, readView, requestPath, toCriteria, writeView, type JobView } from './features/jobs/filters'
import { useFavourites, useOverview, type JobPage } from './features/jobs/data'
import { dateText, educationNames } from './job-text'

type Category = { code: string; name: string; count: number }
type JobDetail = {
  id: string; title: string; originalUrl: string; lastVerifiedAt: string; applicationDeadline: string | null
  company?: string; institution?: string; location?: string; city?: string; description?: string
  employmentType?: string; workModel?: string; requiredSkills?: string[]; preferredSkills?: string[]
  educationLevel?: string | null; department?: string | null; scoreType?: string | null; examYear?: number | null
  minimumScore?: number | null; historicalBaseScore?: number | null; qualificationCodes?: string[]
  companyLogoUrl?: string | null; isVerified?: boolean; salaryRange?: string | null; publishedAt?: string
  applyContact?: string | null; specialConditions?: string[]; requirementsVerified?: boolean; quota?: number | null
}
function stale(value: string) { return Date.now() - Date.parse(value) > 7 * 86400000 }
function safeUrl(value: string) {
  try { const url = new URL(value); return url.protocol === 'https:' && !url.username && !url.password ? url.href : undefined }
  catch { return undefined }
}
function JobPaywall() {
  const { state } = useAuth()
  const salesOpen = useSalesOpen()
  if (!salesOpen && state !== 'member') return <div className="empty-state"><span className="feature-icon blue"><LockKeyhole size={24} /></span>
    <h2>İlanları görmek için ücretsiz üye ol</h2>
    <p>Üyelik ücretsiz, kart bilgisi istenmez. Üye olunca bunların hepsi açılır:</p>
    <BenefitList />
    <div className="inline-actions" style={{ justifyContent: 'center' }}>
      <Link className="button primary" to="/kayit">Ücretsiz üye ol <ArrowRight size={16} /></Link><Link className="button secondary" to="/giris">Giriş yap</Link>
    </div></div>
  return <div className="empty-state"><span className="feature-icon blue"><LockKeyhole size={24} /></span>
    <h2>İlanlar üyelere özel</h2>
    <p>{!salesOpen ? 'İlanları ve geçmiş kayıtları görmek için hesabında aktif bir üyelik olması gerekiyor.' : state === 'member' ? 'İlanları ve geçmiş kayıtları görmek için bir üyelik paketi seç.' : 'İlanları ve geçmiş kayıtları görmek için hesabını aç ve bir üyelik paketi seç.'}</p>
    <div className="inline-actions" style={{ justifyContent: 'center' }}>
      <PlansLink className="button primary">Paketleri incele <ArrowRight size={16} /></PlansLink>
      {state !== 'member' && <><Link className="button secondary" to="/kayit">Kayıt ol</Link><Link className="button secondary" to="/giris">Giriş yap</Link></>}
    </div></div>
}
export function JobDiscover() {
  const { canView, isChecking } = useJobAccess()
  const [params, setParams] = useSearchParams()
  const view = readView(params)
  const { kind, past, inTurkey, page, filters } = view
  const go = (change: Partial<JobView>) => setParams(writeView({ ...view, page: 1, ...change }))
  const active = activeFilters(view)
  const usesAdvanced = kind === 'ozel' && active.some(k => advancedKeys.includes(k))
  const path = requestPath(view)
  const favourites = useFavourites()
  const overview = useOverview()
  const result = useQuery({ enabled: canView, queryKey: ['jobs', path], queryFn: () => api<JobPage>(path) })
  const categories = useQuery({
    queryKey: ['job-categories', kind, inTurkey, past],
    queryFn: () => api<Category[]>('/jobs/categories?' + (kind === 'kamu' ? 'kind=Public' : 'kind=Private&inTurkey=' + inTurkey) + (past ? '&past=true' : '')),
  })
  const denied = result.error instanceof ApiError && [401, 403].includes(result.error.status)
  const locked = !isChecking && (!canView || (denied && !usesAdvanced))
  const items = result.data?.items ?? []
  const total = result.data?.total ?? 0
  const pageSize = result.data?.size || 20
  return <main className="container page-wrap jobs-page">
    <div className="page-heading"><div className="kicker">İLAN KEŞFİ</div><h1>Kariyer fırsatlarını keşfet</h1>
      <p>Kamu ve özel sektör ilanlarını kaynaklarıyla birlikte incele.</p></div>
    <div className="job-tabs" role="group" aria-label="İlan türü">
      {([['ozel', 'Özel sektör', BriefcaseBusiness], ['kamu', 'Kamu ve KPSS', GraduationCap]] as const).map(([id, label, Icon]) =>
        <button type="button" aria-pressed={kind === id} className={kind === id ? 'selected' : ''} key={id}
          onClick={() => go({ kind: id, filters: { ...filters, category: '' } })}><Icon size={18} /> {label}</button>)}
      {kind === 'ozel' && <button type="button" aria-pressed={!inTurkey} className={inTurkey ? '' : 'selected'} onClick={() => go({ inTurkey: !inTurkey, filters: { ...filters, category: '' } })}><Globe2 size={17} /> Yurt dışı ve uzaktan</button>}
      <button type="button" aria-pressed={past} className={past ? 'selected' : ''} onClick={() => go({ past: !past, filters: { ...filters, category: '' } })}><History size={17} /> Geçmiş ilanlar</button>
    </div>
    {canView && !locked && <JobFilters view={view} sources={overview.data?.sources ?? []} categories={categories.data ?? []} onChange={next => go({ filters: next })} />}
    {!!categories.data?.length && <div className="job-categories" role="group" aria-label="Meslek grubu">
      {[{ code: '', name: 'Tüm meslekler', count: 0 }, ...categories.data].map(c =>
        locked ? c.code && <span key={c.code}>{c.name}<small> {c.count}</small></span> : <button type="button" key={c.code} aria-pressed={filters.category === c.code} className={filters.category === c.code ? 'selected' : ''}
          onClick={() => go({ filters: { ...filters, category: c.code } })}>{c.name}{c.count > 0 && <small> {c.count}</small>}</button>)}
    </div>}
    {canView && !locked && kind === 'ozel' && !past && active.length > 0 && <div style={{ marginBottom: 18 }}><SaveSearchButton key={path} criteria={toCriteria(view)} /></div>}
    <SlowLoadingNotice active={!locked && result.isPending} />
    {locked ? <JobPaywall /> : result.isPending ? <div className="job-list">{[1, 2, 3].map(n => <div className="skeleton" key={n} />)}</div> :
      result.isError ? (denied
        ? <div className="notice"><p>Seçtiğin filtreler üyeliğinde açık değil.</p><PlansLink /></div>
        : <div className="notice"><p>{result.error instanceof ApiError && result.error.status === 400 ? result.error.message : 'İlanlar şu anda alınamıyor. Sunucu bağlantısını kontrol edip tekrar deneyebilirsin.'}</p><button className="button secondary" onClick={() => result.refetch()}>Tekrar dene</button></div>) :
      !items.length ? <div className="empty-state"><span className="feature-icon blue"><Search size={24} /></span>
        <h2>İlan bulunamadı</h2><p>{active.length ? 'Arama ölçütlerini değiştirerek tekrar deneyebilirsin.' : past ? 'Bu kategoride henüz kapanmış ilan kaydı yok.' : 'Bu kategoride henüz doğrulanmış aktif ilan bulunmuyor.'}</p>
        {!past && <button type="button" className="button secondary" onClick={() => go({ past: true })}><History size={16} /> Geçmiş ilanlarda ara</button>}</div> :
      <><div className="result-bar"><p className="result-count">{total.toLocaleString('tr-TR')} {past ? 'geçmiş ilan' : 'ilan'} bulundu</p>
        {kind === 'ozel' && <select aria-label="Sıralama" value={view.sort} onChange={e => go({ sort: e.target.value as JobView['sort'] })}><option value="newest">En yeni önce</option><option value="oldest">En eski önce</option></select>}</div>
        {favourites.toggle.isError && <div className="error-box" role="alert" style={{ marginBottom: 12 }}>{favourites.toggle.error.message}</div>}
        <div className="job-list">{items.map(job => <JobCard key={job.id} job={job} kind={kind} past={past} favourites={favourites} />)}</div>
        <div className="pagination"><button className="button secondary" disabled={page <= 1} onClick={() => go({ page: page - 1 })}>Önceki</button>
          <span>{page} / {Math.max(1, Math.ceil(total / pageSize))}</span>
          <button className="button secondary" disabled={page * pageSize >= total} onClick={() => go({ page: page + 1 })}>Sonraki</button></div></>}
  </main>
}
export function JobDetailPage() {
  const { kind, id } = useParams()
  const { state } = useAuth()
  const { canView, isChecking } = useJobAccess()
  const valid = (kind === 'kamu' || kind === 'ozel') && !!id
  const jobKind = kind === 'kamu' ? 'Public' : 'Private'
  const result = useQuery({ queryKey: ['job', kind, id], enabled: valid && canView, retry: false,
    queryFn: () => api<{ job: JobDetail; source: string; isOpen: boolean; seniorityLabel?: string | null; sources?: { sourceCode: string; sourceName: string; url: string; isActive: boolean }[] }>((kind === 'kamu' ? '/public-jobs/' : '/jobs/') + id) })
  const eligibility = useQuery({ queryKey: ['eligibility', id], enabled: false, retry: false,
    queryFn: () => api<{ status: string; checks: { requirement: string; status: string; explanation: string }[] }>('/me/kpss-eligibility/' + id) })
  const favourites = useFavourites()
  const trackApp = useMutation({
    mutationFn: () => api('/me/applications', { method: 'POST', body: JSON.stringify({ kind: jobKind, jobId: id, status: 'Draft', notes: null }) }),
  })
  const job = result.data?.job
  const isOpen = result.data?.isOpen ?? false
  const saved = !!job && favourites.isSaved(job.id)
  const links = (result.data?.sources ?? []).filter(s => safeUrl(s.url))
  const failure = result.error instanceof ApiError && [0, 429, 502, 503, 504].includes(result.error.status) ? result.error : null
  const denied = result.error instanceof ApiError && [401, 403].includes(result.error.status)
  return <main className="container page-wrap detail-page"><Link className="text-link" to="/ilanlar"><ArrowLeft size={17} /> İlanlara dön</Link>
    {!valid ? <div className="notice">İlan bağlantısı geçersiz.</div> : !isChecking && (!canView || denied) ? <JobPaywall /> : result.isPending ? <div className="skeleton" /> :
      result.isError || !job ? <div className="notice"><p>{failure ? failure.message : 'İlan bulunamadı veya artık yayında değil.'}</p>{failure?.status === 429 && <PlansLink />}</div> :
      <article className="detail-card"><div className="job-source">{result.data?.source}</div><h1>{job.title}</h1>
        <p className="detail-company">{job.company || job.institution}{job.isVerified && <span className="verified" title="Doğrulanmış şirket"><BadgeCheck size={17} aria-label="Doğrulanmış şirket" /></span>}</p>
        <div className="job-meta"><span><MapPin size={16} />{job.location || job.city}</span>
          {job.workModel && job.workModel !== 'Belirtilmedi' && <span><BriefcaseBusiness size={16} />{job.workModel}</span>}
          {job.employmentType && job.employmentType !== 'Belirtilmedi' && <span><Clock3 size={16} />{job.employmentType}</span>}
          {result.data?.seniorityLabel && <span><TrendingUp size={16} />{result.data.seniorityLabel}</span>}
          {job.salaryRange && <span><Banknote size={16} />{job.salaryRange}</span>}
          {job.publishedAt && <span><CalendarDays size={16} />Yayın {dateText(job.publishedAt)}</span>}
          {job.applicationDeadline && <span><CalendarDays size={16} />Son gün {dateText(job.applicationDeadline)}</span>}
          <span><ShieldCheck size={16} />Son kontrol {dateText(job.lastVerifiedAt)}</span></div>
        {!isOpen && <div className="notice subdued">Bu ilan kapandı. Bilgiler geçmiş kayıt olarak gösteriliyor, başvuru alınmıyor olabilir.</div>}
        {isOpen && !!job.originalUrl && stale(job.lastVerifiedAt) && <div className="notice subdued">Kaynağın yeniden doğrulanması gerekiyor. Başvuru koşullarını resmi bağlantıdan kontrol et.</div>}
        {job.description && <section><h2>İş tanımı</h2><p className="prewrap">{job.description}</p></section>}
        {job.applyContact && isOpen && <section><h2>Başvuru</h2><p>{job.applyContact}</p><p className="muted">Bu ilanı işveren doğrudan verdi. İş başvurusu için senden para veya kart bilgisi isteyen olursa paylaşma.</p></section>}
        {kind === 'ozel' && !!(job.requiredSkills?.length || job.preferredSkills?.length) && <section><h2>Beceriler</h2><p>Gerekli {job.requiredSkills?.join(', ') || 'Belirtilmedi'}</p>
          <p>Tercih edilen {job.preferredSkills?.join(', ') || 'Belirtilmedi'}</p></section>}
        {kind === 'kamu' && <><section><h2>Kadro koşulları</h2><dl className="detail-facts">
          <div><dt>Öğrenim</dt><dd>{job.educationLevel ? educationNames[job.educationLevel] : 'Belirtilmedi'}</dd></div>
          <div><dt>Bölüm</dt><dd>{job.department || 'Belirtilmedi'}</dd></div>
          <div><dt>Kontenjan</dt><dd>{job.quota ?? 'Belirtilmedi'}</dd></div>
          <div><dt>KPSS türü</dt><dd>{job.scoreType || 'Belirtilmedi'}</dd></div>
          <div><dt>Minimum puan</dt><dd>{job.minimumScore ?? 'Belirtilmedi'}</dd></div>
          <div><dt>Geçmiş taban puan</dt><dd>{job.historicalBaseScore ?? 'Belirtilmedi'}</dd></div>
          <div><dt>Nitelik kodları</dt><dd>{job.qualificationCodes?.join(', ') || 'Belirtilmedi'}</dd></div>
        </dl>{job.specialConditions?.map((c, i) => <p key={i}>Özel şart {i + 1} · {c}</p>)}
          <p className="muted">Geçmiş taban puan atama garantisi sağlamaz.</p></section>
          {isOpen && <section><h2>KPSS uygunluğu</h2>{state === 'member' ? <div className="form-stack">
            <div className="inline-actions"><button className="button secondary" onClick={() => eligibility.refetch()}>Uygunluğumu değerlendir</button>
              <Link className="text-link" to="/panel/kpss">KPSS profilim <ArrowRight size={16} /></Link></div>
            {eligibility.isFetching && <div className="skeleton small" />}
            {eligibility.isError && <div className="error-box">Değerlendirme yapılamadı. Üyeliğini ve KPSS profilini kontrol et.</div>}
            {eligibility.data && <div className="notice"><strong>{{ Eligible: 'Koşullarla uyumlu', Ineligible: 'Koşullarla uyumsuz', Uncertain: 'Doğrulama gerekli' }[eligibility.data.status] || 'Belirsiz'}</strong>
              <ul className="check-list">{eligibility.data.checks.map((c, i) => <li key={i}><b>{c.requirement}</b> · {c.explanation}</li>)}</ul></div>}
          </div> : <p><Link className="text-link" to="/giris">Giriş yaparak uygunluğunu değerlendir <ArrowRight size={16} /></Link></p>}</section>}</>}
        {links.length > 1 && <section><h2>Bu ilanın yayınlandığı kaynaklar</h2><ul className="overview-list">{links.map(s => <li key={s.sourceCode + s.url}>
          <a href={safeUrl(s.url)} target="_blank" rel="noreferrer"><span>{s.sourceName}</span><small>{s.isActive ? 'Yayında' : 'Kapandı'}</small><ExternalLink size={15} /></a></li>)}</ul></section>}
        <div className="inline-actions">
          {safeUrl(job.originalUrl) && <a className="button primary" href={safeUrl(job.originalUrl)} target="_blank" rel="noreferrer">Orijinal ilanı aç <ExternalLink size={16} /></a>}
          {favourites.ready && (isOpen || saved) && <button type="button" className="button secondary" aria-pressed={saved} disabled={favourites.toggle.isPending} onClick={() => favourites.toggle.mutate({ jobId: job.id, kind: jobKind })}><Heart size={16} fill={saved ? 'currentColor' : 'none'} /> {saved ? 'Favorilerimde' : 'Favorilere ekle'}</button>}
          {state === 'member' && isOpen && <>
            <button type="button" className="button secondary" disabled={trackApp.isPending} onClick={() => trackApp.mutate()}><ClipboardList size={16} /> {trackApp.isSuccess ? 'Takibe eklendi' : 'Başvuru takibine ekle'}</button>
          </>}
        </div>
        {(favourites.toggle.isError || trackApp.isError) && <div className="error-box" style={{ marginTop: 12 }}>{(favourites.toggle.error || trackApp.error)?.message}</div>}
      </article>}
  </main>
}
