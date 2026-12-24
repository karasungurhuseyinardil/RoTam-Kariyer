import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { BellRing, CheckCircle2, MailX, Search, Trash2 } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'
import { api, ApiError } from '../../api'
import { dateText } from '../../job-text'
import { filterKeys, filterLabels, filterText, criteriaLink, type Criteria } from './filters'
import { frequencyNames, useFeature, useOverview, useSavedSearches, type EmailFrequency, type SavedSearch } from './data'

function useSave(done?: () => void) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, ...body }: { id?: string; name: string; criteria: Criteria; emailFrequency: EmailFrequency }) =>
      api('/me/saved-searches' + (id ? '/' + id : ''), { method: id ? 'PUT' : 'POST', body: JSON.stringify(body) }),
    onSuccess: () => { client.invalidateQueries({ queryKey: ['saved-searches'] }); done?.() },
  })
}
function useNames() {
  const overview = useOverview()
  return {
    categories: Object.fromEntries((overview.data?.categories ?? []).map(c => [c.code, c.name])),
    sources: Object.fromEntries((overview.data?.sources ?? []).map(s => [s.code, s.name])),
  }
}
export function describe(criteria: Criteria, names: Parameters<typeof filterText>[2]) {
  const parts = filterKeys.filter(k => criteria[k] != null).map(k => filterText(k, String(criteria[k]), names))
  if (criteria.inTurkey === false) parts.push('Yurt dışı ve uzaktan')
  return parts
}

export function SaveSearchButton({ criteria }: { criteria: Criteria }) {
  const allowed = useFeature('saved_searches')
  const [open, setOpen] = useState(false)
  const [name, setName] = useState('')
  const [frequency, setFrequency] = useState<EmailFrequency>('None')
  const list = useSavedSearches(allowed && open)
  const names = useNames()
  const save = useSave()
  if (!allowed) return null
  if (save.isSuccess) return <div className="success-box"><CheckCircle2 size={18} /><span>Arama kaydedildi. Uyan yeni ilanları bildireceğiz. <Link to="/panel/kayitli-aramalar">Kayıtlı aramalarım</Link></span></div>
  if (!open) return <button type="button" className="button secondary" onClick={() => { setName(describe(criteria, names).join(', ').slice(0, 100)); setOpen(true) }}><BellRing size={16} /> Bu aramayı kaydet</button>
  const full = list.data?.limit != null && list.data.items.length >= list.data.limit
  return <form className="job-search" onSubmit={e => { e.preventDefault(); save.mutate({ name: name.trim(), criteria, emailFrequency: frequency }) }}>
    <label>Arama adı<input autoFocus required minLength={2} maxLength={100} value={name} onChange={e => setName(e.target.value)} /></label>
    <label>E-posta sıklığı<select value={frequency} onChange={e => setFrequency(e.target.value as EmailFrequency)}>
      {(list.data?.frequencies ?? ['None' as const]).map(f => <option key={f} value={f}>{frequencyNames[f]}</option>)}</select></label>
    <button className="button primary" disabled={save.isPending || list.isPending || full}>Kaydet</button>
    <button type="button" className="button secondary" onClick={() => { setOpen(false); save.reset() }}>Vazgeç</button>
    {full && <p className="field-error" role="alert">Paketinle en fazla {list.data?.limit} arama kaydedebilirsin. <Link className="text-link" to="/panel/kayitli-aramalar">Aramalarımı yönet</Link></p>}
    {(save.isError || list.isError) && <p className="field-error" role="alert">{(save.error ?? list.error)?.message}</p>}
  </form>
}

