using System.Security.Cryptography;
using System.Text;
using RoTam.Domain;

namespace RoTam.Application;

public sealed record CheckoutRequest(Guid PlanPriceId, string? ReturnUrl, string? AcceptedContractVersion = null);
public sealed record CheckoutSession(string Provider, string ExternalPaymentId, string? RedirectUrl);
public sealed record StoreReceiptInput(string Platform, string ProductId, string ReceiptData, string? TransactionId, Guid? PlanPriceId = null);

public enum PaymentWebhookKind { Succeeded, Failed, Renewed, Refunded, Cancelled }

public sealed record VerifiedPaymentEvent(
    string Provider,
    string ExternalEventId,
    string ExternalPaymentId,
    string? ExternalSubscriptionId,
    PaymentWebhookKind Kind,
    decimal Amount,
    string Currency,
    DateTime OccurredAt,
    string? Reason = null,
    bool Recurring = true);

public interface IPaymentProvider
{
    string Code { get; }
    string DisplayName { get; }
    bool IsConfigured { get; }
    Task<CheckoutSession> CreateCheckoutAsync(
        Guid userId, string email, Guid paymentId, decimal amount, string currency,
        string period, string planCode, string returnUrl, CancellationToken ct);
    bool VerifyWebhookSignature(byte[] body, IReadOnlyDictionary<string, string> headers);
    VerifiedPaymentEvent ParseWebhook(byte[] body);
}

public interface IStoreReceiptValidator
{
    string Platform { get; }
    bool IsConfigured { get; }
    Task<VerifiedPaymentEvent> VerifyAsync(StoreReceiptInput input, CancellationToken ct);
}

public static class SubscriptionLifecycle
{
    public static DateTime CalculateEndDate(DateTime startUtc, string period) =>
        period.Equals("yearly", StringComparison.OrdinalIgnoreCase)
            ? startUtc.AddYears(1)
            : period.Equals("one_time", StringComparison.OrdinalIgnoreCase)
                ? startUtc.AddDays(30)
                : startUtc.AddMonths(1);

    public static string PayloadHash(byte[] body) =>
        Convert.ToHexString(SHA256.HashData(body));

    public static bool AmountsMatch(decimal expected, string expectedCurrency, decimal actual, string actualCurrency) =>
        expected > 0 && expected == actual
        && string.Equals(expectedCurrency, actualCurrency, StringComparison.OrdinalIgnoreCase);

