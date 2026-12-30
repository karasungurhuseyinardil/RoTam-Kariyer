# RoTam Kariyer

Kariyerinin rotasını birlikte çizelim.

## Mevcut durum

Faz 1–7 çekirdek altyapısı oluşturuldu:
- **Backend (`src/backend`)**: Kimlik/JWT/Refresh token rotasyonu, profil, plan & abonelik yaşam döngüsü, ödeme adaptörleri (`IPaymentProvider` / iyzico arayüzü, App Store & Google Play makbuz doğrulama arayüzleri, imzalı webhook doğrulama), ilan keşfi (özel/kamu + gelişmiş filtreler), KPSS uygunluk & tercih ön simülasyonu, şifreli CV saklama & analiz, hibrit eşleştirme, RoTam AI sohbet / yol haritası / mülakat simülasyonu / kariyer raporu, kayıtlı ilanlar, başvuru takibi, Meta WhatsApp webhook/worker, panel içi bildirimler, mobil push cihaz kaydı, KVKK veri dışa aktarma / silme talebi ve Admin yönetim uçları.
- **Web (`src/web`)**: Genel sayfalar, kimlik işlemleri, tüm üye çalışma alanı (profil, abonelik, fatura geçmişi, KPSS, CV, eşleşmeler, kayıtlı ilanlar, başvurular, yol haritası & mülakat, RoTam AI, WhatsApp, bildirimler, hesap & KVKK ayarları, light/dark tema) ve Admin paneli (`/admin`).
- **Mobil (`src/mobile`)**: Flutter (Riverpod, GoRouter, Dio, `flutter_secure_storage`, `in_app_purchase`, Firebase Messaging) ile Splash, Onboarding, Auth, Panel, İlan Keşfi & Detay, Kayıtlı İlanlar, Başvurular, KPSS, RoTam AI, Bildirimler, Profil ve Mağaza Abonelik ekranları.

Harici servisler (SMTP, ClamAV, OpenAI uyumlu AI sağlayıcısı, Meta WhatsApp, iyzico, Apple/Google mağaza doğrulama, Firebase Push, yetkili iş ilanı API adaptörleri) ilgili kimlik bilgileri yapılandırılmadan sahte yanıt üretmez ve açıkça yapılandırılmamış (`503`) durumunu bildirir.

## Yapı

- `src/backend/RoTam.sln`: Çözüm dosyası (`Domain`, `Application`, `Infrastructure`, `Api`, `UnitTests`)
- `src/jobhub`: Özel sektör ilanlarını toplayan ve birleştiren Python (FastAPI) servisi. Canlıda API ile aynı konteynerde çalışır; kapatıldığında API kendi kaynaklarına döner.
- `src/web`: React, TypeScript, Vite ve Tailwind web istemcisi
- `src/mobile`: Flutter Android & iOS mobil istemcisi
- `compose.yml`: Yerel PostgreSQL 17 ve Redis 7 servisleri

## Yerel kurulum

.NET 10 SDK ve PostgreSQL 17 gerekir. Docker kullanılıyorsa kök dizinde PowerShell ile aşağıdaki ortam değişkenlerini tanımlayın. Parolaları ve anahtarları depoya kaydetmeyin. PostgreSQL parolasında bağlantı dizesi için özel karakterler varsa Npgsql bağlantı dizesi kurallarına göre kaçış uygulayın.

    $env:POSTGRES_PASSWORD = Read-Host "Yerel PostgreSQL parolası"
    $env:ConnectionStrings__Career = "Host=localhost;Port=5432;Database=rotam;Username=rotam;Password=$env:POSTGRES_PASSWORD"
    $env:Jwt__Key = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
    $env:ASPNETCORE_ENVIRONMENT = "Development"
    docker compose up -d postgres
    dotnet restore src/backend/RoTam.sln
    dotnet build src/backend/RoTam.sln --no-restore
    dotnet ef database update --project src/backend/RoTam.Infrastructure --startup-project src/backend/RoTam.Api
    dotnet run --project src/backend/RoTam.Api --no-launch-profile --urls http://localhost:5080

EF aracı kurulu değilse uyumlu 10.x dotnet-ef aracını kurun. Yerel PostgreSQL kullanıyorsanız Docker adımını atlayıp bağlantı dizesini kendi sunucunuza göre ayarlayın. Anahtarı kalıcı oturum gereken ortamlarda secret yönetiminde saklayın.

Kayıt, doğrulama ve parola sıfırlama için SMTP gerekir. Smtp__Host, Smtp__Port, Smtp__From, gerekirse Smtp__Username ve Smtp__Password ile Client__BaseUrl ortam değişkenlerini yapılandırın. Web istemcisinde email-verify ve reset-password sayfaları bulunur. SMTP olmadan kayıt hizmeti 503 döndürür.

