import { Link } from 'react-router-dom'

const content = {
  terms: {
    title: 'Kullanım koşulları',
    sections: [
      ['Hizmetin kapsamı', 'RoTam Kariyer, kariyer profili ve üyelik yönetimi için tasarlanan bir platformdur. İlan, KPSS ve yapay zekâ özellikleri geliştirme aşamasındadır.'],
      ['Üyelik ve ödemeler', 'Ücretli özellikler doğrulanmış abonelik ve ilgili paket yetkisi gerektirir. Ödeme sistemi etkinleştirilene kadar platform üzerinden satın alma yapılamaz.'],
      ['Kullanıcı sorumluluğu', 'Hesap bilgilerini güvenli tut ve profilinde doğru bilgiler kullan. Kariyer önerileri işe alınma veya kamuya atanma garantisi sağlamaz.'],
    ],
  },
  privacy: {
    title: 'Gizlilik',
    sections: [
      ['Hesap ve profil bilgileri', 'Hesap işlemlerinde e-posta adresi ve kimlik doğrulama bilgileri kullanılır. Profiline eklediğin eğitim, deneyim ve beceri bilgileri kariyer alanında gösterilir.'],
      ['Favoriler, kayıtlı aramalar ve e-postalar', 'Favori ilanların, kayıtlı aramaların ve sana bildirilen ilanlar hesabında tutulur. İlan e-postası yalnızca senin seçtiğin sıklıkta gönderilir ve her e-postadaki bağlantıyla kapatılır. Günlük sınırı olan paketlerde açtığın ilanlar 30 gün saklanır. Arama istatistikleri kimin aradığını içermez.'],
      ['Oturum bilgileri', 'Oturumu yenilemek için gerekli bir çerez kullanılır. Web istemcisi oturumun geri yüklenebilmesi için tarayıcıda bir oturum işareti tutar.'],
      ['Geliştirme aşaması', 'CV, yapay zekâ ve ödeme sağlayıcıları henüz etkin değildir. Bu hizmetler açılmadan önce veri akışları ve saklama süreleri değerlendirilmelidir.'],
    ],
  },
  kvkk: {
    title: 'KVKK bilgilendirmesi',
    sections: [
      ['Bilgilendirme durumu', 'Veri sorumlusunun kimliği, iletişim kanalları, işleme amaçları ve hukuki sebepler yayın öncesinde tamamlanmalıdır. Bu sayfa henüz nihai aydınlatma metni değildir.'],
      ['İlgili kişi hakları', 'Kişisel verilerin işlenmesi hakkında bilgi isteme, düzeltme ve koşulları oluştuğunda silme talebinde bulunma dahil haklar için Kişisel Verileri Koruma Kurumunun açıklamalarını inceleyebilirsin.'],
      ['Başvuru', 'Başvuru kanalı ve veri sorumlusunun iletişim bilgileri belirlendiğinde burada yayımlanacaktır.'],
    ],
  },
}
export function LegalPage({ kind }: { kind: keyof typeof content }) {
  const page = content[kind]
  return <main className="container page-wrap legal-page">
    <div className="kicker">BİLGİLENDİRME</div><h1>{page.title}</h1>
    <div className="notice subdued">Bu içerik geliştirme taslağıdır. Hukuki inceleme ve işletme bilgileri tamamlanmadan yürürlüğe alınamaz.</div>
    {page.sections.map(([title, text]) => <section key={title}><h2>{title}</h2><p>{text}</p></section>)}
    {kind === 'kvkk' && <a className="text-link" href="https://www.kvkk.gov.tr/Icerik/2036/Ilgili-Kisinin-Haklari" target="_blank" rel="noreferrer">Kurumun ilgili kişi hakları açıklaması ↗</a>}
    <p><Link className="text-link" to="/">Ana sayfaya dön</Link></p>
  </main>
}
