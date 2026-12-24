using System.Text.Json.Serialization;

namespace RoTam.Application;

/// <summary>İlan listesi, gelişmiş arama ve kayıtlı aramaların ortak filtreleri. Verilen bütün filtreler birlikte uygulanır.</summary>
public sealed record JobSearchCriteria(string? Q = null, string? Company = null, string? City = null, string? District = null,
    string? Category = null, string? Source = null, string? WorkModel = null, string? EmploymentType = null, string? Seniority = null,
    string? Skill = null, decimal? MinSalary = null, decimal? MaxSalary = null, bool? InTurkey = null, int? PublishedWithinDays = null)
{
    [JsonIgnore] public bool NeedsAdvanced => EmploymentType is not null || Seniority is not null || Skill is not null || MinSalary is not null || MaxSalary is not null;
    [JsonIgnore] public bool IsEmpty => this == new JobSearchCriteria();

    [JsonIgnore] public bool IsValid => Fits(Q, 150) && Fits(Company, 150) && Fits(City, 100) && Fits(District, 100) && Fits(Category, 40) && Fits(Source, 80)
        && Fits(WorkModel, 80) && Fits(EmploymentType, 80) && Fits(Skill, 100)
        && (Seniority is null || JobLabels.Seniority(Seniority) is not null)
        && MinSalary is null or >= 0 && MaxSalary is null or >= 0 && !(MinSalary > MaxSalary)
        && PublishedWithinDays is null or (>= 1 and <= 365);

    /// <summary>Boş metinleri "filtre yok" sayar.</summary>
    public JobSearchCriteria Clean() => this with
    {
        Q = Trim(Q), Company = Trim(Company), City = Trim(City), District = Trim(District), Category = Trim(Category), Source = Trim(Source),
        WorkModel = Trim(WorkModel), EmploymentType = Trim(EmploymentType), Seniority = Trim(Seniority), Skill = Trim(Skill)
    };

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool Fits(string? value, int max) => value is null || value.Length <= max;

    /// <summary>İstatistikte tutulabilecek arama terimi. Kişisel veri olabilecek metinler (e-posta, telefon) sayılmaz.</summary>
    public static string? StatTerm(string? q)
    {
        var term = string.Join(' ', (q ?? "").ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return term.Length is < 2 or > 60 || term.Contains('@') || term.Count(char.IsDigit) > 4 ? null : term;
    }
}
