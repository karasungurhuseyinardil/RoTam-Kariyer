import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bookmark, BriefcaseBusiness, CheckCircle2, ClipboardList, FileBarChart2, Map, MessageSquareQuote, Sparkles, Trash2 } from 'lucide-react'
import { Link } from 'react-router-dom'
import { api, ApiError } from '../../api'
import { AiConsentPanel } from '../../intelligence-pages'

type SavedJobItem = {
  id: string; kind: 'Private' | 'Public'; jobId: string; title: string
  organization: string; location: string; applicationDeadline: string | null; isActive: boolean; createdAt: string
}
type ApplicationItem = {
  id: string; kind: 'Private' | 'Public'; jobId: string; title: string
  organization: string; status: string; notes: string | null; appliedAt: string | null; updatedAt: string
}
type RecommendationItem = { id: string; title: string; createdAt: string; content: string }

const statusLabels: Record<string, string> = {
  Draft: 'Taslak', Applied: 'Başvuruldu', Interview: 'Mülakat',
  Offer: 'Teklif', Rejected: 'Olumsuz', Withdrawn: 'Geri çekildi',
}
const dateText = (v?: string | null) =>
  v ? new Date(v).toLocaleDateString('tr-TR', { timeZone: 'Europe/Istanbul' }) : 'Belirtilmedi'

function GateNotice({ error, retry }: { error: unknown; retry: () => void }) {
  if (error instanceof ApiError && error.status === 403) {
    return <div className="notice"><p>Bu modül için uygun aktif üyelik paketi gerekiyor.</p>
      <Link className="button secondary" to="/paketler">Paketleri incele</Link></div>
  }
  return <div className="notice"><p>{error instanceof Error ? error.message : 'Veriler alınamadı.'}</p>
    <button className="button secondary" onClick={retry}>Tekrar dene</button></div>
}

export function SavedJobsPage() {
  const client = useQueryClient()
  const list = useQuery({ queryKey: ['saved-jobs'], queryFn: () => api<SavedJobItem[]>('/me/saved-jobs'), retry: false })
  const remove = useMutation({
    mutationFn: (id: string) => api('/me/saved-jobs/' + id, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['saved-jobs'] }),
  })
  return <>
    <div className="member-heading"><div className="kicker">TAKİP</div><h1>Kayıtlı ilanlarım</h1><p>İlgilendiğin kamu ve özel sektör ilanlarını tek yerden yönet.</p></div>
    {list.isPending ? <div className="skeleton" /> : list.isError ? <GateNotice error={list.error} retry={() => list.refetch()} /> :
      list.data.length === 0 ? <div className="empty-state"><span className="feature-icon blue"><Bookmark size={23} /></span>
        <h2>Henüz kayıtlı ilan yok</h2><p>İlan keşfinden beğendiğin ilanları kaydedebilirsin.</p>
        <Link className="button primary" to="/ilanlar">İlan keşfine git</Link></div> :
      <div className="job-list">{list.data.map(item => <article className="job-card" key={item.id}>
        <div className="job-card-icon"><BriefcaseBusiness size={22} /></div>
        <div className="job-card-content">
          <div className="job-source">{item.kind === 'Public' ? 'Kamu' : 'Özel sektör'} · {item.isActive ? 'Aktif' : 'Süresi doldu'}</div>
          <h2>{item.title}</h2>
          <p>{item.organization} · {item.location}</p>
          <small className="muted">Son başvuru {dateText(item.applicationDeadline)} · Kayıt {dateText(item.createdAt)}</small>
        </div>
        <div className="inline-actions">
          <Link className="button secondary" to={`/ilanlar/${item.kind === 'Public' ? 'kamu' : 'ozel'}/${item.jobId}`}>Detay</Link>
          <button className="button secondary" disabled={remove.isPending} onClick={() => remove.mutate(item.id)}><Trash2 size={16} /> Kaldır</button>
        </div>
      </article>)}</div>}
  </>
}

