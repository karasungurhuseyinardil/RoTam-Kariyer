import re

from app.utils.text import fold

PROVINCES = (
    "Adana Adıyaman Afyonkarahisar Ağrı Aksaray Amasya Ankara Antalya Ardahan Artvin Aydın Balıkesir Bartın Batman "
    "Bayburt Bilecik Bingöl Bitlis Bolu Burdur Bursa Çanakkale Çankırı Çorum Denizli Diyarbakır Düzce Edirne Elazığ "
    "Erzincan Erzurum Eskişehir Gaziantep Giresun Gümüşhane Hakkari Hatay Iğdır Isparta İstanbul İzmir Kahramanmaraş "
    "Karabük Karaman Kars Kastamonu Kayseri Kilis Kırıkkale Kırklareli Kırşehir Kocaeli Konya Kütahya Malatya Manisa "
    "Mardin Mersin Muğla Muş Nevşehir Niğde Ordu Osmaniye Rize Sakarya Samsun Şanlıurfa Siirt Sinop Şırnak Sivas "
    "Tekirdağ Tokat Trabzon Tunceli Uşak Van Yalova Yozgat Zonguldak"
).split()

# İlan hacminin yoğunlaştığı illerin ilçeleri. Diğer illerde ilçe, kaynak açıkça verirse kullanılır.
DISTRICTS = {
    "İstanbul": "Adalar Arnavutköy Ataşehir Avcılar Bağcılar Bahçelievler Bakırköy Başakşehir Bayrampaşa Beşiktaş Beykoz "
    "Beylikdüzü Beyoğlu Büyükçekmece Çatalca Çekmeköy Esenler Esenyurt Eyüpsultan Fatih Gaziosmanpaşa Güngören Kadıköy "
    "Kağıthane Kartal Küçükçekmece Maltepe Pendik Sancaktepe Sarıyer Silivri Sultanbeyli Sultangazi Şile Şişli Tuzla "
    "Ümraniye Üsküdar Zeytinburnu",
    "Ankara": "Akyurt Altındağ Çankaya Çubuk Elmadağ Etimesgut Gölbaşı Kahramankazan Keçiören Mamak Polatlı Pursaklar Sincan Yenimahalle",
    "İzmir": "Aliağa Balçova Bayraklı Bergama Bornova Buca Çeşme Çiğli Gaziemir Karabağlar Karşıyaka Kemalpaşa Konak Menderes Menemen Narlıdere Torbalı Urla",
    "Bursa": "Gemlik Gürsu İnegöl Mudanya Nilüfer Osmangazi Yıldırım",
    "Antalya": "Aksu Alanya Belek Döşemealtı Kemer Kepez Konyaaltı Kumluca Manavgat Muratpaşa Serik",
    "Kocaeli": "Başiskele Çayırova Darıca Derince Dilovası Gebze Gölcük İzmit Kartepe Körfez",
    "Adana": "Ceyhan Çukurova Sarıçam Seyhan Yüreğir",
    "Muğla": "Bodrum Dalaman Datça Fethiye Köyceğiz Marmaris Menteşe Milas Ortaca",
    "Tekirdağ": "Çerkezköy Çorlu Ergene Kapaklı Süleymanpaşa",
    "Mersin": "Akdeniz Mezitli Tarsus Toroslar Yenişehir",
    "Konya": "Karatay Meram Selçuklu",
    "Kayseri": "Kocasinan Melikgazi Talas",
    "Gaziantep": "Şahinbey Şehitkamil",
}
# Kendi başına şehir göstermeyen (başka yerde de geçen) ilçe adları yalnızca il yazılıysa kabul edilir.
_AMBIGUOUS = {"Adalar", "Fatih", "Akdeniz", "Yenişehir", "Gölbaşı", "Aksu", "Kemer", "Menderes", "Konak", "Körfez", "Yıldırım"}


def _word(name: str) -> re.Pattern[str]:
    return re.compile(r"\b" + re.escape(fold(name)) + r"\b")


_PROVINCE_RE = [(p, _word(p)) for p in PROVINCES]
_DISTRICT_RE = [(city, d, _word(d)) for city, names in DISTRICTS.items() for d in names.split()]
_TURKEY = re.compile(r"\b(?:turkiye|turkey|istanbul|ankara|izmir)\b")


def mentions_turkey(value: str) -> bool:
    """Dünya geneli kaynaklar için ihtiyatlı denetim; 'Van' veya 'Batman' tek başına Türkiye sayılmaz."""
    return bool(_TURKEY.search(fold(value)))


def find_place(value: str) -> tuple[str | None, str | None]:
    """Türkiye'de olduğu bilinen konum metninden (il, ilçe) çıkarır."""
    folded = fold(value)
    city = next((name for name, pattern in _PROVINCE_RE if pattern.search(folded)), None)
    for district_city, district, pattern in _DISTRICT_RE:
        if pattern.search(folded) and (district_city == city or (city is None and district not in _AMBIGUOUS)):
            return district_city, district
    return city, None


_PROVINCE_BY_FOLD = {fold(p): p for p in PROVINCES}


def tidy_location(value: str, in_turkey: bool) -> str:
    """'Istanbul, ., Turkey' yerine 'İstanbul, Türkiye' gösterir; yinelenen ve boş parçaları atar."""
    parts: dict[str, str] = {}
    for part in (p.strip() for p in value.split(",")):
        key = fold(part)
        if not any(c.isalnum() for c in part):
            continue
        if in_turkey:
            part = "Türkiye" if key in ("turkey", "turkiye", "tr") else _PROVINCE_BY_FOLD.get(key, part)
        parts.setdefault(fold(part), part)
    return ", ".join(parts.values())
