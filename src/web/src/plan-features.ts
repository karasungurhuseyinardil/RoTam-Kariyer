export type LimitUnit = 'None' | 'Daily' | 'Monthly' | 'Total'

/** API adı göndermediğinde (çevrimdışı paket listesi) kullanılır. */
export const featureNames: Record<string, string> = {
  career_matching: 'Kariyer eşleştirme', profile: 'Kariyer profili', cv_analysis: 'CV analizi',
  kpss_eligibility: 'KPSS uygunluk analizi', whatsapp: 'WhatsApp asistanı', notifications: 'Bildirimler',
  roadmap: 'Kariyer yol haritası', applications: 'Başvuru takibi', ai_chat: 'RoTam AI',
  interview: 'Mülakat simülasyonu', advanced_filters: 'Gelişmiş filtreler', career_report: 'Kariyer raporu',
}
export const unitText: Record<LimitUnit, string> = { None: '', Daily: '/gün', Monthly: '/ay', Total: ' adet' }
export function quotaText(quota: number | null, unit: LimitUnit = 'Monthly') {
  return quota === null || unit === 'None' ? '' : ` (${quota}${unitText[unit]})`
}
