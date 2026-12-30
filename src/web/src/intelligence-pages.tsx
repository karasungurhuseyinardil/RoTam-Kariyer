import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router-dom'
import { FileText, MessageCircle, RefreshCw, Send, Sparkles, Trash2, Upload } from 'lucide-react'
import { api, ApiError } from './api'
import { useMembership } from './auth'
import { PlansLink } from './sales'

type Consent = { providerId: string; providerName: string; configured: boolean; granted: boolean; updatedAt: string | null }
export type Draft = { summary: string; skills: string[]; experienceMonths: number | null; education: string; goals: string[] }
type Cv = { id: string; format: string; size: number; createdAt: string; analyzedAt: string | null }
const errorText = (error: unknown) => error instanceof Error ? error.message : 'İşlem tamamlanamadı.'
const date = (value: string) => new Date(value).toLocaleDateString('tr-TR', { timeZone: 'Europe/Istanbul' })
function AccessError({ error, retry }: { error: unknown; retry: () => void }) {
  return <div className="notice">{error instanceof ApiError && error.status === 403 ?
    <><p>Bu özellik için ilgili aktif üyelik gerekiyor.</p><PlansLink /></> :
    <><p>{errorText(error)}</p><button className="button secondary" onClick={retry}>Tekrar dene</button></>}</div>
}
function Heading({ title, text }: { title: string; text: string }) {
  return <div className="member-heading"><div className="kicker">ROTAM AI</div><h1>{title}</h1><p>{text}</p></div>
}
const useConsent = () => useQuery({ queryKey: ['ai-consent'], queryFn: () => api<Consent>('/me/ai/consent'), retry: false })
/** AI sağlayıcısı bağlı değilse veya üyede paket yoksa AI seçenekleri gösterilmez. */
function useAiReady() {
  const { isPaidMember, account } = useMembership()
  const configured = !!useConsent().data?.configured
  return configured && (isPaidMember || !!account?.roles.includes('Admin'))
}
export function AiConsentPanel() {
  const client = useQueryClient()
  const consent = useConsent()
  const [checked, setChecked] = useState(false)
  const update = useMutation({
    mutationFn: (granted: boolean) => api('/me/ai/consent', { method: 'PUT',
      body: JSON.stringify({ providerId: consent.data?.providerId, granted }) }),
    onSuccess: () => { setChecked(false); client.invalidateQueries({ queryKey: ['ai-consent'] }) },
  })
  // Verilmiş onay, sağlayıcı kapalıyken de geri alınabilmelidir.
  if (!consent.data || (!consent.data.configured && !consent.data.granted)) return null
  return <section className="dashboard-card consent-card"><span className="feature-icon teal"><Sparkles size={22} /></span><h2>AI veri aktarımı</h2>
    <p>Sağlayıcı {consent.data.providerName}. İsteğin üzerine CV metni, kariyer ve KPSS profil bilgileri, sohbet ve seçilen ilan bağlamı bu sağlayıcıya gönderilebilir. Kişisel iletişim bilgileri azaltılır. Aktarım ve sağlayıcı kullanımı için işletmenin hukuki değerlendirmesi gerekir.</p>
        {consent.data.granted ? <div className="inline-actions"><span className="success-box">Onay verildi</span>
            <button className="button secondary" disabled={update.isPending} onClick={() => update.mutate(false)}>Onayı geri al</button></div> :
          <><label className="check-label"><input type="checkbox" checked={checked} onChange={e => setChecked(e.target.checked)} /> Belirtilen sağlayıcıya bu verilerin gönderilmesini onaylıyorum.</label>
            <button className="button secondary" disabled={!checked || update.isPending} onClick={() => update.mutate(true)}>Onayı kaydet</button></>}
        {update.isError && <div className="error-box">{errorText(update.error)}</div>}
  </section>
}
function DraftView({ draft }: { draft: Draft }) {
  const client = useQueryClient(), navigate = useNavigate()
  return <div className="notice draft-view"><strong>İncelenecek profil taslağı</strong><p>{draft.summary}</p>
    <p>Beceriler · {draft.skills.join(', ') || 'Belirtilmedi'}</p><p>Deneyim · {draft.experienceMonths ?? 'Belirtilmedi'} ay</p>
    <p>Eğitim · {draft.education || 'Belirtilmedi'}</p><p>Hedefler · {draft.goals.join(', ') || 'Belirtilmedi'}</p>
    <small>Öneriler otomatik olarak profiline yazılmaz. Doğruluğunu kontrol et.</small>
    <button className="button secondary" onClick={() => { client.setQueryData(['profile-import'], draft); navigate('/panel/profil') }}>Profil formuna aktar</button></div>
}
export function CvPage() {
  const client = useQueryClient()
  const cvs = useQuery({ queryKey: ['cvs'], queryFn: () => api<Cv[]>('/me/cvs'), retry: false })
  const [file, setFile] = useState<File | null>(null)
  const [draft, setDraft] = useState<Draft | null>(null)
  const upload = useMutation({
    mutationFn: (f: File) => { const body = new FormData(); body.append('file', f); return api('/me/cvs', { method: 'POST', body }) },
    onSuccess: () => { setFile(null); client.invalidateQueries({ queryKey: ['cvs'] }) },
  })
  const analyze = useMutation({ mutationFn: (id: string) => api<Draft>('/me/cvs/' + id + '/analyze', { method: 'POST' }),
    onSuccess: data => { setDraft(data); client.invalidateQueries({ queryKey: ['cvs'] }) } })
  const view = useMutation({ mutationFn: (id: string) => api<Draft>('/me/cvs/' + id + '/analysis'), onSuccess: setDraft })
  const viewProfile = useMutation({ mutationFn: () => api<Draft>('/me/profile/analysis'), onSuccess: setDraft })
  const remove = useMutation({ mutationFn: (id: string) => api('/me/cvs/' + id, { method: 'DELETE' }),
    onSuccess: () => { setDraft(null); client.invalidateQueries({ queryKey: ['cvs'] }) } })
  const profile = useMutation({ mutationFn: () => api<Draft>('/me/profile/analyze', { method: 'POST' }), onSuccess: setDraft })
  return <><Heading title="CV ve profil analizi" text="CV dosyanı güvenli biçimde sakla ve profil önerilerini incele." />
    {cvs.isPending ? <div className="skeleton" /> : cvs.isError ? <AccessError error={cvs.error} retry={() => cvs.refetch()} /> :
      <div className="profile-form">
        <form className="inline-actions" onSubmit={e => { e.preventDefault(); if (file) upload.mutate(file) }}>
          <label>PDF veya DOCX · en fazla 5 MB<input type="file" accept=".pdf,.docx" onChange={e => setFile(e.target.files?.[0] || null)} /></label>
          <button className="button primary" disabled={!file || upload.isPending}><Upload size={17} /> CV yükle</button>
        </form>
        {cvs.data.length === 0 && <p className="muted">Henüz CV yüklemedin.</p>}
        {cvs.data.map(cv => <div className="history-row" key={cv.id}><span><FileText size={18} /> {cv.format.toUpperCase()} · {date(cv.createdAt)}</span>
          <div className="inline-actions"><button className="button secondary" disabled={analyze.isPending} onClick={() => analyze.mutate(cv.id)}>Analiz et</button>
            {cv.analyzedAt && <button className="button secondary" onClick={() => view.mutate(cv.id)}>Son analizi gör</button>}
            <button className="button secondary" disabled={remove.isPending} onClick={() => { if (window.confirm('Bu CV kalıcı olarak silinsin mi?')) remove.mutate(cv.id) }}><Trash2 size={16} /> Sil</button></div></div>)}
        <div className="inline-actions"><button className="button secondary" disabled={profile.isPending} onClick={() => profile.mutate()}>Kariyer profilimi analiz et</button>
          <button className="button secondary" onClick={() => viewProfile.mutate()}>Son profil analizini gör</button></div>
        {[upload, analyze, remove, profile, view, viewProfile].filter(m => m.isError).map((m, i) => <div className="error-box" key={i}>{errorText(m.error)}</div>)}
        {draft && <DraftView draft={draft} />}
      </div>}
    <AiConsentPanel />
  </>
}

