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
| Çalışıyor | Lever, Greenhouse, Ashby, Workable, SmartRecruiters (şirketlerin açık kariyer API'leri), Jobicy, Himalayas, Arbeitnow, işverenin doğrudan verdiği ilanlar |
| Anahtar veya ayar bekliyor | Jooble (`JOBHUB_JOOBLE_API_KEY`), Recruitee (şirket listesi) |
| Resmî izin bekliyor | Kariyer.net, LinkedIn, Indeed Türkiye, Eleman.net, Secretcv, Yenibiris, İşin Olsun, Youthall, Techcareer, Wellfound, İŞKUR |
| Kullanım şartı engelliyor | Remotive. Ücretli üyelik arkasında yayın için yazılı izin gerekir. |

İzin bekleyen platforma hiçbir istek gönderilmez. Platform yazılı izinle bir ilan beslemesi verirse `JOBHUB_PARTNER_<KOD>_FEED_URL` ve gerekiyorsa `JOBHUB_PARTNER_<KOD>_FEED_TOKEN` tanımlanır; kaynak bundan sonra panelden açılabilir. CAPTCHA, giriş duvarı veya IP kısıtı aşılmaz.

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
