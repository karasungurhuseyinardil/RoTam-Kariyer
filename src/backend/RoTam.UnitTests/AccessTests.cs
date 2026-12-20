using RoTam.Application;
using RoTam.Domain;

namespace RoTam.UnitTests;

public sealed class EntitlementTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    [Theory]
    [InlineData(SubscriptionStatus.Pending, false)]
    [InlineData(SubscriptionStatus.Active, true)]
    [InlineData(SubscriptionStatus.Cancelled, true)]
    [InlineData(SubscriptionStatus.Expired, false)]
    [InlineData(SubscriptionStatus.Refunded, false)]
    [InlineData(SubscriptionStatus.PastDue, false)]
    public void AccessDependsOnStatus(SubscriptionStatus status, bool expected)
    {
        var plan = Guid.NewGuid();
        var subscription = new Subscription { PlanId = plan, Status = status, StartDate = Now.AddDays(-1), EndDate = Now.AddDays(1) };
        var features = new[] { new PlanFeature { PlanId = plan, Feature = "career_matching" } };
        Assert.Equal(expected, EntitlementRules.Allows(subscription, features, "career_matching", Now));
    }
    [Fact]
    public void ExpiryAndWrongPlanDenyAccess()
    {
        var subscription = new Subscription { PlanId = Guid.NewGuid(), Status = SubscriptionStatus.Active, StartDate = Now.AddDays(-1), EndDate = Now };
        Assert.False(EntitlementRules.Allows(subscription, [new PlanFeature { PlanId = subscription.PlanId, Feature = "career_matching" }], "career_matching", Now));
        subscription.EndDate = Now.AddDays(1);
        Assert.False(EntitlementRules.Allows(subscription, [new PlanFeature { PlanId = Guid.NewGuid(), Feature = "career_matching" }], "career_matching", Now));
    }
}

public sealed class ProfileTests
{
    [Fact]
    public void RejectsInvalidExperience()
    {
        var input = new ProfileInput("Ada", null, null, null, null, null, null, -1, null, null, null, null, null, null);
        Assert.False(ProfileValidation.IsValid(input, 2026));
        Assert.True(ProfileValidation.IsValid(input with { ExperienceMonths = 12 }, 2026));
    }
}
