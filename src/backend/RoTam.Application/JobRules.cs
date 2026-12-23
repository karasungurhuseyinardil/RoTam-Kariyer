using System.Globalization;
using RoTam.Domain;

namespace RoTam.Application;

public enum EligibilityStatus { Eligible, Ineligible, Uncertain }
public sealed record EligibilityCheck(string Requirement, EligibilityStatus Status, string Explanation);
public sealed record EligibilityResult(EligibilityStatus Status, IReadOnlyList<EligibilityCheck> Checks);

public static class JobRules
{
    private static string Normalize(string value) => value.Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR"));

    public static bool IsAllowedUrl(string? url, string allowedHost) =>
        url is not null && url.Length <= 2048 && !url.Contains('\\') && !url.Any(char.IsControl)
        && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
        && string.Equals(uri.IdnHost, allowedHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>Resmî iş ortağı erişimi onaylanmadan veri getiremeyen kaynaklar; yönetim panelinden açılamaz.</summary>
    public static bool NeedsPartnerAccess(string sourceCode) => sourceCode is "linkedin" or "kariyer-net" or "iskur";

    /// <summary>Kaynağın boş bıraktığı parçaları atar: "İstanbul, , Türkiye" yerine "İstanbul, Türkiye".</summary>
    public static string CleanLocation(string value)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "Türkiye" : string.Join(", ", parts);
    }

    public static bool IsOpen(DateTime start, DateTime end, DateTime now) => start <= now && now < end;

    public static EligibilityResult Evaluate(KpssProfile profile, PublicJobAnnouncement job, DateTime now)
    {
        var checks = new List<EligibilityCheck>();
        void Add(string name, EligibilityStatus status, string message) => checks.Add(new(name, status, message));
        var yes = EligibilityStatus.Eligible;
        var no = EligibilityStatus.Ineligible;
        var unknown = EligibilityStatus.Uncertain;
        Add("Başvuru dönemi", job.IsActive && IsOpen(job.StartDate, job.ApplicationDeadline, now) ? yes : no,
            "Başlangıç ve son başvuru tarihleri kontrol edildi.");
        if (job.EducationLevel is not null)
            Add("Öğrenim düzeyi", profile.EducationLevel is null ? unknown : profile.EducationLevel == job.EducationLevel ? yes : no,
                "İlanda belirtilen öğrenim düzeyi ile profil karşılaştırıldı.");
        if (!string.IsNullOrWhiteSpace(job.Department))
            Add("Mezuniyet bölümü", string.IsNullOrWhiteSpace(profile.Department) ? unknown :
                Normalize(profile.Department) == Normalize(job.Department) ? yes : no, "Bölüm adı birebir karşılaştırıldı.");
        if (job.MinimumScore is not null || !string.IsNullOrWhiteSpace(job.ScoreType) || job.ExamYear is not null)
        {
            var scores = profile.Scores.Where(s => job.ScoreType is not null
                && string.Equals(s.ScoreType, job.ScoreType, StringComparison.OrdinalIgnoreCase)
                && (job.ExamYear is null || s.ExamYear == job.ExamYear)).ToList();
            Add("KPSS puanı", scores.Count == 0 ? unknown : job.MinimumScore is null || scores.Any(s => s.Score >= job.MinimumScore) ? yes : no,
                "Puan türü, varsa sınav yılı ve minimum puan karşılaştırıldı. Geçmiş taban puanı kullanılmadı.");
        }
        foreach (var code in job.QualificationCodes.Distinct())
        {
            var status = profile.QualificationCodes.Contains(code, StringComparer.OrdinalIgnoreCase) ? yes :
                profile.QualificationCodesComplete ? no : unknown;
            Add("Nitelik kodu " + code, status, status == yes ? "Kod profilde bulunuyor." : "Kod eksik veya profil bilgisi yetersiz.");
        }
        foreach (var condition in job.SpecialConditions)
            Add("Özel şart", unknown, condition + " Resmi duyurudan ayrıca doğrulanmalı.");
        if (!job.RequirementsVerified || job.LastVerifiedAt > now || now - job.LastVerifiedAt > TimeSpan.FromDays(7))
            Add("Kaynak doğrulaması", unknown, "Şartların tamamı güncel resmi kaynakla doğrulanmadı.");
        var result = checks.Any(c => c.Status == no) ? no : checks.Any(c => c.Status == unknown) ? unknown : yes;
        return new(result, checks);
    }
}

public sealed record SourceInput(string Code, string Name, string AllowedHost, JobSourceMode Mode, bool IsEnabled,
    string? FeedUrl = null, JobKind TargetKind = JobKind.Private);
public sealed record JobInput(Guid SourceId, string ExternalId, string Title, string Company, string Description,
    string Location, string? SalaryRange, string EmploymentType, string WorkModel, string? ExperienceLevel,
    string[] RequiredSkills, string[] PreferredSkills, string OriginalUrl, DateTimeOffset PublishedAt,
    DateTimeOffset? ApplicationDeadline, DateTimeOffset LastVerifiedAt, bool IsActive,
    int? MinimumExperienceMonths = null, string? Sector = null, decimal? MinimumSalary = null, decimal? MaximumSalary = null,
    string? Category = null, bool? InTurkey = null);
public sealed record PublicJobInput(Guid SourceId, string ExternalId, string Institution, string Title, int? Quota,
    string City, string? District, EducationLevel? EducationLevel, string? Department, string? ScoreType,
    int? ExamYear, decimal? MinimumScore, decimal? HistoricalBaseScore, string[] QualificationCodes,
    string[] SpecialConditions, bool RequirementsVerified, DateTimeOffset StartDate, DateTimeOffset ApplicationDeadline,
    string OriginalUrl, DateTimeOffset LastVerifiedAt, bool IsActive);
public sealed record ScoreInput(string ScoreType, int ExamYear, decimal Score);
public sealed record KpssInput(EducationLevel? EducationLevel, string? Department, string[] QualificationCodes, bool QualificationCodesComplete,
    string[] PreferredCities, string[] PreferredInstitutions, ScoreInput[] Scores);
