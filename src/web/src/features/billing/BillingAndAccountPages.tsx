import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, ClipboardList, CreditCard, Download, FileText, GraduationCap, KeyRound, MessageCircle, Receipt, ShieldAlert, Sparkles, Target, Trash2 } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../../api'
import { useAuth, useMembership } from '../../auth'
import { SlowLoadingNotice } from '../../components'
import { DEMO_FEATURES } from '../../demoData'

type FeatureItem = { code: string; name: string; category: string; description: string; available?: boolean }
type BillingData = {
  payments: { id: string; planName: string; period: string; provider: string; amount: number; currency: string; status: string; failureReason: string | null; createdAt: string }[]
  events: { id: string; eventType: string; detail: string; occurredAt: string }[]
}
type SessionRow = { id: string; familyId: string; expiresAt: string }

const dateText = (v: string) => new Date(v).toLocaleString('tr-TR', { timeZone: 'Europe/Istanbul' })

const featureVisuals: Record<string, { icon: typeof Sparkles; tone: string; label?: string; summary?: string }> = {
  career_matching: {
    icon: Target,
    tone: 'blue',
    label: 'AI İş Eşleştirme & Filtreleme',
    summary: 'Beceri, deneyim, maaş beklentisi ve çalışma modeline göre özel sektör ilanlarıyla uyum puanını ve eksik alanlarını gör.',
  },
  kpss_eligibility: {
    icon: GraduationCap,
    tone: 'teal',
    label: 'KPSS Uygunluk & Simülasyon',
    summary: 'Puan türün, öğrenim düzeyin ve nitelik kodlarınla kamu kadrolarına ön uygunluğunu kontrol et, tercih simülasyonu yap.',
  },
  cv_analysis: {
    icon: FileText,
    tone: 'purple',
    label: 'Şifreli CV Analizi & Rapor',
    summary: 'PDF veya DOCX özgeçmişini güvenle sakla; teknik becerilerini, güçlü yönlerini ve kariyer raporunu otomatik oluştur.',
  },
  ai_chat: {
    icon: Sparkles,
    tone: 'blue',
    label: 'RoTam AI, Yol Haritası & Mülakat',
    summary: 'İlanları karşılaştır, 30-60-90 günlük gelişim planı çıkar ve hedef pozisyona özel mülakat provası yap.',
  },
  applications: {
    icon: ClipboardList,
    tone: 'teal',
    label: 'Başvuru Takibi & Kayıtlı İlanlar',
    summary: 'Beğendiğin kamu ve özel sektör ilanlarını kaydet; başvuru aşamalarını ve mülakat notlarını tek yerden takip et.',
  },
  whatsapp: {
    icon: MessageCircle,
    tone: 'purple',
    label: 'WhatsApp Asistanı & Bildirimler',
    summary: 'Doğrulanmış WhatsApp hattından kariyer sorularını sor, profiline uyan yeni ilanlar yayımlandığında anında haber al.',
  },
}
const curatedCodes = ['career_matching', 'kpss_eligibility', 'cv_analysis', 'ai_chat', 'applications', 'whatsapp']

export function FeaturesPage() {
  const { isPaidMember, isCheckingMembership } = useMembership()
  const list = useQuery({ queryKey: ['features'], queryFn: () => api<FeatureItem[]>('/features') })
  const showFallback = !isPaidMember && !isCheckingMembership && (list.isError || (list.isSuccess && !list.data?.length))
  const rawItems = list.data?.length ? list.data : (showFallback ? DEMO_FEATURES : [])
  const items = curatedCodes
    .map(code => rawItems.find(f => f.code === code) ?? (showFallback ? DEMO_FEATURES.find(f => f.code === code) : undefined))
    .filter((f): f is FeatureItem => !!f)
    .slice(0, 6)
  return <main className="container page-wrap">
    <div className="page-heading centered"><div className="kicker">ÖZELLİKLER</div>
      <h1>Kariyerin için uçtan uca akıllı araçlar</h1>
      <p>Kamu ve özel sektör iş arayanlar için tasarlanan temel modülleri keşfet.</p></div>
    <SlowLoadingNotice active={list.isPending && !showFallback} />
    {list.isPending && !items.length ? <div className="skeleton-grid">{[1, 2, 3].map(n => <div className="skeleton" key={n} />)}</div> :
      list.isError && !showFallback ? <div className="notice"><p>Özellik listesi alınamadı.</p><button className="button secondary" onClick={() => list.refetch()}>Tekrar dene</button></div> :
      <div className="feature-grid">{items.map(f => {
        const visual = featureVisuals[f.code] || { icon: Sparkles, tone: 'blue' }
        const Icon = visual.icon
        return <article className="feature-card" key={f.code}>
          <span className={'feature-icon ' + visual.tone}><Icon size={22} /></span>
          <small className="muted" style={{ display: 'block', marginTop: 12 }}>{f.category}{f.available === false && <strong> · Yakında</strong>}</small>
          <h3>{visual.label || f.name}</h3>
          <p>{visual.summary || f.description}</p>
        </article>
      })}</div>}
    <div className="center-note"><Link className="button primary" to="/paketler">Paketleri karşılaştır</Link></div>
  </main>
}

