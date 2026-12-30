using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

/// <summary>Satıcı bilgisini ayardan okur, sözleşmeyi siparişe göre hazırlar ve ödeme sonrası alıcıya gönderir.</summary>
public sealed class SalesTerms(CareerDbContext db, IConfiguration config, FeatureStatus status, VerificationMailer mail, ILogger<SalesTerms> log)
{
    public const string Accepted = "ContractAccepted", Sent = "ContractSent";

    public SellerInfo Seller => ReadSeller(config);

    private static SellerInfo ReadSeller(IConfiguration config)
    {
        string Read(string key) => config["Legal:Seller:" + key]?.Trim() ?? "";
        return new(Read("Name"), Read("TaxId"), Read("TaxOffice"), Read("Address"), Read("Phone"), Read("Email"));
    }

    public async Task<IReadOnlyList<SalesDocument>?> ForPrice(Guid priceId, string? buyerEmail, CancellationToken ct)
    {
        var row = await (from pp in db.Prices.AsNoTracking()
            join pl in db.Plans.AsNoTracking() on pp.PlanId equals pl.Id
            where pp.Id == priceId && pp.IsActive && pl.IsActive
            select new { pl.Id, pl.Name, pp.Period, pp.Amount, pp.Currency }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var features = await db.Features.AsNoTracking().Where(f => f.PlanId == row.Id).ToListAsync(ct);
        string Name(PlanFeature f)
        {
            var info = PlanCatalog.All.FirstOrDefault(x => x.Code == f.Feature);
            var unit = info?.Unit switch { LimitUnit.Daily => "günde ", LimitUnit.Monthly => "ayda ", LimitUnit.Total => "en çok ", _ => "" };
            return (info?.Name ?? f.Feature) + (f.MonthlyQuota is { } q && unit.Length > 0 ? $" ({unit}{q})" : "");
        }
        return SalesDocuments.Build(Seller, new(row.Name, row.Period, row.Amount, row.Currency, buyerEmail,
            features.Where(f => status.IsAvailable(f.Feature)).Select(Name).ToList(),
            features.Where(f => !status.IsAvailable(f.Feature)).Select(Name).ToList()));
    }

    /// <summary>Satış ayrıca açılmadıkça satıcı bilgileri kayıtlı olsa bile hiçbir yerde gösterilmez ve ödeme alınmaz.</summary>
    public bool IsOpen => Open(config);
    public static bool Open(IConfiguration config) => config.GetValue("Legal:SalesOpen", false) && ReadSeller(config).IsComplete;

    /// <summary>Satış kapalıyken site ücretsizdir: kayıtlı her üye <see cref="FreeMembership"/> özelliklerini kullanır.</summary>
    public static bool IsFree(IConfiguration config, string feature) => !Open(config) && FreeMembership.Features.ContainsKey(feature);

    /// <summary>Onaylanan metni olduğu gibi saklar; ispat ve alıcıya gönderim bu kayıttan yapılır.</summary>
    public static SubscriptionEvent Record(Guid subscriptionId, IReadOnlyList<SalesDocument> documents, DateTime now) => new()
    {
        SubscriptionId = subscriptionId, EventType = Accepted, OccurredAt = now,
        Detail = $"Sürüm {SalesDocuments.Version}, onay zamanı {now:yyyy-MM-dd HH:mm:ss} UTC\n\n{SalesDocuments.PlainText(documents)}"
    };

    /// <summary>Ödemesi doğrulanan siparişlerin sözleşmesini bir kez gönderir; gönderilemeyen sonraki turda yeniden denenir.</summary>
    public async Task SendPending(CancellationToken ct)
    {
        if (!mail.Configured) return;
        var since = DateTime.UtcNow.AddDays(-7);
        var rows = await (from p in db.Payments.AsNoTracking()
            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
            where p.Status == PaymentStatus.Succeeded && p.UpdatedAt > since && u.EmailConfirmed
                && db.SubscriptionEvents.Any(e => e.SubscriptionId == p.SubscriptionId && e.EventType == Accepted)
                && !db.SubscriptionEvents.Any(e => e.SubscriptionId == p.SubscriptionId && e.EventType == Sent)
            orderby p.UpdatedAt
            select new { SubscriptionId = p.SubscriptionId!.Value, u.Email }).Take(20).ToListAsync(ct);
        foreach (var row in rows)
        {
            var text = await db.SubscriptionEvents.AsNoTracking().Where(e => e.SubscriptionId == row.SubscriptionId && e.EventType == Accepted)
                .OrderByDescending(e => e.OccurredAt).Select(e => e.Detail).FirstAsync(ct);
            try
            {
                await mail.SendText(row.Email!, "RoTam Kariyer üyelik sözleşmen",
                    "Ödemen doğrulandı ve üyeliğin açıldı. Onayladığın ön bilgilendirme formu ve mesafeli satış sözleşmesi aşağıdadır.\n\n" + text);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError("Üyelik sözleşmesi gönderilemedi ({Subscription}): {Reason}", row.SubscriptionId, e.Message);
                continue;
            }
            db.SubscriptionEvents.Add(new SubscriptionEvent { SubscriptionId = row.SubscriptionId, EventType = Sent, Detail = "Sözleşme üyelik e-postasına gönderildi." });
            await db.SaveChangesAsync(ct);
        }
    }

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/legal/seller", (SalesTerms terms) =>
        {
            var seller = terms.Seller;
            return Results.Ok(new { complete = terms.IsOpen, seller = terms.IsOpen ? new { seller.Name, seller.Email } : null });
        });
        api.MapGet("/legal/sales-contract", async (Guid? planPriceId, ClaimsPrincipal user, HttpContext http, SalesTerms terms, CareerDbContext db, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            // Siparişli metin satıcının kişisel bilgilerini içerir; yalnızca giriş yapmış üye görür.
            if (planPriceId is not null && user.Identity?.IsAuthenticated != true) return Results.Unauthorized();
            var seller = terms.Seller;
            if (!terms.IsOpen) return Results.Ok(new { complete = false, version = SalesDocuments.Version, documents = Array.Empty<SalesDocument>() });
            IReadOnlyList<SalesDocument>? documents;
            if (planPriceId is { } price)
            {
                var uid = user.UserId();
                var email = await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.Email).SingleOrDefaultAsync(ct);
                documents = await terms.ForPrice(price, email, ct);
                if (documents is null) return Results.NotFound();
            }
            else documents = SalesDocuments.Build(seller, null);
            return Results.Ok(new { complete = true, version = SalesDocuments.Version, documents });
        });
    }
}
