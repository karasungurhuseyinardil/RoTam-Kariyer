using RoTam.Domain;
using FluentValidation;

namespace RoTam.Application;

public static class EntitlementRules
{
    public static bool Allows(Subscription subscription, IEnumerable<PlanFeature> features,
        string feature, DateTime utcNow) => subscription.HasAccess(utcNow)
        && features.Any(item => item.PlanId == subscription.PlanId && item.Feature == feature);
}

public sealed record ProfileInput(string FullName, string? City, string? Phone,
    string? EducationLevel, string? University, string? Department, int? GraduationYear,
    int? ExperienceMonths, string? CareerGoal, string? WorkPreference,
    decimal? SalaryExpectation, string? Skills, string? Languages, string? WorkHistory, string? SectorExperience = null,
    // Eski istemciler bu alanları göndermez: null değiştirme, boş metin sil demektir.
    string? Occupation = null, string? Certifications = null, string? EmploymentPreference = null, string? PreferredSectors = null);

public static class ProfileValidation
{
    public static bool IsValid(ProfileInput input, int year) => new ProfileValidator(year).Validate(input).IsValid;
}

public sealed class ProfileValidator : AbstractValidator<ProfileInput>
{
    public ProfileValidator(int year)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.GraduationYear).Must(x => x is null || x >= 1950 && x <= year + 10);
        RuleFor(x => x.ExperienceMonths).Must(x => x is null || x >= 0 && x <= 1200);
        RuleFor(x => x.SalaryExpectation).Must(x => x is null || x >= 0);
        RuleForEach(x => new[] { x.City, x.Phone, x.EducationLevel, x.University, x.Department,
            x.CareerGoal, x.WorkPreference, x.Skills, x.Languages, x.WorkHistory, x.SectorExperience,
            x.Occupation, x.Certifications, x.EmploymentPreference, x.PreferredSectors })
            .Must(x => x is null || x.Length <= 4000).OverridePropertyName("ProfileFields");
    }
}
