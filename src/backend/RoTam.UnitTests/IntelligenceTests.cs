using RoTam.Application;
using RoTam.Domain;

namespace RoTam.UnitTests;

public sealed class IntelligenceTests
{
    [Fact]
    public void MissingDataDoesNotBecomeZeroEvidence()
    {
        var result = HybridMatcher.Evaluate(new UserProfile { Skills = "C#, SQL" },
            new JobListing { RequiredSkills = ["C#", "SQL", "Docker"] }, new MatchingConfiguration());
        Assert.Equal(66.7, result.Score);
        Assert.Equal(30, result.Coverage);
        Assert.Equal(["C#", "SQL"], result.MatchedSkills);
        Assert.Equal(["Docker"], result.MissingSkills);
        Assert.Null(result.Components.Single(c => c.Name == "Deneyim").Score);
    }
    [Fact]
    public void SemanticScoreAndWeightsAreExplicit()
    {
        var profile = new UserProfile { CareerGoal = "Yazılım geliştirme" };
        var job = new JobListing { Title = "Yazılım geliştirici" };
        var result = HybridMatcher.Evaluate(profile, job, new MatchingConfiguration(), .8);
        Assert.True(result.SemanticUsed);
        Assert.Equal(80, result.Score);
        Assert.Equal(20, result.Coverage);
    }
    [Fact]
    public void CosineRejectsInvalidVectors()
    {
        Assert.Null(HybridMatcher.Cosine([0, 0], [1, 0]));
        Assert.Null(HybridMatcher.Cosine([1], [1, 0]));
        Assert.Null(HybridMatcher.Cosine([float.NaN], [1]));
        Assert.Equal(1, HybridMatcher.Cosine([1, 0], [1, 0]));
    }
    [Fact]
    public void WeightsMustSumToOneHundred()
    {
        var weights = new MatchingConfiguration { Skills = 31 };
        Assert.False(HybridMatcher.ValidWeights(weights));
        Assert.Throws<ArgumentException>(() => HybridMatcher.Evaluate(new UserProfile(), new JobListing(), weights));
    }
}
