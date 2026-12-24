import { useEffect, useState } from 'react'
import { LockKeyhole, MapPin, Search, SlidersHorizontal, X } from 'lucide-react'
import { Link } from 'react-router-dom'
import { activeFilters, advancedKeys, cities, employmentTypes, filterLabels, filterText, publishedOptions, seniorities, workModels, type FilterKey, type Filters, type JobView } from './filters'
import { useFeature, type Overview } from './data'

const none = (filters: Filters) => Object.fromEntries(Object.keys(filters).map(k => [k, ''])) as Filters

export function JobFilters({ view, onChange, sources, categories }: {
  view: JobView; onChange: (filters: Filters) => void; sources: Overview['sources']; categories: { code: string; name: string }[]
}) {
  const [draft, setDraft] = useState(view.filters)
  const [open, setOpen] = useState(false)
  const [error, setError] = useState('')
  const hasAdvanced = useFeature('advanced_filters')
  // Geri tuşu veya etiketle kaldırma adresi değiştirir; form da onu izler.
  const key = JSON.stringify(view.filters)
  useEffect(() => { setDraft(JSON.parse(key) as Filters); setError('') }, [key])
  const active = activeFilters(view)
  const names = { sources: Object.fromEntries(sources.map(s => [s.code, s.name])), categories: Object.fromEntries(categories.map(c => [c.code, c.name])) }
  const set = (k: FilterKey, value: string) => setDraft(d => ({ ...d, [k]: value }))
  const text = (k: FilterKey, placeholder: string, max: number, disabled = false) =>
    <label>{filterLabels[k]}<input value={draft[k]} maxLength={max} placeholder={placeholder} disabled={disabled} onChange={e => set(k, e.target.value)} /></label>
  const select = (k: FilterKey, options: [string, string][], disabled = false) =>
    <label>{filterLabels[k]}<select value={draft[k]} disabled={disabled} onChange={e => set(k, e.target.value)}><option value="">Tümü</option>
      {draft[k] && !options.some(([v]) => v === draft[k]) && <option value={draft[k]}>{draft[k]}</option>}
      {options.map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>
  const number = (k: FilterKey, disabled: boolean) =>
    <label>{filterLabels[k]}<input type="number" min="0" step="1" inputMode="numeric" value={draft[k]} disabled={disabled} onChange={e => set(k, e.target.value)} /></label>
  return <>
    <form className="job-search" role="search" onSubmit={e => {
      e.preventDefault()
      if (draft.minSalary && draft.maxSalary && Number(draft.minSalary) > Number(draft.maxSalary)) { setError('En az maaş, en çok maaştan büyük olamaz.'); return }
      onChange(Object.fromEntries(Object.entries(draft).map(([k, v]) => [k, v.trim()])) as Filters)
    }}>
      <label>{view.kind === 'kamu' ? 'İlan veya kurum adı' : 'Pozisyon veya şirket'}<div className="input-icon"><Search size={18} /><input value={draft.q} maxLength={150} placeholder={view.kind === 'kamu' ? 'Unvan veya kurum' : 'Örn. muhasebe, yazılım'} onChange={e => set('q', e.target.value)} /></div></label>
      <label>Şehir<div className="input-icon"><MapPin size={18} /><input value={draft.city} maxLength={100} list="sehirler" placeholder="Şehir ara" onChange={e => set('city', e.target.value)} /></div></label>
      <datalist id="sehirler">{cities.map(c => <option key={c} value={c} />)}</datalist>
      {view.kind === 'ozel' && select('workModel', workModels.map(w => [w, w]))}
      <button className="button primary"><Search size={17} /> Ara</button>
      {view.kind === 'ozel' && <button type="button" className="button secondary" aria-expanded={open} onClick={() => setOpen(o => !o)}><SlidersHorizontal size={17} /> Tüm filtreler</button>}
      {view.kind === 'ozel' && open && <div className="filter-panel">
        <div className="filter-grid">
          {text('company', 'Şirket adı', 150)}{text('district', 'Örn. Kadıköy', 100)}
          {select('publishedWithinDays', Object.entries(publishedOptions))}{select('source', sources.map(s => [s.code, s.name]))}
        </div>
        {!hasAdvanced && <p className="muted filter-lock"><LockKeyhole size={15} /> Aşağıdaki filtreler gelişmiş filtreleme içeren paketlerde açılır. <Link className="text-link" to="/paketler">Paketleri incele</Link></p>}
        <div className="filter-grid">
          {select('employmentType', employmentTypes.map(t => [t, t]), !hasAdvanced)}{select('seniority', Object.entries(seniorities), !hasAdvanced)}
          {text('skill', 'C#, Excel, SAP…', 100, !hasAdvanced)}{number('minSalary', !hasAdvanced)}{number('maxSalary', !hasAdvanced)}
        </div>
      </div>}
      {error && <p className="field-error" role="alert">{error}</p>}
    </form>
    {active.length > 0 && <div className="filter-chips" aria-label="Seçili filtreler">
      {active.map(k => <button type="button" key={k} aria-label={`${filterLabels[k]} filtresini kaldır`} onClick={() => onChange({ ...view.filters, [k]: '' })}>
        {filterText(k, view.filters[k], names)} <X size={14} /></button>)}
      <button type="button" className="clear" onClick={() => onChange(none(view.filters))}>Tümünü temizle</button>
      {!hasAdvanced && active.some(k => advancedKeys.includes(k)) && <span className="muted">Seçili filtrelerden bazıları paketinde yok.</span>}
    </div>}
  </>
}
