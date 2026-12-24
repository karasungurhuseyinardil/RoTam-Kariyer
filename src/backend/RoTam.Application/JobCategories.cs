using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RoTam.Domain;

namespace RoTam.Application;

public sealed record JobCategory(string Code, string Name, Regex Pattern);

/// <summary>İlan başlığından meslek grubunu belirler. Listelerde ilk eşleşen grup kazanır.</summary>
public static class JobCategories
{
    private static JobCategory Define(string code, string name, params string[] keywords) =>
        // Desenler doğrusaldır; süre sınırı işlemcisi kısıtlı sunucuda (Render ücretsiz plan) duraklamalara takılmayacak kadar geniştir.
        new(code, name, new Regex(@"\b(?:" + string.Join('|', keywords) + ")", RegexOptions.Compiled | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(5)));

    public static readonly IReadOnlyList<JobCategory> Private =
    [
        Define("asci-mutfak", "Aşçılık ve mutfak", "asci", "mutfak", "chef", "cook", "kitchen", "komi\\b", "commis",
            "pasta", "pastry", "firinci", "baker\\b", "kasap", "bulasik", "steward", "pizza", "sous"),
        Define("kuafor-guzellik", "Kuaför ve güzellik", "kuafor", "berber", "guzellik", "manikur", "estetisyen", "hairdresser", "makyaj"),
        Define("garson-otel", "Garson, otel ve turizm", "garson", "waiter", "waitress", "barista", "barmen", "bartender", "resepsiyon",
            "recepsi", "reception", "otel", "hotel", "housekeep", "kat gorevli", "kat sefi", "bellboy", "bellman", "concierge", "hostes",
            "f&b", "food & beverage", "night auditor", "front (?:office|desk)", "reservation", "rezervasyon", "restoran", "restaurant",
            "spa\\b", "kids club", "floor supervisor", "rooms division", "turizm", "guest"),
        Define("yazilim", "Yazılım ve bilişim", "yazilim", "software", "developer", "gelistirici", "backend", "back-end", "frontend",
            "front-end", "full.?stack", "devops", "programci", "programmer", "bilisim", "bilgi islem", "data (?:scien|engineer|analy)",
            "veri (?:bilim|muhendis|analist)", "machine learning", "\\bml\\b", "\\bai\\b", "\\bqa\\b", "test (?:engineer|muhendis|automation)",
            "siber", "cyber", "security engineer", "cloud", "sre\\b", "site reliability", "system admin", "sistem (?:yonetici|uzman)",
            "network", "ios\\b", "android", "mobile (?:dev|eng)", "unity", "game (?:dev|eng|program)", "product (?:owner|manager)", "\\bsap\\b", "bt destek", "urun yonetici",
            "\\bit\\b(?= (?:support|uzman|specialist|destek|manager))", "react", "\\.net", "java\\b", "python", "php\\b"),
        Define("surucu-lojistik", "Şoför, kurye ve lojistik", "sofor", "surucu", "driver", "kurye", "courier", "depo", "warehouse", "lojistik",
            "logistic", "forklift", "sevkiyat", "supply chain", "tedarik", "sube lideri", "paketleme"),
        Define("saglik", "Sağlık", "hemsire", "nurse", "doktor", "hekim", "eczac", "pharma", "saglik", "hasta", "fizyoterap", "ebe\\b",
            "medical", "clinical", "laborant", "laboratuvar", "veteriner"),
        Define("guvenlik-temizlik", "Güvenlik ve temizlik", "guvenlik", "security (?:guard|officer)", "bekci", "temizlik", "cleaner", "cleaning"),
        Define("muhasebe-finans", "Muhasebe ve finans", "muhasebe", "account(?:ant|ing)", "finans", "financ", "mali ", "audit", "denet",
            "cost controller", "income controller", "ap supervisor", "budget", "butce", "treasury", "bordro", "payroll", "fraud", "risk"),
        Define("satis-magaza", "Satış ve mağaza", "satis", "sales", "magaza", "kasiyer", "cashier", "tezgahtar", "retail", "store",
            "business development", "is gelistirme", "account (?:manager|executive)", "revenue", "seller", "marketplace", "categor", "merchandis"),
        Define("pazarlama-tasarim", "Pazarlama ve tasarım", "pazarlama", "marketing", "sosyal medya", "social media", "tasarim", "design",
            "grafik", "graphic", "content", "icerik", "\\bcrm\\b", "\\bseo\\b", "brand", "growth", "artist", "animator"),
        Define("egitim", "Eğitim", "ogretmen", "teacher", "egitmen", "egitim", "tutor", "okul", "anaokulu", "instructor"),
        Define("teknik-uretim", "Mühendislik, teknik ve üretim", "muhendis", "engineer", "tekniker", "teknisyen", "technician", "teknik",
            "elektrik", "electric", "mekanik", "mechanic", "bakim", "maintenance", "uretim", "production", "operator", "kaynakci", "usta",
            "insaat", "mimar", "architect", "kalite", "quality", "isci", "cnc"),
        Define("ofis-idari", "Ofis, İK ve müşteri hizmetleri", "sekreter", "asistan", "assistant", "ofis", "office", "idari", "administrat",
            "insan kaynak", "human resource", "\\bhr\\b", "recruit", "talent", "musteri", "customer", "cagri merkezi", "call center", "satin alma",
            "purchasing", "hukuk", "legal", "avukat")
    ];

