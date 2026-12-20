import { ArrowUpRight, Compass, GraduationCap, Layers3, Menu, Moon, Sparkles, Sun, Target, X } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link, NavLink } from 'react-router-dom'
import { useAuth } from './auth'

export function ThemeToggle() {
  const [dark, setDark] = useState(() => localStorage.getItem('rotam-theme') === 'dark')
  useEffect(() => {
    document.documentElement.dataset.theme = dark ? 'dark' : 'light'
    localStorage.setItem('rotam-theme', dark ? 'dark' : 'light')
  }, [dark])
  return <button type="button" className="theme-toggle" onClick={() => setDark(d => !d)} aria-label="Tema değiştir">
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

export function Mark({ size = 38 }: { size?: number }) {
  return <svg width={size} height={size} viewBox="0 0 48 48" aria-hidden="true">
    <rect width="48" height="48" rx="14" fill="#356AE6" />
    <path d="M9 15h26l-5 6h-6v16h-7V21H9z" fill="white" />
    <path d="m29 12 9-3-3 9z" fill="#90E1D5" />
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
          {state === 'member' ? <Link className="button primary" to="/panel">Çalışma alanım <ArrowUpRight size={16} /></Link> : <>
            <Link className="login-link" to="/giris">Giriş yap</Link>
            <Link className="button primary" to="/kayit">Hesap oluştur <ArrowUpRight size={16} /></Link>
          </>}
        </div>
      </nav>
    </div>
  </header>
}
export function Footer() {
  return <footer className="footer"><div className="container footer-inner"><Brand /><span>© 2026 RoTam Kariyer</span>
    <div className="footer-links"><Link to="/paketler">Üyelik paketleri</Link><Link to="/kullanim-kosullari">Kullanım koşulları</Link><Link to="/gizlilik">Gizlilik</Link><Link to="/kvkk">KVKK</Link></div>
  </div></footer>
}
export function HeroArtwork() {
  return <div className="hero-art" aria-label="RoTam Kariyer panelinin örnek görseli">
    <svg className="art-lines" viewBox="0 0 560 460" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
      <defs><pattern id="grid" width="32" height="32" patternUnits="userSpaceOnUse"><path d="M32 0H0V32" fill="none" stroke="#a9bff0" strokeWidth=".8" opacity=".5" /></pattern></defs>
      <rect width="560" height="460" fill="url(#grid)" />
      <g fill="none" stroke="#91adef" opacity=".62">
        <circle cx="469" cy="105" r="86" /><circle cx="469" cy="105" r="66" /><circle cx="469" cy="105" r="45" />
        <path d="M369 105h200M469 5v200M-25 375C90 290 139 447 264 390S464 291 590 334" />
        <path d="M-20 391C87 307 160 462 278 407S459 308 590 350" />
      </g>
      <path d="m469 64 7 33 32 8-32 7-7 34-8-34-32-7 32-8z" fill="#7796e3" opacity=".65" />
      <circle cx="46" cy="76" r="4" fill="#24a89a" /><circle cx="516" cy="367" r="4" fill="#356ae6" />
    </svg>
    <div className="art-window">
      <div className="window-bar"><div className="window-dots"><i /><i /><i /></div><span>ROTAM / PANEL</span><Layers3 size={15} /></div>
      <div className="window-body">
        <div className="window-title"><span className="mini-icon"><Compass size={19} /></span><div><strong>Kariyer pusulası</strong><small>Profiline özel görünüm</small></div></div>
        <div className="chart-card">
          <div className="chart-label"><span>Profil gelişimi</span><b>↗</b></div>
          <div className="chart-value">%78 <span>örnek skor</span></div>
          <svg viewBox="0 0 300 87" className="chart" aria-hidden="true">
            <defs><linearGradient id="chartfill" x1="0" y1="0" x2="0" y2="1"><stop stopColor="#7199f8" stopOpacity=".35" /><stop offset="1" stopColor="#7199f8" stopOpacity=".02" /></linearGradient></defs>
            <path d="M0 20H300M0 48H300M0 76H300" stroke="#dfe7f5" strokeDasharray="4 4" />
            <path d="M0 70 C22 72 27 54 46 57 S70 64 91 47 S117 50 140 37 S167 43 190 27 S220 36 244 18 S274 21 300 5 L300 87 L0 87Z" fill="url(#chartfill)" />
            <path d="M0 70 C22 72 27 54 46 57 S70 64 91 47 S117 50 140 37 S167 43 190 27 S220 36 244 18 S274 21 300 5" fill="none" stroke="#356ae6" strokeWidth="3.5" strokeLinecap="round" />
          </svg>
        </div>
        <div className="window-bottom"><span><Target size={16} /> Hedefler</span><span><GraduationCap size={17} /> KPSS</span></div>
      </div>
    </div>
    <div className="floating-card"><span className="floating-icon"><Sparkles size={22} /></span><div><small>RoTam AI</small><strong>Kariyer önerileri</strong></div><span className="float-arrow">↗</span></div>
    <span className="art-caption">Örnek arayüz</span>
  </div>
}
