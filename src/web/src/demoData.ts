import type { Plan } from './api'

export type DemoFeature = { code: string; name: string; category: string; description: string; available?: boolean }

export const DEMO_PLANS: Plan[] = [
  {
    id: 'demo-starter',
    code: 'starter',
    name: 'Başlangıç',
    prices: [
      { id: 'demo-price-1', period: 'monthly', amount: 79, currency: 'TRY' },
      { id: 'demo-price-2', period: 'yearly', amount: 790, currency: 'TRY' },
      { id: 'demo-price-3', period: 'one_time', amount: 99, currency: 'TRY' },
    ],
    features: [
      { feature: 'profile', monthlyQuota: null },
      { feature: 'cv_analysis', monthlyQuota: 3, available: false },
      { feature: 'career_matching', monthlyQuota: 10 },
    ],
  },
  {
    id: 'demo-professional',
    code: 'professional',
    name: 'Profesyonel',
    prices: [
      { id: 'demo-price-4', period: 'monthly', amount: 149, currency: 'TRY' },
      { id: 'demo-price-5', period: 'yearly', amount: 1490, currency: 'TRY' },
      { id: 'demo-price-6', period: 'one_time', amount: 179, currency: 'TRY' },
    ],
    features: [
      { feature: 'profile', monthlyQuota: null },
      { feature: 'cv_analysis', monthlyQuota: 30, available: false },
      { feature: 'career_matching', monthlyQuota: 50 },
      { feature: 'ai_chat', monthlyQuota: 50, available: false },
      { feature: 'whatsapp', monthlyQuota: 50, available: false },
      { feature: 'kpss_eligibility', monthlyQuota: null },
      { feature: 'applications', monthlyQuota: null },
      { feature: 'roadmap', monthlyQuota: null, available: false },
      { feature: 'notifications', monthlyQuota: null },
    ],
  },
  {
    id: 'demo-premium',
    code: 'premium',
    name: 'Premium',
    prices: [
      { id: 'demo-price-7', period: 'monthly', amount: 249, currency: 'TRY' },
      { id: 'demo-price-8', period: 'yearly', amount: 2490, currency: 'TRY' },
      { id: 'demo-price-9', period: 'one_time', amount: 299, currency: 'TRY' },
    ],
    features: [
      { feature: 'profile', monthlyQuota: null },
      { feature: 'cv_analysis', monthlyQuota: 100, available: false },
      { feature: 'career_matching', monthlyQuota: 200 },
      { feature: 'ai_chat', monthlyQuota: 200, available: false },
      { feature: 'whatsapp', monthlyQuota: 200, available: false },
      { feature: 'kpss_eligibility', monthlyQuota: null },
      { feature: 'applications', monthlyQuota: null },
      { feature: 'roadmap', monthlyQuota: null, available: false },
      { feature: 'notifications', monthlyQuota: null },
      { feature: 'interview', monthlyQuota: null, available: false },
      { feature: 'advanced_filters', monthlyQuota: null },
      { feature: 'career_report', monthlyQuota: null, available: false },
    ],
  },
]

export const DEMO_FEATURES: DemoFeature[] = [
  { code: 'profile', name: 'Kariyer profili', category: 'Temel', description: 'Kariyer profili oluşturma ve kaydetme' },
  { code: 'career_matching', name: 'AI iş eşleştirme', category: 'AI', description: 'Hibrit beceri, deneyim ve anlamsal iş eşleştirme' },
  { code: 'cv_analysis', name: 'CV analizi', category: 'AI', description: 'Şifreli CV saklama ve AI tabanlı profil çıkarımı', available: false },
  { code: 'kpss_eligibility', name: 'KPSS uygunluk analizi', category: 'Kamu', description: 'KPSS puan, öğrenim ve nitelik kodu uygunluk kontrolü' },
  { code: 'applications', name: 'Başvuru takip sistemi', category: 'Takip', description: 'Başvuruları aşama ve notlarla takip etme' },
  { code: 'roadmap', name: 'Kariyer yol haritası', category: 'AI', description: 'Eksik becerilere göre adım adım gelişim planı', available: false },
  { code: 'ai_chat', name: 'RoTam AI asistan', category: 'AI', description: 'Kişiselleştirilmiş yapay zekâ kariyer danışmanı', available: false },
  { code: 'whatsapp', name: 'WhatsApp asistanı', category: 'İletişim', description: 'Doğrulanmış WhatsApp üzerinden kariyer asistanı', available: false },
  { code: 'notifications', name: 'Yeni ilan bildirimleri', category: 'İletişim', description: 'Uyumlu özel ve kamu ilanları için akıllı bildirimler' },
  { code: 'interview', name: 'Mülakat simülasyonu', category: 'Premium AI', description: 'Pozisyona özel mülakat soruları ve geri bildirim', available: false },
  { code: 'advanced_filters', name: 'Gelişmiş ilan filtreleme', category: 'Keşif', description: 'Çalışma modeli, maaş aralığı ve beceri bazlı gelişmiş arama' },
  { code: 'career_report', name: 'Detaylı kariyer raporu', category: 'Premium AI', description: 'Profil, piyasa ve KPSS özet kariyer değerlendirme raporu', available: false },
]

const nowIso = new Date().toISOString()
const deadlineIso = new Date(Date.now() + 20 * 86400000).toISOString()
