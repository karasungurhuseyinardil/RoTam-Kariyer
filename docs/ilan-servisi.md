# İlan servisi ve İş İlanları Yönetimi

## Yapı

    Kaynaklar (API, RSS, kariyer sayfası)
            |
    src/jobhub  (Python, FastAPI)   topla, dönüştür, doğrula, birleştir      PostgreSQL "jobhub" şeması
            |  imzalı HTTP, yalnızca değişen kayıtlar
    src/backend (ASP.NET Core)      üyelik, arama, favori, bildirim, eşleştirme   PostgreSQL "public" şeması
            |
    src/web, src/mobile

- Özel sektör ilanında asıl kayıt ilan servisindedir. API'deki `Jobs` tablosu onun kopyasıdır ve beş dakikada bir güncellenir. Kamu ve KPSS ilanları API'de kalır.
- Kullanıcı, üyelik, ödeme ve KVKK kayıtları yalnızca API'dedir. İlan servisine kullanıcı bilgisi gönderilmez.
- `JobHub__BaseUrl` ve `JobHub__ServiceKey` boşsa servis kullanılmaz; API eski yerleşik kaynaklarıyla çalışmayı sürdürür. Servis kapanırsa eldeki ilanlar yayında kalır.
- Redis ve Celery kullanılmaz. Zamanlama APScheduler ile, aynı işin iki kez çalışmaması PostgreSQL kilidiyle sağlanır. Böylece ek bir sunucu gerekmez.

## Servisler arası kimlik doğrulama

Her istek `X-RoTam-Timestamp`, `X-RoTam-Nonce` ve `X-RoTam-Signature` taşır. İmza, ortak anahtarla şu metnin HMAC-SHA256 değeridir:

    zaman\nnonce\nMETOT\n/yol?sorgu\nsha256(gövde)

Eski, değiştirilmiş veya tekrarlanan istek 401 alır. Anahtar en az 32 karakterdir. API düz `http` adresini yalnızca aynı makinede kabul eder; kapalı bir özel ağda `JobHub__AllowHttp=true` ile izin verilir. Uçların tam tanımı: [jobhub-openapi.json](jobhub-openapi.json).

Anahtar değiştirirken iki tarafta aynı anda güncelleyin. Arada geçen sürede ilanlar yayında kalır, yalnızca eşitleme bekler.

## Kaynaklar

| Durum | Kaynaklar |
| --- | --- |
| Resmî veya açık API | Lever, Greenhouse, Ashby, Workable, SmartRecruiters, Recruitee (şirketlerin kariyer sayfaları), Jooble, Jobicy, Himalayas, Arbeitnow |
| Herkese açık sayfadan okunan | İŞKUR, 24 Saatte İş, Koç Kariyerim, HRPeak kullanan şirketler (Medipol, Roketsan, BİM, TEI, Onur Market), SuccessFactors kullanan şirketler (Eczacıbaşı, Rönesans, Borusan, Çalık, Gratis), Baykar |
| Doğrudan | İşverenin RoTam'a verdiği ilanlar |
| Kullanım koşulu engelliyor | Kariyer.net, LinkedIn, Indeed Türkiye, Eleman.net, Secretcv, Yenibiris, İşin Olsun, Youthall, Techcareer, Wellfound, Remotive |

### Sayfadan okuma kuralları

`app/integrations/scrapers.py` yalnızca robots.txt'si ve kullanım koşulları engel koymayan siteleri okur. Kendini `RoTamKariyerBot/1.0` olarak tanıtır, aynı siteye saniyede en çok bir istek atar. CAPTCHA, giriş duvarı veya erişim engeli görürse durur; vekil sunucu veya gizli API kullanmaz. Bir çalıştırmada okumaya en çok 12 dakika ayırır, kalan sayfalar sonraki çalıştırmada okunur.

- **İŞKUR**: Özel sektör ilanlarının yalnızca liste bilgisi alınır. İşyeri adını İŞKUR sadece üyelerine gösterdiği için ilan "Şirket belirtilmedi" görünür; aday, bağlantıyla İŞKUR sayfasına gider. Her altı saatte ilk 25 sayfa ile arşivin sıradaki 125 sayfası okunur; bütün liste iki ile üç günde bir taranır. Yayın tarihi, İŞKUR'un "son 24 saat, 1 hafta, 15 gün" süzgeçlerinden yaklaşık bulunur ve aralığın eski ucu yazılır.
- **24 Saatte İş**: Site haritası üç saatte bir okunur, yalnızca yeni veya değişmiş ilanın sayfası istenir.
- **Koç Kariyerim, HRPeak, SuccessFactors, Baykar**: Yeni ilanın sayfası hemen, bilinen ilanınki yedi çalıştırmada bir okunur. Koç sayfasındaki ilan sorumlusunun adı kişisel veri olduğu için alınmaz. Baykar'ın ana sayfası ilanların tamamını göstermez.

