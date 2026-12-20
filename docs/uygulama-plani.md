# API, ekranlar ve geliştirme planı

## API uçları

Önek `/api/v1` olarak kullanılır. Bu tablo hedef sözleşmeyi gösterir. Kimlik, profil, abonelik temeli ve ilan uçları uygulandı. Diğer uçlar geliştirme planındadır. Çalışan uçların güncel şeması geliştirme ortamında /openapi/v1.json adresindedir. İlan uçları için [ilan ve KPSS belgesine](ilanlar-ve-kpss.md) bakın.

| Alan | Yöntem ve yollar | Erişim |
| --- | --- | --- |
| Genel | GET /plans, GET /features | Herkes |
| Kimlik | POST /auth/register, /auth/login, /auth/verify-email, /auth/forgot-password, /auth/reset-password | Herkes, hız sınırlı |
| Oturum | POST /auth/refresh, /auth/logout, GET /auth/sessions, DELETE /auth/sessions/{id} | Geçerli oturum veya yenileme kanıtı |
| Profil | GET, PUT /me/profile, GET, PUT /me/kpss-profile | Kimliği doğrulanmış kullanıcı |
| CV | POST /me/cvs, GET /me/cvs, DELETE /me/cvs/{id}, POST /me/cvs/{id}/analyze | Sahiplik ve işlem için ilgili paket |
| İlan | GET /jobs, GET /jobs/{id}, GET /public-jobs, GET /public-jobs/{id} | Genel özet ve kaynak bağlantısı herkese açık |
| Eşleşme | GET /me/matches, GET /me/matches/{id}, POST /me/kpss-eligibility | Aktif ilgili paket |
| Takip | GET, POST /me/saved-jobs, DELETE /me/saved-jobs/{id}, GET, POST /me/applications, PATCH /me/applications/{id} | Aktif ilgili paket ve sahiplik |
| AI | GET, POST /me/conversations, GET /me/conversations/{id}/messages, POST /me/conversations/{id}/messages, GET /me/roadmap | Aktif özellik ve kota |
| Abonelik | GET /me/subscription, GET /me/billing, POST /billing/checkout, POST /me/subscription/cancel | Kimliği doğrulanmış kullanıcı |
| Sağlayıcı | POST /webhooks/payments/{provider}, GET, POST /webhooks/whatsapp | Sağlayıcı doğrulaması ve tekrar kontrolü |
| Bildirim | GET /me/notifications, PATCH /me/notifications/{id}, GET, PUT /me/notification-preferences | Sahiplik ve ilgili özellik |
| Veri hakları | POST /me/data-export, POST /me/deletion-request | Kimlik ve yeniden doğrulama |
| Yönetim | GET /admin/dashboard, GET /admin/users, GET /admin/subscriptions, GET, POST, PUT /admin/plans, /admin/jobs, /admin/public-jobs, /admin/sources | Yönetici rolü |
| Yapılandırma | GET, PUT /admin/matching, /admin/ai-config, GET /admin/usage, /admin/audit-logs, /admin/system-logs, POST /admin/notifications | Yönetici rolü ve denetim kaydı |

Premium filtreler ayrı yetkiyle sunucu tarafında kontrol edilir. Kullanıcı kimliği istek gövdesinden alınmaz. Ödeme dönüş sayfası yalnızca durumu sorgular. Abonelik etkinleştirme doğrulanmış sağlayıcı olayıyla gerçekleşir.

## Web akışları

- Ziyaretçi ana sayfa, özellikler, fiyatlandırma, kullanım koşulları, gizlilik ve KVKK aydınlatmasına ulaşır. Kayıt, giriş ve parola sıfırlama ayrı akışlardır.
- Kayıt sonrası e-posta doğrulama, paket seçimi, doğrulanmış ödeme ve profil oluşturma sıralanır. Ödeme başarısızsa üyelik açılmaz.
- Üye paneli profil, CV, ilan keşfi, ilan detayı, eşleşme açıklaması, KPSS paneli ve uygunluk, kayıtlı ilanlar, başvurular, yol haritası, RoTam AI, bildirimler, abonelik, faturalar ve hesap ayarlarına bağlanır.
- Yönetici paneli kullanıcı, abonelik, plan, özel ve kamu ilanları, kaynaklar, AI ve eşleştirme ayarları, kullanım, sistem kayıtları ve bildirim yönetimini içerir.
- Her ekranda yükleme iskeleti, boş durum, hata ve başarılı işlem gösterilir. Yetkisiz özellikler açıklanır, sunucu kontrolü her durumda sürer.

