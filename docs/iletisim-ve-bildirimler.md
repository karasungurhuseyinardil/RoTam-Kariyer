# WhatsApp ve bildirimler

## Kurulum

API için aşağıdaki ortam değişkenlerini secret yönetimi üzerinden sağlayın. Gerçek değerleri depoya eklemeyin.

| Değişken | Açıklama |
| --- | --- |
| `WhatsApp__AppSecret` | Meta uygulamasının gizli anahtarı |
| `WhatsApp__VerifyToken` | Webhook doğrulaması için sizin ürettiğiniz rastgele gizli değer |
| `WhatsApp__AccessToken` | WhatsApp Cloud API erişim belirteci |
| `WhatsApp__PhoneNumberId` | Meta telefon numarası kimliği |
| `WhatsApp__BusinessNumber` | Ülke kodu dahil işletme numarası, artı işareti olmadan |
| `WhatsApp__GraphVersion` | Uygulamanızın desteklediği Graph API sürümü, örneğin `vXX.X` yerine geçerli sürümü yazın |
| `WhatsApp__SupportUrl` | Üyelik veya AI izni olmayan kullanıcılar için resmi HTTPS destek adresi |
| `Storage__Key` | [AI ve CV rehberindeki](ai-ve-eslestirme.md) kalıcı 32 baytlık Base64 anahtar |
| `Jobs__Enabled` | Hangfire işlemleri için `true` |

AI yanıtları için AI sağlayıcısını da yapılandırın. PostgreSQL, Hangfire sunucusu ve dışarıdan erişilebilir HTTPS adresi gerekir. Meta uygulamasında webhook adresini `https://alan-adiniz/webhooks/whatsapp` olarak tanımlayın ve WhatsApp mesaj olaylarına abone olun. Doğrulama belirteci sorgu parametresini ters vekil ve erişim günlüklerinde maskeleyin.

## Bağlantı ve işleme

Kullanıcı panelde açıkça bağlantıyı onaylar ve 10 dakikalık tek kullanımlık kod üretir. Kodu kendi WhatsApp hesabından işletmeye gönderir. Sunucu imzalı webhook içindeki göndereni kodla eşleştirir. Numara başka bir hesaba bağlıysa yeniden bağlanmaz. Kullanıcı panelden veya `DUR` ve `STOP` mesajlarıyla bağlantıyı kaldırabilir.

Webhook gövdesi ham baytlar üzerinden HMAC-SHA256 ile doğrulanır. Meta mesaj kimliği benzersizdir. İşler PostgreSQL üzerinde saklanır ve Hangfire tarafından işlenir. AI çağrısı öncesinde yetki, sağlayıcı onayı ve kota kontrol edilir. Gönderimden önce üyelik ve onay yeniden kontrol edilir. Yalnızca kullanıcıdan gelen son 24 saatlik mesaj penceresinde metin yanıtı gönderilir. Pencere dışı şablon ve toplu mesaj gönderimi bu sürümde bulunmaz.

Gönderim sırasında ağ bağlantısı kesilirse sonuç belirsiz olarak işaretlenir. Çift mesaj riskini azaltmak için otomatik tekrar gönderilmez. `Uncertain` kayıtlarını işletim sürecinde Meta kayıtlarıyla inceleyin. `Sent` Meta API kabulünü ifade eder, teslim veya okunma onayını ifade etmez. Teslim durum webhookları henüz işlenmez.

## Bildirimler

Kullanıcı panel içi ilan bildirimlerini isteğe bağlı açar. İşçi 15 dakikada bir son 7 gündeki etkin özel sektör ilanlarının en yeni 200 kaydını değerlendirir. En az %60 uyum ve %30 veri kapsamı olan ilk 20 ilan kullanıcı başına değerlendirilir. KPSS yetkisi ve profili olan kullanıcılar için son 7 gündeki en yeni 200 kamu ilanından şehir ve kurum tercihleriyle uyumlu, kesin olarak elenmeyen ilk 20 kayıt da değerlendirilir. Belirsiz koşullar bildirimde açıkça belirtilir. Aynı ilan için ikinci bildirim oluşturulmaz. Kullanıcı bildirimleri okundu olarak işaretleyebilir.

WhatsApp mesaj içerikleri ve telefon numaraları şifrelenir. Telefon eşleştirmesinde anahtarlı özet kullanılır. Günlük saklama işi tamamlanmış WhatsApp kayıtlarını varsayılan 30 gün, okunmuş bildirimleri 90 gün sonra siler. `Communications__WhatsAppRetentionDays` ve `Communications__ReadNotificationRetentionDays` değerleri 7–365 arasında ayarlanabilir. Saklama sürelerini yayın öncesi hukuki ve işletim değerlendirmesiyle belirleyin. Anahtar değişiminde telefon özetleri ve şifreli kayıtlar için veri taşıma gerekir.

## Doğrulama

Birim testleri imza, bozuk imza, mesaj ayrıştırma ve 24 saat sınırını kapsar. Gerçek Meta hesabı, PostgreSQL ve Hangfire ile bağlantı, tekrar teslim ve gönderim senaryolarını ayrıca test edin. Meta belgeleri [webhook doğrulaması](https://developers.facebook.com/docs/graph-api/webhooks/getting-started/) ve [WhatsApp Business Platform](https://developers.facebook.com/documentation/business-messaging/whatsapp/overview/) adreslerinde bulunur.
