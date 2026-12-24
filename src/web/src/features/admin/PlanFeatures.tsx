import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2 } from 'lucide-react'
import { api } from '../../api'
import { unitText, type LimitUnit } from '../../plan-features'

type Feature = { feature: string; monthlyQuota: number | null }
type CatalogItem = { code: string; name: string; category: string; unit: LimitUnit; available?: boolean }

/** Paketteki özellikler ve sınırlar. Boş sınır, sınırsız demektir. */
export function PlanFeatures({ planId, features }: { planId: string; features: Feature[] }) {
  const client = useQueryClient()
  const [open, setOpen] = useState(false)
  const [draft, setDraft] = useState<Record<string, string> | null>(null)
  const catalog = useQuery({ queryKey: ['features'], queryFn: () => api<CatalogItem[]>('/features'), enabled: open })
  const values = draft ?? Object.fromEntries(features.map(f => [f.feature, f.monthlyQuota === null ? '' : String(f.monthlyQuota)]))
  const save = useMutation({
    mutationFn: () => api(`/admin/plans/${planId}/features`, { method: 'PUT', body: JSON.stringify({ features: Object.entries(values).map(([feature, quota]) => ({ feature, monthlyQuota: quota === '' ? null : Number(quota) })) }) }),
    onSuccess: async () => { await client.invalidateQueries({ queryKey: ['admin', 'plans'] }); client.invalidateQueries({ queryKey: ['plans'] }); setDraft(null) },
  })
  const edit = (next: Record<string, string>) => { save.reset(); setDraft(next) }
  if (!open) return <button className="button secondary" onClick={() => setOpen(true)}>Özellik ve sınırları düzenle ({features.length})</button>
  if (catalog.isPending) return <div className="skeleton small" />
  if (catalog.isError) return <div className="error-box" role="alert">{catalog.error.message}</div>
  return <form className="form-stack" onSubmit={e => { e.preventDefault(); save.mutate() }}>
    <div className="table-scroll"><table className="data-table"><thead><tr><th>Özellik</th><th>Sınır (boş: sınırsız)</th></tr></thead><tbody>{catalog.data.map(f => {
      const enabled = f.code in values
      return <tr key={f.code}><td><label className="check-label"><input type="checkbox" checked={enabled} onChange={e => {
        const { [f.code]: _, ...rest } = values
        edit(e.target.checked ? { ...rest, [f.code]: '' } : rest)
      }} /> {f.name}{f.available === false && <small className="muted">henüz bağlı değil</small>}</label></td>
        <td>{f.unit === 'None' ? <span className="muted">Açık / kapalı</span> : <span className="quota-input"><input type="number" min="0" step="1" aria-label={f.name + ' sınırı'} disabled={!enabled} value={values[f.code] ?? ''} onChange={e => edit({ ...values, [f.code]: e.target.value })} />{unitText[f.unit]}</span>}</td></tr>
    })}</tbody></table></div>
    {save.isError && <div className="error-box" role="alert">{save.error.message}</div>}
    {save.isSuccess && <div className="success-box"><CheckCircle2 size={17} /> Paket güncellendi.</div>}
    <div className="inline-actions"><button className="button primary" disabled={!draft || save.isPending}>Sınırları kaydet</button><button type="button" className="button secondary" onClick={() => { setDraft(null); setOpen(false) }}>Kapat</button></div>
  </form>
}
