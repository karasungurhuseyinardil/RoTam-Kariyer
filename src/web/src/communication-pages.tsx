import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api } from './api'

type WhatsAppState = { configured: boolean; businessNumber: string | null; linked: boolean; pending: boolean }
type LinkCode = { message: string; businessNumber: string; expiresAt: string }
type Notification = { id: string; kind: string; referenceId: string; title: string; body: string; createdAt: string; readAt: string | null }
const message = (e: unknown) => e instanceof Error ? e.message : 'İşlem tamamlanamadı.'
const date = (s: string) => new Date(s).toLocaleDateString('tr-TR', { timeZone: 'Europe/Istanbul' })
function Heading({ title, text }: { title: string; text: string }) {
  return <div className="member-heading"><div className="kicker">İLETİŞİM</div><h1>{title}</h1><p>{text}</p></div>
}
export function WhatsAppPage() {
  const client = useQueryClient()
  const [consent, setConsent] = useState(false)
  const [code, setCode] = useState<LinkCode | null>(null)
  const state = useQuery({ queryKey: ['whatsapp'], queryFn: () => api<WhatsAppState>('/me/whatsapp'),
    retry: false, refetchInterval: q => q.state.data?.pending ? 5000 : false })
  const link = useMutation({ mutationFn: () => api<LinkCode>('/me/whatsapp/link', {
    method: 'POST', body: JSON.stringify({ consent }),
  }), onSuccess: data => { setCode(data); client.invalidateQueries({ queryKey: ['whatsapp'] }) } })
  const unlink = useMutation({ mutationFn: () => api('/me/whatsapp', { method: 'DELETE' }),
    onSuccess: () => { setCode(null); setConsent(false); client.invalidateQueries({ queryKey: ['whatsapp'] }) } })
  return <><Heading title="WhatsApp asistanı" text="Hesabını doğrulayarak RoTam AI ile WhatsApp üzerinden konuş." />
    {state.isPending ? <div className="skeleton" /> : state.isError ? <div className="error-box">{message(state.error)}</div> :
      <section className="profile-form form-stack">
        {state.data.linked ? <><div className="success-box">WhatsApp numaran doğrulandı.</div>
          <button className="button secondary" disabled={unlink.isPending} onClick={() => { if (window.confirm('WhatsApp bağlantısı ve sohbet kayıtları silinsin mi?')) unlink.mutate() }}>Bağlantıyı kaldır</button></> :
          !state.data.configured ? <div className="notice">WhatsApp hizmeti henüz yapılandırılmadı.</div> :
          <><p>Bağlantı için tek kullanımlık kod oluştur. Mesajı kendi WhatsApp hesabından işletme numarasına gönder. Kod 10 dakika geçerlidir.</p>
            <label className="check-label"><input type="checkbox" checked={consent} onChange={e => setConsent(e.target.checked)} />
              WhatsApp üzerinden hizmet almayı ve mesajlarımın AI sağlayıcısına iletilebilmesini onaylıyorum.</label>
            <p className="muted">AI aktarım onayını ayrıca <Link className="text-link" to="/panel/ai">AI panelinden</Link> yönetebilirsin. Bağlantıyı buradan veya WhatsApp üzerinden DUR yazarak kaldırabilirsin.</p>
            <button className="button primary" disabled={!consent || link.isPending} onClick={() => link.mutate()}>Bağlantı kodu oluştur</button>
            {code && state.data.pending && <div className="notice"><p>Gönderilecek mesaj</p><code>{code.message}</code>
              <p>İşletme numarası · +{code.businessNumber}</p>
              <a className="button secondary" target="_blank" rel="noreferrer" href={'https://wa.me/' + code.businessNumber + '?text=' + encodeURIComponent(code.message)}>WhatsApp’ta aç</a></div>}</>}
        {link.isError && <div className="error-box">{message(link.error)}</div>}
        {unlink.isError && <div className="error-box">{message(unlink.error)}</div>}
      </section>}
  </>
}
export function NotificationsPage() {
  const client = useQueryClient()
  const [page, setPage] = useState(1)
  const [choice, setChoice] = useState<boolean | null>(null)
  const prefs = useQuery({ queryKey: ['notification-preferences'], queryFn: () => api<{ jobAlerts: boolean }>('/me/notification-preferences'), retry: false })
  const list = useQuery({ queryKey: ['notifications', page], queryFn: () => api<Notification[]>('/me/notifications?page=' + page), retry: false })
  const save = useMutation({ mutationFn: (jobAlerts: boolean) => api('/me/notification-preferences', {
    method: 'PUT', body: JSON.stringify({ jobAlerts }),
  }), onSuccess: () => { setChoice(null); client.invalidateQueries({ queryKey: ['notification-preferences'] }) } })
  const read = useMutation({ mutationFn: (id: string) => api('/me/notifications/' + id, { method: 'PATCH' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['notifications'] }) })
  return <><Heading title="Bildirimlerim" text="Yeni ilan önerilerini ve bildirim tercihlerini yönet." />
    <section className="profile-form form-stack"><h2>Bildirim tercihleri</h2>
      {prefs.isPending ? <div className="skeleton small" /> : prefs.isError ? <div className="error-box">{message(prefs.error)}</div> :
        <><label className="check-label"><input type="checkbox" checked={choice ?? prefs.data.jobAlerts} onChange={e => setChoice(e.target.checked)} /> Uygun yeni ilanlar için panel bildirimi al</label>
          <button className="button secondary" disabled={choice === null || save.isPending} onClick={() => { if (choice !== null) save.mutate(choice) }}>Tercihi kaydet</button></>}
      {save.isError && <div className="error-box">{message(save.error)}</div>}
      <p className="muted">E-posta sıklığını (anlık, günlük, haftalık) her kayıtlı araman için ayrı seçebilirsin. <Link className="text-link" to="/panel/kayitli-aramalar">Kayıtlı aramalarım</Link></p>
    </section>
    {list.isPending ? <div className="skeleton" /> : list.isError ? <div className="error-box">{message(list.error)}</div> :
      list.data.length === 0 ? <div className="empty-state"><h2>Bildirim yok</h2><p>Yeni bildirimlerin burada görünecek.</p></div> :
      <div className="job-list">{list.data.map(n => <article className="dashboard-card" key={n.id}><small>{date(n.createdAt)} · {n.readAt ? 'Okundu' : 'Yeni'}</small>
        <h2>{n.title}</h2><p>{n.body}</p><div className="inline-actions">
          {n.kind === 'job' && <Link className="text-link" to={'/ilanlar/ozel/' + n.referenceId}>İlanı incele</Link>}
          {n.kind === 'public-job' && <Link className="text-link" to={'/ilanlar/kamu/' + n.referenceId}>Kamu ilanını incele</Link>}
          {!n.readAt && <button className="button secondary" disabled={read.isPending} onClick={() => read.mutate(n.id)}>Okundu işaretle</button>}</div>
      </article>)}
        <div className="pagination"><button className="button secondary" disabled={page === 1} onClick={() => setPage(p => p - 1)}>Önceki</button>
          <span>{page}</span><button className="button secondary" disabled={list.data.length < 20} onClick={() => setPage(p => p + 1)}>Sonraki</button></div></div>}
    {read.isError && <div className="error-box">{message(read.error)}</div>}
  </>
}