export function BillingHistoryPage() {
  const billing = useQuery({ queryKey: ['me', 'billing'], queryFn: () => api<BillingData>('/me/billing'), retry: false })
  const contract = useMutation({
    mutationFn: (id: string) => api<{ text: string }>(`/me/billing/${id}/contract`),
    onSuccess: data => {
      const url = URL.createObjectURL(new Blob([data.text], { type: 'text/plain;charset=utf-8' }))
      const a = document.createElement('a')
      a.href = url
      a.download = 'rotam-uyelik-sozlesmesi.txt'
      a.click()
      URL.revokeObjectURL(url)
    },
  })
  return <>
    <div className="member-heading"><div className="kicker">FATURALANDIRMA</div><h1>Ödeme ve fatura geçmişi</h1>
      <p>Ödeme işlemlerini ve abonelik yaşam döngüsü olaylarını takip et.</p></div>
    {billing.isPending ? <div className="skeleton" /> : billing.isError ?
      <div className="notice"><p>{billing.error.message}</p><button className="button secondary" onClick={() => billing.refetch()}>Tekrar dene</button></div> :
      <div className="form-stack">
        <section className="profile-form"><h2><Receipt size={19} /> Ödemeler</h2>
          {billing.data.payments.length === 0 ? <p className="muted">Henüz ödeme kaydı bulunmuyor.</p> :
            billing.data.payments.map(p => <div className="history-row" key={p.id}>
              <strong>{p.planName} ({p.period === 'yearly' ? 'Yıllık' : p.period === 'one_time' ? 'Tek seferlik' : 'Aylık'})</strong>
              <span>{new Intl.NumberFormat('tr-TR', { style: 'currency', currency: p.currency }).format(p.amount)} · {p.provider}</span>
              <span>{p.status} · {dateText(p.createdAt)}</span>
              {p.provider === 'shopier' && <button className="button secondary" disabled={contract.isPending} onClick={() => contract.mutate(p.id)}><Download size={16} /> Sözleşme</button>}
            </div>)}
        </section>
        {contract.isError && <div role="alert" className="error-box">Sözleşme indirilemedi. {contract.error.message}</div>}
        <section className="profile-form"><h2><CreditCard size={19} /> Abonelik olayları</h2>
          {billing.data.events.length === 0 ? <p className="muted">Henüz abonelik olayı bulunmuyor.</p> :
            billing.data.events.map(e => <div className="history-row" key={e.id}>
              <strong>{e.eventType}</strong><span>{e.detail}</span><span>{dateText(e.occurredAt)}</span>
            </div>)}
        </section>
      </div>}
  </>
}

