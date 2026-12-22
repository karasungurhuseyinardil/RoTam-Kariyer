import { useState, type FormEvent } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowRight, CheckCircle2 } from 'lucide-react'
import { Link } from 'react-router-dom'
import { api } from './api'

export function SubmitJobPage() {
  const [consent, setConsent] = useState(false)
  const categories = useQuery({ queryKey: ['submission-categories'], queryFn: () => api<{ code: string; name: string }[]>('/job-submissions/categories') })
  const send = useMutation({
    mutationFn: (data: Record<string, unknown>) => api('/job-submissions', { method: 'POST', body: JSON.stringify(data) }),
  })
  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    send.mutate({ ...Object.fromEntries(new FormData(e.currentTarget)), consent })
  }
  return <main className="container page-wrap" style={{ maxWidth: 820 }}>
    <div className="page-heading"><div className="kicker">İŞVERENLER İÇİN</div><h1>Ücretsiz ilan ver</h1>
      <p>Formu doldur. İlanın incelendikten sonra 30 gün yayında kalır.</p></div>
    {send.isSuccess ? <div className="success-box" role="status"><CheckCircle2 size={22} /><div>İlanın incelemeye alındı. Onaylanınca üyelerimize gösterilecek.<br /><Link to="/">Ana sayfaya dön</Link></div></div> :
      <form className="profile-form form-stack" onSubmit={submit}>
        <div className="form-grid">
          <label>İşletme adı<input name="company" required minLength={2} maxLength={250} autoComplete="organization" /></label>
          <label>İlan başlığı<input name="title" required minLength={3} maxLength={250} placeholder="Örnek: Aşçı yardımcısı" /></label>
          <label>Meslek grubu<select name="category" required defaultValue=""><option value="" disabled>Seç</option>
            {categories.data?.map(c => <option key={c.code} value={c.code}>{c.name}</option>)}</select>
            {categories.isError && <button type="button" className="button secondary" onClick={() => categories.refetch()}>Meslek grupları alınamadı, tekrar dene</button>}</label>
          <label>Şehir<input name="city" required minLength={2} maxLength={100} placeholder="İstanbul, Kadıköy" /></label>
          <label>Çalışma şekli<select name="employmentType"><option>Tam zamanlı</option><option>Yarı zamanlı</option><option>Dönemsel</option><option>Staj</option></select></label>
          <label>Çalışma yeri<select name="workModel"><option>Yerinde</option><option>Hibrit</option><option>Uzaktan</option></select></label>
          <label>Ücret (isteğe bağlı)<input name="salaryRange" maxLength={100} /></label>
          <label>Başvuru telefonu veya e-postası<input name="applyContact" required minLength={5} maxLength={200} /></label>
        </div>
        <label>İş tanımı<textarea name="description" required minLength={30} maxLength={5000} rows={7} placeholder="Yapılacak iş, çalışma saatleri, aranan şartlar" /></label>
        <div className="form-grid">
          <label>Adın soyadın<input name="submitterName" required minLength={2} maxLength={150} autoComplete="name" /></label>
          <label>E-posta adresin<input name="submitterEmail" type="email" required maxLength={254} autoComplete="email" /></label>
        </div>
        <small className="muted">Adın ve e-postan ilanda gösterilmez, yalnızca inceleme için kullanılır.</small>
        <div aria-hidden="true" style={{ position: 'absolute', left: -9999 }}><label>Web sitesi<input name="website" tabIndex={-1} autoComplete="off" /></label></div>
        <label style={{ display: 'flex', gap: 10, alignItems: 'flex-start' }}><input type="checkbox" required checked={consent} onChange={e => setConsent(e.target.checked)} style={{ width: 18, minHeight: 18, height: 18, flex: 'none' }} />
          <span>Başvuru iletişim bilgisinin ilanda üyelere gösterilmesini kabul ediyorum. <Link className="text-link" to="/kvkk">KVKK bilgilendirmesi</Link></span></label>
        {send.isError && <div role="alert" className="error-box">{send.error.message}</div>}
        <button className="button primary" disabled={send.isPending}>{send.isPending ? 'Gönderiliyor…' : 'İncelemeye gönder'} <ArrowRight size={17} /></button>
      </form>}
  </main>
}
