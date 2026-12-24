namespace RoTam.Application;

/// <summary>Kotanın sayıldığı dönem. None: özellik yalnızca açık veya kapalıdır.</summary>
public enum LimitUnit { None, Daily, Monthly, Total }

public sealed record PlanFeatureInfo(string Code, string Name, string Category, string Description, LimitUnit Unit);

/// <summary>Paketlere verilebilen bütün özellikler. Hangi pakette ve hangi sınırla açık oldukları yönetim panelinden belirlenir.</summary>
public static class PlanCatalog
{
    public const string JobViews = "job_views", SavedJobs = "saved_jobs", SavedSearches = "saved_searches";

    public static readonly IReadOnlyList<PlanFeatureInfo> All =
    [
        new("profile", "Kariyer profili", "Temel", "Kariyer profili oluşturma ve kaydetme", LimitUnit.None),
        new(JobViews, "İlan detayı görüntüleme", "Keşif", "Bir günde açılabilecek farklı ilan sayısı", LimitUnit.Daily),
        new(SavedJobs, "Favori ilanlar", "Takip", "Aynı anda favorilerde tutulabilecek ilan sayısı", LimitUnit.Total),
        new(SavedSearches, "Kayıtlı aramalar", "Keşif", "Kriterlerine uyan yeni ilanları haber veren kayıtlı arama sayısı", LimitUnit.Total),
        new("email_weekly", "Haftalık ilan e-postası", "İletişim", "Kayıtlı aramalara uyan ilanların haftalık özeti", LimitUnit.None),
        new("email_daily", "Günlük ilan e-postası", "İletişim", "Kayıtlı aramalara uyan ilanların günlük özeti", LimitUnit.None),
        new("email_instant", "Anlık ilan e-postası", "İletişim", "Yeni ilan bulununca birkaç dakika içinde e-posta", LimitUnit.None),
        new("career_matching", "AI iş eşleştirme", "AI", "Hibrit beceri, deneyim ve anlamsal iş eşleştirme", LimitUnit.Monthly),
        new("cv_analysis", "CV analizi", "AI", "Şifreli CV saklama ve AI tabanlı profil çıkarımı", LimitUnit.Monthly),
        new("kpss_eligibility", "KPSS uygunluk analizi", "Kamu", "KPSS puan, öğrenim ve nitelik kodu uygunluk kontrolü", LimitUnit.None),
        new("applications", "Başvuru takip sistemi", "Takip", "Başvuruları aşama ve notlarla takip etme", LimitUnit.None),
        new("roadmap", "Kariyer yol haritası", "AI", "Eksik becerilere göre adım adım gelişim planı", LimitUnit.Monthly),
        new("ai_chat", "RoTam AI asistan", "AI", "Kişiselleştirilmiş yapay zekâ kariyer danışmanı", LimitUnit.Monthly),
        new("whatsapp", "WhatsApp asistanı", "İletişim", "Doğrulanmış WhatsApp üzerinden kariyer asistanı", LimitUnit.Monthly),
        new("notifications", "Yeni ilan bildirimleri", "İletişim", "Uyumlu özel ve kamu ilanları için akıllı bildirimler", LimitUnit.None),
        new("interview", "Mülakat simülasyonu", "Premium AI", "Pozisyona özel mülakat soruları ve geri bildirim", LimitUnit.Monthly),
        new("advanced_filters", "Gelişmiş ilan filtreleme", "Keşif", "Çalışma şekli, deneyim seviyesi, maaş aralığı ve beceri bazlı arama", LimitUnit.None),
        new("career_report", "Detaylı kariyer raporu", "Premium AI", "Profil, piyasa ve KPSS özet kariyer değerlendirme raporu", LimitUnit.Monthly)
    ];

    public static LimitUnit UnitOf(string code) => All.FirstOrDefault(f => f.Code == code)?.Unit ?? LimitUnit.None;

    /// <summary>Kullanıcının etkin paketlerindeki sınırlardan en genişi. Boş kota sınırsız demektir.</summary>
    public static int? Widest(IReadOnlyCollection<int?> quotas) => quotas.Count == 0 || quotas.Any(q => q is null) ? null : quotas.Max();
}
