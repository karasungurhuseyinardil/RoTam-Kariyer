import type { Plan } from './api'

export type DemoFeature = { code: string; name: string; category: string; description: string }

export type DemoJobSummary = {
  id: string
  title: string
  source: string
  originalUrl: string
  lastVerifiedAt: string
  company?: string
  institution?: string
  location?: string
  city?: string
  workModel?: string
  employmentType?: string
  publishedAt?: string
  applicationDeadline?: string | null
  educationLevel?: string | null
  quota?: number | null
}

export type DemoJobDetail = {
  id: string
  kind: 'ozel' | 'kamu'
  source: string
  title: string
  company?: string
  institution?: string
  location?: string
  city?: string
  description: string
  workModel?: string
  employmentType?: string
  requiredSkills?: string[]
  preferredSkills?: string[]
  educationLevel?: string | null
  department?: string | null
  scoreType?: string | null
  examYear?: number | null
  minimumScore?: number | null
  historicalBaseScore?: number | null
  qualificationCodes?: string[]
  specialConditions?: string[]
  quota?: number | null
  applicationDeadline: string | null
  lastVerifiedAt: string
}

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
      { feature: 'cv_analysis', monthlyQuota: 3 },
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
      { feature: 'cv_analysis', monthlyQuota: 30 },
      { feature: 'career_matching', monthlyQuota: 50 },
      { feature: 'ai_chat', monthlyQuota: 50 },
      { feature: 'whatsapp', monthlyQuota: 50 },
      { feature: 'kpss_eligibility', monthlyQuota: null },
      { feature: 'applications', monthlyQuota: null },
      { feature: 'roadmap', monthlyQuota: null },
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
      { feature: 'cv_analysis', monthlyQuota: 100 },
      { feature: 'career_matching', monthlyQuota: 200 },
      { feature: 'ai_chat', monthlyQuota: 200 },
      { feature: 'whatsapp', monthlyQuota: 200 },
      { feature: 'kpss_eligibility', monthlyQuota: null },
      { feature: 'applications', monthlyQuota: null },
      { feature: 'roadmap', monthlyQuota: null },
      { feature: 'notifications', monthlyQuota: null },
      { feature: 'interview', monthlyQuota: null },
      { feature: 'advanced_filters', monthlyQuota: null },
      { feature: 'career_report', monthlyQuota: null },
    ],
  },
]

export const DEMO_FEATURES: DemoFeature[] = [
  { code: 'profile', name: 'Kariyer profili', category: 'Temel', description: 'Kariyer profili oluşturma ve kaydetme' },
  { code: 'career_matching', name: 'AI iş eşleştirme', category: 'AI', description: 'Hibrit beceri, deneyim ve anlamsal iş eşleştirme' },
  { code: 'cv_analysis', name: 'CV analizi', category: 'AI', description: 'Şifreli CV saklama ve AI tabanlı profil çıkarımı' },
  { code: 'kpss_eligibility', name: 'KPSS uygunluk analizi', category: 'Kamu', description: 'KPSS puan, öğrenim ve nitelik kodu uygunluk kontrolü' },
  { code: 'applications', name: 'Başvuru takip sistemi', category: 'Takip', description: 'Başvuruları aşama ve notlarla takip etme' },
  { code: 'roadmap', name: 'Kariyer yol haritası', category: 'AI', description: 'Eksik becerilere göre adım adım gelişim planı' },
  { code: 'ai_chat', name: 'RoTam AI asistan', category: 'AI', description: 'Kişiselleştirilmiş yapay zekâ kariyer danışmanı' },
  { code: 'whatsapp', name: 'WhatsApp asistanı', category: 'İletişim', description: 'Doğrulanmış WhatsApp üzerinden kariyer asistanı' },
  { code: 'notifications', name: 'Yeni ilan bildirimleri', category: 'İletişim', description: 'Uyumlu özel ve kamu ilanları için akıllı bildirimler' },
  { code: 'interview', name: 'Mülakat simülasyonu', category: 'Premium AI', description: 'Pozisyona özel mülakat soruları ve geri bildirim' },
  { code: 'advanced_filters', name: 'Gelişmiş ilan filtreleme', category: 'Keşif', description: 'Çalışma modeli, maaş aralığı ve beceri bazlı gelişmiş arama' },
  { code: 'career_report', name: 'Detaylı kariyer raporu', category: 'Premium AI', description: 'Profil, piyasa ve KPSS özet kariyer değerlendirme raporu' },
]

