# AI, CV ve eşleştirme

## Yapılandırma

API aşağıdaki ortam değişkenlerini okur. Anahtarları kaynak koduna veya sürüm kontrolüne eklemeyin.

| Değişken | Açıklama |
| --- | --- |
| `Storage__Key` | AES-256 için 32 baytlık anahtarın Base64 karşılığı |
| `Storage__CvRoot` | Web kökü dışında, yalnızca API hesabının erişebildiği mutlak dizin |
| `ClamAv__Host` | Özel ağdaki ClamAV sunucusunun adresi |
| `ClamAv__Port` | TCP portu, varsayılan 3310 |
| `Ai__Enabled` | Dış AI çağrılarını açmak için `true` |
| `Ai__ApiKey` | Sağlayıcı API anahtarı |
| `Ai__Model` | Responses ve yapılandırılmış çıktı destekleyen model |
| `Ai__EmbeddingModel` | Embedding modeli |
| `Ai__BaseUrl` | İsteğe bağlı HTTPS OpenAI uyumlu API kökü, varsayılan `https://api.openai.com/v1/` |
| `Ai__MonthlyRequestLimit` | Kullanıcı başına toplam aylık çağrı üst sınırı, varsayılan 200 |

Yeni kurulum için anahtar üretmek üzere PowerShell üzerinde `[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))` çalıştırılabilir. Anahtarı kalıcı bir secret yönetiminde saklayın. Anahtar kaybolursa eski veriler açılamaz. Anahtar değişimi için önce veri taşıma ve geri yükleme planı hazırlayın.

PostgreSQL geçişlerini README içindeki komutla uygulayın. Şifreli CV yüklemek için ClamAV ve depolama ayarları gerekir. Tarayıcıya ulaşılamazsa yükleme reddedilir. AI ayarları yoksa dış çağrılar kapalı kalır. Sağlayıcı değiştiğinde kullanıcıdan yeniden aktarım onayı alınır.

## Kullanım

Web panelinde CV ve analiz, İş eşleşmelerim ve AI kariyer asistanı sayfaları bulunur. PDF ve DOCX dosyaları 5 MB ile sınırlıdır. Metin içermeyen taranmış PDF için OCR desteği yoktur. Analiz taslağı profil formuna aktarılabilir ve kullanıcı kontrol edip kaydeder. Sohbetten de profil taslağı çıkarılabilir.

Eşleştirme en yeni 200 etkin özel sektör ilanını değerlendirir. İsteğe bağlı anlamsal karşılaştırma ilk 30 adaya uygulanır. İlan vektörleri içerik özeti ve model bazında önbelleğe alınır. Diğer adaylarda sözcük benzerliği kullanılır. Eksik veri kapsam dışında tutulur ve kapsam yüzdesi gösterilir. Skor işe alınma olasılığı değildir. Kamu ilanı uygunluğu ayrı KPSS kurallarıyla değerlendirilir.

AI çağrıları için aktif özellik yetkisi, sağlayıcı onayı ve aylık kota gerekir. Başarısız çağrılar da kotaya sayılır. Varsayılan plan kotaları veritabanı geçişinde tanımlanır. Eşleştirme ağırlıkları yönetici yetkisiyle `/api/v1/admin/matching` üzerinden toplam 100 olacak şekilde güncellenir.

## Üretime geçiş notları

CV, sohbet ve analiz içerikleri şifrelenir. E-posta ve telefon maskelemesi tüm kişisel verileri kaldırmayı garanti etmez. Sağlayıcıya aktarım, saklama süreleri, açık rızanın uygunluğu ve silme politikaları için ayrıca hukuki ve güvenlik değerlendirmesi gerekir. Dosya ayrıştırma işlemini üretimde kaynak sınırları olan izole bir işçiye taşıma ve zararlı dosya testleri yapılmalıdır. Depolama erişim izinleri, yedekleme ve anahtar yönetimi işletim ortamında yapılandırılmalıdır.

Vektör benzerliği uygulama içinde hesaplanır. Daha büyük veri hacmi için pgvector ve arama indeksleri değerlendirilmelidir. Gerçek sağlayıcı, ClamAV ve PostgreSQL ile uçtan uca doğrulama kurulu servisler gerektirir.
