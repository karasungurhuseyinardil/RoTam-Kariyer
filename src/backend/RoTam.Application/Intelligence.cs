using System.Globalization;
using System.Text.RegularExpressions;
using RoTam.Domain;

namespace RoTam.Application;

public sealed record AiProfileDraft(string Summary, string[] Skills, int? ExperienceMonths, string Education, string[] Goals);
public sealed record AiTurn(string Role, string Content);
public interface IAiProvider
{
    string Id { get; }
    string DisplayName { get; }
    string EmbeddingModel { get; }
    bool IsConfigured { get; }
    Task<AiProfileDraft> AnalyzeAsync(string text, CancellationToken ct);
    Task<string> ReplyAsync(IReadOnlyList<AiTurn> turns, CancellationToken ct);
    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct);
}

public sealed record MatchComponent(string Name, double? Score, int Weight, string Explanation);
public sealed record MatchResult(double Score, double Coverage, string[] MatchedSkills, string[] MissingSkills,
    MatchComponent[] Components, bool SemanticUsed);

public static class HybridMatcher
{
    private static string Normalize(string value) => value.Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR"));
    private static HashSet<string> Terms(string? value) => (value ?? "").Split([',', ';', '\n', '|'],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Normalize).ToHashSet();
    private static HashSet<string> Words(string? value) => Regex.Matches(Normalize(value ?? ""), @"[\p{L}\p{N}+#.]{3,}")
        .Select(m => m.Value).Where(w => w is not ("VEYA" or "İLE" or "İÇİN" or "BİR" or "THE" or "AND")).ToHashSet();
    private static double? Similarity(HashSet<string> a, HashSet<string> b) =>
        a.Count == 0 || b.Count == 0 ? null : (double)a.Intersect(b).Count() / a.Union(b).Count();
    public static double? Cosine(float[]? a, float[]? b)
    {
        if (a is null || b is null || a.Length == 0 || a.Length != b.Length) return null;
        double dot = 0, x = 0, y = 0;
        for (var i = 0; i < a.Length; i++) { dot += (double)a[i] * b[i]; x += (double)a[i] * a[i]; y += (double)b[i] * b[i]; }
        if (x == 0 || y == 0 || !double.IsFinite(dot + x + y)) return null;
        return Math.Clamp(dot / Math.Sqrt(x * y), 0, 1);
    }
    /// <summary>Yalnızca bilinen ölçütlerin ortalaması. Eksik bilgi puanı düşürmez.</summary>
    private static double? Mean(params double?[] values) => values.Any(v => v is not null) ? values.Average() : null;
    private static bool SameStem(string a, string b) => a == b || (Math.Min(a.Length, b.Length) >= 5 && (a.StartsWith(b) || b.StartsWith(a)));
    private static string? Known(string? value) => string.IsNullOrWhiteSpace(value) || Normalize(value) == "BELİRTİLMEDİ" ? null : Normalize(JobLabels.Canonical(value));
    private static EducationLevel? Education(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (Enum.TryParse<EducationLevel>(value, true, out var parsed)) return parsed;
        var text = JobCategories.Fold(value);
        if (text.Contains("yuksek lisans") || text.Contains("doktora")) return EducationLevel.Graduate;
        if (text.Contains("on lisans") || text.Contains("onlisans")) return EducationLevel.Associate;
        if (text.Contains("lisans") || text.Contains("universite")) return EducationLevel.Bachelor;
        return text.Contains("lise") || text.Contains("ortaogretim") ? EducationLevel.Secondary : null;
    }

    public static string Level(double score) => score switch
    {
        >= 95 => "Çok yüksek", >= 80 => "Yüksek", >= 60 => "Orta", _ => "Düşük"
    };

    public static bool ValidWeights(MatchingConfiguration w) => new[] { w.Skills, w.Experience, w.Description,
        w.Location, w.Sector, w.Expectations }.All(x => x >= 0 && x <= 100)
        && w.Skills + w.Experience + w.Description + w.Location + w.Sector + w.Expectations == 100;

