using RoTam.Domain;

namespace RoTam.Application;

/// <summary>Havale gibi site dışı ödemelerde yöneticinin elle verdiği üyelik.</summary>
public static class ManualMembership
{
    public const string Provider = "manual";
    public static bool IsValidDuration(int days) => days is 30 or 90 or 365;

    /// <summary>Aynı pakette süren elle verilmiş üyelik varsa kalan günleri koruyarak uzatır, yoksa yenisini başlatır.</summary>
    public static Subscription Grant(Subscription? current, Guid userId, Guid planId, int days, DateTime now)
    {
        if (!IsValidDuration(days)) throw new ArgumentOutOfRangeException(nameof(days));
        if (current is not null && current.PaymentProvider == Provider && current.UserId == userId
            && current.PlanId == planId && current.HasAccess(now))
        {
            current.EndDate = current.EndDate.AddDays(days);
            return current;
        }
        return new Subscription
        {
            UserId = userId, PlanId = planId, Status = SubscriptionStatus.Active, StartDate = now, EndDate = now.AddDays(days),
            PaymentProvider = Provider, AutoRenew = false, CreatedAt = now
        };
    }
}