export function ApplicationsPage() {
  const client = useQueryClient()
  const list = useQuery({ queryKey: ['applications'], queryFn: () => api<ApplicationItem[]>('/me/applications'), retry: false })
  const [editing, setEditing] = useState<string | null>(null)
  const [status, setStatus] = useState('Applied')
  const [notes, setNotes] = useState('')

  const update = useMutation({
    mutationFn: (id: string) => api('/me/applications/' + id, { method: 'PATCH', body: JSON.stringify({ status, notes }) }),
    onSuccess: () => { setEditing(null); client.invalidateQueries({ queryKey: ['applications'] }) },
  })
  const remove = useMutation({
    mutationFn: (id: string) => api('/me/applications/' + id, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['applications'] }),
  })

  return <>
    <div className="member-heading"><div className="kicker">BAŞVURULAR</div><h1>Başvuru takip sistemi</h1><p>Başvuru süreçlerini aşama ve notlarla takip et.</p></div>
    {list.isPending ? <div className="skeleton" /> : list.isError ? <GateNotice error={list.error} retry={() => list.refetch()} /> :
      list.data.length === 0 ? <div className="empty-state"><span className="feature-icon teal"><ClipboardList size={23} /></span>
        <h2>Henüz başvuru kaydı yok</h2><p>İlan detay sayfasından başvurularını takibe alabilirsin.</p>
        <Link className="button primary" to="/ilanlar">İlanlara göz at</Link></div> :
      <div className="job-list">{list.data.map(app => <article className="dashboard-card" key={app.id}>
        <div className="job-source">{app.kind === 'Public' ? 'Kamu' : 'Özel sektör'} · {statusLabels[app.status] || app.status}</div>
        <h2>{app.title}</h2>
        <p>{app.organization} · Güncelleme {dateText(app.updatedAt)}</p>
        {app.notes && <p className="prewrap">{app.notes}</p>}
        {editing === app.id ? <div className="form-stack">
          <label>Durum<select value={status} onChange={e => setStatus(e.target.value)}>
            {Object.entries(statusLabels).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select></label>
          <label>Notlar<textarea rows={3} maxLength={2000} value={notes} onChange={e => setNotes(e.target.value)} /></label>
          <div className="inline-actions">
            <button className="button primary" disabled={update.isPending} onClick={() => update.mutate(app.id)}>Kaydet</button>
            <button className="button secondary" onClick={() => setEditing(null)}>Vazgeç</button>
          </div>
        </div> : <div className="inline-actions">
          <Link className="button secondary" to={`/ilanlar/${app.kind === 'Public' ? 'kamu' : 'ozel'}/${app.jobId}`}>İlanı aç</Link>
          <button className="button secondary" onClick={() => { setEditing(app.id); setStatus(app.status); setNotes(app.notes || '') }}>Durumu güncelle</button>
          <button className="button secondary" disabled={remove.isPending} onClick={() => remove.mutate(app.id)}><Trash2 size={16} /> Sil</button>
        </div>}
      </article>)}</div>}
    {(update.isError || remove.isError) && <div className="error-box">{(update.error || remove.error)?.message}</div>}
  </>
}