export function AccountSettingsPage() {
  const client = useQueryClient()
  const navigate = useNavigate()
  const { logout } = useAuth()

  const sessions = useQuery({ queryKey: ['auth', 'sessions'], queryFn: () => api<SessionRow[]>('/auth/sessions'), retry: false })
  const revoke = useMutation({
    mutationFn: (familyId: string) => api('/auth/sessions/' + familyId, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['auth', 'sessions'] }),
  })

  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [pwMessage, setPwMessage] = useState('')
  const changePw = useMutation({
    mutationFn: () => api('/me/change-password', { method: 'POST', body: JSON.stringify({ currentPassword, newPassword }) }),
    onSuccess: () => { setCurrentPassword(''); setNewPassword(''); setPwMessage('Parolanız güncellendi. Tüm diğer oturumlar kapatıldı.') },
  })

  const [kvkkPassword, setKvkkPassword] = useState('')
  const exportData = useMutation({
    mutationFn: () => api<unknown>('/me/data-export', { method: 'POST', body: JSON.stringify({ password: kvkkPassword }) }),
    onSuccess: data => {
      const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' })
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `rotam-verilerim-${new Date().toISOString().slice(0, 10)}.json`
      a.click()
      URL.revokeObjectURL(url)
    },
  })

  const deleteAccount = useMutation({
    mutationFn: () => api('/me/deletion-request', { method: 'POST', body: JSON.stringify({ password: kvkkPassword }) }),
    onSuccess: async () => {
      try { await logout() } catch { /* Sunucu oturumu zaten kapatıldı */ }
      navigate('/', { replace: true })
    },
  })

  return <>
    <div className="member-heading"><div className="kicker">HESAP VE KVKK</div><h1>Hesap ayarları</h1>
      <p>Oturum güvenliği, parola değişikliği ve KVKK kapsamında veri hakların.</p></div>
    <div className="form-stack">
      <section className="profile-form form-stack">
        <h2><KeyRound size={19} /> Parola değiştir</h2>
        <div className="form-grid">
          <label>Mevcut parola<input type="password" value={currentPassword} onChange={e => setCurrentPassword(e.target.value)} /></label>
          <label>Yeni parola<input type="password" placeholder="En az 12 karakter" value={newPassword} onChange={e => setNewPassword(e.target.value)} /></label>
        </div>
        {changePw.isError && <div className="error-box">{changePw.error.message}</div>}
        {pwMessage && <div className="success-box"><CheckCircle2 size={18} /> {pwMessage}</div>}
        <button className="button primary" disabled={!currentPassword || newPassword.length < 12 || changePw.isPending} onClick={() => changePw.mutate()}>Parolayı güncelle</button>
      </section>

      <section className="profile-form form-stack">
        <h2>Aktif oturumlar</h2>
        {sessions.isPending ? <div className="skeleton small" /> : sessions.isError ? <div className="notice"><p>Oturumlar alınamadı.</p><button className="button secondary" onClick={() => sessions.refetch()}>Tekrar dene</button></div> :
          sessions.data.map(s => <div className="history-row" key={s.id}>
            <strong>Oturum ({s.familyId.slice(0, 8)})</strong>
            <span>Bitiş {dateText(s.expiresAt)}</span>
            <button className="button secondary" disabled={revoke.isPending} onClick={() => revoke.mutate(s.familyId)}>Oturumu kapat</button>
          </div>)}
      </section>

      <section className="profile-form form-stack">
        <h2><ShieldAlert size={19} /> KVKK veri hakları</h2>
        <p className="muted">Verilerini JSON biçiminde dışa aktarabilir veya kişisel kariyer verilerinin silinmesini talep edebilirsin. Finansal kayıtlar yasal saklama süreleri kapsamında korunur.</p>
        <label>Doğrulama için parolanız<input type="password" value={kvkkPassword} onChange={e => setKvkkPassword(e.target.value)} /></label>
        <div className="inline-actions">
          <button className="button secondary" disabled={!kvkkPassword || exportData.isPending} onClick={() => exportData.mutate()}><Download size={16} /> Verilerimi indir</button>
          <button className="button secondary" disabled={!kvkkPassword || deleteAccount.isPending}
            onClick={() => { if (window.confirm('Tüm kişisel kariyer verileriniz, CV dosyalarınız ve hesabınız kalıcı olarak silinsin mi?')) deleteAccount.mutate() }}>
            <Trash2 size={16} /> Hesabımı ve verilerimi sil</button>
        </div>
        {(exportData.isError || deleteAccount.isError) && <div className="error-box">{(exportData.error || deleteAccount.error)?.message}</div>}
      </section>
    </div>
  </>
}
