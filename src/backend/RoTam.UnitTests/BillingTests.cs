using RoTam.Application;
using RoTam.Domain;

namespace RoTam.UnitTests;

public sealed class BillingTests
{
    private static readonly DateTime Now = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private static (Subscription sub, Payment pay, PlanPrice price) Setup(string period = "monthly")
    {
        var planId = Guid.NewGuid();
        var price = new PlanPrice { Id = Guid.NewGuid(), PlanId = planId, Period = period, Amount = 299m, Currency = "TRY", IsActive = true };
        var sub = new Subscription { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), PlanId = planId, Status = SubscriptionStatus.Pending, PaymentProvider = "iyzico" };
        var pay = new Payment { Id = Guid.NewGuid(), UserId = sub.UserId, SubscriptionId = sub.Id, PlanPriceId = price.Id, Provider = "iyzico", ExternalPaymentId = "tok-1", Amount = 299m, Currency = "TRY", Status = PaymentStatus.Pending };
        return (sub, pay, price);
    }

    [Fact]
    public void SucceededPaymentActivatesMonthlyAndYearlySubscriptions()
    {
        var (sub, pay, price) = Setup("yearly");
        var ev = new VerifiedPaymentEvent("iyzico", "ev-1", "tok-1", "sub-ext-1", PaymentWebhookKind.Succeeded, 299m, "TRY", Now);
        var subEv = SubscriptionLifecycle.ApplyPaymentEvent(sub, pay, price, ev, Now);

        Assert.Equal(PaymentStatus.Succeeded, pay.Status);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(Now.AddYears(1), sub.EndDate);
        Assert.True(sub.AutoRenew);
        Assert.Equal("sub-ext-1", sub.ExternalSubscriptionId);
        Assert.Equal("Activated", subEv.EventType);
    }

    [Fact]
    public void AmountMismatchIsRejected()
    {
        var (sub, pay, price) = Setup();
        var ev = new VerifiedPaymentEvent("iyzico", "ev-2", "tok-1", null, PaymentWebhookKind.Succeeded, 10m, "TRY", Now);
        Assert.Throws<InvalidOperationException>(() => SubscriptionLifecycle.ApplyPaymentEvent(sub, pay, price, ev, Now));
        Assert.Equal(SubscriptionStatus.Pending, sub.Status);
    }

    [Fact]
    public void CancelPreservesAccessUntilEndDateWhileRefundRevokesImmediately()
    {
        var (sub, pay, price) = Setup();
        SubscriptionLifecycle.ApplyPaymentEvent(sub, pay, price,
            new VerifiedPaymentEvent("iyzico", "ev-1", "tok-1", null, PaymentWebhookKind.Succeeded, 299m, "TRY", Now), Now);

        SubscriptionLifecycle.CancelAutoRenew(sub, Now.AddDays(5));
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.False(sub.AutoRenew);
        Assert.True(sub.HasAccess(Now.AddDays(10)));

        SubscriptionLifecycle.ApplyPaymentEvent(sub, pay, price,
            new VerifiedPaymentEvent("iyzico", "ev-3", "tok-1", null, PaymentWebhookKind.Refunded, 299m, "TRY", Now.AddDays(11)),
            Now.AddDays(11));
        Assert.Equal(SubscriptionStatus.Refunded, sub.Status);
        Assert.False(sub.HasAccess(Now.AddDays(11)));
    }

    [Fact]
    public void OneTimePurchaseGrants30DaysWithoutAutoRenew()
    {
        var (sub, pay, price) = Setup("one_time");
        price.Amount = 99m;
        pay.Amount = 99m;
        var ev = new VerifiedPaymentEvent("iyzico", "ev-once", "tok-1", null, PaymentWebhookKind.Succeeded, 99m, "TRY", Now);
        SubscriptionLifecycle.ApplyPaymentEvent(sub, pay, price, ev, Now);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.False(sub.AutoRenew);
        Assert.Null(sub.RenewalDate);
        Assert.Equal(Now.AddDays(30), sub.EndDate);
        Assert.True(sub.HasAccess(Now.AddDays(29)));
        Assert.False(sub.HasAccess(Now.AddDays(30)));
    }
}