type Component = { name: string; score: number | null; weight: number; explanation: string }
type Match = { id: string; title: string; company: string; companyLogoUrl: string | null; location: string; workModel: string; level: string; limitedData: boolean; weightVersion: number; calculatedAt: string
  result: { score: number; coverage: number; matchedSkills: string[]; missingSkills: string[]; components: Component[]; semanticUsed: boolean } }
export function MatchesPage() {
  const client = useQueryClient()
  const aiReady = useAiReady()
  const [semantic, setSemantic] = useState(false)
  const [page, setPage] = useState(1)
  const [minScore, setMinScore] = useState(0)
  const [explanation, setExplanation] = useState<{ id: string; text: string } | null>(null)
  const matches = useQuery({ queryKey: ['matches', page, minScore], queryFn: () => api<Match[]>(`/me/matches?page=${page}&minScore=${minScore}`), retry: false })
  const refresh = useMutation({ mutationFn: () => api<{ count: number }>('/me/matches/refresh', {
    method: 'POST', body: JSON.stringify({ semantic }),
  }), onSuccess: () => { setPage(1); client.invalidateQueries({ queryKey: ['matches'] }) } })
  const explain = useMutation({ mutationFn: (id: string) => api<{ explanation: string }>('/me/matches/' + id + '/explain', { method: 'POST' }),
    onSuccess: (data, id) => setExplanation({ id, text: data.explanation }) })
  return <><Heading title="İş eşleşmelerim" text="Profilinle ilanları karşılaştır, puanın bileşenlerini incele." />
    <div className="profile-form">{aiReady && <label className="check-label"><input type="checkbox" checked={semantic} onChange={e => setSemantic(e.target.checked)} /> Anlamsal AI benzerliğini kullan</label>}
      <p className="muted">{aiReady && 'Anlamsal işlem sağlayıcı onayı ve AI kotası gerektirir. '}Sonuç işe alınma olasılığı değildir.</p>
      <button className="button primary" disabled={refresh.isPending} onClick={() => refresh.mutate()}><RefreshCw size={16} /> {refresh.isPending ? 'Hesaplanıyor…' : 'Eşleşmeleri hesapla'}</button>
      {refresh.isError && <div className="error-box">{errorText(refresh.error)}</div>}
    </div>
    <div className="job-tabs" role="group" aria-label="Uyum düzeyi" style={{ marginTop: 18 }}>{([[0, 'Tümü'], [95, 'Çok yüksek (95+)'], [80, 'Yüksek (80+)'], [60, 'Orta ve üstü (60+)']] as const).map(([value, label]) =>
      <button type="button" key={value} aria-pressed={minScore === value} className={minScore === value ? 'selected' : ''} onClick={() => { setMinScore(value); setPage(1) }}>{label}</button>)}</div>
    {matches.isPending ? <div className="skeleton" /> : matches.isError ? <AccessError error={matches.error} retry={() => matches.refetch()} /> :
      matches.data.length === 0 ? <div className="empty-state"><h2>{minScore ? 'Bu düzeyde eşleşme yok' : 'Henüz eşleşme yok'}</h2><p>{minScore ? 'Daha düşük bir düzey seçebilir veya profilini tamamlayabilirsin.' : 'Profilini tamamlayıp eşleşmeleri hesaplayabilirsin.'}</p></div> :
      <div className="job-list">{matches.data.map(m => <article className="dashboard-card" key={m.id}><div className="job-source">Uyum %{m.result.score} · {m.level}</div>
        <h2>{m.title}</h2><p>{m.company} · {m.location}{m.workModel !== 'Belirtilmedi' && ' · ' + m.workModel}</p>
        {m.limitedData && <p className="muted">Puan sınırlı bilgiye dayanıyor (veri kapsamı %{m.result.coverage}). Eksik bilgiler puanı düşürmez, <Link className="text-link" to="/panel/profil">profilini tamamlarsan</Link> sonuç netleşir.</p>}
        <ul className="check-list">{m.result.components.map(c => <li key={c.name}><b>{c.name}</b> · {c.score === null ? 'Veri yok' : '%' + c.score} · ağırlık {c.weight} — {c.explanation}</li>)}</ul>
        <p>Eşleşen beceriler · {m.result.matchedSkills.join(', ') || 'Yok'}</p><p>Eksik beceriler · {m.result.missingSkills.join(', ') || 'Yok'}</p>
        <div className="inline-actions"><Link className="text-link" to={'/ilanlar/ozel/' + m.id}>İlanı aç</Link>
          {aiReady && <button className="button secondary" disabled={explain.isPending} onClick={() => explain.mutate(m.id)}>AI açıklaması</button>}</div>
        {explanation?.id === m.id && <div className="notice">{explanation.text}</div>}
      </article>)}
        <div className="pagination"><button className="button secondary" disabled={page === 1} onClick={() => setPage(p => p - 1)}>Önceki</button>
          <span>{page}</span><button className="button secondary" disabled={matches.data.length < 20} onClick={() => setPage(p => p + 1)}>Sonraki</button></div>
      </div>}
    {explain.isError && <div className="error-box">{errorText(explain.error)}</div>}
    <AiConsentPanel />
  </>
}

