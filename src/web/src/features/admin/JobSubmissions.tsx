import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Inbox } from 'lucide-react'
import { api } from '../../api'

type Submission = {
  id: string; company: string; title: string; category: string; city: string; description: string
  employmentType: string; workModel: string; salaryRange: string | null; applyContact: string
  submitterName: string; submitterEmail: string; createdAt: string
}

export function JobSubmissions() {
  const client = useQueryClient()
  const list = useQuery({ queryKey: ['admin', 'job-submissions'], queryFn: () => api<Submission[]>('/admin/job-submissions'), retry: false })
  const review = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) => api(`/admin/job-submissions/${id}/review?approve=${approve}`, { method: 'POST' }),
    onSettled: () => {
      client.invalidateQueries({ queryKey: ['admin', 'job-submissions'] })
      client.invalidateQueries({ queryKey: ['admin', 'jobs'] })
    },
  })
  return <section className="profile-form form-stack">
    <h2><Inbox size={18} /> Onay bekleyen işveren ilanları</h2>
    {review.isError && <div className="error-box">{review.error.message}</div>}
    {list.isPending ? <div className="skeleton small" /> : list.isError ? <div className="error-box">{list.error.message}</div> :
      !list.data.length ? <p className="muted">Onay bekleyen ilan yok.</p> : list.data.map(s => <article className="detail-card" key={s.id}>
        <h3>{s.title}</h3>
        <p>{[s.company, s.city, s.category, s.employmentType, s.workModel, s.salaryRange].filter(Boolean).join(' · ')}</p>
        <p className="prewrap">{s.description}</p>
        <p><b>Başvuru:</b> {s.applyContact}<br /><b>Gönderen:</b> {s.submitterName}, {s.submitterEmail}</p>
        <div className="inline-actions">
          <button className="button primary" disabled={review.isPending} onClick={() => review.mutate({ id: s.id, approve: true })}>Onayla ve yayınla</button>
          <button className="button secondary" disabled={review.isPending} onClick={() => review.mutate({ id: s.id, approve: false })}>Reddet</button>
        </div>
      </article>)}
  </section>
}
