using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

/// <summary>Max boşsa sınırsızdır.</summary>
public sealed record PlanLimit(bool Allowed, int? Max);

/// <summary>Üyenin etkin paketlerindeki sınırlar yönetim panelinden değiştirilir. Satış kapalıyken ücretsiz üyeliğin sınırları da sayılır, geniş olan geçerlidir.</summary>
public sealed class PlanLimits(CareerDbContext db, IConfiguration config)
{
    private static readonly TimeZoneInfo Turkey = FindTurkey();
    private static TimeZoneInfo FindTurkey() =>
        TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Istanbul", out var zone) || TimeZoneInfo.TryFindSystemTimeZoneById("Turkey Standard Time", out zone) ? zone : TimeZoneInfo.Utc;

    public static DateTime TurkeyNow() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Turkey);
    public static DateOnly Today() => DateOnly.FromDateTime(TurkeyNow());
    public static DateTime StartOfTodayUtc() => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(TurkeyNow().Date, DateTimeKind.Unspecified), Turkey);

    /// <param name="missingIsUnlimited">Özellik pakette tanımlı değilse sınırsız mı, kapalı mı sayılacağı.</param>
    public async Task<PlanLimit> Get(ClaimsPrincipal user, string feature, bool missingIsUnlimited, CancellationToken ct) =>
        user.IsInRole("Admin") ? new(true, null) : await Get(user.UserId(), feature, missingIsUnlimited, ct);

    public async Task<PlanLimit> Get(Guid user, string feature, bool missingIsUnlimited, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var quotas = await (from s in db.Subscriptions
            join f in db.Features on s.PlanId equals f.PlanId
            where s.UserId == user && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                && s.StartDate <= now && s.EndDate > now && f.Feature == feature
            select f.MonthlyQuota).ToListAsync(ct);
        if (SalesTerms.IsFree(config, feature)) quotas.Add(FreeMembership.Features[feature]);
        return quotas.Count == 0 ? new(missingIsUnlimited, null) : new(true, PlanCatalog.Widest(quotas));
    }

    /// <summary>Günlük sınırı uygular. Aynı gün yeniden açılan ilan hakkı azaltmaz. Sınır dolduysa yanıtı, dolmadıysa null döndürür.</summary>
    public async Task<IResult?> RecordView(ClaimsPrincipal principal, Guid jobId, CancellationToken ct)
    {
        var limit = await Get(principal, PlanCatalog.JobViews, missingIsUnlimited: true, ct);
        if (limit.Max is not int max) return null;
        var user = principal.UserId(); var day = Today();
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO ""JobViews"" (""UserId"", ""Day"", ""JobId"") SELECT {user}, {day}, {jobId}
            WHERE (SELECT count(*) FROM ""JobViews"" WHERE ""UserId"" = {user} AND ""Day"" = {day}) < {max} ON CONFLICT DO NOTHING", ct);
        return await db.JobViews.AnyAsync(v => v.UserId == user && v.Day == day && v.JobId == jobId, ct) ? null
            : Results.Problem($"Üyeliğinle günde en fazla {max} ilan açabilirsin. Yarın devam edebilirsin.", statusCode: 429);
    }
}
