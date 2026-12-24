/** Arama ölçütleri adres çubuğunda durur: sayfa yenilenince, paylaşılınca ve geri tuşunda kaybolmaz. */
export const filterKeys = ['q', 'company', 'city', 'district', 'workModel', 'employmentType', 'seniority', 'skill', 'minSalary', 'maxSalary', 'publishedWithinDays', 'source', 'category'] as const
export type FilterKey = typeof filterKeys[number]
export type Filters = Record<FilterKey, string>
export type Criteria = Partial<Record<Exclude<FilterKey, 'minSalary' | 'maxSalary' | 'publishedWithinDays'>, string>> &
  { minSalary?: number; maxSalary?: number; publishedWithinDays?: number; inTurkey?: boolean }

export const advancedKeys: FilterKey[] = ['employmentType', 'seniority', 'skill', 'minSalary', 'maxSalary']
const publicKeys: FilterKey[] = ['q', 'city', 'category']
const numeric: FilterKey[] = ['minSalary', 'maxSalary', 'publishedWithinDays']

export const workModels = ['Hibrit', 'Uzaktan', 'Yerinde']
export const employmentTypes = ['Tam zamanlı', 'Yarı zamanlı', 'Staj', 'Sözleşmeli', 'Dönemsel', 'Serbest']
export const seniorities: Record<string, string> = {
  entry: 'Deneyimsiz', junior: 'Başlangıç (junior)', mid: 'Orta seviye', senior: 'Kıdemli (senior)', lead: 'Yönetici / lider',
}
export const publishedOptions: Record<string, string> = { 1: 'Son 24 saat', 3: 'Son 3 gün', 7: 'Son 7 gün', 14: 'Son 14 gün', 30: 'Son 30 gün' }
export const filterLabels: Record<FilterKey, string> = {
  q: 'Arama', company: 'Şirket', city: 'Şehir', district: 'İlçe', workModel: 'Çalışma modeli', employmentType: 'Çalışma şekli', seniority: 'Deneyim seviyesi',
  skill: 'Beceri', minSalary: 'En az maaş', maxSalary: 'En çok maaş', publishedWithinDays: 'Yayın tarihi', source: 'Kaynak', category: 'Meslek grubu',
}

export type JobView = { filters: Filters; kind: 'ozel' | 'kamu'; past: boolean; inTurkey: boolean; sort: 'newest' | 'oldest'; page: number }

export function readView(params: URLSearchParams): JobView {
  const filters = Object.fromEntries(filterKeys.map(k => {
    const value = (params.get(k) ?? '').trim()
    return [k, numeric.includes(k) && !/^\d+$/.test(value) ? '' : value]
  })) as Filters
  const page = Number(params.get('page'))
  return {
    filters, kind: params.get('tur') === 'kamu' ? 'kamu' : 'ozel', past: params.get('gecmis') === '1', inTurkey: params.get('yurtdisi') !== '1',
    sort: params.get('sort') === 'oldest' ? 'oldest' : 'newest', page: Number.isInteger(page) && page > 0 ? page : 1,
  }
}
export function writeView(view: JobView): URLSearchParams {
  const params = new URLSearchParams()
  if (view.kind === 'kamu') params.set('tur', 'kamu')
  for (const k of filterKeys) if (view.filters[k]) params.set(k, view.filters[k])
  if (view.past) params.set('gecmis', '1')
  if (!view.inTurkey) params.set('yurtdisi', '1')
  if (view.sort === 'oldest') params.set('sort', 'oldest')
  if (view.page > 1) params.set('page', String(view.page))
  return params
}
/** Kamu ilanlarında olmayan filtreler ekranda da istekte de yer almaz. */
export function activeFilters(view: JobView): FilterKey[] {
  return filterKeys.filter(k => view.filters[k] && (view.kind === 'ozel' || publicKeys.includes(k)))
}
export function requestPath(view: JobView): string {
  const active = activeFilters(view)
  const params = new URLSearchParams({ page: String(view.page), size: '20' })
  for (const k of active) params.set(k, view.filters[k])
  if (view.past) params.set('past', 'true')
  if (view.kind === 'kamu') return '/public-jobs?' + params
  params.set('inTurkey', String(view.inTurkey))
  if (view.sort === 'oldest') params.set('sort', 'oldest')
  return (active.some(k => advancedKeys.includes(k)) ? '/jobs/advanced?' : '/jobs?') + params
}
export function toCriteria(view: JobView): Criteria {
  const result: Record<string, string | number | boolean> = {}
  for (const k of activeFilters(view)) result[k] = numeric.includes(k) ? Number(view.filters[k]) : view.filters[k]
  return { ...result, inTurkey: view.inTurkey }
}
export function criteriaLink(criteria: Criteria): string {
  const params = new URLSearchParams()
  for (const k of filterKeys) if (criteria[k] != null) params.set(k, String(criteria[k]))
  if (criteria.inTurkey === false) params.set('yurtdisi', '1')
  return '/ilanlar?' + params
}
export function filterText(key: FilterKey, value: string, names: { categories?: Record<string, string>; sources?: Record<string, string> } = {}): string {
  if (key === 'seniority') return seniorities[value] ?? value
  if (key === 'publishedWithinDays') return publishedOptions[value] ?? `Son ${value} gün`
  if (key === 'category') return names.categories?.[value] ?? value
  if (key === 'source') return names.sources?.[value] ?? value
  if (key === 'minSalary' || key === 'maxSalary') return `${filterLabels[key]} ${Number(value).toLocaleString('tr-TR')}`
  return value
}

export const cities = ['Adana', 'Adıyaman', 'Afyonkarahisar', 'Ağrı', 'Aksaray', 'Amasya', 'Ankara', 'Antalya', 'Ardahan', 'Artvin', 'Aydın', 'Balıkesir', 'Bartın', 'Batman', 'Bayburt', 'Bilecik', 'Bingöl', 'Bitlis', 'Bolu', 'Burdur', 'Bursa', 'Çanakkale', 'Çankırı', 'Çorum', 'Denizli', 'Diyarbakır', 'Düzce', 'Edirne', 'Elazığ', 'Erzincan', 'Erzurum', 'Eskişehir', 'Gaziantep', 'Giresun', 'Gümüşhane', 'Hakkari', 'Hatay', 'Iğdır', 'Isparta', 'İstanbul', 'İzmir', 'Kahramanmaraş', 'Karabük', 'Karaman', 'Kars', 'Kastamonu', 'Kayseri', 'Kilis', 'Kırıkkale', 'Kırklareli', 'Kırşehir', 'Kocaeli', 'Konya', 'Kütahya', 'Malatya', 'Manisa', 'Mardin', 'Mersin', 'Muğla', 'Muş', 'Nevşehir', 'Niğde', 'Ordu', 'Osmaniye', 'Rize', 'Sakarya', 'Samsun', 'Şanlıurfa', 'Siirt', 'Sinop', 'Şırnak', 'Sivas', 'Tekirdağ', 'Tokat', 'Trabzon', 'Tunceli', 'Uşak', 'Van', 'Yalova', 'Yozgat', 'Zonguldak']