type Conversation = { id: string; createdAt: string }
type Message = { id: string; role: string; content: string; createdAt: string }
type JobChoice = { id: string; title: string; company: string }
export function ChatPage() {
  const client = useQueryClient()
  const [selected, setSelected] = useState<string | null>(null)
  const [message, setMessage] = useState('')
  const [jobQuery, setJobQuery] = useState('')
  const [jobFilter, setJobFilter] = useState('')
  const [jobs, setJobs] = useState<JobChoice[]>([])
  const [draft, setDraft] = useState<Draft | null>(null)
  const choices = useQuery({ queryKey: ['chat-job-choices', jobFilter], enabled: !!jobFilter,
    queryFn: () => api<{ items: JobChoice[] }>('/jobs?' + new URLSearchParams({ q: jobFilter, size: '20' })), retry: false })
  const conversations = useQuery({ queryKey: ['conversations'], queryFn: () => api<Conversation[]>('/me/conversations'), retry: false })
  const messages = useQuery({ queryKey: ['messages', selected], enabled: !!selected,
    queryFn: () => api<Message[]>('/me/conversations/' + selected + '/messages'), retry: false })
  const create = useMutation({ mutationFn: () => api<Conversation>('/me/conversations', { method: 'POST' }),
    onSuccess: data => { setSelected(data.id); client.invalidateQueries({ queryKey: ['conversations'] }) } })
  const send = useMutation({ mutationFn: ({ id, text }: { id: string; text: string }) =>
    api('/me/conversations/' + id + '/messages', { method: 'POST', body: JSON.stringify({ message: text, jobIds: jobs.map(j => j.id) }) }),
    onSuccess: () => { setMessage(''); setJobs([]); setJobFilter(''); setJobQuery(''); client.invalidateQueries({ queryKey: ['messages', selected] }) } })
  const remove = useMutation({ mutationFn: (id: string) => api('/me/conversations/' + id, { method: 'DELETE' }),
    onSuccess: () => { setSelected(null); client.invalidateQueries({ queryKey: ['conversations'] }) } })
  const profileDraft = useMutation({ mutationFn: (id: string) => api<Draft>('/me/conversations/' + id + '/profile-draft', { method: 'POST' }),
    onSuccess: setDraft })
  return <><Heading title="RoTam AI kariyer asistanı" text="Kariyer hedeflerin, mülakat hazırlığın ve gelişim adımların hakkında konuş." />
    {conversations.isPending ? <div className="skeleton" /> : conversations.isError ? <AccessError error={conversations.error} retry={() => conversations.refetch()} /> :
      <div className="profile-form"><div className="inline-actions"><button className="button primary" disabled={create.isPending} onClick={() => create.mutate()}><MessageCircle size={17} /> Yeni sohbet</button>
        <select aria-label="Sohbet seç" value={selected || ''} onChange={e => { setSelected(e.target.value || null); setDraft(null) }}>
          <option value="">Sohbet seç</option>{conversations.data.map((c, i) => <option key={c.id} value={c.id}>Sohbet {conversations.data.length - i} · {date(c.createdAt)}</option>)}</select>
        {selected && <button className="button secondary" onClick={() => { if (window.confirm('Sohbet kalıcı olarak silinsin mi?')) remove.mutate(selected) }}><Trash2 size={16} /> Sil</button>}</div>
        {selected && <><button className="button secondary" disabled={profileDraft.isPending} onClick={() => profileDraft.mutate(selected)}>Sohbetten profil taslağı oluştur</button>
          {messages.isPending ? <div className="skeleton small" /> : messages.isError ? <AccessError error={messages.error} retry={() => messages.refetch()} /> :
          <div className="chat-messages">{messages.data.map(m => <div className={'chat-message ' + (m.role === 'user' ? 'own' : '')} key={m.id}>
            <strong>{m.role === 'user' ? 'Sen' : 'RoTam AI'}</strong><p>{m.content}</p></div>)}</div>}
          <form className="form-stack" onSubmit={e => { e.preventDefault(); if (message.trim()) send.mutate({ id: selected, text: message.trim() }) }}>
            <label>Mesajın<textarea maxLength={2000} value={message} onChange={e => setMessage(e.target.value)} rows={3} /></label>
            <details><summary>Karşılaştırmak için ilan ekle</summary>
              <div className="inline-actions"><input aria-label="İlan ara" value={jobQuery} maxLength={150} onChange={e => setJobQuery(e.target.value)} />
                <button type="button" className="button secondary" onClick={() => setJobFilter(jobQuery.trim())}>Ara</button></div>
              {choices.isFetching && <p>İlanlar aranıyor…</p>}
              {choices.isError && <div className="inline-actions"><p>İlanlar alınamadı.</p><button type="button" className="button secondary" onClick={() => choices.refetch()}>Tekrar dene</button></div>}
              {choices.data?.items.map(j => <button type="button" className="button secondary" key={j.id}
                disabled={jobs.length >= 3 || jobs.some(x => x.id === j.id)} onClick={() => setJobs([...jobs, j])}>{j.title} · {j.company}</button>)}
              {jobs.map(j => <div className="inline-actions" key={j.id}><span>{j.title}</span>
                <button type="button" className="button secondary" onClick={() => setJobs(jobs.filter(x => x.id !== j.id))}>Kaldır</button></div>)}
            </details>
            <button className="button primary" disabled={!message.trim() || send.isPending}><Send size={16} /> {send.isPending ? 'Gönderiliyor…' : 'Gönder'}</button></form></>}
        {draft && <DraftView draft={draft} />}
        {[create, send, remove, profileDraft].filter(m => m.isError).map((m, i) => <div className="error-box" key={i}>{errorText(m.error)}</div>)}
      </div>}
    <AiConsentPanel />
  </>
}
