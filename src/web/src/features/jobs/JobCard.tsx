import { useState } from 'react'
import { ArrowRight, BadgeCheck, Banknote, BriefcaseBusiness, Building2, CalendarDays, Clock3, GraduationCap, Heart, MapPin, TrendingUp } from 'lucide-react'
import { Link } from 'react-router-dom'
import { dateText, educationNames } from '../../job-text'
import { seniorities } from './filters'
import type { JobSummary, useFavourites } from './data'

const known = (value?: string | null) => value && value !== 'Belirtilmedi' ? value : null
const stale = (value: string) => Date.now() - Date.parse(value) > 7 * 86400000

export function CompanyLogo({ url, size = 23 }: { url?: string | null; size?: number }) {
  const [broken, setBroken] = useState(false)
  return <div className="job-card-icon">{url?.startsWith('https://') && !broken
    ? <img src={url} alt="" loading="lazy" referrerPolicy="no-referrer" onError={() => setBroken(true)} /> : <Building2 size={size} />}</div>
}
export function JobCard({ job, kind, past = false, favourites }: { job: JobSummary; kind: 'ozel' | 'kamu'; past?: boolean; favourites?: ReturnType<typeof useFavourites> }) {
  const saved = favourites?.isSaved(job.id) ?? false
  const others = (job.sourceCount ?? 1) - 1
  return <article className="job-card"><CompanyLogo url={job.companyLogoUrl} />
    <div className="job-card-content">
      <div className="job-source">{job.source}{others > 0 && ` + ${others} kaynak`}{past && ' · Kapandı'}</div>
      <h2><Link to={`/ilanlar/${kind}/${job.id}`}>{job.title}</Link></h2>
      <p>{job.company || job.institution}{job.isVerified && <span className="verified" title="Doğrulanmış şirket"><BadgeCheck size={16} aria-label="Doğrulanmış şirket" /></span>}</p>
      <div className="job-meta"><span><MapPin size={15} />{job.location || job.city || 'Konum belirtilmedi'}</span>
        {known(job.workModel) && <span><BriefcaseBusiness size={15} />{job.workModel}</span>}
        {known(job.employmentType) && <span><Clock3 size={15} />{job.employmentType}</span>}
        {job.seniority && seniorities[job.seniority] && <span><TrendingUp size={15} />{seniorities[job.seniority]}</span>}
        {known(job.salaryRange) && <span><Banknote size={15} />{job.salaryRange}</span>}
        {job.educationLevel && <span><GraduationCap size={16} />{educationNames[job.educationLevel] || job.educationLevel}</span>}
        {job.publishedAt && <span><CalendarDays size={15} />{dateText(job.publishedAt)}</span>}
        {job.startDate && Date.parse(job.startDate) > Date.now() && <span><CalendarDays size={15} />Başvuru {dateText(job.startDate)} tarihinde açılıyor</span>}
        {job.applicationDeadline && <span><CalendarDays size={15} />Son gün {dateText(job.applicationDeadline)}</span>}</div>
      {!!job.requiredSkills?.length && <div className="preview-tags">{job.requiredSkills.map(s => <span className="tag-muted" key={s}>{s}</span>)}</div>}
      <small className="muted">Son kontrol {dateText(job.lastVerifiedAt)}{!past && stale(job.lastVerifiedAt) ? ' · Yeniden doğrulanmalı' : ''}</small>
    </div>
    <div className="job-card-actions">
      {favourites?.ready && (!past || saved) && <button type="button" className={'icon-button' + (saved ? ' active' : '')} aria-pressed={saved} disabled={favourites.toggle.isPending}
        aria-label={(saved ? 'Favorilerden çıkar: ' : 'Favorilere ekle: ') + job.title}
        onClick={() => favourites.toggle.mutate({ jobId: job.id, kind: kind === 'kamu' ? 'Public' : 'Private' })}><Heart size={19} fill={saved ? 'currentColor' : 'none'} /></button>}
      <Link className="button secondary" to={`/ilanlar/${kind}/${job.id}`}>Detay <ArrowRight size={16} /></Link>
    </div>
  </article>
}
