import { useState, type FormEvent, type ReactNode } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, CheckCircle2, Clock3, ExternalLink, Plus, RefreshCw, XCircle } from 'lucide-react'
import { Link } from 'react-router-dom'
import { api, ApiError } from '../../api'

type Paged<T> = { items: T[]; total: number; page: number; pageSize?: number; size?: number }
type HubSource = {
  code: string; name: string; adapter: string; allowedHosts: string[]; config: Record<string, unknown>; isEnabled: boolean; intervalMinutes: number; priority: number; staleAfterDays: number
  accessStatus: string; accessNote: string; alternative: string; isRunning: boolean; nextSyncAt: string | null; lastSuccessAt: string | null; lastFailureAt: string | null
  lastError: string | null; consecutiveFailures: number; activeJobs: number
}
type JobRow = {
  id: string; title: string; company: string; location: string; category: string | null; categoryLocked: boolean; isActive: boolean; isHidden: boolean; publishedAt: string; firstSeenAt: string
  source: string; sources: { sourceCode: string; sourceName: string; url: string; isActive: boolean }[]
}
type SyncRow = { id: string; sourceName: string; trigger: string; status: string; startedAt: string; finishedAt: string | null; fetched: number; created: number; updated: number; unchanged: number; merged: number; rejected: number; deactivated: number; error: string | null }
type LogRow = { id: number; sourceName: string; syncId: string | null; level: string; code: string; message: string; createdAt: string }
type HubJob = { id: string; title: string; state: string; company: { name: string } | null; location: string; publishedAt: string; sources: { linkId: string; name: string; url: string; isActive: boolean }[] }
type Duplicate = { id: string; score: number; status: string; createdAt: string; jobA: HubJob; jobB: HubJob }
type CompanyRow = { id: string; name: string; logoUrl: string | null; isVerified: boolean; activeJobs: number; totalJobs: number }
type Categories = { items: { code: string; name: string; count: number; locked: number }[]; uncategorized: number }
type JobStats = {
  hubConfigured: boolean; totalJobs: number; activeJobs: number; newToday: number; multiSourceJobs: number; users: number; savedSearches: number; savedJobs: number; alertsToday: number
  daily: { day: string; count: number }[]; sources: { name: string; count: number; newToday: number }[]; topSearches: { term: string; count: number }[]
}
type HubStats = { totalJobs: number; activeJobs: number; newToday: number; multiSourceJobs: number; pendingDuplicates: number; errorsLast24h: number; companies: number }

const when = (value: string | null) => value ? new Date(value).toLocaleString('tr-TR', { timeZone: 'Europe/Istanbul', dateStyle: 'short', timeStyle: 'short' }) : 'Yok'
const isReady = (s: HubSource) => s.accessStatus === 'active' || s.accessStatus === 'push'
const num = (value: number) => value.toLocaleString('tr-TR')
const hubKey = (...rest: unknown[]) => ['admin', 'job-hub', ...rest]
const httpsUrl = (value: string) => value.startsWith('https://') ? value : undefined
const query = (values: Record<string, string | number>) => '?' + new URLSearchParams(Object.entries(values).filter(([, v]) => v !== '').map(([k, v]) => [k, String(v)]))

const useCategories = () => useQuery({ queryKey: ['admin', 'job-categories'], queryFn: () => api<Categories>('/admin/job-categories') })
const useStats = () => useQuery({ queryKey: ['admin', 'job-stats'], queryFn: () => api<JobStats>('/admin/job-stats') })
const useSources = () => useQuery({
  queryKey: hubKey('sources'), queryFn: () => api<HubSource[]>('/admin/job-hub/sources'), retry: false,
  refetchInterval: q => q.state.data?.some(s => s.isRunning) ? 5000 : false,
})
/** Yönetim işlemi; bitince ilan ekranlarının tamamını yeniler. */
function useAction<T>(run: (input: T) => Promise<unknown>, done?: () => void) {
  const client = useQueryClient()
  return useMutation({ mutationFn: run, onSuccess: () => { client.invalidateQueries({ queryKey: ['admin'] }); done?.() } })
}
const send = (method: string, path: string, body?: unknown) => api('/admin' + path, { method, body: body === undefined ? undefined : JSON.stringify(body) })

