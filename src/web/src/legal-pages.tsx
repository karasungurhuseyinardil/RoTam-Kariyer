import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api } from './api'

type Seller = { name: string; taxId: string; taxOffice: string | null; address: string; phone: string; email: string }
type SalesDocument = { title: string; sections: { title: string; text: string }[] }
export type SalesContract = { complete: boolean; version: string; documents: SalesDocument[] }

const updated = '30 Aralık 2026'
const fallbackEmail = 'info.rotamkariyer@gmail.com'

/** {email} satıcının iletişim adresiyle değişir. */
const content: Record<'terms' | 'privacy' | 'kvkk' | 'refund', { title: string; sections: [string, string][] }> = {
  terms: {
    title: 'Kullanım koşulları',
    sections: [
      ['Hizmetin kapsamı', 'RoTam Kariyer, özel sektör ve kamu iş ilanlarını tek yerde gösteren, KPSS ön uygunluk kontrolü, ilan eşleştirme, kayıtlı arama ve başvuru takibi sunan bir üyelik sitesidir. RoTam Kariyer işveren veya özel istihdam bürosu değildir. Başvurular ilanın kendi sayfasında yapılır.'],
      ['İlanların kaynağı', 'İlanlar şirketlerin kariyer sayfalarından, herkese açık ilan sayfalarından, ilan servislerinden ve siteye ilan gönderen işletmelerden gelir. Her ilanda kaynağı ve varsa özgün adresi gösterilir. İlanın doğruluğundan ve başvuru sonucundan ilan sahibi sorumludur. Başvurmadan önce bilgileri özgün ilandan doğrula.\nBir ilanın sana ait olduğunu ve kaldırılması gerektiğini düşünüyorsan ilanın adresiyle {email} adresine yaz.'],
      ['Hesap', 'Hesap açarken geçerli bir e-posta adresi kullan ve parolanı kimseyle paylaşma. Hesabını istediğin zaman Hesap ayarları sayfasından silebilirsin. 18 yaşından küçükler ücretli üyeliği yalnızca yasal temsilcisinin onayıyla alabilir.'],
      ['Üyelik ve ödemeler', 'Ücretli paketlerin içeriği, süresi ve vergiler dahil fiyatı Paketler sayfasında gösterilir. "Yakında" yazan özellikler henüz kullanılamaz ve açılana kadar pakete dahil değildir. Ödeme tek seferliktir, üyelik otomatik yenilenmez. Satın almada ön bilgilendirme formu ve mesafeli satış sözleşmesi ayrıca onaylanır.'],
      ['Öneriler ve KPSS sonuçları', 'Eşleşme puanı, KPSS ön uygunluk sonucu ve diğer öneriler bilgilendirme amaçlıdır. İşe alınma veya kamuya yerleşme garantisi vermez. Kamu kadrolarında resmî ilan ve kılavuz esastır.'],
      ['Yasak kullanım', 'Siteye zarar vermek, başkasının hesabını kullanmak, ilanları otomatik araçlarla toplu olarak kopyalamak ve gerçek dışı veya hukuka aykırı ilan göndermek yasaktır. Bu durumda hesap veya ilan kapatılabilir.'],
      ['Değişiklikler ve hukuk', 'Koşullar değişirse yeni metin bu sayfada tarihiyle yayımlanır. Satın alınmış bir üyeliğe, satın alma sırasında onaylanan sözleşme uygulanır. Türk hukuku geçerlidir ve tüketicinin Kanun\'dan doğan hakları saklıdır.'],
    ],
  },
  privacy: {
    title: 'Gizlilik ve çerezler',
    sections: [
      ['Kısaca', 'Verilerini hesabını çalıştırmak, sana uygun ilanları göstermek ve satın aldığın üyeliği sunmak için kullanırız. Verilerini satmayız, reklam veya izleme çerezi kullanmayız. Hukuki ayrıntılar KVKK aydınlatma metnindedir.'],
      ['Zorunlu çerez', 'Oturumunun açık kalması için "rotam_refresh" adlı tek bir çerez kullanılır. En çok 14 gün geçerlidir, çıkış yapınca silinir ve yalnızca oturum yenilemek için okunur.'],
      ['Tarayıcıda tutulan tercihler', 'Tarayıcında açık veya koyu tema tercihin, oturum açık işareti ve paketin olup olmadığı bilgisi saklanır. Bunlar kimliğini içermez ve tarayıcı ayarlarından silinebilir.'],
      ['E-postalar', 'Hesap doğrulama, parola ve satın alma e-postaları hizmetin parçasıdır. İlan e-postaları yalnızca senin seçtiğin sıklıkta gönderilir ve her e-postadaki bağlantıyla kapatılabilir.'],
      ['Ödeme bilgileri', 'Ödeme Shopier\'in sayfasında yapılır. Kart bilgilerin RoTam Kariyer\'e ulaşmaz ve burada saklanmaz.'],
      ['Verilerin üzerinde kontrol', 'Hesap ayarları sayfasından verilerini indirebilir, hesabını ve kariyer verilerini silebilirsin.'],
    ],
  },
  kvkk: {
    title: 'KVKK aydınlatma metni',
    sections: [
      ['İşlenen veriler ve amaçları', '• Hesap: e-posta adresi, parolanın geri çevrilemeyen özeti, oturum kayıtları. Hesabı açmak ve korumak için.\n• Kariyer profili: ad soyad, telefon, şehir, eğitim, deneyim, beceri, ücret beklentisi ve tercihler. Yalnızca senin girdiğin alanlar, sana uygun ilanları göstermek için.\n• KPSS profili: puan türü, yıl, puan, öğrenim düzeyi, nitelik kodları ve tercihler. Ön uygunluk kontrolü için.\n• Kullanım: kayıtlı ilan ve aramalar, başvuru takibi, bildirimler, açılan ilanlar. Bu özellikleri ve paket sınırlarını çalıştırmak için.\n• Satın alma: paket, tutar, sipariş numarası, onaylanan sözleşme ve ödeme durumu. Üyeliği sunmak, iade ve yasal kayıt için.\n• İlan gönderenler: işletme adı, ad soyad, e-posta ve başvuru iletişim bilgisi. İlanı incelemek ve yayımlamak için. Başvuru iletişim bilgisi ilanda üyelere gösterilir.\n• Güvenlik: IP adresi, aşırı istekleri sınırlamak için anlık olarak işlenir ve barındırma sağlayıcısının erişim günlüklerinde yer alabilir.'],
      ['Toplama yöntemi', 'Veriler, sitedeki ve uygulamadaki formlardan ve kullanım sırasında oluşan kayıtlardan tamamen otomatik yollarla elde edilir. Satın almada ödeme sonucu Shopier\'den alınır.'],
      ['Hukuki sebepler', '• Hesap, profil, kullanım ve satın alma verileri: sözleşmenin kurulması ve ifası (KVKK m.5/2-c).\n• Satış, iade ve başvuru kayıtları: hukuki yükümlülük (m.5/2-ç) ve bir hakkın tesisi, kullanılması veya korunması (m.5/2-e).\n• Güvenlik ve kötüye kullanımın önlenmesi: meşru menfaat (m.5/2-f).\n• WhatsApp bağlantısı ve yapay zekâ sağlayıcısına veri gönderimi: yalnızca ayrıca verilen açık rıza (m.5/1). Bu özellikler açılmadan ve onay vermeden veri gönderilmez, onay her zaman geri alınabilir.'],
      ['Verilerin aktarıldığı taraflar', '• Render: uygulamanın çalıştığı sunucu, Almanya.\n• Supabase: veritabanının tutulduğu yurt dışı sunucu.\n• Brevo: hesap, satın alma ve ilan e-postalarının gönderimi, e-posta adresi ve ileti içeriği, yurt dışı.\n• Shopier: ödemenin alınması. Ad, iletişim ve kart bilgilerini Shopier\'e doğrudan sen verirsin.\n• Yetkili kurumlar: yalnızca kanunun zorunlu kıldığı hallerde.\nBarındırma, veritabanı ve e-posta hizmetleri yurt dışında olduğundan veriler bu hizmetlerin sunulması amacıyla yurt dışında işlenir.'],
      ['Saklama süreleri', '• Hesap, profil, kayıtlı ilan, arama ve başvurular: hesabın silinene kadar.\n• Açılan ilanlar: 30 gün. Okunmuş bildirimler: 90 gün.\n• İlan gönderim formu: inceleme sonuçlandıktan 30 gün sonra silinir. Yayımlanan ilan ve içindeki iletişim bilgisi ayrıca tutulur.\n• Satış, sözleşme ve iade kayıtları: en az 3 yıl. Vergi ve ticaret mevzuatının daha uzun süre öngördüğü belgeler o süre kadar.\n• Hesap silinince kariyer verileri hemen silinir, e-posta adresi hesaptan kaldırılır. Güvenlik yedeklerindeki kopyalar en çok 90 gün daha kalabilir.'],
      ['Hakların', 'KVKK m.11 uyarınca verilerinin işlenip işlenmediğini öğrenme, işlenmişse bilgi isteme, işlenme amacını ve amacına uygun kullanılıp kullanılmadığını öğrenme, yurt içinde veya yurt dışında aktarıldığı üçüncü kişileri bilme, eksik veya yanlışsa düzeltilmesini isteme, şartları oluşunca silinmesini veya yok edilmesini isteme, bu işlemlerin aktarılan kişilere bildirilmesini isteme, yalnızca otomatik analizle aleyhine çıkan sonuca itiraz etme ve hukuka aykırı işleme nedeniyle zararının giderilmesini talep etme hakkın vardır.'],
      ['Başvuru', 'Verilerini Hesap ayarları sayfasından kendin indirebilir ve silebilirsin. Diğer isteklerini hesabındaki e-posta adresinden {email} adresine gönder. Başvurular en geç 30 gün içinde ücretsiz sonuçlandırılır. İşlem ayrıca maliyet gerektirirse Kurulun belirlediği ücret istenebilir. Yanıttan memnun kalmazsan Kişisel Verileri Koruma Kuruluna şikâyette bulunabilirsin.'],
    ],
  },
  refund: {
    title: 'İptal ve iade koşulları',
    sections: [
      ['14 gün içinde koşulsuz iade', 'Üyeliği satın aldığın günden başlayarak 14 gün içinde gerekçe göstermeden cayabilirsin. Üyeliği kullanmış olman iadeyi engellemez ve kesinti yapılmaz.'],
      ['Nasıl istenir', 'Üyelik e-postandan {email} adresine iade istediğini yaz. Sipariş tarihini eklemen işlemi hızlandırır. Mesafeli satış sözleşmesi sayfasındaki örnek formu da kullanabilirsin.'],
      ['Ödemenin iadesi', 'Tutarın tamamı, isteğin bize ulaşmasından itibaren en geç 14 gün içinde ödeme yaptığın karta Shopier üzerinden iade edilir. Kartına yansıma süresi bankana göre değişebilir. İade yapılınca üyelik kapanır.'],
      ['14 günden sonra', 'Üyelik otomatik yenilenmediği için ayrıca iptal gerekmez, süre sonunda kendiliğinden biter. Hizmet eksik veya sözleşmeye aykırı sunulursa Kanun\'dan doğan hakların 14 günden sonra da geçerlidir.'],
    ],
  },
}