function Row({ item, frequencies }: { item: SavedSearch; frequencies: EmailFrequency[] }) {
  const client = useQueryClient()
  const names = useNames()
  const save = useSave()
  const remove = useMutation({ mutationFn: () => api('/me/saved-searches/' + item.id, { method: 'DELETE' }), onSuccess: () => client.invalidateQueries({ queryKey: ['saved-searches'] }) })
  const options = frequencies.includes(item.emailFrequency) ? frequencies : [...frequencies, item.emailFrequency]
  return <article className="job-card"><div className="job-card-icon"><Search size={21} /></div>
    <div className="job-card-content"><h2 style={{ marginTop: 0 }}>{item.name}</h2>
      <div className="preview-tags">{describe(item.criteria, names).map(t => <span key={t}>{t}</span>)}</div>
      <small className="muted">Kaydedildi {dateText(item.createdAt)}</small>
      {!frequencies.includes(item.emailFrequency) && <p className="field-error">{frequencyNames[item.emailFrequency]} e-posta şu anki paketinde yok, gönderilmiyor.</p>}
      {(save.isError || remove.isError) && <p className="field-error" role="alert">{(save.error ?? remove.error)?.message}</p>}</div>
    <div className="job-card-actions">
      <select aria-label={'E-posta sıklığı: ' + item.name} value={item.emailFrequency} disabled={save.isPending}
        onChange={e => save.mutate({ id: item.id, name: item.name, criteria: item.criteria, emailFrequency: e.target.value as EmailFrequency })}>
        {options.map(f => <option key={f} value={f}>{frequencyNames[f]}</option>)}</select>
      <Link className="button secondary" to={criteriaLink(item.criteria)}>İlanları gör</Link>
      <button type="button" className="icon-button" aria-label={'Sil: ' + item.name} disabled={remove.isPending} onClick={() => { if (window.confirm(`“${item.name}” silinsin mi?`)) remove.mutate() }}><Trash2 size={18} /></button>
    </div></article>
}
export function SavedSearchesPage() {
  const list = useSavedSearches(true)
  return <><div className="member-heading"><div className="kicker">TAKİP</div><h1>Kayıtlı aramalarım</h1>
    <p>Aramana uyan yeni ilanlar bildirimlerinde görünür, istersen e-postayla da gelir. Aynı ilan için ikinci kez haber vermeyiz.</p></div>
    {list.isPending ? <div className="skeleton" /> : list.isError ? <div className="notice"><p>{list.error instanceof ApiError && list.error.status === 403 ? 'Kayıtlı aramalar için uygun bir üyelik gerekiyor.' : list.error.message}</p>
      {list.error instanceof ApiError && list.error.status === 403 ? <Link className="button secondary" to="/paketler">Paketleri incele</Link> : <button className="button secondary" onClick={() => list.refetch()}>Tekrar dene</button>}</div> :
      !list.data.items.length ? <div className="empty-state"><span className="feature-icon blue"><BellRing size={23} /></span><h2>Henüz kayıtlı arama yok</h2>
        <p>İlan keşfinde filtreleri seçip “Bu aramayı kaydet” düğmesine bas.</p><Link className="button primary" to="/ilanlar">İlan keşfine git</Link></div> :
      <><p className="result-count">{list.data.items.length}{list.data.limit != null && ` / ${list.data.limit}`} kayıtlı arama</p>
        <div className="job-list">{list.data.items.map(i => <Row key={i.id} item={i} frequencies={list.data.frequencies} />)}</div></>}
  </>
}

/** E-postadaki "bildirimleri kapat" bağlantısı. Oturum gerekmez, değişiklik düğmeye basınca yapılır. */
export function EmailPreferencePage() {
  const [params] = useSearchParams()
  const token = params.get('token')
  const stop = useMutation({ mutationFn: () => api('/email/unsubscribe', { method: 'POST', body: JSON.stringify({ token }) }, false) })
  return <main className="container page-wrap centered"><span className="feature-icon blue"><MailX /></span><h1>İlan e-postaları</h1>
    {!token ? <p>Bağlantı eksik. E-postadaki bağlantının tamamını aç.</p> : stop.isSuccess ? <p role="status">Tüm kayıtlı aramaların için e-posta kapatıldı. Panel bildirimlerin sürüyor.</p> : <>
      <p>Kayıtlı aramalarına uyan ilanlar için gönderilen bütün e-postalar kapatılacak.</p>
      <p><button className="button primary" disabled={stop.isPending} onClick={() => stop.mutate()}>E-postaları kapat</button></p>
      {stop.isError && <div className="error-box" role="alert">{stop.error.message}</div>}</>}
    <p><Link className="text-link" to="/panel/kayitli-aramalar">Sıklığı aramaya göre ayarla</Link></p></main>
}