function Page({ title, text, children }: { title: string; text: string; children: ReactNode }) {
  return <><div className="member-heading"><div className="kicker">İŞ İLANLARI YÖNETİMİ</div><h1>{title}</h1><p>{text}</p></div><div className="form-stack">{children}</div></>
}
export function Problem({ error, retry }: { error: Error; retry?: () => void }) {
  if (error instanceof ApiError && error.status === 503) return <div className="notice"><h2>İlan servisi bağlı değil</h2>
    <p>Bu ekran Python ilan servisinden beslenir. API ortamında <code>JobHub__BaseUrl</code> ve <code>JobHub__ServiceKey</code> tanımlanınca açılır. O zamana kadar ilanlar API içindeki kaynaklardan toplanır.</p>
    <Link className="button secondary" to="/admin/ilanlar">API içindeki kaynaklar</Link></div>
  return <div className="error-box" role="alert"><p>{error.message}</p>{retry && <button className="button secondary" onClick={retry}>Tekrar dene</button>}</div>
}
function Failure({ of }: { of: { error: Error | null }[] }) {
  const error = of.find(m => m.error)?.error
  return error ? <div className="error-box" role="alert">{error.message}</div> : null
}
function Pager({ data, page, onPage }: { data: { total: number; pageSize?: number; size?: number }; page: number; onPage: (page: number) => void }) {
  const pages = Math.max(1, Math.ceil(data.total / (data.pageSize ?? data.size ?? 20)))
  return pages < 2 ? null : <div className="pagination"><button type="button" className="button secondary" disabled={page <= 1} onClick={() => onPage(page - 1)}>Önceki</button>
    <span>{page} / {pages}</span><button type="button" className="button secondary" disabled={page >= pages} onClick={() => onPage(page + 1)}>Sonraki</button></div>
}
const statusText: Record<string, [string, 'ok' | 'bad' | 'wait']> = {
  succeeded: ['Başarılı', 'ok'], partial: ['Kısmen tamamlandı', 'wait'], failed: ['Başarısız', 'bad'], running: ['Çalışıyor', 'wait'],
  active: ['Bağlı', 'ok'], push: ['Kaynak gönderiyor', 'ok'], pending_access: ['Resmî erişim bekliyor', 'wait'], not_configured: ['Yapılandırılmadı', 'wait'], blocked_by_terms: ['Kullanım şartı engelliyor', 'bad'],
  error: ['Hata', 'bad'], warning: ['Uyarı', 'wait'], info: ['Bilgi', 'ok'],
}
function Status({ value }: { value: string }) {
  const [label, tone] = statusText[value] ?? [value, 'wait']
  const Icon = tone === 'ok' ? CheckCircle2 : tone === 'bad' ? XCircle : Clock3
  return <span className={'status-pill ' + tone}><Icon size={14} /> {label}</span>
}

