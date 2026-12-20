# Mimari ve erişim modeli

## Öneri

Tek ASP.NET Core API içinde modüler monolit. Web ve Flutter aynı sürümlü REST API sözleşmesini kullanır. PostgreSQL kalıcı veri kaynağıdır. Redis kısa süreli önbellek ve dağıtık hız sınırları için değerlendirilecek. Hangfire işleri ayrı kuyruklarda yürütür. PostgreSQL için Hangfire depolama sağlayıcısının sürüm ve lisansı kurulum öncesi doğrulanır.

Modüller Kimlik, Kariyer, Kamu, İlanlar, Eşleştirme, AI, Abonelik, Bildirim ve Yönetim olarak ayrılır. Modüller arası erişim tanımlı uygulama sözleşmeleriyle yapılır. Dış servis çağrıları adaptörlerden geçer. Olayların güvenilir teslimi için aynı işlemde outbox kaydı yazılır, işleyici tekrarları ayıklar.

## Önerilen klasörler

```text
src/
  backend/
    RoTam.sln
    RoTam.Domain/              # Modüllere göre varlıklar ve kurallar
    RoTam.Application/         # Kullanım senaryoları, DTO, doğrulama, portlar
    RoTam.Infrastructure/      # EF Core, adaptörler, işler, depolama
    RoTam.Api/                 # HTTP, kimlik, OpenAPI, middleware
    tests/
      RoTam.UnitTests/
      RoTam.IntegrationTests/
  web/
    src/app/                   # Router, sağlayıcılar, tema
    src/features/              # auth, dashboard, jobs, kpss, ai, billing, admin
    src/shared/                # UI, API istemcisi, doğrulama
  mobile/
    lib/core/                  # Dio, güvenli depolama, yönlendirme, tema
    lib/features/              # Her özellikte data, domain, presentation
    test/
docs/
```

.NET 10 LTS önerilir. React, TypeScript, Vite, Tailwind, erişilebilir shadcn/ui bileşenleri, Lucide, TanStack Query, React Router, React Hook Form ve Zod kullanılır. Flutter tarafında Riverpod, GoRouter, Dio ve platform güvenli depolaması tercih edilir. Sürümler uygulama başlangıcında sabitlenir ve kilit dosyaları izlenir.

## Kimlik ve abonelik

ASP.NET Core Identity ile parola hashleme, e-posta doğrulama ve süreli sıfırlama bağlantıları. Kısa ömürlü JWT erişim belirteci, hashlenmiş ve döndürülen refresh token, oturum iptali ve tekrar kullanım tespiti. Web refresh token için Secure, HttpOnly, SameSite çerezi ve CSRF koruması; mobilde Keychain/Keystore. Erişim belirteci web belleğinde tutulur. E-posta doğrulanmadan hassas işlemler açılmaz. Yönetici rolü ve kritik işlemler için çok faktörlü doğrulama önerilir.

Her premium uçta kimlik ve sunucu tarafında entitlement politikası uygulanır. Aktif abonelik, tarih aralığı, plan özelliği ve kota kontrol edilir. Kota tüketimi atomik yapılır. İstemci plan veya rol beyanı yetki sağlamaz. Kullanıcı kaynaklarına erişimde sahiplik kontrol edilir. Yönetim uçları ayrı rol ve denetim kaydı gerektirir.

Planlar ve aylık/yıllık fiyatlar yönetimden sürümlenir. Başlangıç, Profesyonel ve Premium özellikleri ayrı tanımlanır. Ödeme sağlayıcısı imzalı webhook ve sağlayıcı doğrulamasıyla aboneliği günceller. Olay kimliği benzersizdir, tekrarlar güvenle işlenir. Bekleyen, aktif, gecikmiş, iptal edilmiş, süresi dolmuş ve iade edilmiş durumları modellenir. İptal edilen yenileme, ödenmiş erişim süresini otomatik olarak kesmez.

## Entegrasyon sınırları

AI için profil analizi, embedding ve açıklama portları tanımlanır. CV içeriği güvenilmeyen veri kabul edilir, araç yetkisi vermez. PII azaltılır, şema doğrulanır ve sağlayıcı anahtarları secret yönetiminden alınır. Eşleştirme skoru beceri %30, deneyim %20, tanım %20, konum/model %10, sektör %10, beklenti %10 ağırlıklarıyla başlar. Ağırlıklar sürümlenir ve toplamı doğrulanır. Skor işe alınma olasılığı değildir.

İlan sağlayıcıları yalnızca yetkili API veya izinli kaynaklarla çalışır. Kaynak, özgün bağlantı ve son doğrulama zamanı saklanır. Süresi geçen ilanlar aktif listeden çıkarılır. Kamu uygunluğu tüm zorunlu şartları ayrı değerlendirir, eksik bilgi varsa belirsiz sonuç verir. Geçmiş taban puanı minimum şart olarak kullanılmaz.

WhatsApp adaptörü webhook imzasını doğrular, mesaj kimliğini tekilleştirir ve doğrulanmış telefon ile aktif yetkiyi kontrol eder. Yetkisiz kişiye yalnızca üyelik ve destek yönlendirmesi yapılır. Onay, mesajlaşma penceresi ve şablon kuralları gönderim öncesi kontrol edilir.

## Güvenlik ve veri yönetimi

CV dosyaları özel nesne depolamada, boyut ve tür sınırı, zararlı içerik taraması ve kısa süreli erişim ile tutulur. Parametreli sorgular, çıktı kodlama, CSP, hız sınırı, gizli bilgi maskeleme ve güvenli hata yanıtları uygulanır. Kullanıcı veri dışa aktarma ve silme talepleri için iş akışı oluşturulur. Saklama süreleri veri envanteri ve hukuki yükümlülüklerle belirlenir. AI ve diğer yurt dışı aktarımlar için hukuki değerlendirme ve uygun aktarım mekanizması gerekir. Aydınlatma, açık rıza ve ticari ileti izinleri ayrı süreçlerdir.

## Dış politika kaynakları

- [Apple App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/) ve [Google Play ödeme politikası](https://support.google.com/googleplay/android-developer/answer/10281818?hl=en) dijital aboneliklerde mağaza ödeme kurallarını ve istisnaları belirler. Mobilde StoreKit / Play Billing ve sunucu tarafında makbuz doğrulaması planlanır. Bölgeye özgü istisnalar yayın öncesi tekrar incelenir.
- [iyzico abonelik](https://docs.iyzico.com/urunler/abonelik) ve [webhook](https://docs.iyzico.com/ek-servisler/webhook) web sağlayıcısı değerlendirmesi için adaydır. Ticari uygunluk ve erişim doğrulanmadan etkinleştirilmez.
- [KVKK yurt dışına aktarım](https://www.kvkk.gov.tr/Icerik/2053/Yurtdisina-Aktarim) rehberliği hukuki inceleme için başlangıç kaynağıdır. Yayın öncesi uzman değerlendirmesi gerekir.
