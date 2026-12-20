# Veritabanı taslağı

PostgreSQL için UUID anahtarlar, UTC zaman damgaları ve EF Core migration önerilir. Aşağıdaki ERD mantıksal taslaktır. Alan türleri ve kısıtlar ilk migration öncesi netleştirilir.

```mermaid
erDiagram
  Users ||--o{ UserRoles : has
  Roles ||--o{ UserRoles : grants
  Users ||--o{ RefreshTokens : owns
  Users ||--o| UserProfiles : owns
  UserProfiles ||--o{ Educations : includes
  UserProfiles ||--o{ Experiences : includes
  UserProfiles ||--o{ UserSkills : has
  Skills ||--o{ UserSkills : identifies
  UserProfiles ||--o| UserPreferences : sets
  Users ||--o{ UserCVs : owns
  Users ||--o| KpssProfiles : owns
  KpssProfiles ||--o{ KpssExamScores : has
  KpssProfiles ||--o{ KpssProfileCodes : has
  KpssQualificationCodes ||--o{ KpssProfileCodes : identifies
  PublicInstitutions ||--o{ PublicJobAnnouncements : publishes
  PublicJobAnnouncements ||--o{ PublicJobRequirements : requires
  PublicJobAnnouncements ||--o{ PublicJobLocations : locates
  PublicJobRequirements }o--o| KpssQualificationCodes : references
  JobSources ||--o{ JobListings : supplies
  JobListings ||--o{ JobSkills : requires
  Skills ||--o{ JobSkills : identifies
  JobReferences ||--o| JobListings : private_listing
  JobReferences ||--o| PublicJobAnnouncements : public_listing
  Users ||--o{ SavedJobs : saves
  JobReferences ||--o{ SavedJobs : saved_as
  Users ||--o{ JobMatches : receives
  JobReferences ||--o{ JobMatches : scored_as
  Users ||--o{ Applications : tracks
  JobReferences ||--o{ Applications : concerns
  Users ||--o{ Conversations : owns
  Conversations ||--o{ Messages : contains
  Users ||--o{ AIUsageLogs : uses
  Users ||--o{ ProfileAnalyses : receives
  Users ||--o{ CareerRecommendations : receives
  JobListings ||--o{ Embeddings : indexes
  SubscriptionPlans ||--o{ PlanFeatures : includes
  SubscriptionPlans ||--o{ Subscriptions : defines
  Users ||--o{ Subscriptions : owns
  Subscriptions ||--o{ Payments : charges
  Payments ||--o{ PaymentTransactions : records
  Subscriptions ||--o{ SubscriptionEvents : records
  Users ||--o{ Notifications : receives
  Users ||--o| NotificationPreferences : sets
  Users ||--o| WhatsAppAccounts : verifies
  WhatsAppAccounts ||--o{ WhatsAppMessages : receives
  Users ||--o{ AuditLogs : acts
```

## Alanlar ve kısıtlar

- Users için normalize e-posta benzersizdir. RefreshTokens yalnızca token hash, aile kimliği, süre ve iptal bilgisi tutar. UserRoles birleşik anahtarı tekrarları engeller.
- UserProfiles eğitim, deneyim, şehir ve hedef bilgilerini ilişkilendirir. UserPreferences çalışma modeli ve maaş aralığını tutar. UserCVs özel dosya anahtarı, tarama durumu ve sürüm içerir.
- KpssExamScores puan türü, yıl ve puanı tutar. Kamu ilanlarında resmi URL, son kontrol, tarih, kontenjan, öğrenim düzeyi ve puan şartı bulunur. Gereksinimlerde zorunluluk ve doğrulanma durumu saklanır.
- JobListings başlık, açıklama, konum, ücret aralığı, çalışma modeli, deneyim, yayın ve son başvuru tarihlerini içerir. Kaynak ve dış kimlik benzersizdir. Kamu ilanları ayrı kurallarla işlenir. Ortak ilan kimliği üzerinden sahiplik ve tek ilan türü kısıtları korunur.
- JobMatches skor bileşenleri, eksik beceriler ve ağırlık sürümünü tutar. Embeddings model sürümü ve boyutuyla saklanır. pgvector uygunluğu ve indeks maliyeti yük testinde değerlendirilir.
- SubscriptionPlans fiyatı sabitlemez. Plan sürümü, para birimi, dönem, fiyat ve özellik kotası yönetimden belirlenir. Subscriptions UserId, PlanId, Status, StartDate, EndDate, RenewalDate, PaymentProvider, ExternalSubscriptionId, AutoRenew, CreatedAt alanlarını içerir. Sağlayıcı ve dış kimlik benzersizdir. PaymentTransactions ve SubscriptionEvents değişmez olay geçmişi tutar.
- AIUsageLogs kota dönemi ve kullanım miktarı içerir. Conversations ve Messages kullanıcıya göre sınırlandırılır. SystemConfigurations eşleştirme ağırlıkları ve sürümünü tutar. AuditLogs yönetici işlemlerini kişisel veri içermeyen özetlerle kaydeder.

Önerilen ortak ilan kimliği tablosu JobReferences, özel ve kamu ilanlarının her biri için tek kayıt tutar. SavedJobs, JobMatches ve Applications bu kimliğe bağlanır. İlanın türü ile ilgili alt kaydın tutarlılığı işlem ve veritabanı kısıtlarıyla korunur. Böylece kamu ilanları özel ilan modeline dönüştürülmeden takip edilebilir.

## İndeksler ve saklama

Aktif ilanlar için son başvuru tarihi ve konum, kamu ilanları için kurum ve puan türü, kullanıcı kayıtlarında UserId ve CreatedAt indekslenir. Büyük metin araması için PostgreSQL tam metin araması ve Türkçe dil davranışı test edilir. Kaynak olay ve webhook kimlikleri benzersiz tutulur. Bildirimler için kullanıcı ve okunma durumu indekslenir.

Saklama süreleri veri envanteriyle belirlenir. CV ve sohbet içerikleri silme taleplerine dahil edilir. Finansal kayıtlar için yasal saklama istisnaları ayrıca değerlendirilir. Yedeklerin silme ve geri yükleme prosedürü belgelenir. Süresiz kişisel veri saklama varsayılmaz.