export function JobListingsPage() {
  const [draft, setDraft] = useState(''), [filter, setFilter] = useState({ q: '', source: '', category: '', state: 'active' }), [page, setPage] = useState(1)
  const list = useQuery({ queryKey: ['admin', 'job-listings', filter, page], queryFn: () => api<Paged<JobRow>>('/admin/job-listings' + query({ ...filter, page })), placeholderData: keepPreviousData })
  const categories = useCategories()
  const sources = useSources()
  const visibility = useAction(({ id, isActive }: { id: string; isActive: boolean }) => send('PATCH', `/job-listings/${id}/visibility`, { isActive }))
  const remove = useAction((id: string) => send('DELETE', '/job-listings/' + id))
  const category = useAction(({ id, value }: { id: string; value: string }) => send('PATCH', `/job-listings/${id}/category`, { category: value || null }))
  const busy = visibility.isPending || remove.isPending || category.isPending
  const change = (next: Partial<typeof filter>) => { setFilter(f => ({ ...f, ...next })); setPage(1) }
  return <Page title="İlan yönetimi" text="Özel sektör ilanlarını ara, yayından kaldır, sil veya meslek grubunu düzelt.">
    <form className="job-search" onSubmit={e => { e.preventDefault(); change({ q: draft.trim() }) }}>
      <label>Başlık veya şirket<input value={draft} maxLength={150} onChange={e => setDraft(e.target.value)} /></label>
      <label>Durum<select value={filter.state} onChange={e => change({ state: e.target.value })}><option value="active">Yayında</option><option value="closed">Kapanmış</option><option value="hidden">Yöneticinin gizlediği</option><option value="">Tümü</option></select></label>
      <label>Meslek grubu<select value={filter.category} onChange={e => change({ category: e.target.value })}><option value="">Tümü</option><option value="none">Grupsuz</option>{categories.data?.items.map(c => <option key={c.code} value={c.code}>{c.name}</option>)}</select></label>
      {sources.data && <label>Kaynak<select value={filter.source} onChange={e => change({ source: e.target.value })}><option value="">Tümü</option>{sources.data.map(s => <option key={s.code} value={s.code}>{s.name}</option>)}</select></label>}
      <button className="button primary">Ara</button>
    </form>
    <Failure of={[visibility, remove, category]} />
    {list.isPending ? <div className="skeleton" /> : list.isError ? <Problem error={list.error} retry={() => list.refetch()} /> : <section className="profile-form">
      <p className="result-count">{num(list.data.total)} ilan</p>
      {!list.data.items.length && <p className="muted">Bu ölçütlere uyan ilan yok.</p>}
      {list.data.items.map(j => <div className="history-row" key={j.id}>
        <div className="row-main"><strong>{j.title}</strong><span>{j.company} · {j.location}</span>
          <small className="muted">Yayın {when(j.publishedAt)} · {(j.sources.length ? j.sources : [{ sourceCode: j.source, sourceName: j.source, url: '', isActive: true }]).map((s, i) => <span key={s.sourceCode + i}>{i > 0 && ', '}
            {httpsUrl(s.url) ? <a className="text-link" href={s.url} target="_blank" rel="noreferrer">{s.sourceName}</a> : s.sourceName}{!s.isActive && ' (kapandı)'}</span>)}</small></div>
        <div className="inline-actions">
          <select aria-label={'Meslek grubu: ' + j.title} value={j.category ?? ''} disabled={busy} onChange={e => category.mutate({ id: j.id, value: e.target.value })}>
            <option value="">{j.categoryLocked ? 'Otomatik belirle' : 'Grupsuz'}</option>{categories.data?.items.map(c => <option key={c.code} value={c.code}>{c.name}</option>)}</select>
          {(j.isHidden || j.isActive) && <button className="button secondary" disabled={busy} onClick={() => visibility.mutate({ id: j.id, isActive: j.isHidden })}>{j.isHidden ? 'Yayına al' : 'Yayından kaldır'}</button>}
          <button className="button secondary" disabled={busy} onClick={() => { if (window.confirm(`“${j.title}” silinsin mi? İlan kaynaktan yeniden gelse de gösterilmez.`)) remove.mutate(j.id) }}>Sil</button>
        </div></div>)}
      <Pager data={list.data} page={page} onPage={setPage} />
    </section>}
  </Page>
}