HRPeak kullanan başka bir şirket (`sirket.hrpeak.com`) panelden **İlan Kaynakları > Şirket kariyer sayfaları (HRPeak)** ayarına `alan-adı=Şirket adı` satırıyla eklenir. HRPeak, Render sunucusundan gelen istekleri çoğu şirkette reddediyor; bu engel aşılmaz, yalnızca yanıt veren siteler okunur.

Koşulları izin vermeyen platforma hiçbir istek gönderilmez; gerekçe panelde yazar. Platform yazılı izinle bir ilan beslemesi verirse `JOBHUB_PARTNER_<KOD>_FEED_URL` ve gerekiyorsa `JOBHUB_PARTNER_<KOD>_FEED_TOKEN` tanımlanır; kaynak bundan sonra panelden açılabilir.

Panelden **İlan Kaynakları > Kaynak ekle** ile yeni bir RSS beslemesi veya şirket kariyer sayfası eklenir. Kariyer sayfası, sayfadaki schema.org `JobPosting` verisini okur ve robots.txt kurallarına uyar. Farklı bir API için `app/integrations/base.py` içindeki sınıf genişletilir (`fetch_jobs`, `normalize_job`, `validate_job`, `get_source_status`) ve `registry.py` listesine eklenir.

## Aynı ilanların birleştirilmesi

Şirket %35, başlık %30, konum %15, açıklama %15 ve tarih %5 ağırlıkla karşılaştırılır. Benzerlik 0,88 ve üstündeyse ilanlar tek kayıtta birleşir, bütün kaynak bağlantıları korunur. 0,72 ile 0,88 arası **Duplicate İlanlar** ekranında karar bekler. Yöneticinin sildiği veya gizlediği ilan başka bir kaynaktan geri gelmez. Birleşen ilanın favorileri, başvuruları ve bildirimleri kalan ilana taşınır.

## Kayıtlı arama ve e-posta

Kayıtlı aramalar on beş dakikada bir kontrol edilir. Bir ilan bir üyeye en çok bir kez bildirilir. E-posta sıklığı her arama için seçilir: anlık, günlük 08.00, haftalık pazartesi 08.00 veya kapalı. Gönderilemeyen e-posta sonraki turda yeniden denenir. Her e-postada girişsiz kapatma bağlantısı bulunur.

## Paket sınırları

Yönetim panelinde **Paket & Fiyatlar > Özellik ve sınırları düzenle** ekranından değişir. Boş sınır, sınırsız demektir.

| Özellik | Başlangıç | Profesyonel | Premium |
| --- | --- | --- | --- |
| Günlük ilan görüntüleme, favori ilan | Sınırsız | Sınırsız | Sınırsız |
| Kayıtlı arama | 3 | 10 | 50 |
| İlan e-postası | Haftalık | Günlük, haftalık | Anlık, günlük, haftalık |
| Gelişmiş filtreler | Yok | Yok | Var |

## Yayına alma

Canlıda ilan servisi API ile aynı konteynerde çalışır; ikinci bir Render servisi ve ücretli plan gerekmez. `render.yaml` içindeki `JobHub__Embedded=true` bunu açar, süreci `src/backend/start.sh` başlatır:

- Servis yalnızca `127.0.0.1:8099` adresini dinler, dışarıdan erişilemez. Ortak anahtar her açılışta rastgele üretilir.
- Veritabanı adresi `ConnectionStrings__Career`, Jooble anahtarı `Providers__Jooble__ApiKey` değerinden alınır. Veritabanı adresi `postgresql://` ile başlamalıdır.
- İlan servisi durursa API ve eldeki ilanlar çalışmayı sürdürür; servis 60 saniye sonra yeniden başlatılır.
- Render ücretsiz planının sınırlarıyla (512 MB bellek, 0,15 CPU) denendi: iki süreç birlikte en çok 251 MB kullandı, ilk toplama yaklaşık yedi dakika sürdü.

API'deki mevcut ilanlar kimlik ve bağlantılarıyla eşleştirilir, favoriler korunur. Yayından sonra **Entegrasyon Durumları** ekranını kontrol edin. Geri dönmek için `JobHub__Embedded` değerini `false` yapmak yeterlidir.

Servisi ayrı bir sunucuda çalıştırmak için `src/jobhub/Dockerfile` kullanılır; API'de `JobHub__BaseUrl` ve `JobHub__ServiceKey` tanımlanır. Bu durumda gömülü servis başlamaz.

## Test

    cd src/jobhub && .venv\Scripts\python -m pytest
    dotnet test src/backend/RoTam.UnitTests
    $env:ROTAM_TEST_DB = "Host=localhost;Port=5432;Database=rotam_test;Username=postgres"; dotnet test src/backend/RoTam.IntegrationTests
    cd src/web && npm test

`ROTAM_TEST_DB` veritabanı her çalıştırmada silinip yeniden kurulur; adında `test` geçmesi zorunludur. Tanımlı değilse entegrasyon testleri "atlandı" görünür.
