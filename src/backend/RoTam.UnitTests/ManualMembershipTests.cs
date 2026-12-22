using RoTam.Application;
using RoTam.Domain;

namespace RoTam.UnitTests;

public sealed class ManualMembershipTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ExtendsSamePlanWithoutLosingRemainingDays()
    {
        Guid user = Guid.NewGuid(), plan = Guid.NewGuid();
        var first = ManualMembership.Grant(null, user, plan, 30, Now);
        Assert.True(first.HasAccess(Now));
        Assert.False(first.AutoRenew);
        Assert.Same(first, ManualMembership.Grant(first, user, plan, 30, Now.AddDays(10)));
        Assert.Equal(Now.AddDays(60), first.EndDate);
    }

    [Fact]
    public void StartsNewMembershipForExpiredOrPaidSubscription()
    {
        Guid user = Guid.NewGuid(), plan = Guid.NewGuid();
        var old = ManualMembership.Grant(null, user, plan, 30, Now);
        Assert.NotSame(old, ManualMembership.Grant(old, user, plan, 30, Now.AddDays(31)));
        var paid = new Subscription { UserId = user, PlanId = plan, Status = SubscriptionStatus.Active, StartDate = Now, EndDate = Now.AddDays(30), PaymentProvider = "iyzico" };
        Assert.NotSame(paid, ManualMembership.Grant(paid, user, plan, 30, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualMembership.Grant(null, user, plan, 7, Now));
    }
}
