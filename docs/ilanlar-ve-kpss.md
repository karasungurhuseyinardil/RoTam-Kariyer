# İlan keşfi ve KPSS

Özel sektör ilanlarını toplayan Python servisi, birleştirme, kayıtlı aramalar ve yönetim ekranları [İlan servisi](ilan-servisi.md) belgesindedir. Servis bağlandığında aşağıdaki özel sektör kaynakları oradan yönetilir (Jooble anahtarı da orada tanımlanır); kamu ilanları burada anlatıldığı gibi kalır.

## Çalışan kapsam

Özel sektör ilanları ve kamu kadroları ayrı modellerde tutulur. Her kayıt kaynak kimliği, dış kimlik, özgün HTTPS bağlantısı ve son kontrol zamanını içerir. Aynı kaynak ve dış kimlik tekrar geldiğinde kayıt güncellenir. Kaynağı kapatmak ilgili ilanları aramadan kaldırır. Başvuru süresi biten kayıtlar, bakım görevi henüz çalışmamış olsa da herkese açık listeden çıkarılır.

Web üzerindeki İlan keşfi ekranı gerçek API sonuçlarını sayfalar. Kayıt yoksa boş durum gösterir. Kaynağın son kontrolü yedi günden eskiyse yeniden doğrulama uyarısı gösterilir. Bu süre değerlendirme için ihtiyatlı bir uygulama eşiğidir.

## Kaynak yönetimi

Yönetim uçları yalnızca Admin rolüne açıktır. Yetkili işletmeci, migration uygulandıktan ve hesap e-postası doğrulandıktan sonra rolü yerel yönetim komutuyla atayabilir. Komut mevcut veritabanı ve JWT yapılandırmasını kullanır. Yalnızca yetkili hesap için çalıştırılmalıdır.

    dotnet run --project src/backend/RoTam.Api --no-launch-profile -- --provision-admin yetkili@kurum.example

Kullanıcı rol atamasından sonra yeniden giriş yapmalıdır. Komutun üretimde çalıştırılması ayrı işletim yetkisi gerektirir.

- GET ve POST /api/v1/admin/sources kaynakları listeler ve oluşturur.
- PATCH /api/v1/admin/sources/{id}/enabled?enabled=true kaynağı açar. false değeri kaynağı kapatır.
- POST /api/v1/admin/jobs ve /api/v1/admin/public-jobs, Manual türündeki etkin kaynak için kayıt ekler veya günceller.
- POST /api/v1/admin/sources/{id}/sync, AuthorizedApi kaynağını Hangfire kuyruğuna alır.

Kaynak oluştururken kod küçük harf, rakam ve tire içerir. AllowedHost yalnızca izin verilen tam alan adı olmalıdır. İlan bağlantısı bu alan adına ve HTTPS kullanımına göre doğrulanır. Kaynak izni, ilan doğruluğu ve LastVerifiedAt bilgisi yetkili işletmeci tarafından doğrulanmalıdır. Bir kaynağın tanımlanması kullanım izni alındığını kanıtlamaz.

## Otomatik işleme

Hangfire PostgreSQL depolaması kullanır. Saatlik bakım süresi bitmiş kayıtları pasifleştirir ve etkin yetkili API kaynaklarını kuyruğa alır. Jobs__Enabled=false ayarı sunucuyu ve zamanlamayı kapatır. Hangfire şemasının oluşturulması için uygun veritabanı yetkileri gerekir.

IJobSourceProvider sözleşmesine uyan, kullanım izni doğrulanmış adaptörler DI üzerinden kaydedilebilir. Adaptör kodu kaynak koduyla eşleşir. LinkedIn, İŞKUR ve Kariyer.net adaptörleri resmi erişim sağlanana kadar kapalıdır. Yapılandırılmamış kaynak ProviderNotConfigured olarak kaydedilir. İzinsiz veri toplama yapılmaz. Sağlayıcıya özgü kimlik bilgileri secret yönetiminden alınmalıdır.

### Türkiye kaynakları ve meslek grupları