    public static MatchResult Evaluate(UserProfile profile, JobListing job, MatchingConfiguration w, double? semantic = null)
    {
        if (!ValidWeights(w)) throw new ArgumentException("Ağırlıkların toplamı 100 olmalıdır.");
        var skills = Terms(profile.Skills);
        var certificates = Terms(profile.Certifications);
        skills.UnionWith(certificates);
        skills.UnionWith(Terms(profile.Languages));
        var required = job.RequiredSkills.DistinctBy(Normalize).ToArray();
        var matched = required.Where(s => skills.Contains(Normalize(s))).ToArray();
        var missing = required.Where(s => !skills.Contains(Normalize(s))).ToArray();
        double? skillScore = skills.Count == 0 || required.Length == 0 ? null : (double)matched.Length / required.Length;
        double? experience = profile.ExperienceMonths is null || job.MinimumExperienceMonths is null ? null :
            job.MinimumExperienceMonths == 0 ? 1 : Math.Clamp((double)profile.ExperienceMonths.Value / job.MinimumExperienceMonths.Value, 0, 1);
        double? education = Education(profile.EducationLevel) is { } own && job.EducationLevel is { } wanted ? own >= wanted ? 1 : 0 : null;
        var words = Words(job.Title + " " + job.Description);
        var title = Words(job.Title);
        var occupation = Words(profile.Occupation);
        // Meslek adının ilan başlığında geçmesi, serbest metin benzerliğinden daha güçlü kanıttır.
        double? occupationScore = occupation.Count == 0 ? null : (double)occupation.Count(w => title.Any(t => SameStem(w, t))) / occupation.Count;
        var textScore = Mean(semantic ?? Similarity(Words(profile.CareerGoal + " " + profile.WorkHistory), words), occupationScore);
        var remote = Normalize(job.WorkModel) == "UZAKTAN";
        double? city = remote || string.IsNullOrWhiteSpace(profile.City) || string.IsNullOrWhiteSpace(job.Location) ? null
            : Normalize(job.City + " " + job.Location).Contains(Normalize(profile.City)) ? 1 : 0;
        double? model = Known(profile.WorkPreference) is { } preference && Known(job.WorkModel) is { } offered ? preference == offered ? 1 : 0 : null;
        var sector = Terms(profile.SectorExperience);
        sector.UnionWith(Terms(profile.PreferredSectors));
        double? sectorScore = sector.Count == 0 || string.IsNullOrWhiteSpace(job.Sector) ? null
            : sector.Contains(Normalize(job.Sector)) || JobCategories.Private.Any(c => c.Code == job.Category && sector.Contains(Normalize(c.Name))) ? 1 : 0;
        // Döviz cinsinden ilan, TL beklentiyle karşılaştırılmaz.
        double? salary = profile.SalaryExpectation is null || job.Currency is not (null or "TRY") || (job.MinimumSalary is null && job.MaximumSalary is null) ? null :
            (job.MaximumSalary ?? job.MinimumSalary) >= profile.SalaryExpectation ? 1
            : Math.Clamp((double)((job.MaximumSalary ?? job.MinimumSalary)!.Value / profile.SalaryExpectation.Value), 0, 1) >= .9 ? .5 : 0;
        double? employment = Known(profile.EmploymentPreference) is { } wish && Known(job.EmploymentType) is { } type ? wish == type ? 1 : 0 : null;
        static double? Percent(double? n) => n is null ? null : Math.Round(Math.Clamp(n.Value, 0, 1) * 100, 1);
        MatchComponent[] parts = [
            new("Teknik beceriler", Percent(skillScore), w.Skills, "Beceri, sertifika ve dillerin ilanda istenenlerle karşılaştırıldı."),
            new("Deneyim", Percent(Mean(experience, education)), w.Experience, "Deneyim süren ve öğrenim düzeyin ilandaki asgari koşulla karşılaştırıldı."),
            new("İş tanımı", Percent(textScore), w.Description, semantic is null ? "Meslek, hedef ve iş geçmişin ilan metniyle karşılaştırıldı." : "Anlamsal vektör benzerliği kullanıldı."),
            new("Konum ve çalışma modeli", Percent(Mean(city, model)), w.Location, remote ? "Uzaktan ilanda şehir dikkate alınmadı." : "Bilinen konum ve çalışma tercihleri karşılaştırıldı."),
            new("Sektör", Percent(sectorScore), w.Sector, "Sektör deneyimin ve tercihlerin karşılaştırıldı."),
            new("Beklentiler", Percent(Mean(salary, employment)), w.Expectations, "Maaş beklentin ve çalışma şekli tercihin karşılaştırıldı.")
        ];
        var known = parts.Where(p => p.Score is not null && p.Weight > 0).Sum(p => p.Weight);
        var total = known == 0 ? 0 : parts.Where(p => p.Score is not null).Sum(p => p.Score!.Value * p.Weight) / known;
        return new(Math.Round(total, 1), known, matched, missing, parts, semantic is not null);
    }
}