function useSeller() {
  return useQuery({ queryKey: ['legal', 'seller'], queryFn: () => api<{ complete: boolean; seller: Seller | null }>('/legal/seller', {}, false) })
}
function SellerSection({ title, query }: { title: string; query: ReturnType<typeof useSeller> }) {
  const seller = query.data?.seller
  return <section><h2>{title}</h2>
    {seller ? <p>{seller.name}<br />Vergi kimlik no: {seller.taxId}{seller.taxOffice ? ` (${seller.taxOffice})` : ''}<br />Adres: {seller.address}<br />Telefon: {seller.phone}<br />E-posta: <a className="text-link" href={'mailto:' + seller.email}>{seller.email}</a></p> :
      query.isPending ? <p role="status">Bilgiler yükleniyor…</p> :
      query.isError ? <p>Bilgiler şu anda alınamadı. <button className="button secondary" onClick={() => query.refetch()}>Tekrar dene</button></p> :
      <p>RoTam Kariyer. Kimlik ve adres bilgileri henüz yayımlanmadı, bu bilgiler tamamlanana kadar ücretli üyelik satılmaz. İletişim: <a className="text-link" href={'mailto:' + fallbackEmail}>{fallbackEmail}</a></p>}
  </section>
}
const Lines = ({ text }: { text: string }) => <p style={{ whiteSpace: 'pre-line' }}>{text}</p>