| Kod | Kaynak | Not |
| --- | --- | --- |
| kamu-ilan | Kamu İlan Portalı (kamuilan.sbb.gov.tr) | Tek istekle bütün açık kamu ilanları okunur. İptal ve düzeltme ilanları atlanır. Portalın detay bağlantıları oturuma özel olduğu için portal ana sayfasına yönlendirilir. Portal Render sunucusuna 403 döndürdüğü için sayfayı Windows'taki zamanlanmış görev indirir (tools/kamu-ilan/install.ps1) ve POST /api/v1/ingest/kamu-ilan ucuna Ingest__Key ile gönderir. |
| smartrecruiters-tr | SmartRecruiters Posting API | Şirket listesi Providers__SmartRecruiters__Companies ile değişir (kimlik=Ad;kimlik=Ad). |
| lever-tr | Lever Postings API | Şirket listesi Providers__Lever__Companies ile değişir. |
| greenhouse-tr | Greenhouse Job Board API | Şirket listesi Providers__Greenhouse__Companies ile değişir. |
| ashby-tr | Ashby Job Postings API | Şirket listesi Providers__Ashby__Companies ile değişir. |
| isveren | İşverenden doğrudan | /ilan-ver sayfasından gelir, yönetici onayıyla 30 gün yayınlanır. |
| jooble-tr | Jooble REST API | Providers__Jooble__ApiKey gerekir. Ücretsiz anahtar günde 100 istek verir, her eşitleme 25 istek kullanır. |

Jooble ve isveren dışındaki kaynaklar bütün açık ilanlarını döndürür. Listeden kalkan ilan sonraki eşitlemede yayından kalkar. Meslek grubu, ilan başlığından JobCategories sınıfındaki anahtar kelimelerle belirlenir. GET /api/v1/jobs/categories açık ilanı olan grupları sayılarıyla döndürür. /jobs ve /public-jobs uçları category, /jobs ucu ayrıca inTurkey parametresini kabul eder.

## Erişim, geçmiş ve işveren ilanları

İlan listesi ve detay uçları etkin üyelik veya Admin rolü ister (JobListings politikası). Yalnızca meslek grubu sayıları herkese açıktır. past=true parametresi kapanmış ilanları döndürür. Geçmiş, sistemin kendi topladığı kayıtlardan oluşur; kayıtlar silinmez. Yöneticinin kapattığı ilan IsHidden olarak işaretlenir, geçmişte görünmez ve eşitlemeyle yeniden açılmaz.

POST /api/v1/job-submissions herkese açıktır ve ilanı onay kuyruğuna ekler. Yönetici /admin/ilanlar ekranında onaylar veya reddeder. Sonuçlanan başvuru kaydı 30 gün sonra silinir.

## Arama ve uygunluk

- GET /api/v1/jobs ve /api/v1/public-jobs q, city, page ve size parametrelerini destekler. Sayfa boyutu 1–100 arasındadır.
- GET /api/v1/jobs ayrıca company, district, workModel, source, publishedWithinDays ve sort (newest, oldest) kabul eder. employmentType, seniority, skill, minSalary ve maxSalary yalnızca /api/v1/jobs/advanced ucunda, gelişmiş filtreleme içeren paketlerde çalışır.
- GET /api/v1/jobs/{id} ve /api/v1/public-jobs/{id} özgün bağlantı ve doğrulama tarihini döndürür.
- GET ve PUT /api/v1/me/kpss-profile ile profil yönetilir. GET /api/v1/me/kpss-eligibility/{id} değerlendirme açıklamalarını döndürür. Bu uçlar aktif Profesyonel veya Premium yetkisi gerektirir.

Değerlendirme öğrenim düzeyi, bölüm adı, puan türü, sınav yılı, minimum puan ve zorunlu nitelik kodlarını karşılaştırır. Geçmiş taban puanı minimum puan yerine kullanılmaz. Özel şartlar ve eksik ya da eski kaynak doğrulaması belirsiz sonuç üretir. Tercih edilen şehir ve kurumlar başvuru şartı sayılmaz. Kod listesi yalnızca tümünün zorunlu olduğu durumlarda kullanılmalıdır. Alternatif nitelik grupları gibi temsil edilemeyen şartlar özel şart olarak kaydedilmeli ve kesin uygunluk verilmemelidir. Son karar resmi kılavuza aittir.

## Doğrulama

    dotnet build src/backend/RoTam.sln
    dotnet test src/backend/RoTam.UnitTests
    dotnet ef database update --project src/backend/RoTam.Infrastructure --startup-project src/backend/RoTam.Api
    Set-Location src/web
    npm run build

Canlı kaynak, PostgreSQL ve Hangfire çalışma testleri erişilebilir bir PostgreSQL ortamı ile yapılmalıdır. Büyük veri hacminde ILIKE araması için PostgreSQL trigram indeksleri ve sorgu planı incelemesi önerilir.
