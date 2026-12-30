import { BellRing, BriefcaseBusiness, Check, ClipboardList, GraduationCap, SlidersHorizontal, Target } from 'lucide-react'

/** Ücretsiz üyeliğin açtıkları; sunucudaki FreeMembership listesiyle aynı olmalıdır. */
const benefits = [
  { icon: BriefcaseBusiness, color: 'blue', name: 'Bütün ilanlar', text: 'Özel sektör, kamu ve geçmiş ilanların tamamını özgün bağlantısıyla aç.' },
  { icon: SlidersHorizontal, color: 'teal', name: 'Gelişmiş filtreler', text: 'Maaş, deneyim seviyesi, çalışma şekli ve beceriye göre daralt.' },
  { icon: BellRing, color: 'purple', name: 'Yeni ilan haberi', text: '10 aramaya kadar kaydet. Uyan ilanlar bildirimle, istersen günlük veya haftalık e-postayla gelsin.' },
  { icon: Target, color: 'blue', name: 'Profiline göre eşleşme', text: 'İlanların sana ne kadar uyduğunu ve eksik kalan koşulları gör.' },
  { icon: GraduationCap, color: 'teal', name: 'KPSS uygunluk kontrolü', text: 'Puanın, öğrenimin ve nitelik kodlarınla hangi kadrolara uyduğunu gör.' },
  { icon: ClipboardList, color: 'purple', name: 'Favoriler ve başvuru takibi', text: 'Beğendiğin ilanları sakla, başvurularını aşama ve notlarla izle.' },
]
export function MemberBenefits() {
  return <div className="feature-grid">{benefits.map(({ icon: Icon, color, name, text }) =>
    <article className="feature-card" key={name}><span className={'feature-icon ' + color}><Icon size={23} strokeWidth={1.8} /></span><h3>{name}</h3><p>{text}</p></article>)}</div>
}
export function BenefitList() {
  return <ul className="benefit-list">{benefits.map(b => <li key={b.name}><Check size={17} aria-hidden="true" /> {b.name}</li>)}</ul>
}
