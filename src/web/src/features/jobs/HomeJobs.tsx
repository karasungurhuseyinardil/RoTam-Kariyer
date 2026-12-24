import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ArrowUpRight, MapPin, Search } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../../api'
import { useJobAccess } from '../../auth'
import { CompanyLogo, JobCard } from './JobCard'
import { cities, workModels } from './filters'
import { useFavourites, useOverview, type JobPage } from './data'

const count = (n: number) => n.toLocaleString('tr-TR')
const to = (key: string, value: string) => '/ilanlar?' + new URLSearchParams({ [key]: value })

export function HeroSearch() {
  const navigate = useNavigate()
  const [q, setQ] = useState(''), [city, setCity] = useState(''), [workModel, setWorkModel] = useState('')
  const overview = useOverview()
  return <><form className="job-search hero-search" role="search" onSubmit={e => {
    e.preventDefault()
    const params = new URLSearchParams()
    for (const [k, v] of Object.entries({ q, city, workModel })) if (v.trim()) params.set(k, v.trim())
    navigate('/ilanlar' + (params.size ? '?' + params : ''))
  }}>
    <label>Pozisyon veya şirket<div className="input-icon"><Search size={18} /><input value={q} maxLength={150} placeholder="Örn. muhasebe, yazılım" onChange={e => setQ(e.target.value)} /></div></label>
    <label>Şehir<div className="input-icon"><MapPin size={18} /><input value={city} maxLength={100} list="ana-sehirler" placeholder="Tüm şehirler" onChange={e => setCity(e.target.value)} /></div></label>
    <datalist id="ana-sehirler">{cities.map(c => <option key={c} value={c} />)}</datalist>
    <label>Çalışma modeli<select value={workModel} onChange={e => setWorkModel(e.target.value)}><option value="">Tümü</option>{workModels.map(w => <option key={w}>{w}</option>)}</select></label>
    <button className="button primary"><Search size={17} /> İlan ara</button>
  </form>
    {!!overview.data?.popularSearches.length && <p className="popular-searches">Çok aranan {overview.data.popularSearches.map(t => <Link key={t} to={to('q', t)}>{t}</Link>)}</p>}</>
}

export function HomeJobs() {
  const { canView } = useJobAccess()
  const overview = useOverview()
  const favourites = useFavourites()
  const latest = useQuery({ queryKey: ['jobs', 'latest'], enabled: canView, queryFn: () => api<JobPage>('/jobs?inTurkey=true&size=4') })
  const data = overview.data
  // Özet alınamazsa bölüm gizlenir; yerine uydurma sayı konmaz.
  if (!data || data.activeJobs + data.publicJobs === 0) return null
  return <section className="feature-section"><div className="container">
    <div className="section-heading"><div><div className="kicker">GÜNCEL İLANLAR</div><h2>{count(data.activeJobs)} özel sektör, {count(data.publicJobs)} kamu ilanı açık</h2>
      {data.newToday > 0 && <p className="muted">Bugün {count(data.newToday)} yeni ilan eklendi.</p>}</div>
      <Link className="text-link" to="/ilanlar">Tüm ilanlar <ArrowUpRight size={17} /></Link></div>
    {canView && !!latest.data?.items.length && <div className="job-list" style={{ marginBottom: 28 }}>{latest.data.items.map(j => <JobCard key={j.id} job={j} kind="ozel" favourites={favourites} />)}</div>}
    <div className="overview-grid">
      {data.categories.length > 0 && <div><h3>Meslek grupları</h3><div className="job-categories">{data.categories.map(c => <Link key={c.code} to={to('category', c.code)}>{c.name}<small> {count(c.count)}</small></Link>)}</div></div>}
      {data.companies.length > 0 && <div><h3>En çok ilan veren şirketler</h3><ul className="overview-list">{data.companies.map(c =>
        <li key={c.name}><Link to={to('company', c.name)}><CompanyLogo url={c.logoUrl} size={17} /><span>{c.name}</span><small>{count(c.count)}</small></Link></li>)}</ul></div>}
      {data.sources.length > 0 && <div><h3>İlan kaynakları</h3><ul className="overview-list">{data.sources.slice(0, 8).map(s =>
        <li key={s.code}><Link to={to('source', s.code)}><span>{s.name}</span><small>{count(s.count)}</small></Link></li>)}</ul></div>}
    </div>
  </div></section>
}
