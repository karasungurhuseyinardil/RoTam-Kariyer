import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { ArrowRight, CheckCircle2, Compass, LockKeyhole, Mail } from 'lucide-react'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { api } from './api'
import { useAuth } from './auth'
import { BenefitList } from './membership'
import { useSalesOpen } from './sales'

const email = z.string().trim().email('Geçerli bir e-posta adresi girin.')
const password = z.string().min(12, 'Parola en az 12 karakter olmalıdır.')
const credentials = z.object({ email, password })
type Credentials = z.infer<typeof credentials>
function AuthFrame({ title, subtitle, joining = false, children }: { title: string; subtitle: string; joining?: boolean; children: React.ReactNode }) {
  const salesOpen = useSalesOpen()
  return <main className="auth-layout container">
    <div className="auth-aside"><span className="aside-mark"><Compass size={30} /></span><div className="kicker">ROTAM KARİYER</div>
      <h2>Kamu ve özel sektör tek hesapta.</h2><p>Hesabını doğruladıktan sonra profilini oluşturabilir, ilanları kaydedip başvurularını takip edebilirsin.</p>
      {joining && !salesOpen && <><p><strong>Üyelik ücretsiz. Üye olunca açılanlar:</strong></p><BenefitList /></>}
    </div>
    <section className="auth-card"><h1>{title}</h1><p className="muted">{subtitle}</p>{children}</section>
  </main>
}
export function AuthPage({ mode }: { mode: 'login' | 'register' | 'forgot' | 'reset' }) {
  const { state, login } = useAuth()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const schema = mode === 'forgot' ? z.object({ email, password: z.string() }) : credentials
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<Credentials>({
    resolver: zodResolver(schema), defaultValues: { email: params.get('email') || '', password: '' },
  })
  if (state === 'member' && (mode === 'login' || mode === 'register')) return <Navigate to="/panel" replace />
  const titles = { login: 'Giriş yap', register: 'Hesap oluştur', forgot: 'Parolamı unuttum', reset: 'Yeni parola belirle' }
  const subtitles = {
    login: 'Kariyer çalışma alanına erişmek için giriş yap.',
    register: 'E-posta adresinle RoTam Kariyer hesabını oluştur.',
    forgot: 'Parola sıfırlama bağlantısı için e-posta adresini gir.',
    reset: 'Hesabın için yeni ve güvenli bir parola belirle.',
  }
  async function submit(data: Credentials) {
    setError('')
    try {
      if (mode === 'login') { await login(data.email, data.password); navigate('/panel', { replace: true }); return }
      if (mode === 'register') {
        await api('/auth/register', { method: 'POST', body: JSON.stringify(data) }, false)
        setMessage('Doğrulama bağlantısı e-posta adresine gönderildi. Giriş yapmadan önce adresini doğrula.')
      } else if (mode === 'forgot') {
        await api('/auth/forgot-password', { method: 'POST', body: JSON.stringify({ email: data.email }) }, false)
        setMessage('Adres kayıtlıysa parola sıfırlama bağlantısı gönderildi.')
      } else {
        const token = params.get('token')
        if (!token) { setError('Sıfırlama bağlantısı eksik veya geçersiz.'); return }
        await api('/auth/reset-password', { method: 'POST', body: JSON.stringify({ ...data, token }) }, false)
        setMessage('Parolan güncellendi. Yeni parolanla giriş yapabilirsin.')
      }
    } catch (e) { setError(e instanceof Error ? e.message : 'İşlem tamamlanamadı.') }
  }
  return <AuthFrame title={titles[mode]} subtitle={subtitles[mode]} joining={mode === 'register'}>
    {message ? <div className="success-box"><CheckCircle2 size={22} /><div>{message}<br /><Link to="/giris">Giriş sayfasına git</Link></div></div> :
      <form className="form-stack" onSubmit={handleSubmit(submit)}>
        <label>E-posta adresi<div className="input-icon"><Mail size={18} /><input type="email" autoComplete="email" placeholder="ornek@eposta.com" {...register('email')} /></div>
          {errors.email && <span className="field-error">{errors.email.message}</span>}</label>
        {mode !== 'forgot' && <label>Parola<div className="input-icon"><LockKeyhole size={18} /><input type="password" autoComplete={mode === 'login' ? 'current-password' : 'new-password'} placeholder="Parolanı gir" {...register('password')} /></div>
          {errors.password && <span className="field-error">{errors.password.message}</span>}</label>}
        {mode === 'register' && <small className="muted">En az 12 karakter, büyük ve küçük harf, rakam ve özel karakter kullan.</small>}
        {mode === 'login' && <Link className="form-link" to="/sifremi-unuttum">Parolamı unuttum</Link>}
        {mode === 'register' && <small className="muted">Hesap oluşturarak <Link to="/kullanim-kosullari" target="_blank">Kullanım koşullarını</Link> kabul edersin. Verilerinin nasıl işlendiği <Link to="/kvkk" target="_blank">KVKK aydınlatma metninde</Link> yazar.</small>}
        {error && <div role="alert" className="error-box">{error}</div>}
        <button className="button primary full" disabled={isSubmitting}>{isSubmitting ? 'İşleniyor…' : titles[mode]} <ArrowRight size={18} /></button>
      </form>}
    {mode === 'login' && <p className="auth-switch">Hesabın yok mu? <Link to="/kayit">Hesap oluştur</Link></p>}
    {mode === 'register' && <p className="auth-switch">Hesabın var mı? <Link to="/giris">Giriş yap</Link></p>}
  </AuthFrame>
}

export function VerifyEmail() {
  const [params] = useSearchParams()
  const [status, setStatus] = useState<'idle' | 'busy' | 'done' | 'error'>('idle')
  const email = params.get('email'), token = params.get('token')
  async function verify() {
    setStatus('busy')
    try { await api('/auth/verify-email', { method: 'POST', body: JSON.stringify({ email, token }) }, false); setStatus('done') }
    catch { setStatus('error') }
  }
  return <AuthFrame title="E-posta doğrulama" subtitle="Hesabının e-posta adresini doğrula.">
    {!email || !token ? <div className="error-box">Doğrulama bağlantısı eksik.</div> :
      status === 'done' ? <div className="success-box"><CheckCircle2 /> Adresin doğrulandı. <Link to="/giris">Giriş yap</Link></div> :
      <div className="form-stack">{status === 'error' && <div className="error-box">Bağlantı geçersiz veya süresi dolmuş.</div>}
        <button className="button primary full" disabled={status === 'busy'} onClick={verify}>Adresi doğrula <ArrowRight size={18} /></button></div>}
  </AuthFrame>
}