const nowIso = new Date().toISOString()
const deadlineIso = new Date(Date.now() + 20 * 86400000).toISOString()

export const DEMO_PRIVATE_JOBS: DemoJobSummary[] = [
  {
    id: 'demo-priv-1',
    title: 'Backend Geliştirici (.NET / PostgreSQL)',
    company: 'Anadolu Yazılım A.Ş.',
    location: 'İstanbul (Hibrit)',
    workModel: 'Hibrit',
    employmentType: 'Tam zamanlı',
    publishedAt: nowIso,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Özel Sektör',
  },
  {
    id: 'demo-priv-2',
    title: 'React & TypeScript Frontend Geliştiricisi',
    company: 'Ege Bulut Teknolojileri',
    location: 'Uzaktan (Türkiye)',
    workModel: 'Uzaktan',
    employmentType: 'Tam zamanlı',
    publishedAt: nowIso,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Özel Sektör',
  },
  {
    id: 'demo-priv-3',
    title: 'Veri ve İş Zekâsı Analisti',
    company: 'Başkent Veri Sistemleri',
    location: 'Ankara',
    workModel: 'Hibrit',
    employmentType: 'Tam zamanlı',
    publishedAt: nowIso,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Özel Sektör',
  },
]

export const DEMO_PUBLIC_JOBS: DemoJobSummary[] = [
  {
    id: 'demo-pub-1',
    title: 'Sözleşmeli Bilişim Personeli / Mühendis',
    institution: 'Bilgi Teknolojileri Genel Müdürlüğü',
    city: 'Ankara',
    educationLevel: 'Bachelor',
    quota: 4,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Kamu · KPSS',
  },
  {
    id: 'demo-pub-2',
    title: 'Büro Personeli (KPSS B Grubu)',
    institution: 'Üniversite İdari Personel Dairesi',
    city: 'İzmir',
    educationLevel: 'Associate',
    quota: 8,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Kamu · KPSS',
  },
  {
    id: 'demo-pub-3',
    title: 'Uzman Yardımcısı Giriş Sınavı Duyurusu',
    institution: 'Merkez Teşkilat Uzmanlık Birimi',
    city: 'İstanbul',
    educationLevel: 'Bachelor',
    quota: 12,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
    originalUrl: '',
    source: 'Kamu · KPSS',
  },
]

