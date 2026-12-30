namespace RoTam.Application;

/// <summary>
/// Satış kapalıyken kayıtlı her üyeye açık olan özellikler. WhatsApp asistanı, sohbet asistanı ve sağlayıcıya
/// ücret doğuran diğer AI özellikleri listede yoktur; onlar yalnızca paketle açılır.
/// </summary>
public static class FreeMembership
{
    /// <summary>Özellik ve sınırı. Boş sınır sınırsız demektir.</summary>
    public static readonly IReadOnlyDictionary<string, int?> Features = new Dictionary<string, int?>
    {
        ["profile"] = null, [PlanCatalog.JobViews] = null, [PlanCatalog.SavedJobs] = null, [PlanCatalog.SavedSearches] = 10,
        ["email_weekly"] = null, ["email_daily"] = null, ["advanced_filters"] = null, ["career_matching"] = null,
        ["kpss_eligibility"] = null, ["applications"] = null, ["notifications"] = null
    };
}
