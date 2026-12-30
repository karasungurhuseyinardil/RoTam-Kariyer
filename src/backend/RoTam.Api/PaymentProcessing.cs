using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public enum PaymentResult { Applied, AlreadyProcessed, Unknown }

/// <summary>Doğrulanmış ödeme olayını bir kez uygular; bildirim ve düzenli kontrol aynı yolu kullanır.</summary>
public sealed class PaymentProcessor(CareerDbContext db)
{
    public async Task<PaymentResult> Apply(VerifiedPaymentEvent ev, string payloadHash, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734215902::bigint)", ct);
        if (await db.PaymentTransactions.AnyAsync(t => t.Provider == ev.Provider && t.ExternalEventId == ev.ExternalEventId, ct))
            return PaymentResult.AlreadyProcessed;

        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Provider == ev.Provider && p.ExternalPaymentId == ev.ExternalPaymentId, ct);
        if (payment?.SubscriptionId is null) return PaymentResult.Unknown;
        var sub = await db.Subscriptions.SingleOrDefaultAsync(s => s.Id == payment.SubscriptionId, ct);
        var price = await db.Prices.AsNoTracking().SingleOrDefaultAsync(p => p.Id == payment.PlanPriceId, ct);
        if (sub is null || price is null) return PaymentResult.Unknown;

        var now = DateTime.UtcNow;
        // Süresi dolmadan yeniden alınan aynı paket, kalan günlerin üstüne eklenir.
        var paidUntil = ev.Recurring ? null : await db.Subscriptions.Where(s => s.UserId == sub.UserId && s.PlanId == sub.PlanId && s.Id != sub.Id
            && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.EndDate > now)
            .MaxAsync(s => (DateTime?)s.EndDate, ct);
        var subEvent = SubscriptionLifecycle.ApplyPaymentEvent(sub, payment, price, ev, now, paidUntil);
        db.PaymentTransactions.Add(new PaymentTransaction
        {
            PaymentId = payment.Id, Provider = ev.Provider, ExternalEventId = ev.ExternalEventId, EventType = ev.Kind.ToString(),
            Status = payment.Status, Amount = ev.Amount, Currency = ev.Currency, PayloadHash = payloadHash, OccurredAt = ev.OccurredAt
        });
        db.SubscriptionEvents.Add(subEvent);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return PaymentResult.Applied;
    }
}

/// <summary>Kaçan Shopier bildirimlerini tamamlar ve ödenmeden kalan ürünleri mağazadan kaldırır.</summary>
public sealed class ShopierSyncWorker(CareerDbContext db, ShopierPaymentProvider shopier, PaymentProcessor processor, SalesTerms terms,
    IConfiguration config, ILogger<ShopierSyncWorker> log)
{
    private static readonly TimeSpan CheckoutLifetime = TimeSpan.FromHours(48);

    [DisableConcurrentExecution(60)]
    [AutomaticRetry(Attempts = 0)]
    public async Task Run(CancellationToken ct)
    {
        if (!shopier.IsConfigured) return;
        await terms.SendPending(ct);
        var now = DateTime.UtcNow;
        var hasPending = await db.Payments.AnyAsync(p => p.Provider == ShopierPaymentProvider.ProviderCode && p.Status == PaymentStatus.Pending, ct);
        // Bekleyen ödeme yoksa yalnızca saatte bir, iadeleri yakalamak için bakılır.
        if (!hasPending && now.Minute >= 5) return;

        await Apply(await shopier.ReadOrdersSinceAsync(now.AddDays(hasPending ? -3 : -30), ct), ct);

        var stale = await db.Payments.Where(p => p.Provider == ShopierPaymentProvider.ProviderCode && p.Status == PaymentStatus.Pending
            && p.CreatedAt < now - CheckoutLifetime).OrderBy(p => p.CreatedAt).Take(20).ToListAsync(ct);
        foreach (var payment in stale)
        {
            await shopier.DeleteProductAsync(payment.ExternalPaymentId, ct);
            payment.Status = PaymentStatus.Cancelled; payment.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task RegisterWebhooks(CancellationToken ct)
    {
        var baseUrl = (config["Payments:Shopier:NotificationBaseUrl"] ?? config["RENDER_EXTERNAL_URL"])?.TrimEnd('/');
        if (!shopier.IsConfigured || string.IsNullOrWhiteSpace(baseUrl)) return;
        await shopier.EnsureWebhooksAsync(baseUrl + "/webhooks/payments/shopier", ct);
    }

    public async Task Apply(IEnumerable<VerifiedPaymentEvent> events, CancellationToken ct)
    {
        foreach (var ev in events)
        {
            try { await processor.Apply(ev, "", ct); }
            catch (InvalidOperationException e)
            {
                db.ChangeTracker.Clear();
                log.LogError("Shopier ödemesi uygulanamadı ({Event}): {Reason}", ev.ExternalEventId, e.Message);
            }
        }
        await terms.SendPending(ct);
    }
}