export function CareerToolsPage() {
  const client = useQueryClient()
  const [tab, setTab] = useState<'roadmap' | 'interview' | 'report'>('roadmap')
  const [targetRole, setTargetRole] = useState('')
  const [focus, setFocus] = useState('')

  const roadmaps = useQuery({ queryKey: ['roadmap'], queryFn: () => api<RecommendationItem[]>('/me/roadmap'), enabled: tab === 'roadmap', retry: false })
  const interviews = useQuery({ queryKey: ['interviews'], queryFn: () => api<RecommendationItem[]>('/me/interviews'), enabled: tab === 'interview', retry: false })
  const reports = useQuery({ queryKey: ['career-report'], queryFn: () => api<RecommendationItem[]>('/me/career-report'), enabled: tab === 'report', retry: false })

  const genRoadmap = useMutation({
    mutationFn: () => api<RecommendationItem>('/me/roadmap', { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['roadmap'] }),
  })
  const genInterview = useMutation({
    mutationFn: () => api<RecommendationItem>('/me/interviews/simulate', { method: 'POST', body: JSON.stringify({ targetRole: targetRole || null, focus: focus || null }) }),
    onSuccess: () => { setTargetRole(''); setFocus(''); client.invalidateQueries({ queryKey: ['interviews'] }) },
  })
  const genReport = useMutation({
    mutationFn: () => api<RecommendationItem>('/me/career-report', { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['career-report'] }),
  })

  const currentQuery = tab === 'roadmap' ? roadmaps : tab === 'interview' ? interviews : reports
  const currentGen = tab === 'roadmap' ? genRoadmap : tab === 'interview' ? genInterview : genReport

  return <>
    <div className="member-heading"><div className="kicker">ROTAM AI ARAÇLARI</div><h1>Kariyer yol haritası ve mülakat</h1>
      <p>Kişiselleştirilmiş gelişim planı, mülakat simülasyonu ve kariyer değerlendirme raporu.</p></div>
    <div className="job-tabs" role="tablist">
      <button role="tab" aria-selected={tab === 'roadmap'} className={tab === 'roadmap' ? 'selected' : ''} onClick={() => setTab('roadmap')}><Map size={17} /> Yol haritası</button>
      <button role="tab" aria-selected={tab === 'interview'} className={tab === 'interview' ? 'selected' : ''} onClick={() => setTab('interview')}><MessageSquareQuote size={17} /> Mülakat simülasyonu</button>
      <button role="tab" aria-selected={tab === 'report'} className={tab === 'report' ? 'selected' : ''} onClick={() => setTab('report')}><FileBarChart2 size={17} /> Kariyer raporu</button>
    </div>

    {currentQuery.isPending ? <div className="skeleton" /> : currentQuery.isError ? <GateNotice error={currentQuery.error} retry={() => currentQuery.refetch()} /> : <>
      <div className="profile-form form-stack">
        {tab === 'interview' && <div className="form-grid">
          <label>Hedef pozisyon<input maxLength={150} placeholder="Örn. Kıdemli .NET Geliştirici" value={targetRole} onChange={e => setTargetRole(e.target.value)} /></label>
          <label>Odak alanı<input maxLength={400} placeholder="Örn. Sistem tasarımı, davranışsal sorular" value={focus} onChange={e => setFocus(e.target.value)} /></label>
        </div>}
        <button className="button primary" disabled={currentGen.isPending} onClick={() => currentGen.mutate()}>
          <Sparkles size={17} /> {currentGen.isPending ? 'Hazırlanıyor…' : tab === 'roadmap' ? 'Yeni yol haritası oluştur' : tab === 'interview' ? 'Mülakat simülasyonu başlat' : 'Kariyer raporu üret'}
        </button>
        {currentGen.isError && <div className="error-box">{currentGen.error.message}</div>}
        {currentGen.isSuccess && <div className="success-box"><CheckCircle2 size={18} /> İçerik başarıyla oluşturuldu.</div>}
      </div>

      {currentQuery.data.length === 0 ? <div className="empty-state"><h2>Henüz kayıt bulunmuyor</h2><p>Yukarıdaki düğmeyle ilk çıktını oluşturabilirsin.</p></div> :
        <div className="job-list">{currentQuery.data.map(item => <article className="dashboard-card" key={item.id}>
          <small className="muted">{dateText(item.createdAt)}</small>
          <h2>{item.title}</h2>
          <p className="prewrap">{item.content}</p>
        </article>)}</div>}
    </>}
    <AiConsentPanel />
  </>
}
