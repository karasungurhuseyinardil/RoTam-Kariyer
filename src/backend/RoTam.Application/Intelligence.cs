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
    public static bool ValidWeights(MatchingConfiguration w) => new[] { w.Skills, w.Experience, w.Description,
        w.Location, w.Sector, w.Expectations }.All(x => x >= 0 && x <= 100)
        && w.Skills + w.Experience + w.Description + w.Location + w.Sector + w.Expectations == 100;

    public static MatchResult Evaluate(UserProfile profile, JobListing job, MatchingConfiguration w, double? semantic = null)
    {
        if (!ValidWeights(w)) throw new ArgumentException("Ağırlıkların toplamı 100 olmalıdır.");
        var skills = Terms(profile.Skills);
        var required = job.RequiredSkills.DistinctBy(Normalize).ToArray();
        var matched = required.Where(s => skills.Contains(Normalize(s))).ToArray();
        var missing = required.Where(s => !skills.Contains(Normalize(s))).ToArray();
        double? skillScore = skills.Count == 0 || required.Length == 0 ? null : (double)matched.Length / required.Length;
        double? experience = profile.ExperienceMonths is null || job.MinimumExperienceMonths is null ? null :
            job.MinimumExperienceMonths == 0 ? 1 : Math.Clamp((double)profile.ExperienceMonths.Value / job.MinimumExperienceMonths.Value, 0, 1);
        var textScore = semantic ?? Similarity(Words(profile.CareerGoal + " " + profile.WorkHistory), Words(job.Title + " " + job.Description));
        var locationParts = new List<double>();
        if (!string.IsNullOrWhiteSpace(profile.City) && !string.IsNullOrWhiteSpace(job.Location))
            locationParts.Add(Normalize(job.Location).Contains(Normalize(profile.City)) ? 1 : 0);
        if (!string.IsNullOrWhiteSpace(profile.WorkPreference) && !string.IsNullOrWhiteSpace(job.WorkModel))
            locationParts.Add(Normalize(profile.WorkPreference) == Normalize(job.WorkModel) ? 1 : 0);
        var sector = Terms(profile.SectorExperience);
        double? sectorScore = sector.Count == 0 || string.IsNullOrWhiteSpace(job.Sector) ? null : sector.Contains(Normalize(job.Sector)) ? 1 : 0;
        double? salary = profile.SalaryExpectation is null || (job.MinimumSalary is null && job.MaximumSalary is null) ? null :
            (job.MinimumSalary is null || profile.SalaryExpectation >= job.MinimumSalary)
            && (job.MaximumSalary is null || profile.SalaryExpectation <= job.MaximumSalary) ? 1 : 0;
        static double? Percent(double? n) => n is null ? null : Math.Round(Math.Clamp(n.Value, 0, 1) * 100, 1);
        MatchComponent[] parts = [
            new("Teknik beceriler", Percent(skillScore), w.Skills, "Gerekli beceriler profilinle karşılaştırıldı."),
            new("Deneyim", Percent(experience), w.Experience, "Deneyim ayı asgari deneyimle karşılaştırıldı."),
            new("İş tanımı", Percent(textScore), w.Description, semantic is null ? "Metin sözcük benzerliği kullanıldı." : "Anlamsal vektör benzerliği kullanıldı."),
            new("Konum ve çalışma modeli", Percent(locationParts.Count == 0 ? null : locationParts.Average()), w.Location, "Bilinen konum ve çalışma tercihleri karşılaştırıldı."),
            new("Sektör", Percent(sectorScore), w.Sector, "Sektör deneyimi karşılaştırıldı."),
            new("Beklentiler", Percent(salary), w.Expectations, "Maaş beklentisi ilan aralığıyla karşılaştırıldı.")
        ];
        var known = parts.Where(p => p.Score is not null && p.Weight > 0).Sum(p => p.Weight);
        var total = known == 0 ? 0 : parts.Where(p => p.Score is not null).Sum(p => p.Score!.Value * p.Weight) / known;
        return new(Math.Round(total, 1), known, matched, missing, parts, semantic is not null);
    }
}
