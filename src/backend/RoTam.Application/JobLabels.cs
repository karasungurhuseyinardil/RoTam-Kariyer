namespace RoTam.Application;

/// <summary>İlan servisindeki kodların arayüzde ve filtrelerde kullanılan Türkçe karşılıkları.</summary>
public static class JobLabels
{
    public const string Unknown = "Belirtilmedi";

    public static string WorkModel(string? code) => code switch
    {
        "remote" => "Uzaktan", "hybrid" => "Hibrit", "onsite" => "Yerinde", _ => Unknown
    };

    public static string Employment(string? code) => code switch
    {
        "full_time" => "Tam zamanlı", "part_time" => "Yarı zamanlı", "contract" => "Sözleşmeli", "internship" => "Staj",
        "seasonal" => "Dönemsel", "freelance" => "Serbest", _ => Unknown
    };

    public static string? Seniority(string? code) => code switch
    {
        "entry" => "Deneyimsiz", "junior" => "Başlangıç (junior)", "mid" => "Orta seviye", "senior" => "Kıdemli (senior)", "lead" => "Yönetici / lider", _ => null
    };

    /// <summary>Serbest yazılmış değeri ortak etikete çevirir; tanınmayan değer olduğu gibi kalır.</summary>
    public static string Canonical(string value)
    {
        var text = JobCategories.Fold(value);
        bool Has(params string[] words) => words.Any(text.Contains);
        if (Has("hibrit", "hybrid")) return "Hibrit";
        if (Has("uzaktan", "remote", "evden")) return "Uzaktan";
        if (Has("yerinde", "ofis", "on-site", "onsite")) return "Yerinde";
        if (Has("staj", "intern")) return "Staj";
        if (Has("yari zaman", "part")) return "Yarı zamanlı";
        if (Has("tam zaman", "full")) return "Tam zamanlı";
        if (Has("sozlesme", "contract")) return "Sözleşmeli";
        return value.Trim();
    }

    /// <summary>Yalnızca başlıkta açıkça yazan seviye.</summary>
    public static string? SeniorityFromTitle(string title)
    {
        var words = JobCategories.Fold(title).Split([' ', '-', '/', '(', ')', ',', '.'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (words.Overlaps(["lead", "principal", "staff", "direktor", "director", "muduru"])) return "lead";
        if (words.Overlaps(["senior", "sr", "kidemli"])) return "senior";
        if (words.Overlaps(["junior", "jr"])) return "junior";
        return words.Overlaps(["deneyimsiz", "tecrubesiz"]) ? "entry" : null;
    }
}