## Mobil akışlar

Splash ve kısa tanıtımdan giriş veya kayda geçilir. Alt gezinme panel, keşif, KPSS, AI ve profil alanlarını açar. İlan detayı, kayıtlı ilanlar, başvurular, bildirimler ve abonelik yönetimi ilgili ekranlardan erişilir. Satın alma mağaza akışını ve sunucu doğrulamasını kullanır. Flutter bileşenleri, erişilebilirlik ve küçük ekran davranışları cihazda test edilir.

## Fazlar

1. Çözüm ve modüller, PostgreSQL migration, kimlik, profil, plan ve abonelik yetkisi. Kabul ölçütü kimlik ve yetki entegrasyon testleridir.
2. Web tasarım sistemi, genel sayfalar, kayıt ve giriş, ödeme adaptörü ve üye paneli. Kabul ölçütü doğrulanmış ödeme ve yetki senaryolarıdır.
3. İzinli ilan kaynakları, arka plan işleri, kamu modeli, KPSS ve arama. Kabul ölçütü süre, tekilleştirme ve uygunluk testleridir.
4. CV işleme, AI portları, hibrit eşleştirme ve sohbet. Kabul ölçütü kota, veri izolasyonu ve açıklama doğrulamasıdır.
5. WhatsApp, bildirimler ve güvenilir iş kuyrukları. Kabul ölçütü imza, izin ve tekrar işleme testleridir.
6. Flutter istemcisi, mağaza abonelikleri ve push altyapısı. Kabul ölçütü Android ve iOS uçtan uca senaryolarıdır.
7. Yönetim ekranları, gözlemlenebilirlik, yük ve güvenlik testleri, dağıtım hazırlığı. Kabul ölçütü geri yükleme ve yayın kontrol listesidir.

Her fazda derleme, birim ve entegrasyon testleri çalıştırılır, belgeler güncellenir. Gerçek erişimi olmayan entegrasyon açıkça yapılandırılmamış olarak gösterilir. Fazlar bağımlılıklara göre küçük teslimlere ayrılır.

## Riskler ve bağımlılıklar

| Risk | Önlem veya bağımlılık |
| --- | --- |
| İlan erişim izni | LinkedIn, İŞKUR ve diğer kaynaklar için sözleşme/API erişimi doğrulanır. İzin yoksa adaptör kapalı kalır. |
| Kamu şartlarının yorumu | Resmi kılavuz sürümü ve doğrulama tarihi kaydedilir. Eksik koşullarda kesin uygunluk verilmez. |
| Ödeme ve mağaza kuralları | Web için sağlayıcı hesabı ve webhook sırları gerekir. Mobilde mağaza ürünleri ve sunucu doğrulama kimlikleri gerekir. Kurallar yayın öncesi kontrol edilir. |
| AI maliyeti ve güvenilirliği | Sağlayıcı bütçesi, kota, şema doğrulaması ve değerlendirme veri seti kullanılır. Kişisel veri aktarımı hukuken değerlendirilir. |
| WhatsApp onayı | Meta işletme hesabı, doğrulanmış numara, erişim belirteci ve onaylı şablonlar gerekir. |
| Veri güvenliği | Özel dosya depolama, şifreleme, yedekleme, erişim kontrolü ve silme süreçleri doğrulanır. |
| İşletim | PostgreSQL, Redis, e-posta ve nesne depolama hizmetleri gerekir. İzleme, alarm ve geri yükleme testleri planlanır. |
| Hukuki yükümlülükler | KVKK, ticari ileti, tüketici ve abonelik süreçleri için uzman incelemesi gerekir. Metinler ve izinler yayın öncesi onaylanır. |
