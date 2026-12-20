import { ArrowUpRight, BriefcaseBusiness, CheckCircle2, GraduationCap, MapPin, Menu, Moon, Sun, X } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link, NavLink } from 'react-router-dom'
import { useAuth } from './auth'

export function ThemeToggle() {
  const [dark, setDark] = useState(() => localStorage.getItem('rotam-theme') === 'dark')
  useEffect(() => {
    document.documentElement.dataset.theme = dark ? 'dark' : 'light'
    localStorage.setItem('rotam-theme', dark ? 'dark' : 'light')
    const meta = document.querySelector('meta[name="theme-color"]')
    if (meta) meta.setAttribute('content', dark ? '#0b111c' : '#F7F8FA')
  }, [dark])
  return <button
    type="button"
    className="theme-toggle"
    onClick={() => setDark(d => !d)}
    aria-label={dark ? 'Aydınlık temaya geç' : 'Karanlık temaya geç'}
    title={dark ? 'Aydınlık temaya geç' : 'Karanlık temaya geç'}>
    {dark ? <Sun size={17} /> : <Moon size={17} />}
  </button>
}

export function SlowLoadingNotice({ active }: { active: boolean }) {
  const [slow, setSlow] = useState(false)
  useEffect(() => {
    if (!active) { setSlow(false); return }
    const timer = setTimeout(() => setSlow(true), 3500)
    return () => clearTimeout(timer)
  }, [active])
  if (!active || !slow) return null
  return <div className="notice subdued" style={{ marginBottom: 14 }}>Sunucu uyandırılıyor; ilk yanıt 30–60 saniye sürebilir…</div>
}

export function DemoBanner({ message, onRetry }: { message?: string; onRetry?: () => void }) {
  return <div className="notice subdued" style={{ marginBottom: 18, display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
    <div>
      <strong>Örnek Veri (Demo)</strong>
      <p style={{ margin: '4px 0 0' }}>{message || 'Canlı veri şu anda alınamadığı veya bu alanda henüz gerçek kayıt bulunmadığı için inceleme amaçlı örnek veriler gösterilmektedir. Gerçek ilan/üye verisi değildir.'}</p>
    </div>
    {onRetry && <button type="button" className="button secondary" onClick={onRetry}>Canlı veriyi tekrar dene</button>}
  </div>
}

export function Mark({ size = 36 }: { size?: number }) {
  return <svg width={size} height={size} viewBox="0 0 48 48" aria-hidden="true">
    <rect width="48" height="48" rx="12" fill="#2F62DB" />
    <path d="M10 15h24l-4.5 5.5H24v16.5h-6.5V20.5H10z" fill="white" />
    <path d="m29 12 8.5-2.5-2.5 8.5z" fill="#7AD3C6" />
  </svg>
}

export function Brand() {
  return <Link className="brand" to="/" aria-label="RoTam Kariyer ana sayfa"><Mark /><span>RoTam <b>Kariyer</b></span></Link>
}

export function Header() {
  const { state } = useAuth()
  const [open, setOpen] = useState(false)
  return <header className="site-header">
    <div className="header-inner">
      <Brand />
      <button className="menu-toggle" onClick={() => setOpen(!open)} aria-label={open ? 'Menüyü kapat' : 'Menüyü aç'} aria-expanded={open}>{open ? <X /> : <Menu />}</button>
      <nav className={open ? 'header-nav open' : 'header-nav'} onClick={() => setOpen(false)}>
        <div className="nav-links">
          <NavLink to="/ozellikler">Özellikler</NavLink>
          <NavLink to="/ilanlar">İlan keşfi</NavLink>
          <Link to="/#nasil-calisir">Nasıl çalışır?</Link>
          <NavLink to="/paketler">Paketler</NavLink>
        </div>
        <div className="nav-actions">
          <ThemeToggle />
          {state === 'member' ? <Link className="button primary" to="/panel">Panelim <ArrowUpRight size={16} /></Link> : <>
            <Link className="login-link" to="/giris">Giriş yap</Link>
            <Link className="button primary" to="/kayit">Kayıt ol <ArrowUpRight size={16} /></Link>
          </>}
        </div>
      </nav>
    </div>
  </header>
}

export function Footer() {
  return <footer className="footer"><div className="container footer-inner"><Brand /><span>© 2026 RoTam Kariyer</span>
    <div className="footer-links"><Link to="/paketler">Paketler</Link><Link to="/kullanim-kosullari">Kullanım koşulları</Link><Link to="/gizlilik">Gizlilik</Link><Link to="/kvkk">KVKK</Link></div>
  </div></footer>
}

export function HeroArtwork() {
  return <div className="hero-preview" aria-label="RoTam Kariyer örnek ilan ve KPSS görünümü">
    <div className="preview-header">
      <span>Örnek görünüm</span>
      <span className="preview-pill">Kamu & Özel Sektör</span>
    </div>
    <article className="preview-card">
      <div className="preview-row">
        <span className="job-source">Özel Sektör</span>
        <span className="preview-score">Profil uyumu %86</span>
      </div>
      <h3>Backend Geliştirici (.NET / PostgreSQL)</h3>
      <p className="preview-meta"><BriefcaseBusiness size={14} /> Hibrit · <MapPin size={14} /> İstanbul / Uzaktan</p>
      <div className="preview-tags">
        <span><CheckCircle2 size={13} /> C# &amp; .NET</span>
        <span><CheckCircle2 size={13} /> PostgreSQL</span>
        <span className="tag-muted">Eksik: Docker</span>
      </div>
    </article>
    <article className="preview-card">
      <div className="preview-row">
        <span className="job-source">Kamu · KPSS</span>
        <span className="preview-badge">Ön koşul uyumlu</span>
      </div>
      <h3>Mühendis / Uzman Alım Duyurusu</h3>
      <p className="preview-meta"><GraduationCap size={14} /> P3 Min. 75 · Lisans · Resmi kaynak bağlantılı</p>
      <p className="preview-note">Geçmiş taban puanı garanti olarak sunulmaz; özel şartlar ayrıca işaretlenir.</p>
    </article>
  </div>
}
