using System.Text;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class JobSearchTests
{
    // Aynı vektör src/jobhub/tests/test_security.py içinde de doğrulanır; iki taraf ayrışırsa testlerden biri düşer.
    [Fact]
    public void ServiceSignatureMatchesTheHub() => Assert.Equal("8545e7f590aaa9f3b5737059f8d29268988b17704674e691b70a902498351b3f",
        JobHubClient.Sign(new string('k', 32), "1798000000", new string('a', 32), "POST", "/internal/v1/jobs?q=a%20b", Encoding.UTF8.GetBytes("{\"ad\":\"İş\"}")));

    [Fact]
    public void BlankFiltersCountAsNoFilter()
    {
        Assert.True(new JobSearchCriteria(Q: "  ", City: "").Clean().IsEmpty);
        Assert.False(new JobSearchCriteria(InTurkey: true).IsEmpty);
        Assert.DoesNotContain("isValid", System.Text.Json.JsonSerializer.Serialize(new JobSearchCriteria(), JobHubClient.Json));
    }

    [Fact]
    public void OnlyPaidFiltersNeedTheAdvancedFeature()
    {
        Assert.False(new JobSearchCriteria(Q: "a", City: "b", WorkModel: "Hibrit", Source: "x", PublishedWithinDays: 7).NeedsAdvanced);
        Assert.All(new JobSearchCriteria[] { new(Seniority: "mid"), new(Skill: "C#"), new(MinSalary: 1), new(MaxSalary: 1), new(EmploymentType: "Staj") }, c => Assert.True(c.NeedsAdvanced));
    }

    [Fact]
    public void ImpossibleFiltersAreRejected()
    {
        Assert.True(new JobSearchCriteria(MinSalary: 10, MaxSalary: 10, Seniority: "entry", PublishedWithinDays: 365).IsValid);
        Assert.All(new JobSearchCriteria[] { new(MinSalary: 11, MaxSalary: 10), new(MinSalary: -1), new(Seniority: "x"), new(PublishedWithinDays: 0), new(Q: new string('a', 151)) }, c => Assert.False(c.IsValid));
    }

    [Theory]
    [InlineData("  Yazılım   UZMANI ", "yazılım uzmanı")]
    [InlineData("İŞ ANALİSTİ", "iş analisti")]
    [InlineData("ali@example.com", null)]
    [InlineData("0555 123 45 67", null)]
    [InlineData("a", null)]
    public void SearchStatisticsSkipPersonalData(string input, string? expected) => Assert.Equal(expected, JobSearchCriteria.StatTerm(input));

    [Fact]
    public void WidestActivePlanLimitWins()
    {
        Assert.Equal(10, PlanCatalog.Widest([3, 10]));
        Assert.Null(PlanCatalog.Widest([3, null]));
        Assert.Equal(PlanCatalog.All.Count, PlanCatalog.All.Select(f => f.Code).Distinct().Count());
        Assert.Equal(LimitUnit.Daily, PlanCatalog.UnitOf(PlanCatalog.JobViews));
    }

    [Theory]
    [InlineData("Hybrid", "Hibrit")]
    [InlineData("Evden çalışma", "Uzaktan")]
    [InlineData("full-time", "Tam zamanlı")]
    [InlineData("Vardiyalı", "Vardiyalı")]
    public void FreeTextLabelsBecomeCanonical(string input, string expected) => Assert.Equal(expected, JobLabels.Canonical(input));

    [Theory]
    [InlineData("Sr. Backend Developer", "senior")]
    [InlineData("Junior Muhasebe Elemanı", "junior")]
    [InlineData("Team Lead", "lead")]
    [InlineData("Kasiyer", null)]
    public void SeniorityComesOnlyFromTheTitle(string title, string? expected) => Assert.Equal(expected, JobLabels.SeniorityFromTitle(title));

    [Theory]
    [InlineData(95, "Çok yüksek")]
    [InlineData(94.9, "Yüksek")]
    [InlineData(80, "Yüksek")]
    [InlineData(60, "Orta")]
    [InlineData(59.9, "Düşük")]
    public void ScoreLevelsFollowTheThresholds(double score, string expected) => Assert.Equal(expected, HybridMatcher.Level(score));

    [Fact]
    public void EmptyProfileFieldsDoNotLowerTheScore()
    {
        var job = new JobListing { Title = "Backend Developer", City = "İstanbul", Location = "İstanbul", RequiredSkills = ["C#"], WorkModel = "Hibrit", EmploymentType = "Tam zamanlı" };
        var less = HybridMatcher.Evaluate(new UserProfile { Skills = "C#" }, job, new MatchingConfiguration());
        var more = HybridMatcher.Evaluate(new UserProfile { Skills = "C#", Occupation = "Backend Developer", City = "İstanbul", WorkPreference = "Hibrit", EmploymentPreference = "Tam zamanlı" }, job, new MatchingConfiguration());
        Assert.Equal(100, less.Score);
        Assert.True(more.Coverage > less.Coverage);
        Assert.True(more.Score >= 95, more.Score.ToString());
    }
}