export const DEMO_JOB_DETAILS: Record<string, DemoJobDetail> = {
  'demo-priv-1': {
    id: 'demo-priv-1',
    kind: 'ozel',
    source: 'Özel Sektör',
    title: 'Backend Geliştirici (.NET / PostgreSQL)',
    company: 'Anadolu Yazılım A.Ş.',
    location: 'İstanbul (Hibrit)',
    workModel: 'Hibrit',
    employmentType: 'Tam zamanlı',
    description: 'ASP.NET Core Web API geliştirme, PostgreSQL sorgu optimizasyonu, birim ve entegrasyon testleri süreçlerinde görev alacak takım arkadaşı aranmaktadır.',
    requiredSkills: ['C#', '.NET', 'PostgreSQL', 'REST API'],
    preferredSkills: ['Docker', 'Redis', 'Hangfire'],
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
  'demo-priv-2': {
    id: 'demo-priv-2',
    kind: 'ozel',
    source: 'Özel Sektör',
    title: 'React & TypeScript Frontend Geliştiricisi',
    company: 'Ege Bulut Teknolojileri',
    location: 'Uzaktan (Türkiye)',
    workModel: 'Uzaktan',
    employmentType: 'Tam zamanlı',
    description: 'React + TypeScript arayüz geliştirme, erişilebilir form tasarımı ve REST API entegrasyonu süreçlerinde deneyimli frontend geliştiricisi.',
    requiredSkills: ['React', 'TypeScript', 'CSS'],
    preferredSkills: ['TanStack Query', 'Zod'],
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
  'demo-priv-3': {
    id: 'demo-priv-3',
    kind: 'ozel',
    source: 'Özel Sektör',
    title: 'Veri ve İş Zekâsı Analisti',
    company: 'Başkent Veri Sistemleri',
    location: 'Ankara',
    workModel: 'Hibrit',
    employmentType: 'Tam zamanlı',
    description: 'SQL tabanlı raporlama, Python ile veri temizleme ve karar destek panoları hazırlama süreçlerinde rol alacak veri analisti.',
    requiredSkills: ['SQL', 'Python', 'Veri Analizi'],
    preferredSkills: ['Power BI'],
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
  'demo-pub-1': {
    id: 'demo-pub-1',
    kind: 'kamu',
    source: 'Kamu · KPSS',
    title: 'Sözleşmeli Bilişim Personeli / Mühendis',
    institution: 'Bilgi Teknolojileri Genel Müdürlüğü',
    city: 'Ankara',
    description: 'KPSS P3 puan türü ve ilgili lisans mezuniyet şartlarıyla sözleşmeli bilişim personeli kadrosu önizlemesi.',
    educationLevel: 'Bachelor',
    department: 'Bilgisayar Mühendisliği / Yazılım Mühendisliği',
    scoreType: 'P3',
    examYear: 2024,
    minimumScore: 70,
    historicalBaseScore: 81.4,
    qualificationCodes: ['4531'],
    specialConditions: ['İlgili alanda en az 2 yıl mesleki tecrübe (resmi kılavuzdan doğrulanmalıdır).'],
    quota: 4,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
  'demo-pub-2': {
    id: 'demo-pub-2',
    kind: 'kamu',
    source: 'Kamu · KPSS',
    title: 'Büro Personeli (KPSS B Grubu)',
    institution: 'Üniversite İdari Personel Dairesi',
    city: 'İzmir',
    description: 'Ön lisans KPSS P93 puan türüyle büro personeli alım kadrosu.',
    educationLevel: 'Associate',
    department: 'Büro Yönetimi / Bilgisayar Programcılığı',
    scoreType: 'P93',
    examYear: 2024,
    minimumScore: 65,
    historicalBaseScore: 76.8,
    qualificationCodes: ['3001', '3249'],
    specialConditions: ['Vardiyalı çalışma engeli bulunmamak.'],
    quota: 8,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
  'demo-pub-3': {
    id: 'demo-pub-3',
    kind: 'kamu',
    source: 'Kamu · KPSS',
    title: 'Uzman Yardımcısı Giriş Sınavı Duyurusu',
    institution: 'Merkez Teşkilat Uzmanlık Birimi',
    city: 'İstanbul',
    description: 'KPSS P3 puanı ve giriş sınavı şartlarıyla uzman yardımcısı kadrosu.',
    educationLevel: 'Bachelor',
    department: 'İktisat / İşletme / Hukuk / Mühendislik',
    scoreType: 'P3',
    examYear: 2024,
    minimumScore: 75,
    historicalBaseScore: null,
    qualificationCodes: ['4421'],
    specialConditions: ['Yazılı ve sözlü giriş sınavında başarılı olmak.'],
    quota: 12,
    applicationDeadline: deadlineIso,
    lastVerifiedAt: nowIso,
  },
}