function SourceEditor({ source, close }: { source: HubSource; close: () => void }) {
  const [values, setValues] = useState({ intervalMinutes: String(source.intervalMinutes), priority: String(source.priority), staleAfterDays: String(source.staleAfterDays) })
  const companies = source.config.companies as Record<string, string> | undefined
  const hasCompanies = ['smartrecruiters', 'lever', 'greenhouse', 'ashby', 'workable', 'recruitee'].includes(source.adapter)
  const [list, setList] = useState(Object.entries(companies ?? {}).map(([k, v]) => `${k}=${v}`).join('\n'))
  const [error, setError] = useState('')
  const save = useAction((body: unknown) => send('PATCH', '/job-hub/sources/' + source.code, body), close)
  function submit(e: FormEvent) {
    e.preventDefault()
    const rows = list.split('\n').map(l => l.trim()).filter(Boolean).map(l => l.split(/=(.*)/s).map(x => x.trim()))
    if (hasCompanies && rows.some(r => !r[0] || !r[1])) { setError('Her satır kimlik=Şirket adı biçiminde olmalı.'); return }
    setError('')
    save.mutate({ ...Object.fromEntries(Object.entries(values).map(([k, v]) => [k, Number(v)])), ...(hasCompanies && { config: { ...source.config, companies: Object.fromEntries(rows) } }) })
  }
  return <form className="form-stack source-editor" onSubmit={submit}><div className="form-grid">
    <label>Eşitleme aralığı (dakika)<input type="number" min="30" max="10080" required value={values.intervalMinutes} onChange={e => setValues({ ...values, intervalMinutes: e.target.value })} /></label>
    <label>Öncelik (1–100)<input type="number" min="1" max="100" required value={values.priority} onChange={e => setValues({ ...values, priority: e.target.value })} /></label>
    <label>Görülmeyen ilan kaç günde kapansın<input type="number" min="1" max="90" required value={values.staleAfterDays} onChange={e => setValues({ ...values, staleAfterDays: e.target.value })} /></label>
    {hasCompanies && <label className="wide">Şirketler (her satırda kimlik=Şirket adı)<textarea rows={6} value={list} onChange={e => setList(e.target.value)} /></label>}
  </div>{error && <p className="field-error" role="alert">{error}</p>}<Failure of={[save]} />
    <div className="inline-actions"><button className="button primary" disabled={save.isPending}>Kaydet</button><button type="button" className="button secondary" onClick={close}>Vazgeç</button></div></form>
}
const emptySource = { code: '', name: '', adapter: 'career_page', hosts: '', urls: '', company: '' }
function NewSource() {
  const [form, setForm] = useState(emptySource)
  const lines = (text: string) => text.split(/[\n,]/).map(x => x.trim()).filter(Boolean)
  const create = useAction(() => send('POST', '/job-hub/sources', {
    code: form.code.trim(), name: form.name.trim(), adapter: form.adapter, allowedHosts: lines(form.hosts),
    config: form.adapter === 'push' ? {} : { urls: lines(form.urls), ...(form.company.trim() && { company: form.company.trim() }) },
  }), () => setForm(emptySource))
  const input = (key: keyof typeof form) => ({ value: form[key], onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }) })
  return <section className="profile-form form-stack"><h2><Plus size={18} /> Kaynak ekle</h2>
    <p className="muted">Yalnızca ilanlarını yayınlama iznin olan sayfa ve beslemeleri ekle. Servis robots.txt kurallarına uyar, giriş veya CAPTCHA isteyen sayfayı okumaz.</p>
    <form className="form-stack" onSubmit={e => { e.preventDefault(); create.mutate(undefined) }}><div className="form-grid">
      <label>Kaynak adı<input required minLength={2} maxLength={250} {...input('name')} /></label>
      <label>Kod (küçük harf, rakam, tire)<input required pattern="[a-z0-9]+(-[a-z0-9]+)*" maxLength={80} {...input('code')} /></label>
      <label>Tür<select {...input('adapter')}><option value="career_page">Şirket kariyer sayfası</option><option value="rss">RSS / Atom beslemesi</option><option value="push">İlanları kaynak gönderir</option></select></label>
      <label>İzinli alan adları<input required placeholder="kariyer.ornek.com" {...input('hosts')} /></label>
      {form.adapter !== 'push' && <><label>Şirket adı<input maxLength={250} {...input('company')} /></label>
        <label className="wide">Adresler (her satırda bir HTTPS adresi)<textarea required rows={3} {...input('urls')} /></label></>}
    </div><Failure of={[create]} />{create.isSuccess && <div className="success-box"><CheckCircle2 size={17} /> Kaynak eklendi. İlk eşitleme birkaç dakika içinde başlar.</div>}
      <button className="button primary" disabled={create.isPending}>Kaynağı ekle</button></form></section>
}
export function JobSourcesPage() {
  const sources = useSources()
  const [editing, setEditing] = useState('')
  const toggle = useAction(({ code, isEnabled }: { code: string; isEnabled: boolean }) => send('PATCH', '/job-hub/sources/' + code, { isEnabled }))
  const sync = useAction((code: string) => send('POST', `/job-hub/sources/${code}/sync`))
  return <Page title="İlan kaynakları" text="Kaynakları aç, kapat, ayarla veya hemen eşitle.">
    {sources.isPending ? <div className="skeleton" /> : sources.isError ? <Problem error={sources.error} retry={() => sources.refetch()} /> : <>
      <Failure of={[toggle, sync]} />
      <section className="profile-form">{sources.data.map(s => <div key={s.code}><div className="history-row">
        <div className="row-main"><strong>{s.name}</strong><span>{num(s.activeJobs)} açık ilan · {s.isEnabled ? `${s.intervalMinutes} dakikada bir` : 'Kapalı'} · Son başarı {when(s.lastSuccessAt)}</span>
          {!isReady(s) && <small className="muted">{s.accessNote}</small>}</div>
        <div className="inline-actions">
          {s.isRunning ? <Status value="running" /> : !isReady(s) && <Status value={s.accessStatus} />}
          {(isReady(s) || s.isEnabled) && <button className="button secondary" disabled={toggle.isPending} onClick={() => {
            if (!s.isEnabled || window.confirm(`${s.name} kapatılsın mı? Yalnızca bu kaynakta olan ${num(s.activeJobs)} ilana kadar ilan yayından kalkar.`)) toggle.mutate({ code: s.code, isEnabled: !s.isEnabled })
          }}>{s.isEnabled ? 'Kapat' : 'Aç'}</button>}
          {s.isEnabled && isReady(s) && s.adapter !== 'push' && <button className="button secondary" disabled={sync.isPending || s.isRunning} onClick={() => sync.mutate(s.code)}><RefreshCw size={15} /> Eşitle</button>}
          <button className="button secondary" aria-expanded={editing === s.code} onClick={() => setEditing(e => e === s.code ? '' : s.code)}>Ayarlar</button>
        </div></div>{editing === s.code && <SourceEditor source={s} close={() => setEditing('')} />}</div>)}</section>
      <NewSource /></>}
  </Page>
}
export function JobIntegrationsPage() {
  const sources = useSources()
  const groups: [string, (s: HubSource) => boolean][] = [
    ['Çalışan kaynaklar', s => s.isEnabled && isReady(s) && !s.consecutiveFailures], ['Hata veren kaynaklar', s => s.isEnabled && isReady(s) && s.consecutiveFailures > 0],
    ['Hazır ama kapalı', s => !s.isEnabled && isReady(s)], ['Erişim veya izin bekleyenler', s => !isReady(s)],
  ]
  return <Page title="Entegrasyon durumları" text="Hangi platforma gerçekten bağlıyız, hangisi neyi bekliyor.">
    {sources.isPending ? <div className="skeleton" /> : sources.isError ? <Problem error={sources.error} retry={() => sources.refetch()} /> : groups.map(([title, match]) => {
      const rows = sources.data.filter(match)
      return rows.length > 0 && <section className="profile-form" key={title}><h2>{title} ({rows.length})</h2>{rows.map(s => <div className="history-row" key={s.code}>
        <div className="row-main"><strong>{s.name}</strong><span>{s.accessNote}</span>{s.alternative && <small className="muted">Seçenek: {s.alternative}</small>}
          {s.consecutiveFailures > 0 && <small className="field-error">Art arda {s.consecutiveFailures} hata. {s.lastError}</small>}</div>
        <small className="muted">Son başarı {when(s.lastSuccessAt)}<br />Son hata {when(s.lastFailureAt)}</small><Status value={isReady(s) && s.consecutiveFailures ? 'failed' : s.accessStatus} /></div>)}</section>
    })}
  </Page>
}
export function JobSyncHistoryPage() {
  const [page, setPage] = useState(1), [source, setSource] = useState('')
  const sources = useSources()
  const list = useQuery({ queryKey: hubKey('history', source, page), queryFn: () => api<Paged<SyncRow>>('/admin/job-hub/sync-history' + query({ source, page })), retry: false, placeholderData: keepPreviousData })
  return <Page title="Veri toplama geçmişi" text="Her eşitlemede kaç ilan geldi, kaçı yeni, kaçı birleştirildi.">
    {list.isPending ? <div className="skeleton" /> : list.isError ? <Problem error={list.error} retry={() => list.refetch()} /> : <>
      <SourceSelect sources={sources.data} value={source} onChange={v => { setSource(v); setPage(1) }} />
      <section className="profile-form"><div className="table-scroll"><table className="data-table"><thead><tr><th>Kaynak</th><th>Başlangıç</th><th>Durum</th><th>Gelen</th><th>Yeni</th><th>Güncel</th><th>Aynı</th><th>Birleşen</th><th>Geçersiz</th><th>Kapanan</th></tr></thead>
        <tbody>{list.data.items.map(r => <tr key={r.id}><td><strong>{r.sourceName}</strong><br /><small className="muted">{{ manual: 'Elle', schedule: 'Zamanlanmış', scheduled: 'Zamanlanmış', push: 'Kaynak gönderdi' }[r.trigger] ?? r.trigger}</small></td><td>{when(r.startedAt)}</td>
          <td><Status value={r.status} />{r.error && <small className="field-error">{r.error}</small>}</td>{[r.fetched, r.created, r.updated, r.unchanged, r.merged, r.rejected, r.deactivated].map((n, i) => <td className="number" key={i}>{num(n)}</td>)}</tr>)}</tbody></table></div>
        {!list.data.items.length && <p className="muted">Henüz eşitleme yapılmadı.</p>}<Pager data={list.data} page={page} onPage={setPage} /></section></>}
  </Page>
}
function SourceSelect({ sources, value, onChange }: { sources?: HubSource[]; value: string; onChange: (value: string) => void }) {
  return <label className="narrow">Kaynak<select value={value} onChange={e => onChange(e.target.value)}><option value="">Tümü</option>{sources?.map(s => <option key={s.code} value={s.code}>{s.name}</option>)}</select></label>
}
export function JobErrorsPage() {
  const [page, setPage] = useState(1), [source, setSource] = useState(''), [level, setLevel] = useState('')
  const sources = useSources()
  const list = useQuery({ queryKey: hubKey('logs', source, level, page), queryFn: () => api<Paged<LogRow>>('/admin/job-hub/logs' + query({ source, level, page })), retry: false, placeholderData: keepPreviousData })
  return <Page title="Sistem hata kayıtları" text="İlan toplama sırasında oluşan hata ve uyarılar.">
    {list.isPending ? <div className="skeleton" /> : list.isError ? <Problem error={list.error} retry={() => list.refetch()} /> : <>
      <div className="inline-actions"><SourceSelect sources={sources.data} value={source} onChange={v => { setSource(v); setPage(1) }} />
        <label className="narrow">Düzey<select value={level} onChange={e => { setLevel(e.target.value); setPage(1) }}><option value="">Tümü</option><option value="error">Hata</option><option value="warning">Uyarı</option></select></label></div>
      <section className="profile-form">{list.data.items.map(l => <div className="history-row" key={l.id}><div className="row-main"><strong>{l.sourceName}</strong><span>{l.message}</span><small className="muted">{l.code} · {when(l.createdAt)}</small></div><Status value={l.level} /></div>)}
        {!list.data.items.length && <p className="muted">Kayıt yok.</p>}<Pager data={list.data} page={page} onPage={setPage} /></section></>}
  </Page>
}
function DuplicateSide({ job }: { job: HubJob }) {
  return <div className="duplicate-side"><strong>{job.title}</strong><span>{job.company?.name ?? 'Şirket belirtilmedi'}</span><span>{job.location}</span><small className="muted">Yayın {when(job.publishedAt)}</small>
    {job.sources.map(s => httpsUrl(s.url) && <a className="text-link" key={s.linkId} href={s.url} target="_blank" rel="noreferrer">{s.name} <ExternalLink size={13} /></a>)}</div>
}
export function JobDuplicatesPage() {
  const [page, setPage] = useState(1), [status, setStatus] = useState('pending')
  const list = useQuery({ queryKey: hubKey('duplicates', status, page), queryFn: () => api<Paged<Duplicate>>('/admin/job-hub/duplicates' + query({ status, page })), retry: false, placeholderData: keepPreviousData })
  const merge = useAction(({ id, keepId }: { id: string; keepId: string }) => send('POST', `/job-hub/duplicates/${id}/merge`, { keepId }))
  const reject = useAction((id: string) => send('POST', `/job-hub/duplicates/${id}/reject`))
  const busy = merge.isPending || reject.isPending
  return <Page title="Duplicate ilanlar" text="Açıkça aynı olan ilanlar kendiliğinden birleşir. Emin olunamayanlar burada karar bekler.">
    {list.isPending ? <div className="skeleton" /> : list.isError ? <Problem error={list.error} retry={() => list.refetch()} /> : <>
      <label className="narrow">Durum<select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}><option value="pending">Karar bekleyen</option><option value="merged">Birleştirilen</option><option value="rejected">Farklı ilan denilen</option></select></label>
      <Failure of={[merge, reject]} />
      {!list.data.items.length && <div className="empty-state"><h2>Kayıt yok</h2><p>Bu durumda ilan çifti bulunmuyor.</p></div>}
      {list.data.items.map(d => <article className="dashboard-card" key={d.id}><strong>Benzerlik %{Math.round(d.score * 100)}</strong>
        <div className="duplicate-pair"><DuplicateSide job={d.jobA} /><DuplicateSide job={d.jobB} /></div>
        {d.status === 'pending' && <div className="inline-actions"><button className="button primary" disabled={busy} onClick={() => merge.mutate({ id: d.id, keepId: d.jobA.id })}>Birleştir, soldakini koru</button>
          <button className="button secondary" disabled={busy} onClick={() => merge.mutate({ id: d.id, keepId: d.jobB.id })}>Birleştir, sağdakini koru</button>
          <button className="button secondary" disabled={busy} onClick={() => reject.mutate(d.id)}>Farklı ilanlar</button></div>}</article>)}
      <Pager data={list.data} page={page} onPage={setPage} /></>}
  </Page>
}
function CompanyEditor({ company, others, close }: { company: CompanyRow; others: CompanyRow[]; close: () => void }) {
  const [name, setName] = useState(company.name), [logoUrl, setLogo] = useState(company.logoUrl ?? ''), [isVerified, setVerified] = useState(company.isVerified), [keepId, setKeep] = useState('')
  const save = useAction(() => send('PATCH', '/job-hub/companies/' + company.id, { name: name.trim(), logoUrl: logoUrl.trim(), isVerified }), close)
  const merge = useAction(() => send('POST', `/job-hub/companies/${company.id}/merge`, { keepId }), close)
  return <form className="form-stack source-editor" onSubmit={e => { e.preventDefault(); save.mutate(undefined) }}><div className="form-grid">
    <label>Şirket adı<input required minLength={2} maxLength={250} value={name} onChange={e => setName(e.target.value)} /></label>
    <label>Logo adresi (HTTPS)<input type="url" pattern="https://.*" maxLength={1000} value={logoUrl} onChange={e => setLogo(e.target.value)} /></label>
    <label className="check-label"><input type="checkbox" checked={isVerified} onChange={e => setVerified(e.target.checked)} /> Doğrulanmış şirket</label></div>
    <Failure of={[save, merge]} />
    <div className="inline-actions"><button className="button primary" disabled={save.isPending}>Kaydet</button><button type="button" className="button secondary" onClick={close}>Vazgeç</button>
      <select aria-label="Birleştirilecek şirket" value={keepId} onChange={e => setKeep(e.target.value)}><option value="">Şu şirketle birleştir…</option>{others.filter(o => o.id !== company.id).map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select>
      <button type="button" className="button secondary" disabled={!keepId || merge.isPending} onClick={() => { if (window.confirm(`${company.name} ilanları seçilen şirkete taşınsın mı? Bu işlem geri alınamaz.`)) merge.mutate(undefined) }}>Birleştir</button></div></form>
}
export function JobCompaniesPage() {
  const [page, setPage] = useState(1), [draft, setDraft] = useState(''), [q, setQ] = useState(''), [editing, setEditing] = useState('')
  const list = useQuery({ queryKey: hubKey('companies', q, page), queryFn: () => api<Paged<CompanyRow>>('/admin/job-hub/companies' + query({ q, page })), retry: false, placeholderData: keepPreviousData })
  return <Page title="Şirket yönetimi" text="Şirket adını, logosunu ve doğrulama durumunu düzenle, aynı şirketin farklı yazımlarını birleştir.">
    {list.isPending ? <div className="skeleton" /> : list.isError ? <Problem error={list.error} retry={() => list.refetch()} /> : <>
      <form className="job-search" onSubmit={e => { e.preventDefault(); setQ(draft.trim()); setPage(1); setEditing('') }}><label>Şirket adı<input value={draft} maxLength={120} onChange={e => setDraft(e.target.value)} /></label><button className="button primary">Ara</button></form>
      <section className="profile-form"><p className="result-count">{num(list.data.total)} şirket</p>{list.data.items.map(c => <div key={c.id}><div className="history-row"><div className="row-main"><strong>{c.name}</strong><span>{num(c.activeJobs)} açık, toplam {num(c.totalJobs)} ilan{c.isVerified && ' · Doğrulanmış'}</span></div>
        <button className="button secondary" aria-expanded={editing === c.id} onClick={() => setEditing(e => e === c.id ? '' : c.id)}>Düzenle</button></div>
        {editing === c.id && <CompanyEditor company={c} others={list.data.items} close={() => setEditing('')} />}</div>)}<Pager data={list.data} page={page} onPage={setPage} /></section></>}
  </Page>
}
export function JobCategoriesPage() {
  const categories = useCategories()
  return <Page title="İlan kategorileri" text="İlanlar başlığına göre meslek gruplarına ayrılır. Yanlış grubu İlan yönetimi ekranından düzeltebilirsin, düzeltme sonraki eşitlemede korunur.">
    {categories.isPending ? <div className="skeleton" /> : categories.isError ? <Problem error={categories.error} retry={() => categories.refetch()} /> :
      <section className="profile-form"><div className="table-scroll"><table className="data-table"><thead><tr><th>Meslek grubu</th><th>Açık ilan</th><th>Elle düzeltilen</th></tr></thead><tbody>
        {categories.data.items.map(c => <tr key={c.code}><td>{c.name}</td><td className="number">{num(c.count)}</td><td className="number">{num(c.locked)}</td></tr>)}
        <tr><td><strong>Grupsuz</strong></td><td className="number">{num(categories.data.uncategorized)}</td><td /></tr></tbody></table></div></section>}
  </Page>
}

const shortDay = (day: string) => new Date(day + 'T12:00:00Z').toLocaleDateString('tr-TR', { day: 'numeric', month: 'short', timeZone: 'UTC' })
export function DailyChart({ days }: { days: JobStats['daily'] }) {
  const max = Math.max(1, ...days.map(d => d.count))
  const peak = days.findIndex(d => d.count === max)
  return <figure className="day-chart"><figcaption>Son 14 günde eklenen ilanlar</figcaption>
    <div className="day-bars">{days.map((d, i) => <div className="day-slot" key={d.day} tabIndex={0} aria-label={`${shortDay(d.day)}: ${num(d.count)} ilan`} data-tip={`${shortDay(d.day)} · ${num(d.count)}`}>
      {d.count > 0 && (i === peak || i === days.length - 1) && <small>{num(d.count)}</small>}<div className="day-bar" style={{ height: `${d.count / max * 100}%` }} /></div>)}</div>
    <div className="day-axis" aria-hidden="true"><span>{days[0] && shortDay(days[0].day)}</span><span>Bugün</span></div></figure>
}
export function JobStatsPage() {
  const stats = useStats()
  const hub = useQuery({ queryKey: hubKey('stats'), queryFn: () => api<HubStats>('/admin/job-hub/stats'), enabled: stats.data?.hubConfigured === true, retry: false })
  if (stats.isPending) return <div className="skeleton" />
  if (stats.isError) return <Problem error={stats.error} retry={() => stats.refetch()} />
  const s = stats.data, top = Math.max(1, ...s.sources.map(x => x.count))
  const tiles: [string, number][] = [['Toplam ilan', s.totalJobs], ['Açık ilan', s.activeJobs], ['Bugün eklenen', s.newToday], ['Birden çok kaynakta', s.multiSourceJobs], ['Kullanıcı', s.users], ['Favori', s.savedJobs], ['Kayıtlı arama', s.savedSearches], ['Bugünkü eşleşme bildirimi', s.alertsToday]]
  if (hub.data) tiles.push(['Karar bekleyen duplicate', hub.data.pendingDuplicates], ['Son 24 saatte hata', hub.data.errorsLast24h], ['Şirket', hub.data.companies])
  return <Page title="İlan istatistikleri" text="İlan havuzunun ve kullanımın güncel durumu.">
    {!s.hubConfigured && <div className="notice subdued"><AlertTriangle size={16} /> İlan servisi bağlı değil. Sayılar API içindeki kaynaklardan geliyor.</div>}
    {hub.isError && <Problem error={hub.error} retry={() => hub.refetch()} />}
    <div className="stat-grid">{tiles.map(([label, value]) => <article className="dashboard-card" key={label}><small className="muted">{label}</small><h2>{num(value)}</h2></article>)}</div>
    <section className="profile-form"><DailyChart days={s.daily} /></section>
    <section className="profile-form"><h2>Kaynaklara göre açık ilan</h2>{s.sources.length ? <table className="data-table bar-table"><thead><tr><th>Kaynak</th><th>Açık ilan</th><th>Bugün</th></tr></thead>
      <tbody>{s.sources.map(x => <tr key={x.name}><td>{x.name}</td><td><span className="bar-cell"><span className="bar" style={{ width: `${x.count / top * 70}%` }} />{num(x.count)}</span></td><td className="number">{num(x.newToday)}</td></tr>)}</tbody></table> : <p className="muted">Açık ilan yok.</p>}</section>
    <section className="profile-form"><h2>En çok aranan pozisyonlar (30 gün)</h2>{s.topSearches.length ? s.topSearches.map(t => <div className="history-row" key={t.term}><strong>{t.term}</strong><span>{num(t.count)} arama</span></div>) : <p className="muted">Henüz arama kaydı yok.</p>}</section>
  </Page>
}
