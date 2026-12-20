import { useEffect, useState } from 'react'
import { useFieldArray, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { GraduationCap, Plus, Trash2 } from 'lucide-react'
import { Link } from 'react-router-dom'
import { api, ApiError } from './api'
import { educationNames } from './job-pages'

type Score = { scoreType: string; examYear: number; score: number }
type KpssProfile = {
  educationLevel: string | null; department: string | null; qualificationCodes: string[]
  qualificationCodesComplete: boolean; preferredCities: string[]; preferredInstitutions: string[]; scores: Score[]
}
const scoreSchema = z.object({
  scoreType: z.string().regex(/^P[0-9]{1,3}$/, 'P3 gibi bir puan türü girin.'),
  examYear: z.string().refine(v => Number.isInteger(+v) && +v >= 2000 && +v <= new Date().getFullYear(), 'Sınav yılını kontrol edin.'),
  score: z.string().refine(v => v !== '' && Number.isFinite(+v) && +v >= 0 && +v <= 100, 'Puan 0–100 arasında olmalıdır.'),
})
const schema = z.object({
  educationLevel: z.string(), department: z.string().max(250), codes: z.string().max(4000),
  codesComplete: z.boolean(), cities: z.string().max(1000), institutions: z.string().max(4000),
  scores: z.array(scoreSchema).max(50),
}).superRefine((v, ctx) => {
  const keys = v.scores.map(s => s.scoreType + ':' + s.examYear)
  if (new Set(keys).size !== keys.length) ctx.addIssue({ code: 'custom', path: ['scores'], message: 'Aynı tür ve yıl için tek puan girin.' })
})
type Form = z.infer<typeof schema>
const empty: Form = { educationLevel: '', department: '', codes: '', codesComplete: false, cities: '', institutions: '', scores: [] }
const split = (s: string) => [...new Set(s.split(',').map(x => x.trim()).filter(Boolean))]
const key = ['me', 'kpss-profile']
async function load() {
  try { return await api<KpssProfile>('/me/kpss-profile') }
  catch (e) { if (e instanceof ApiError && e.status === 404) return null; throw e }
}
export function KpssPage() {
  const query = useQuery({ queryKey: key, queryFn: load, retry: false })
  const client = useQueryClient()
  const [saved, setSaved] = useState(false)
  const form = useForm<Form>({ resolver: zodResolver(schema), defaultValues: empty })
  const scores = useFieldArray({ control: form.control, name: 'scores' })
  useEffect(() => {
    if (!query.isSuccess) return
    const p = query.data
    form.reset(p ? { educationLevel: p.educationLevel || '', department: p.department || '',
      codes: p.qualificationCodes.join(', '), codesComplete: p.qualificationCodesComplete,
      cities: p.preferredCities.join(', '), institutions: p.preferredInstitutions.join(', '),
      scores: p.scores.map(s => ({ scoreType: s.scoreType, examYear: String(s.examYear), score: String(s.score) })),
    } : empty)
  }, [query.isSuccess, query.data, form.reset])
  const mutation = useMutation({
    mutationFn: (v: Form) => api<KpssProfile>('/me/kpss-profile', { method: 'PUT', body: JSON.stringify({
      educationLevel: v.educationLevel || null, department: v.department || null, qualificationCodes: split(v.codes),
      qualificationCodesComplete: v.codesComplete, preferredCities: split(v.cities), preferredInstitutions: split(v.institutions),
      scores: v.scores.map(s => ({ scoreType: s.scoreType, examYear: +s.examYear, score: +s.score })),
    }) }),
    onSuccess: data => { client.setQueryData(key, data); client.invalidateQueries({ queryKey: ['eligibility'] }); setSaved(true) },
  })
  return <><div className="member-heading"><div className="kicker">KAMU KARİYERİ</div><h1>KPSS profilim</h1>
    <p>İlan koşullarını değerlendirmek için sınav ve mezuniyet bilgilerini ekle.</p></div>
    {query.isPending ? <div className="skeleton" /> : query.isError ?
      <div className="notice">{query.error instanceof ApiError && query.error.status === 403 ?
        <><p>KPSS uygunluk analizi için aktif Profesyonel veya Premium üyelik gerekiyor.</p><Link className="button secondary" to="/paketler">Paketleri incele</Link></> :
        <><p>KPSS profili alınamadı.</p><button className="button secondary" onClick={() => query.refetch()}>Tekrar dene</button></>}</div> :
      <form className="profile-form" onChange={() => setSaved(false)} onSubmit={form.handleSubmit(v => mutation.mutate(v))}>
        <div className="form-grid">
          <label>Öğrenim düzeyi<select {...form.register('educationLevel')}><option value="">Belirtilmedi</option>
            {Object.entries(educationNames).map(([v, label]) => <option value={v} key={v}>{label}</option>)}</select></label>
          <label>Mezuniyet bölümü<input {...form.register('department')} /></label>
          <label className="wide">Nitelik kodları<input placeholder="Kodları virgülle ayır" {...form.register('codes')} /></label>
          <label className="check-label wide"><input type="checkbox" {...form.register('codesComplete')} /> Nitelik kodlarımın tamamını girdim</label>
          <label>Tercih edilen şehirler<input placeholder="Virgülle ayır" {...form.register('cities')} /></label>
          <label>Tercih edilen kurumlar<input placeholder="Virgülle ayır" {...form.register('institutions')} /></label>
        </div>
        <div className="inline-actions"><span className="feature-icon blue"><GraduationCap size={22} /></span><h2>KPSS puanlarım</h2></div>
        {scores.fields.map((field, i) => <div className="score-row" key={field.id}>
          <label>Puan türü<input placeholder="P3" {...form.register(`scores.${i}.scoreType`)} />
            <span className="field-error">{form.formState.errors.scores?.[i]?.scoreType?.message}</span></label>
          <label>Sınav yılı<input type="number" {...form.register(`scores.${i}.examYear`)} />
            <span className="field-error">{form.formState.errors.scores?.[i]?.examYear?.message}</span></label>
          <label>Puan<input type="number" step="any" {...form.register(`scores.${i}.score`)} />
            <span className="field-error">{form.formState.errors.scores?.[i]?.score?.message}</span></label>
          <button type="button" className="button secondary" aria-label="Puanı kaldır" onClick={() => scores.remove(i)}><Trash2 size={17} /></button>
        </div>)}
        <button type="button" className="button secondary" onClick={() => scores.append({ scoreType: '', examYear: String(new Date().getFullYear()), score: '' })}><Plus size={17} /> Puan ekle</button>
        {form.formState.errors.scores?.message && <div className="error-box">{form.formState.errors.scores.message}</div>}
        {mutation.isError && <div className="error-box">{mutation.error.message}</div>}
        {saved && <div className="success-box">KPSS profilin kaydedildi.</div>}
        <button className="button primary" disabled={mutation.isPending}>{mutation.isPending ? 'Kaydediliyor…' : 'KPSS profilini kaydet'}</button>
      </form>}
    <KpssSimulationPanel />
  </>
}

function KpssSimulationPanel() {
  const [scoreType, setScoreType] = useState('P3')
  const [simulatedScore, setSimulatedScore] = useState('')
  const [city, setCity] = useState('')
  const sim = useMutation({
    mutationFn: () => api<{ disclaimer: string; count: number; items: { id: string; institution: string; title: string; city: string; status: string; historicalBaseScore: number | null; minimumScore: number | null }[] }>('/me/kpss-simulation', {
      method: 'POST', body: JSON.stringify({ scoreType: scoreType || null, simulatedScore: simulatedScore ? Number(simulatedScore) : null, city: city || null }),
    }),
  })
  return <section className="profile-form form-stack" style={{ marginTop: 22 }}>
    <h2>KPSS tercih ön simülasyonu</h2>
    <p className="muted">Hedef puan veya şehirle elenmeyen aktif kamu kadrolarını incele. Son karar resmi ÖSYM kılavuzuna aittir.</p>
    <div className="form-grid">
      <label>Puan türü<input placeholder="P3" value={scoreType} onChange={e => setScoreType(e.target.value)} /></label>
      <label>Simülasyon puanı<input type="number" min="0" max="100" step="0.01" placeholder="Opsiyonel" value={simulatedScore} onChange={e => setSimulatedScore(e.target.value)} /></label>
      <label>Şehir filtresi<input placeholder="Opsiyonel" value={city} onChange={e => setCity(e.target.value)} /></label>
    </div>
    <button className="button secondary" disabled={sim.isPending} onClick={() => sim.mutate()}>Simülasyonu çalıştır</button>
    {sim.isError && <div className="error-box">{sim.error.message}</div>}
    {sim.data && <div className="form-stack">
      <div className="notice subdued">{sim.data.disclaimer} ({sim.data.count} kadro)</div>
      {sim.data.items.map(it => <div className="history-row" key={it.id}>
        <strong>{it.title}</strong><span>{it.institution} · {it.city} · {it.status === 'Eligible' ? 'Uyumlu' : 'Doğrulama gerekli'}</span>
        <span>Min: {it.minimumScore ?? '-'} · Geçmiş taban: {it.historicalBaseScore ?? '-'}</span>
      </div>)}
    </div>}
  </section>
}
