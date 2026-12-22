using RoTam.Application;

namespace RoTam.UnitTests;

public sealed class SubmissionRulesTests
{
    private static readonly JobSubmissionInput Valid = new(" Lokanta ", "Aşçı", "asci-mutfak", "Konya", new string('a', 40),
        "Tam zamanlı", "Yerinde", "", "0332 000 00 00", "Deneme Kişi", "deneme@example.com", true, null);

    [Fact]
    public void PublishesValidSubmissionForThirtyDays()
    {
        var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        Assert.Null(SubmissionRules.Validate(Valid));
        var job = SubmissionRules.Publish(SubmissionRules.Create(Valid, now), Guid.NewGuid(), now);
        Assert.Equal(("Lokanta", now.AddDays(30), true), (job.Company, job.ApplicationDeadline!.Value, job.IsActive));
        Assert.Null(job.SalaryRange);
    }

    [Fact]
    public void RejectsMissingConsentUnknownCategoryAndBadEmail()
    {
        Assert.NotNull(SubmissionRules.Validate(Valid with { Consent = false }));
        Assert.NotNull(SubmissionRules.Validate(Valid with { Category = "yok" }));
        Assert.NotNull(SubmissionRules.Validate(Valid with { SubmitterEmail = "deneme" }));
        Assert.NotNull(SubmissionRules.Validate(Valid with { Title = null }));
    }
}
