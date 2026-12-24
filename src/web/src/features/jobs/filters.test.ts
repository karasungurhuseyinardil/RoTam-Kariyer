import { describe, expect, it } from 'vitest'
import { criteriaLink, readView, requestPath, toCriteria, writeView } from './filters'

const view = (text: string) => readView(new URLSearchParams(text))
const request = (text: string) => new URL('http://x' + requestPath(view(text)))

describe('arama adresi', () => {
  it('adrese yazılıp geri okununca değişmez', () => {
    const v = view('q=yazılım&city=İzmir&minSalary=40000&sort=oldest&page=3&yurtdisi=1&gecmis=1')
    expect(readView(writeView(v))).toEqual(v)
  })
  it('bozuk değerleri yok sayar', () => {
    const v = view('page=-2&minSalary=abc&sort=x&tur=y')
    expect([v.page, v.filters.minSalary, v.sort, v.kind]).toEqual([1, '', 'newest', 'ozel'])
  })
  it('temel filtreleri herkese açık uca, gelişmişleri paketli uca gönderir', () => {
    expect(request('city=Ankara&workModel=Hibrit&publishedWithinDays=7&source=x').pathname).toBe('/jobs')
    for (const f of ['employmentType=Staj', 'seniority=junior', 'skill=SAP', 'minSalary=1', 'maxSalary=2']) expect(request(f).pathname).toBe('/jobs/advanced')
  })
  it('kamu ilanında geçersiz filtreleri göndermez', () => {
    const url = request('tur=kamu&city=Ankara&seniority=senior&company=x')
    expect(url.pathname).toBe('/public-jobs')
    expect([...url.searchParams.keys()].sort()).toEqual(['city', 'page', 'size'])
  })
  it('kayıtlı arama aynı filtrelerle yeniden açılır', () => {
    const criteria = toCriteria(view('q=aşçı&maxSalary=90000&yurtdisi=1'))
    expect(criteria).toEqual({ q: 'aşçı', maxSalary: 90000, inTurkey: false })
    expect(toCriteria(readView(new URL('http://x' + criteriaLink(criteria)).searchParams))).toEqual(criteria)
  })
})
