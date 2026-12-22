import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, ArrowRight, Bookmark, BriefcaseBusiness, Building2, CalendarDays, ClipboardList, ExternalLink, Globe2, GraduationCap, History, LockKeyhole, MapPin, Search, ShieldCheck, SlidersHorizontal } from 'lucide-react'
import { Link, useParams } from 'react-router-dom'
import { api, ApiError } from './api'
import { useAuth, useJobAccess } from './auth'
import { SlowLoadingNotice } from './components'

export const educationNames: Record<string, string> = {
  Secondary: 'Ortaöğretim', Associate: 'Ön lisans', Bachelor: 'Lisans', Graduate: 'Lisansüstü',
}
type JobSummary = {
  id: string; title: string; source: string; originalUrl: string; lastVerifiedAt: string
  company?: string; institution?: string; location?: string; city?: string; workModel?: string
  employmentType?: string; publishedAt?: string; applicationDeadline?: string | null
  educationLevel?: string | null; quota?: number | null; startDate?: string
}
type Category = { code: string; name: string; count: number }
type Page = { items: JobSummary[]; total: number; page: number; size: number }
type JobDetail = {
  id: string; title: string; originalUrl: string; lastVerifiedAt: string; applicationDeadline: string | null
  company?: string; institution?: string; location?: string; city?: string; description?: string
  employmentType?: string; workModel?: string; requiredSkills?: string[]; preferredSkills?: string[]
  educationLevel?: string | null; department?: string | null; scoreType?: string | null; examYear?: number | null
  minimumScore?: number | null; historicalBaseScore?: number | null; qualificationCodes?: string[]
  applyContact?: string | null; specialConditions?: string[]; requirementsVerified?: boolean; quota?: number | null
}
export function dateText(value?: string | null) {
  if (!value || !Number.isFinite(Date.parse(value))) return 'Belirtilmedi'
  return new Intl.DateTimeFormat('tr-TR', { dateStyle: 'medium', timeZone: 'Europe/Istanbul' }).format(new Date(value))
}
function stale(value: string) { return Date.now() - Date.parse(value) > 7 * 86400000 }
function safeUrl(value: string) {
  try { const url = new URL(value); return url.protocol === 'https:' && !url.username && !url.password ? url.href : undefined }
  catch { return undefined }
}
function JobPaywall() {
  const { state } = useAuth()
  return <div className="empty-state"><span className="feature-icon blue"><LockKeyhole size={24} /></span>
    <h2>İlanlar üyelere özel</h2>
    <p>{state === 'member' ? 'İlanları ve geçmiş kayıtları görmek için bir üyelik paketi seç.' : 'İlanları ve geçmiş kayıtları görmek için hesabını aç ve bir üyelik paketi seç.'}</p>
    <div className="inline-actions" style={{ justifyContent: 'center' }}>
      <Link className="button primary" to="/paketler">Paketleri incele <ArrowRight size={16} /></Link>
      {state !== 'member' && <><Link className="button secondary" to="/kayit">Kayıt ol</Link><Link className="button secondary" to="/giris">Giriş yap</Link></>}
    </div></div>
}
export function JobDiscover() {
  const { state } = useAuth()
  const { canView, isChecking } = useJobAccess()
  const [past, setPast] = useState(false)
  const [kind, setKind] = useState<'ozel' | 'kamu'>('ozel')
  const [inTurkey, setInTurkey] = useState(true)
  const [category, setCategory] = useState('')
  const [advanced, setAdvanced] = useState(false)
  const [draft, setDraft] = useState({ q: '', city: '', workModel: '', employmentType: '', minSalary: '', skill: '' })
  const [filters, setFilters] = useState(draft)
  const [page, setPage] = useState(1)
  const useAdv = kind === 'ozel' && advanced && (!!filters.workModel || !!filters.employmentType || !!filters.minSalary || !!filters.skill)
  const result = useQuery({
    enabled: canView, queryKey: ['jobs', kind, inTurkey, past, category, useAdv, filters, page],
    queryFn: () => {
      const params = new URLSearchParams({ page: String(page), size: '20' })
      if (filters.q) params.set('q', filters.q)
      if (filters.city) params.set('city', filters.city)
      if (category) params.set('category', category)
      if (past) params.set('past', 'true')
      if (kind === 'ozel') params.set('inTurkey', String(inTurkey))
      if (useAdv) {
        if (filters.workModel) params.set('workModel', filters.workModel)
        if (filters.employmentType) params.set('employmentType', filters.employmentType)
        if (filters.minSalary) params.set('minSalary', filters.minSalary)
        if (filters.skill) params.set('skill', filters.skill)
        return api<Page>('/jobs/advanced?' + params)
      }
      return api<Page>((kind === 'kamu' ? '/public-jobs?' : '/jobs?') + params)
    },
  })
  const categories = useQuery({
    queryKey: ['job-categories', kind, inTurkey, past],
    queryFn: () => api<Category[]>('/jobs/categories?' + (kind === 'kamu' ? 'kind=Public' : 'kind=Private&inTurkey=' + inTurkey) + (past ? '&past=true' : '')),
  })
  const hasSearch = !!(filters.q || filters.city || category || useAdv)
  const denied = result.error instanceof ApiError && [401, 403].includes(result.error.status)
  const locked = !isChecking && (!canView || (denied && !useAdv))
  const items = result.data?.items ?? []
  const total = result.data?.total ?? 0
  const pageSize = result.data?.size || 20
  return <main className="container page-wrap jobs-page">
    <div className="page-heading"><div className="kicker">İLAN KEŞFİ</div><h1>Kariyer fırsatlarını keşfet</h1>
      <p>Kamu ve özel sektör ilanlarını kaynaklarıyla birlikte incele.</p></div>
    <div className="job-tabs" role="tablist" aria-label="İlan türü">
      {([['ozel', 'Özel sektör', BriefcaseBusiness], ['kamu', 'Kamu ve KPSS', GraduationCap]] as const).map(([id, label, Icon]) =>
        <button role="tab" aria-selected={kind === id} className={kind === id ? 'selected' : ''} key={id}
          onClick={() => { setKind(id); setCategory(''); setPage(1) }}><Icon size={18} /> {label}</button>)}
      {kind === 'ozel' && <button type="button" aria-pressed={!inTurkey} className={inTurkey ? '' : 'selected'} onClick={() => { setInTurkey(v => !v); setCategory(''); setPage(1) }}><Globe2 size={17} /> Yurt dışı ve uzaktan</button>}
      <button type="button" aria-pressed={past} className={past ? 'selected' : ''} onClick={() => { setPast(v => !v); setCategory(''); setPage(1) }}><History size={17} /> Geçmiş ilanlar</button>
      {kind === 'ozel' && canView && state === 'member' && <button type="button" className={advanced ? 'selected' : ''} onClick={() => setAdvanced(a => !a)}><SlidersHorizontal size={17} /> Gelişmiş filtreler</button>}
    </div>
    {canView && !locked && <form className="job-search" onSubmit={e => {
      e.preventDefault()
      setFilters({ q: draft.q.trim(), city: draft.city.trim(), workModel: draft.workModel.trim(), employmentType: draft.employmentType.trim(), minSalary: draft.minSalary.trim(), skill: draft.skill.trim() })
      setPage(1)
    }}>
      <label>İlan veya kurum adı<div className="input-icon"><Search size={18} /><input value={draft.q} maxLength={150} placeholder="Unvan veya kurum" onChange={e => setDraft({ ...draft, q: e.target.value })} /></div></label>
      <label>Şehir<div className="input-icon"><MapPin size={18} /><input value={draft.city} maxLength={100} placeholder="Şehir ara" onChange={e => setDraft({ ...draft, city: e.target.value })} /></div></label>
      {kind === 'ozel' && advanced && <>
        <label>Çalışma modeli<input value={draft.workModel} maxLength={80} placeholder="Hibrit / Uzaktan" onChange={e => setDraft({ ...draft, workModel: e.target.value })} /></label>
        <label>Beceri<input value={draft.skill} maxLength={100} placeholder="C#, React..." onChange={e => setDraft({ ...draft, skill: e.target.value })} /></label>
        <label>Asgari maaş<input type="number" min="0" value={draft.minSalary} onChange={e => setDraft({ ...draft, minSalary: e.target.value })} /></label>
      </>}
      <button className="button primary"><Search size={17} /> Ara</button>
      {(filters.q || filters.city || filters.workModel || filters.skill || filters.minSalary) && <button type="button" className="button secondary" onClick={() => {
        const empty = { q: '', city: '', workModel: '', employmentType: '', minSalary: '', skill: '' }
        setDraft(empty); setFilters(empty); setPage(1)
      }}>Temizle</button>}
    </form>}
    {!!categories.data?.length && <div className="job-categories" role="group" aria-label="Meslek grubu">
      {[{ code: '', name: 'Tüm meslekler', count: 0 }, ...categories.data].map(c =>
        locked ? c.code && <span key={c.code}>{c.name}<small> {c.count}</small></span> : <button type="button" key={c.code} aria-pressed={category === c.code} className={category === c.code ? 'selected' : ''}
          onClick={() => { setCategory(c.code); setPage(1) }}>{c.name}{c.count > 0 && <small> {c.count}</small>}</button>)}
    </div>}
    <SlowLoadingNotice active={!locked && result.isPending} />
    {locked ? <JobPaywall /> : result.isPending ? <div className="job-list">{[1, 2, 3].map(n => <div className="skeleton" key={n} />)}</div> :
      result.isError ? (denied
        ? <div className="notice"><p>Gelişmiş ilan filtreleme için Premium üyelik paketi gerekiyor.</p><Link className="button secondary" to="/paketler">Paketleri incele</Link></div>
        : <div className="notice"><p>İlanlar şu anda alınamıyor. Sunucu bağlantısını kontrol edip tekrar deneyebilirsin.</p><button className="button secondary" onClick={() => result.refetch()}>Tekrar dene</button></div>) :
      !items.length ? <div className="empty-state"><span className="feature-icon blue"><Search size={24} /></span>
        <h2>İlan bulunamadı</h2><p>{hasSearch ? 'Arama ölçütlerini değiştirerek tekrar deneyebilirsin.' : past ? 'Bu kategoride henüz kapanmış ilan kaydı yok.' : 'Bu kategoride henüz doğrulanmış aktif ilan bulunmuyor.'}</p>
        {!past && <button type="button" className="button secondary" onClick={() => { setPast(true); setPage(1) }}><History size={16} /> Geçmiş ilanlarda ara</button>}</div> :
      <><p className="result-count">{total} {past ? 'geçmiş ilan' : 'ilan'} bulundu</p><div className="job-list">{items.map(job =>
        <article className="job-card" key={job.id}><div className="job-card-icon"><Building2 size={23} /></div>
          <div className="job-card-content"><div className="job-source">{job.source}{past && ' · Kapandı'}</div><h2>{job.title}</h2>
            <p>{job.company || job.institution}</p><div className="job-meta"><span><MapPin size={15} />{job.location || job.city}</span>
              {job.workModel && <span><BriefcaseBusiness size={15} />{job.workModel}</span>}
              {job.educationLevel && <span><GraduationCap size={16} />{educationNames[job.educationLevel] || job.educationLevel}</span>}
              {job.startDate && Date.parse(job.startDate) > Date.now() && <span><CalendarDays size={15} />Başvuru {dateText(job.startDate)} tarihinde açılıyor</span>}
              {job.applicationDeadline && <span><CalendarDays size={15} />Son gün {dateText(job.applicationDeadline)}</span>}</div>
            <small className="muted">Son kontrol {dateText(job.lastVerifiedAt)}{!past && stale(job.lastVerifiedAt) ? ' · Yeniden doğrulanmalı' : ''}</small>
          </div><Link className="button secondary" to={'/ilanlar/' + kind + '/' + job.id}>Detay <ArrowRight size={16} /></Link>
        </article>)}</div>
        <div className="pagination"><button className="button secondary" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Önceki</button>
          <span>{page} / {Math.max(1, Math.ceil(total / pageSize))}</span>
          <button className="button secondary" disabled={page * pageSize >= total} onClick={() => setPage(p => p + 1)}>Sonraki</button></div></>}
  </main>
}
export function JobDetailPage() {
  const { kind, id } = useParams()
  const { state } = useAuth()
  const { canView, isChecking } = useJobAccess()
  const valid = (kind === 'kamu' || kind === 'ozel') && !!id
  const jobKind = kind === 'kamu' ? 'Public' : 'Private'
  const result = useQuery({ queryKey: ['job', kind, id], enabled: valid && canView, retry: false,
    queryFn: () => api<{ job: JobDetail; source: string; isOpen: boolean }>((kind === 'kamu' ? '/public-jobs/' : '/jobs/') + id) })
  const eligibility = useQuery({ queryKey: ['eligibility', id], enabled: false, retry: false,
    queryFn: () => api<{ status: string; checks: { requirement: string; status: string; explanation: string }[] }>('/me/kpss-eligibility/' + id) })
  const saveJob = useMutation({
    mutationFn: () => api('/me/saved-jobs', { method: 'POST', body: JSON.stringify({ kind: jobKind, jobId: id }) }),
  })
  const trackApp = useMutation({
    mutationFn: () => api('/me/applications', { method: 'POST', body: JSON.stringify({ kind: jobKind, jobId: id, status: 'Draft', notes: null }) }),
  })
  const job = result.data?.job
  const isOpen = result.data?.isOpen ?? false
  const denied = result.error instanceof ApiError && [401, 403].includes(result.error.status)
  return <main className="container page-wrap detail-page"><Link className="text-link" to="/ilanlar"><ArrowLeft size={17} /> İlanlara dön</Link>
    {!valid ? <div className="notice">İlan bağlantısı geçersiz.</div> : !isChecking && (!canView || denied) ? <JobPaywall /> : result.isPending ? <div className="skeleton" /> :
      result.isError || !job ? <div className="notice">İlan bulunamadı veya artık yayında değil.</div> :
      <article className="detail-card"><div className="job-source">{result.data?.source}</div><h1>{job.title}</h1>
        <p className="detail-company">{job.company || job.institution}</p>
        <div className="job-meta"><span><MapPin size={16} />{job.location || job.city}</span>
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
            {eligibility.isError && <div className="error-box">Değerlendirme yapılamadı. Aktif Profesyonel veya Premium üyeliğini ve KPSS profilini kontrol et.</div>}
            {eligibility.data && <div className="notice"><strong>{{ Eligible: 'Koşullarla uyumlu', Ineligible: 'Koşullarla uyumsuz', Uncertain: 'Doğrulama gerekli' }[eligibility.data.status] || 'Belirsiz'}</strong>
              <ul className="check-list">{eligibility.data.checks.map((c, i) => <li key={i}><b>{c.requirement}</b> · {c.explanation}</li>)}</ul></div>}
          </div> : <p><Link className="text-link" to="/giris">Giriş yaparak uygunluğunu değerlendir <ArrowRight size={16} /></Link></p>}</section>}</>}
        <div className="inline-actions">
          {safeUrl(job.originalUrl) && <a className="button primary" href={safeUrl(job.originalUrl)} target="_blank" rel="noreferrer">Orijinal ilanı aç <ExternalLink size={16} /></a>}
          {state === 'member' && isOpen && <>
            <button type="button" className="button secondary" disabled={saveJob.isPending} onClick={() => saveJob.mutate()}><Bookmark size={16} /> {saveJob.isSuccess ? 'Kaydedildi' : 'İlanı kaydet'}</button>
            <button type="button" className="button secondary" disabled={trackApp.isPending} onClick={() => trackApp.mutate()}><ClipboardList size={16} /> {trackApp.isSuccess ? 'Takibe eklendi' : 'Başvuru takibine ekle'}</button>
          </>}
        </div>
        {(saveJob.isError || trackApp.isError) && <div className="error-box" style={{ marginTop: 12 }}>{(saveJob.error || trackApp.error)?.message}</div>}
      </article>}
  </main>
}
