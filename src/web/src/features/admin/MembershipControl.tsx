import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CreditCard } from 'lucide-react'
import { api } from '../../api'

export type Membership = { plan: string; endDate: string; isManual: boolean }

export function MembershipControl({ userId, email, confirmed, memberships }: { userId: string; email: string; confirmed: boolean; memberships: Membership[] }) {
  const client = useQueryClient()
  const [open, setOpen] = useState(false)
  const [planId, setPlanId] = useState('')
  const [days, setDays] = useState('30')
  const plans = useQuery({ queryKey: ['admin', 'plans'], queryFn: () => api<{ id: string; name: string; isActive: boolean }[]>('/admin/plans'), enabled: open, retry: false })
  const done = () => { setOpen(false); client.invalidateQueries({ queryKey: ['admin'] }) }
  const grant = useMutation({
    mutationFn: () => api(`/admin/users/${userId}/membership`, { method: 'POST', body: JSON.stringify({ planId, days: Number(days) }) }), onSuccess: done,
  })
  const revoke = useMutation({ mutationFn: () => api(`/admin/users/${userId}/membership`, { method: 'DELETE' }), onSuccess: done })
  const busy = grant.isPending || revoke.isPending
  const error = grant.error || revoke.error || plans.error
  return <>
    <button type="button" className="button secondary" disabled={!confirmed} aria-expanded={open} onClick={() => setOpen(o => !o)}><CreditCard size={15} /> Üyelik ver</button>
    {memberships.some(m => m.isManual) && <button type="button" className="button secondary" disabled={busy}
      onClick={() => { if (window.confirm(`${email} için elle verilen üyelik hemen bitirilsin mi?`)) revoke.mutate() }}>Üyeliği bitir</button>}
    {open && <form className="inline-actions" style={{ width: '100%' }} onSubmit={e => { e.preventDefault(); grant.mutate() }}>
      <select aria-label="Paket" required value={planId} onChange={e => setPlanId(e.target.value)} style={{ width: 'auto' }}>
        <option value="" disabled>Paket seç</option>{plans.data?.filter(p => p.isActive).map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
      <select aria-label="Süre" value={days} onChange={e => setDays(e.target.value)} style={{ width: 'auto' }}>
        <option value="30">30 gün</option><option value="90">90 gün</option><option value="365">1 yıl</option></select>
      <button className="button primary" disabled={busy || !planId}>{grant.isPending ? 'Veriliyor…' : 'Onayla'}</button>
    </form>}
    {error && <div role="alert" className="error-box">{error.message}</div>}
  </>
}