export function LegalPage({ kind }: { kind: keyof typeof content }) {
  const page = content[kind], query = useSeller(), email = query.data?.seller?.email || fallbackEmail
  return <main className="container page-wrap legal-page">
    <div className="kicker">BİLGİLENDİRME</div><h1>{page.title}</h1>
    <p className="muted">Son güncelleme: {updated}</p>
    {kind === 'kvkk' && <SellerSection title="Veri sorumlusu" query={query} />}
    {page.sections.map(([title, text]) => <section key={title}><h2>{title}</h2><Lines text={text.replaceAll('{email}', email)} /></section>)}
    {kind !== 'kvkk' && <SellerSection title="İletişim" query={query} />}
    {kind === 'refund' && <p><Link className="text-link" to="/mesafeli-satis">Mesafeli satış sözleşmesi ve örnek cayma formu</Link></p>}
    {kind === 'privacy' && <p><Link className="text-link" to="/kvkk">KVKK aydınlatma metni</Link></p>}
    <p><Link className="text-link" to="/">Ana sayfaya dön</Link></p>
  </main>
}

export function DocumentView({ document }: { document: SalesDocument }) {
  return <>{document.sections.map(s => <section key={s.title}><h3>{s.title}</h3><Lines text={s.text} /></section>)}</>
}

export function SalesContractPage() {
  const contract = useQuery({ queryKey: ['legal', 'contract', ''], queryFn: () => api<SalesContract>('/legal/sales-contract', {}, false) })
  return <main className="container page-wrap legal-page">
    <div className="kicker">BİLGİLENDİRME</div><h1>Mesafeli satış sözleşmesi</h1>
    {contract.isPending ? <div className="skeleton" /> :
      contract.isError ? <div className="notice"><p>Sözleşme şu anda alınamadı.</p><button className="button secondary" onClick={() => contract.refetch()}>Tekrar dene</button></div> :
      !contract.data.complete ? <div className="notice">Satıcı bilgileri henüz yayımlanmadı. Bu bilgiler tamamlanana kadar ücretli üyelik satılmaz.</div> :
      <><p className="muted">Sürüm {contract.data.version}. Seçtiğin paketin bilgileri satın alma adımında bu metne eklenir.</p>
        {contract.data.documents.map(d => <article key={d.title}><h2>{d.title}</h2><DocumentView document={d} /></article>)}</>}
    <p><Link className="text-link" to="/iade">İptal ve iade koşulları</Link></p>
  </main>
}
