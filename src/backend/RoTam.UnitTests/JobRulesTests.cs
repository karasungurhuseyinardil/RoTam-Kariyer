using RoTam.Application;
using RoTam.Domain;

namespace RoTam.UnitTests;

public sealed class JobRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private static PublicJobAnnouncement Job() => new()
    {
        IsActive = true, StartDate = Now.AddDays(-1), ApplicationDeadline = Now.AddDays(1),
        LastVerifiedAt = Now, RequirementsVerified = true, EducationLevel = EducationLevel.Bachelor,
        ScoreType = "P3", ExamYear = 2026, MinimumScore = 70, HistoricalBaseScore = 95,
        QualificationCodes = ["4001"]
    };
    private static KpssProfile Profile() => new()
    {
        EducationLevel = EducationLevel.Bachelor, QualificationCodes = ["4001"],
        Scores = [new KpssExamScore { ScoreType = "P3", ExamYear = 2026, Score = 75 }]
    };
    [Fact]
    public void UsesMinimumInsteadOfHistoricalBaseScore() =>
        Assert.Equal(EligibilityStatus.Eligible, JobRules.Evaluate(Profile(), Job(), Now).Status);
    [Fact]
    public void SpecialConditionsAndStaleSourcesRemainUncertain()
    {
        var job = Job(); job.SpecialConditions = ["Ek belge şartı"]; job.LastVerifiedAt = Now.AddDays(-8);
        Assert.Equal(EligibilityStatus.Uncertain, JobRules.Evaluate(Profile(), job, Now).Status);
    }
    [Fact]
    public void MissingCodeIsUnknownUntilProfileIsComplete()
    {
        var profile = Profile(); profile.QualificationCodes = [];
        Assert.Equal(EligibilityStatus.Uncertain, JobRules.Evaluate(profile, Job(), Now).Status);
        profile.QualificationCodesComplete = true;
        Assert.Equal(EligibilityStatus.Ineligible, JobRules.Evaluate(profile, Job(), Now).Status);
    }
    [Fact]
    public void ExpiryAndLowScoreReject()
    {
        var job = Job(); job.ApplicationDeadline = Now;
        Assert.Equal(EligibilityStatus.Ineligible, JobRules.Evaluate(Profile(), job, Now).Status);
        var profile = Profile(); profile.Scores[0].Score = 69;
        Assert.Equal(EligibilityStatus.Ineligible, JobRules.Evaluate(profile, Job(), Now).Status);
    }
    [Theory]
    [InlineData("https://kariyer.example.org/ilan/1", true)]
    [InlineData("http://kariyer.example.org/ilan/1", false)]
    [InlineData("https://kariyer.example.org.evil.test/", false)]
    [InlineData("https://kariyer.example.org@evil.test/", false)]
    [InlineData("https://kariyer.example.org:8443/", false)]
    public void AllowsOnlyExactHttpsHost(string url, bool expected) =>
        Assert.Equal(expected, JobRules.IsAllowedUrl(url, "kariyer.example.org"));
}