    public static readonly IReadOnlyList<JobCategory> Public =
    [
        Define("akademik", "Akademik kadro", "ogretim (?:uye|eleman|gorevli)", "arastirma gorevli"),
        Define("guvenlik-itfaiye", "Zabıta, itfaiye ve güvenlik", "zabita", "itfaiye", "guvenlik", "koruma", "polis", "komiser", "erbas",
            "sozlesmeli er\\b", "subay", "astsubay", "bekci", "infaz"),
        Define("asci-mutfak", "Aşçılık ve mutfak", "asci", "mutfak", "garson"),
        Define("yazilim", "Yazılım ve bilişim", "bilisim", "yazilim", "programci", "cozumleyici"),
        Define("saglik", "Sağlık", "hemsire", "saglik", "tabip", "doktor", "ebe\\b", "eczaci", "psikolog"),
        Define("teknik-uretim", "Mühendis, mimar ve teknik", "muhendis", "mimar", "tekniker", "teknisyen", "restorator"),
        Define("uzman-mufettis", "Uzman ve müfettiş", "mufettis", "uzman", "kontrolor", "denetci", "muhasebeci"),
        Define("isci", "Sürekli işçi", "surekli isci", "isci", "gemi adami", "sofor"),
        Define("memur", "Memur", "memur", "veri hazirlama", "katip"),
        Define("sozlesmeli", "Sözleşmeli personel", "sozlesmeli", "destek personeli")
    ];

    public static IReadOnlyList<JobCategory> For(JobKind kind) => kind == JobKind.Public ? Public : Private;

    public static bool IsKnown(JobKind kind, string code) => For(kind).Any(c => c.Code == code);

    public static string? Classify(JobKind kind, string title)
    {
        var text = Fold(title);
        return For(kind).FirstOrDefault(c => c.Pattern.IsMatch(text))?.Code;
    }

    /// <summary>Türkçe küçük harfe çevirir ve aksanları kaldırır (İŞÇİ, işçi ve isci aynı metne dönüşür).</summary>
    public static string Fold(string value)
    {
        var lower = value.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Replace('ı', 'i').Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(lower.Length);
        foreach (var ch in lower)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) result.Append(ch);
        return result.ToString();
    }
}

public static class TurkishPlaces
{
    private static readonly string[] Provinces =
    [
        "Adana", "Adıyaman", "Afyonkarahisar", "Ağrı", "Aksaray", "Amasya", "Ankara", "Antalya", "Ardahan", "Artvin", "Aydın", "Balıkesir",
        "Bartın", "Batman", "Bayburt", "Bilecik", "Bingöl", "Bitlis", "Bolu", "Burdur", "Bursa", "Çanakkale", "Çankırı", "Çorum", "Denizli",
        "Diyarbakır", "Düzce", "Edirne", "Elazığ", "Erzincan", "Erzurum", "Eskişehir", "Gaziantep", "Giresun", "Gümüşhane", "Hakkari", "Hatay",
        "Iğdır", "Isparta", "İstanbul", "İzmir", "Kahramanmaraş", "Karabük", "Karaman", "Kars", "Kastamonu", "Kayseri", "Kilis", "Kırıkkale",
        "Kırklareli", "Kırşehir", "Kocaeli", "Konya", "Kütahya", "Malatya", "Manisa", "Mardin", "Mersin", "Muğla", "Muş", "Nevşehir", "Niğde",
        "Ordu", "Osmaniye", "Rize", "Sakarya", "Samsun", "Şanlıurfa", "Siirt", "Sinop", "Şırnak", "Sivas", "Tekirdağ", "Tokat", "Trabzon",
        "Tunceli", "Uşak", "Van", "Yalova", "Yozgat", "Zonguldak"
    ];
    private static readonly (string Name, Regex Pattern)[] Lookup = Provinces
        .Select(p => (p, new Regex(@"\b" + JobCategories.Fold(p) + @"\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5)))).ToArray();
    private static readonly Regex Turkey = new(@"\b(?:turkiye|turkey|istanbul|ankara|izmir)\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    public static string? FindProvince(string text)
    {
        var folded = JobCategories.Fold(text);
        return Lookup.FirstOrDefault(p => p.Pattern.IsMatch(folded)).Name;
    }

    public static bool IsInTurkey(string location) => Turkey.IsMatch(JobCategories.Fold(location));
}