    public static SubscriptionEvent ApplyPaymentEvent(
        Subscription subscription,
        Payment payment,
        PlanPrice price,
        VerifiedPaymentEvent ev,
        DateTime nowUtc,
        DateTime? paidUntil = null)
    {
        // Fiyat ödeme sürerken değişmiş olabilir; ölçüt, ödeme başlatılırken kaydedilen tutardır.
        if (!AmountsMatch(payment.Amount, payment.Currency, ev.Amount, ev.Currency))
            throw new InvalidOperationException("Ödeme tutarı veya para birimi plan fiyatıyla eşleşmiyor.");

        switch (ev.Kind)
        {
            case PaymentWebhookKind.Succeeded:
                var isOneTime = !ev.Recurring || price.Period.Equals("one_time", StringComparison.OrdinalIgnoreCase);
                payment.Status = PaymentStatus.Succeeded;
                payment.UpdatedAt = nowUtc;
                subscription.Status = SubscriptionStatus.Active;
                if (subscription.StartDate == default || subscription.EndDate <= nowUtc)
                {
                    subscription.StartDate = nowUtc;
                    subscription.EndDate = CalculateEndDate(paidUntil > nowUtc ? paidUntil.Value : nowUtc, price.Period);
                }
                subscription.AutoRenew = !isOneTime;
                subscription.RenewalDate = isOneTime ? null : subscription.EndDate;
                if (!string.IsNullOrWhiteSpace(ev.ExternalSubscriptionId))
                    subscription.ExternalSubscriptionId = ev.ExternalSubscriptionId;
                return new SubscriptionEvent
                {
                    SubscriptionId = subscription.Id,
                    EventType = "Activated",
                    Detail = $"{ev.Provider} ödemesi doğrulandı ({ev.Amount:0.00} {ev.Currency}, {(isOneTime ? "tek seferlik" : price.Period)}).",
                    OccurredAt = nowUtc
                };

            case PaymentWebhookKind.Renewed:
                payment.Status = PaymentStatus.Succeeded;
                payment.UpdatedAt = nowUtc;
                var anchor = subscription.EndDate > nowUtc ? subscription.EndDate : nowUtc;
                subscription.Status = SubscriptionStatus.Active;
                subscription.EndDate = CalculateEndDate(anchor, price.Period);
                subscription.RenewalDate = subscription.EndDate;
                subscription.AutoRenew = true;
                return new SubscriptionEvent
                {
                    SubscriptionId = subscription.Id,
                    EventType = "Renewed",
                    Detail = $"Abonelik {subscription.EndDate:yyyy-MM-dd} tarihine kadar yenilendi.",
                    OccurredAt = nowUtc
                };

            case PaymentWebhookKind.Failed:
                payment.Status = PaymentStatus.Failed;
                payment.FailureReason = ev.Reason;
                payment.UpdatedAt = nowUtc;
                if (subscription.Status == SubscriptionStatus.Active)
                    subscription.Status = SubscriptionStatus.PastDue;
                return new SubscriptionEvent
                {
                    SubscriptionId = subscription.Id,
                    EventType = "PaymentFailed",
                    Detail = string.IsNullOrWhiteSpace(ev.Reason) ? "Ödeme tahsilatı başarısız oldu." : ev.Reason,
                    OccurredAt = nowUtc
                };

            case PaymentWebhookKind.Refunded:
                payment.Status = PaymentStatus.Refunded;
                payment.UpdatedAt = nowUtc;
                subscription.Status = SubscriptionStatus.Refunded;
                subscription.AutoRenew = false;
                subscription.RenewalDate = null;
                subscription.EndDate = nowUtc;
                return new SubscriptionEvent
                {
                    SubscriptionId = subscription.Id,
                    EventType = "Refunded",
                    Detail = "Ödeme iade edildi ve abonelik erişimi sonlandırıldı.",
                    OccurredAt = nowUtc
                };

            case PaymentWebhookKind.Cancelled:
                subscription.AutoRenew = false;
                subscription.RenewalDate = null;
                if (subscription.Status == SubscriptionStatus.Active)
                    subscription.Status = SubscriptionStatus.Cancelled;
                else
                {
                    payment.Status = PaymentStatus.Cancelled;
                    payment.UpdatedAt = nowUtc;
                }
                return new SubscriptionEvent
                {
                    SubscriptionId = subscription.Id,
                    EventType = "Cancelled",
                    Detail = "Otomatik yenileme iptal edildi; mevcut dönem sonuna kadar erişim korunur.",
                    OccurredAt = nowUtc
                };

            default:
                throw new ArgumentOutOfRangeException(nameof(ev.Kind));
        }
    }

    public static SubscriptionEvent CancelAutoRenew(Subscription subscription, DateTime nowUtc)
    {
        subscription.AutoRenew = false;
        subscription.RenewalDate = null;
        if (subscription.Status == SubscriptionStatus.Active)
            subscription.Status = SubscriptionStatus.Cancelled;
        return new SubscriptionEvent
        {
            SubscriptionId = subscription.Id,
            EventType = "UserCancelled",
            Detail = "Kullanıcı otomatik yenilemeyi iptal etti.",
            OccurredAt = nowUtc
        };
    }
}

public sealed record SavedJobInput(JobKind Kind, Guid JobId);
public sealed record ApplicationCreateInput(JobKind Kind, Guid JobId, ApplicationStatus Status, string? Notes);
public sealed record ApplicationUpdateInput(ApplicationStatus Status, string? Notes);
public sealed record PushDeviceInput(string Token, string Platform);
