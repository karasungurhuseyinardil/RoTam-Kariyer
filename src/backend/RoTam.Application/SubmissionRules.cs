using System.Net.Mail;
using RoTam.Domain;

namespace RoTam.Application;

public sealed record JobSubmissionInput(string? Company, string? Title, string? Category, string? City, string? Description,
    string? EmploymentType, string? WorkModel, string? SalaryRange, string? ApplyContact, string? SubmitterName,
    string? SubmitterEmail, bool Consent, string? Website);

public static class SubmissionRules
{
    /// <summary>Geçerliyse null, değilse kullanıcıya gösterilecek açıklamayı döndürür.</summary>
    public static string? Validate(JobSubmissionInput input)
    {
        static bool Text(string? value, int min, int max) => value?.Trim() is { } v && v.Length >= min && v.Length <= max;
        if (!Text(input.Company, 2, 250) || !Text(input.Title, 3, 250) || !Text(input.City, 2, 100)) return "İşletme adı, ilan başlığı ve şehir gerekli.";
        if (!Text(input.Description, 30, 5000)) return "İş tanımı 30 ile 5000 karakter arasında olmalı.";
        if (input.Category is null || !JobCategories.IsKnown(JobKind.Private, input.Category)) return "Meslek grubunu seç.";
        if (!Text(input.EmploymentType, 2, 80) || !Text(input.WorkModel, 2, 80) || input.SalaryRange?.Trim().Length > 100) return "Çalışma bilgilerini kontrol et.";
        if (!Text(input.ApplyContact, 5, 200)) return "Adayların başvuracağı telefon veya e-postayı yaz.";
        if (!Text(input.SubmitterName, 2, 150) || !Text(input.SubmitterEmail, 5, 254) || !MailAddress.TryCreate(input.SubmitterEmail!.Trim(), out _))
            return "Adını ve geçerli bir e-posta adresini yaz.";
        return input.Consent ? null : "İletişim bilgisinin ilanda gösterilmesi için onay gerekli.";
    }

    public static JobSubmission Create(JobSubmissionInput input, DateTime now) => new()
    {
        Company = input.Company!.Trim(), Title = input.Title!.Trim(), Category = input.Category!, City = input.City!.Trim(),
        Description = input.Description!.Trim(), EmploymentType = input.EmploymentType!.Trim(), WorkModel = input.WorkModel!.Trim(),
        SalaryRange = string.IsNullOrWhiteSpace(input.SalaryRange) ? null : input.SalaryRange.Trim(), ApplyContact = input.ApplyContact!.Trim(),
        SubmitterName = input.SubmitterName!.Trim(), SubmitterEmail = input.SubmitterEmail!.Trim(), Status = SubmissionStatus.Pending, CreatedAt = now
    };

    public static JobListing Publish(JobSubmission submission, Guid sourceId, DateTime now) => new()
    {
        SourceId = sourceId, ExternalId = submission.Id.ToString(), Title = submission.Title, Company = submission.Company,
        Description = submission.Description, Location = submission.City, SalaryRange = submission.SalaryRange,
        EmploymentType = submission.EmploymentType, WorkModel = submission.WorkModel, Category = submission.Category, InTurkey = true,
        City = TurkishPlaces.FindProvince(submission.City), Seniority = JobLabels.SeniorityFromTitle(submission.Title),
        ApplyContact = submission.ApplyContact, PublishedAt = now, LastVerifiedAt = now, ApplicationDeadline = now.AddDays(30), IsActive = true
    };
}