## Test

    dotnet test src/backend/RoTam.sln --disable-build-servers -m:1

Entegrasyon testleri `ROTAM_TEST_DB` tanımlı değilse atlanır. İlan servisi ve web testleri dahil bütün komutlar: [docs/ilan-servisi.md](docs/ilan-servisi.md#test)

## Ödeme ve Mağaza Ortam Değişkenleri

- **Web (Shopier)**: `Payments__Shopier__AccessToken` (kişisel erişim anahtarı). Boşken satın alma kapalıdır; bildirim aboneliği açılışta kendiliğinden kurulur.
- **Satıcı bilgileri**: `Legal__Seller__Name`, `Legal__Seller__TaxId`, `Legal__Seller__TaxOffice` (isteğe bağlı), `Legal__Seller__Address`, `Legal__Seller__Phone`, `Legal__Seller__Email`. Ad ve e-posta herkese, diğerleri yalnızca satın alma adımındaki üyeye gösterilir; eksikse satın alma kapalıdır. `Legal__SalesOpen=true` olmadan satış açılmaz, bu bilgiler kimseye gösterilmez ve sitede paket, fiyat, satın alma ve iade sayfaları yer almaz. Satış kapalıyken site ücretsizdir: `FreeMembership.cs` içindeki özellikler kayıtlı herkese açılır, WhatsApp ve AI asistanları kapalı kalır. Sözleşme metni `SalesDocuments.cs` içindedir; metin değişince `Version` da değişmelidir.
- **Web (iyzico)**: `Payments__Iyzico__Enabled=true`, `Payments__Iyzico__BaseUrl`, `Payments__Iyzico__ApiKey`, `Payments__Iyzico__SecretKey`, `Payments__Iyzico__WebhookSecret`
- **Apple App Store**: `StoreBilling__Apple__Enabled=true`, `StoreBilling__Apple__KeyId`, `StoreBilling__Apple__IssuerId`, `StoreBilling__Apple__PrivateKey`
- **Google Play**: `StoreBilling__Google__Enabled=true`, `StoreBilling__Google__PackageName`, `StoreBilling__Google__ServiceAccountJson`

## Veritabanı yedeği

    .\tools\yedek\yedek-al.ps1

Supabase bağlantı adresini gizli olarak sorar, yedeği `Belgeler\RoTam Yedek` klasörüne alır ve dosyanın okunabildiğini doğrular. Yedek kişisel veri içerir, paylaşma.
90 günden eski yedekler yeni yedek alınınca silinir (KVKK metnindeki süre). Geri yükleme yalnızca boş bir veritabanına yapılır:

    pg_restore --no-owner --no-privileges --dbname "BOS_VERITABANI_ADRESI" "yedek.dump"

`schema "public" already exists` uyarısı zararsızdır.

## Mobil istemci (Flutter)

    Set-Location src/mobile
    flutter pub get
    flutter analyze
    flutter test
    flutter run --dart-define=API_BASE_URL=https://api.alan-adiniz/api/v1

## Supabase ve Render ile Yayınlama

1. **Supabase**: Yeni proje (bölge: Frankfurt/eu-central-1) oluşturun. *Connect* > **Session pooler** URI'sini alın (Direct connection IPv6'dır, Render'dan erişilemez). Bağlantı havuzunu küçük tutmak için sonuna `?Maximum%20Pool%20Size=8` ekleyin. API `postgres://` / `postgresql://` URI'lerini Npgsql formatına çevirir (`SSL Mode=Require`); transaction pooler (6543) kullanılırsa hazırlanmış ifadeler otomatik kapatılır.
2. **Brevo** (e-posta): Render free planı SMTP portlarını (25/465/587) engeller. Brevo'da `info.rotamkariyer@gmail.com` adresini gönderici olarak doğrulayın, *SMTP & API > API Keys* altından anahtar oluşturun ve `Email__Brevo__ApiKey` olarak girin. Anahtar yoksa `Smtp__*` ayarları kullanılır.
3. **Render**: *New > Blueprint* ile depoyu bağlayın; `render.yaml` `rotam-api` (Docker, `/health/ready`) ve `rotam-web` (statik) servislerini oluşturur. `rotam-web`, `/api/*` isteklerini `rotam-api`'ye proxy eder; böylece çerezler aynı origin'de kalır, CORS gerekmez. API'nin gerçek URL'i `rotam-api.onrender.com` değilse `render.yaml` içindeki rewrite hedefini güncelleyin.
4. **Ortam değişkenleri** (`sync: false` olanlar): `ConnectionStrings__Career`, `Storage__Key` (32 bayt base64), `Client__BaseUrl` (web adresi), `Email__Brevo__ApiKey`, `Admin__BootstrapEmail`.
5. **Migration**: `Database__MigrateOnStartup=true` ile açılışta uygulanır. Elle: `dotnet RoTam.Api.dll --migrate`.
6. **Zamanlanmış İlan Çekimi**: Etkin `AuthorizedApi` açık kaynakları (`kamu-ilan`, `smartrecruiters-tr`, `lever-tr`, `jooble-tr`, `remotive`, `arbeitnow`, `jobicy`, `himalayas` ve Admin'den eklenen izinli RSS/API kaynakları) `Jobs__SyncCron` (varsayılan `0 6,12,18 * * *`, Türkiye saati) ile çekilir; `Jobs__SyncOnStartup=true` ile açılışta son 6 saatte eşitlenmeyen kaynaklar kuyruğa alınır. `linkedin`, `iskur` ve `kariyer-net` adaptörleri resmî API erişim anahtarları girilene kadar devre dışıdır (`Providers__LinkedIn__*`, `Providers__Iskur__*`, `Providers__KariyerNet__*`).
7. **Yönetici**: Kayıt + e-posta doğrulamasından sonra Render ortam değişkeni `Admin__BootstrapEmail` ile otomatik Admin rolü atanır veya Render Shell / yerelde `dotnet RoTam.Api.dll --provision-admin <eposta>` çalıştırılır. İlk yöneticiden sonra `/admin` üzerinden diğer kullanıcılara da Admin rolü verilebilir.

Başlangıç paketleri migration ile aylık, yıllık ve 30 günlük tek seferlik (`one_time`) TRY fiyatlarıyla gelir ve `/admin/paketler` üzerinden istenildiği zaman güncellenebilir.

Bilinen free plan sınırları: servis 15 dk boşta kalınca uyur (ilk istek ~1 dk sürer, Hangfire işleri uykuda çalışmaz); dosya sistemi kalıcı değildir, bu yüzden yüklenen CV dosyaları yeniden dağıtımda silinir (kalıcı disk veya nesne depolama gerekir); ClamAV olmadığından CV yükleme 503 döner. DataProtection anahtarları veritabanında tutulur, e-posta doğrulama bağlantıları yeniden başlatmadan etkilenmez.

## Web istemcisi

Node.js kurulu bir PowerShell penceresinde, depo kökünden aşağıdaki komutları çalıştırın.

    Set-Location src/web
    npm ci
    npm run dev

Tarayıcıda http://127.0.0.1:5173 adresini açın. Vite, /api isteklerini varsayılan olarak http://localhost:5080 adresine iletir. API farklı bir adresteyse sunucuyu başlatmadan önce ROTAM_API_URL ortam değişkenini tanımlayın.

E-posta bağlantılarının web istemcisine dönmesi için API sürecinde Client__BaseUrl değerini http://127.0.0.1:5173 olarak ayarlayın. Kayıt ve parola sıfırlama gerçek SMTP yapılandırması gerektirir. Üretimde HTTPS ve aynı köken üzerinden API yönlendirmesi yapılandırılmalıdır.

Web derlemesi için src/web dizininde npm run build çalıştırın. Paket ve abonelik ekranları API verisini kullanır. API veya veritabanı erişimi yoksa hata durumu gösterilir. Ana sayfadaki panel görseli örnek olarak işaretlenmiştir.

## API

Uçlar /api/v1 altında bulunur. GET /health/live süreç canlılığını, GET /api/v1/plans etkin planları döndürür. Kimlik uçları register, login, verify-email, resend-verification, forgot-password, reset-password, refresh ve logout yollarındadır. Profil GET ve PUT /api/v1/me/profile, abonelik GET /api/v1/me/subscription üzerinden yönetilir. GET /api/v1/me/matching-access sunucu tarafı özellik yetkisini kontrol eder.

Giriş kısa ömürlü erişim belirteci ve HttpOnly yenileme çerezi döndürür. refresh ve logout çağrılarında X-Requested-With başlığı RoTam olmalıdır. Üretimde HTTPS gerekir. Mobil belirteç akışı, dağıtık hız sınırı ve ödeme doğrulaması sonraki fazlarda tamamlanacaktır.

## Plan belgeleri

- [Mimari](docs/mimari.md)
- [Veritabanı taslağı](docs/veritabani.md)
- [API ve geliştirme planı](docs/uygulama-plani.md)
- [İlan keşfi, kaynak yönetimi ve KPSS](docs/ilanlar-ve-kpss.md)
- [İlan servisi ve İş İlanları Yönetimi](docs/ilan-servisi.md)
- [AI, CV ve eşleştirme kurulumu](docs/ai-ve-eslestirme.md)
- [WhatsApp ve bildirim kurulumu](docs/iletisim-ve-bildirimler.md)
