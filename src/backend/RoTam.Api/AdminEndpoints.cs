using System.Security.Claims;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record LockUserInput(bool Locked);
public sealed record AdminRoleInput(bool IsAdmin);
public sealed record GrantMembershipInput(Guid PlanId, int Days);
public sealed record PlanPriceCreateInput(string Period, decimal Amount, string Currency, bool IsActive);
public sealed record PlanPriceUpdateInput(decimal Amount, string Currency, bool IsActive);
public sealed record PlanFeatureItem(string Feature, int? MonthlyQuota);
public sealed record PlanFeaturesUpdateInput(PlanFeatureItem[] Features);
public sealed record ActiveToggleInput(bool IsActive);
public sealed record AiConfigUpdateInput(int MonthlyRequestLimit);
public sealed record AdminNotificationInput(Guid? UserId, string Title, string Body);

public static class AdminEndpoints
{
    private static IResult Problem(int status, string message) => Results.Problem(message, statusCode: status);

    private static void AddAudit(CareerDbContext db, ClaimsPrincipal actor, string action, string targetType, string targetId, string summary) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actor.UserId(),
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Summary = summary[..Math.Min(summary.Length, 500)]
        });

    public static void MapAdminPanel(this WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization(p => p.RequireRole("Admin"));

        admin.MapGet("/dashboard", async (CareerDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            return Results.Ok(new
            {
                users = await db.Users.Existing().CountAsync(ct),
                activeSubscriptions = await db.Subscriptions.CountAsync(s =>
                    (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.StartDate <= now && s.EndDate > now, ct),
                activePrivateJobs = await db.Jobs.CountAsync(j => j.IsActive, ct),
                activePublicJobs = await db.PublicJobs.CountAsync(j => j.IsActive, ct),
                enabledSources = await db.JobSources.CountAsync(s => s.IsEnabled, ct),
                aiRequestsThisMonth = await db.AiUsageLogs.CountAsync(l => l.CreatedAt >= monthStart, ct),
                failedPayments = await db.Payments.CountAsync(p => p.Status == PaymentStatus.Failed, ct),
                uncertainWhatsApp = await db.WhatsAppMessages.CountAsync(m => m.Status == InboxStatus.Uncertain, ct)
            });
        });

        admin.MapGet("/users", async (CareerDbContext db, UserManager<AppUser> users, ClaimsPrincipal actor, string? q, int? page, CancellationToken ct) =>
        {
            var p = Math.Max(1, page ?? 1);
            var query = db.Users.AsNoTracking().Existing();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToUpperInvariant();
                query = query.Where(u => u.NormalizedEmail != null && u.NormalizedEmail.Contains(term));
            }
            var total = await query.CountAsync(ct);
            var raw = await query.OrderBy(u => u.Email).Skip((p - 1) * 20).Take(20).ToListAsync(ct);
            var ids = raw.Select(u => u.Id).ToArray();
            var activeSubs = await db.Subscriptions.AsNoTracking()
                .Where(s => ids.Contains(s.UserId) && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.EndDate > DateTime.UtcNow)
                .Join(db.Plans, s => s.PlanId, p => p.Id, (s, p) => new { s.UserId, plan = p.Name, s.EndDate, isManual = s.PaymentProvider == ManualMembership.Provider })
                .OrderByDescending(s => s.EndDate)
                .ToListAsync(ct);
            var adminIds = (await users.GetUsersInRoleAsync("Admin")).Select(u => u.Id).ToHashSet();

            var rows = raw.Select(u => new
            {
                u.Id, u.Email, u.EmailConfirmed,
                isSelf = u.Id == actor.UserId(),
                locked = u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow,
                isAdmin = adminIds.Contains(u.Id),
                memberships = activeSubs.Where(s => s.UserId == u.Id).Select(s => new { s.plan, s.EndDate, s.isManual })
            }).ToList();
            return Results.Ok(new { items = rows, total, page = p, size = 20 });
        });

        admin.MapPost("/users/{id:guid}/admin-role", async (Guid id, AdminRoleInput input, ClaimsPrincipal actor, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, CareerDbContext db, CancellationToken ct) =>
        {
            if (id == actor.UserId() && !input.IsAdmin) return Problem(400, "Kendi yönetici yetkinizi kaldıramazsınız.");
            var target = await users.FindByIdAsync(id.ToString());
            if (target is null) return Results.NotFound();
            if (!await users.IsEmailConfirmedAsync(target)) return Problem(400, "Yalnızca e-postası doğrulanmış kullanıcılara yönetici rolü verilebilir.");
            if (!await roles.RoleExistsAsync("Admin")) await roles.CreateAsync(new IdentityRole<Guid>("Admin"));
            if (input.IsAdmin && !await users.IsInRoleAsync(target, "Admin")) await users.AddToRoleAsync(target, "Admin");
            if (!input.IsAdmin && await users.IsInRoleAsync(target, "Admin")) await users.RemoveFromRoleAsync(target, "Admin");
            AddAudit(db, actor, input.IsAdmin ? "AdminRoleGranted" : "AdminRoleRevoked", "User", id.ToString(), $"Yönetici rolü {(input.IsAdmin ? "verildi" : "kaldırıldı")}.");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapPost("/users/{id:guid}/membership", async (Guid id, GrantMembershipInput input, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            if (!ManualMembership.IsValidDuration(input.Days)) return Problem(400, "Süre 30, 90 veya 365 gün olmalı.");
            var confirmed = await db.Users.Where(u => u.Id == id).Select(u => (bool?)u.EmailConfirmed).SingleOrDefaultAsync(ct);
            if (confirmed is null) return Results.NotFound();
            if (confirmed == false) return Problem(400, "Yalnızca e-postası doğrulanmış kullanıcılara üyelik verilebilir.");
            var plan = await db.Plans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == input.PlanId && p.IsActive, ct);
            if (plan is null) return Problem(400, "Etkin bir paket seçin.");
            var now = DateTime.UtcNow;
            var current = await db.Subscriptions.Where(s => s.UserId == id && s.PlanId == plan.Id && s.PaymentProvider == ManualMembership.Provider
                && s.Status == SubscriptionStatus.Active && s.EndDate > now).OrderByDescending(s => s.EndDate).FirstOrDefaultAsync(ct);
            var granted = ManualMembership.Grant(current, id, plan.Id, input.Days, now);
            if (granted != current) db.Subscriptions.Add(granted);
            var summary = $"{plan.Name} üyeliği {input.Days} gün {(granted == current ? "uzatıldı" : "verildi")}. Bitiş {granted.EndDate:yyyy-MM-dd}.";
            db.SubscriptionEvents.Add(new SubscriptionEvent { SubscriptionId = granted.Id, EventType = "ManualGrant", Detail = summary, OccurredAt = now });
            AddAudit(db, actor, "MembershipGranted", "User", id.ToString(), summary);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Yalnızca elle verilen üyeliği bitirir; ödeme sağlayıcısından gelen aboneliğe dokunmaz.
        admin.MapDelete("/users/{id:guid}/membership", async (Guid id, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var subs = await db.Subscriptions.Where(s => s.UserId == id && s.PaymentProvider == ManualMembership.Provider
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.EndDate > now).ToListAsync(ct);
            if (subs.Count == 0) return Results.NotFound();
            foreach (var s in subs)
            {
                s.Status = SubscriptionStatus.Expired; s.EndDate = now;
                db.SubscriptionEvents.Add(new SubscriptionEvent { SubscriptionId = s.Id, EventType = "ManualRevoke", Detail = "Üyelik yönetici tarafından bitirildi.", OccurredAt = now });
            }
            AddAudit(db, actor, "MembershipRevoked", "User", id.ToString(), "Elle verilen üyelik bitirildi.");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapPost("/sources/sync-all", async (CareerDbContext db, Hangfire.IBackgroundJobClient jobs, IConfiguration config, JobHubClient hub, CancellationToken ct) =>
        {
            if (!config.GetValue("Jobs:Enabled", true)) return Problem(503, "Arka plan işleyicisi etkin değil.");
            var sources = await db.JobSources.AsNoTracking()
                .Where(s => s.IsEnabled && s.Mode == JobSourceMode.AuthorizedApi)
                .Select(s => new { s.Id, s.Code, s.HubManaged }).ToListAsync(ct);
            var queued = 0;
            foreach (var source in sources)
            {
                if (source.HubManaged && hub.IsConfigured)
                {
                    // Zaten çalışan veya o an eşitlenemeyen kaynak diğerlerini durdurmaz.
                    try { await hub.Execute(HttpMethod.Post, $"/sources/{source.Code}/sync", null, ct); }
                    catch (JobHubException e) when (e.Status == 409) { continue; }
                }
                else jobs.Enqueue<JobSyncWorker>(w => w.Run(source.Id, CancellationToken.None));
                queued++;
            }
            return Results.Accepted(value: new { queued });
        });

        admin.MapPost("/users/{id:guid}/lockout", async (Guid id, LockUserInput input, ClaimsPrincipal actor, UserManager<AppUser> users, CareerDbContext db, CancellationToken ct) =>
        {
            if (id == actor.UserId()) return Problem(400, "Kendi yönetici hesabınızı kilitleyemezsiniz.");
            var target = await users.FindByIdAsync(id.ToString());
            if (target is null) return Results.NotFound();
            target.LockoutEnabled = true;
            target.LockoutEnd = input.Locked ? DateTimeOffset.UtcNow.AddYears(10) : null;
            await users.UpdateAsync(target);
            if (input.Locked)
                await db.RefreshSessions.Where(s => s.UserId == id && s.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            AddAudit(db, actor, input.Locked ? "UserLocked" : "UserUnlocked", "User", id.ToString(), $"Kullanıcı kilidi {(input.Locked ? "kondu" : "kaldırıldı")}.");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/plans", async (CareerDbContext db, CancellationToken ct) =>
            await db.Plans.AsNoTracking().Include(p => p.Prices).Include(p => p.Features).OrderBy(p => p.Code).ToListAsync(ct));

        admin.MapPost("/plans/{planId:guid}/prices", async (Guid planId, PlanPriceCreateInput input, ClaimsPrincipal actor, CareerDbContext db, IDistributedCache cache, CancellationToken ct) =>
        {
            if (input.Period is not ("monthly" or "yearly" or "one_time") || input.Amount <= 0 || string.IsNullOrWhiteSpace(input.Currency) || input.Currency.Length > 10)
                return Problem(400, "Dönem (monthly/yearly/one_time), pozitif tutar ve para birimi girin.");
            if (!await db.Plans.AnyAsync(p => p.Id == planId, ct)) return Results.NotFound();
            if (await db.Prices.AnyAsync(p => p.PlanId == planId && p.Period == input.Period, ct))
                return Problem(409, "Bu plan ve dönem için fiyat zaten tanımlı.");
            var price = new PlanPrice
            {
                PlanId = planId, Period = input.Period, Amount = input.Amount,
                Currency = input.Currency.Trim().ToUpperInvariant(), IsActive = input.IsActive
            };
            db.Prices.Add(price);
            AddAudit(db, actor, "PlanPriceCreated", "Plan", planId.ToString(), $"{input.Period} fiyatı {input.Amount} {price.Currency} olarak eklendi.");
            await db.SaveChangesAsync(ct);
            await cache.RemoveAsync("public:plans", ct);
            return Results.Created("/api/v1/admin/plans", price);
        });

        admin.MapPut("/prices/{priceId:guid}", async (Guid priceId, PlanPriceUpdateInput input, ClaimsPrincipal actor, CareerDbContext db, IDistributedCache cache, CancellationToken ct) =>
        {
            if (input.Amount <= 0 || string.IsNullOrWhiteSpace(input.Currency) || input.Currency.Length > 10)
                return Problem(400, "Geçerli tutar ve para birimi girin.");
            var price = await db.Prices.SingleOrDefaultAsync(p => p.Id == priceId, ct);
            if (price is null) return Results.NotFound();
            price.Amount = input.Amount;
            price.Currency = input.Currency.Trim().ToUpperInvariant();
            price.IsActive = input.IsActive;
            AddAudit(db, actor, "PlanPriceUpdated", "PlanPrice", priceId.ToString(), $"Fiyat {price.Amount} {price.Currency} (aktif={price.IsActive}) olarak güncellendi.");
            await db.SaveChangesAsync(ct);
            await cache.RemoveAsync("public:plans", ct);
            return Results.Ok(price);
        });

        admin.MapPut("/plans/{planId:guid}/features", async (Guid planId, PlanFeaturesUpdateInput input, ClaimsPrincipal actor, CareerDbContext db, IDistributedCache cache, CancellationToken ct) =>
        {
            if (!await db.Plans.AnyAsync(p => p.Id == planId, ct)) return Results.NotFound();
            if (input.Features.Any(f => string.IsNullOrWhiteSpace(f.Feature) || f.MonthlyQuota < 0))
                return Problem(400, "Özellik adı ve kota değerlerini kontrol edin.");
            if (input.Features.FirstOrDefault(f => PlanCatalog.All.All(c => c.Code != f.Feature.Trim())) is { } unknown)
                return Problem(400, $"Tanınmayan özellik: {unknown.Feature}");
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Features.Where(f => f.PlanId == planId).ExecuteDeleteAsync(ct);
            foreach (var item in input.Features.DistinctBy(f => f.Feature.Trim()))
                db.Features.Add(new PlanFeature { PlanId = planId, Feature = item.Feature.Trim(), MonthlyQuota = item.MonthlyQuota });
            AddAudit(db, actor, "PlanFeaturesUpdated", "Plan", planId.ToString(), $"Plan özellikleri güncellendi ({input.Features.Length} özellik).");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await cache.RemoveAsync("public:plans", ct);
            return Results.NoContent();
        });

        admin.MapGet("/subscriptions", async (CareerDbContext db, int? page, CancellationToken ct) =>
        {
            var p = Math.Max(1, page ?? 1);
            var items = await (from s in db.Subscriptions.AsNoTracking()
                join pl in db.Plans.AsNoTracking() on s.PlanId equals pl.Id
                join u in db.Users.AsNoTracking() on s.UserId equals u.Id
                orderby s.CreatedAt descending
                select new
                {
                    s.Id, u.Email, PlanName = pl.Name, Status = s.Status.ToString(),
                    s.PaymentProvider, s.StartDate, s.EndDate, s.AutoRenew, s.CreatedAt
                }).Skip((p - 1) * 20).Take(20).ToListAsync(ct);
            return Results.Ok(items);
        });

        admin.MapGet("/jobs", async (CareerDbContext db, int? page, CancellationToken ct) =>
        {
            var p = Math.Max(1, page ?? 1);
            return Results.Ok(await db.Jobs.AsNoTracking().Where(j => !j.IsDeleted && j.MergedIntoId == null).OrderByDescending(j => j.PublishedAt).Skip((p - 1) * 20).Take(20)
                .Select(j => new { j.Id, j.Title, j.Company, j.Location, j.IsActive, j.ApplicationDeadline, j.LastVerifiedAt }).ToListAsync(ct));
        });

        admin.MapPatch("/jobs/{id:guid}/active", async (Guid id, ActiveToggleInput input, ClaimsPrincipal actor, CareerDbContext db, JobHubClient hub, CancellationToken ct) =>
        {
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && !j.IsDeleted && j.MergedIntoId == null, ct);
            if (job is null) return Results.NotFound();
            await AdminJobEndpoints.SetVisible(db, hub, job, input.IsActive, ct);
            AddAudit(db, actor, "JobActiveToggled", "JobListing", id.ToString(), $"Özel ilan aktiflik={input.IsActive}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/public-jobs", async (CareerDbContext db, int? page, CancellationToken ct) =>
        {
            var p = Math.Max(1, page ?? 1);
            return Results.Ok(await db.PublicJobs.AsNoTracking().OrderByDescending(j => j.StartDate).Skip((p - 1) * 20).Take(20)
                .Select(j => new { j.Id, j.Title, j.Institution, j.City, j.ScoreType, j.IsActive, j.ApplicationDeadline, j.LastVerifiedAt }).ToListAsync(ct));
        });

        admin.MapPatch("/public-jobs/{id:guid}/active", async (Guid id, ActiveToggleInput input, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            var changed = await db.PublicJobs.Where(j => j.Id == id).ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, input.IsActive).SetProperty(j => j.IsHidden, !input.IsActive), ct);
            if (changed == 0) return Results.NotFound();
            AddAudit(db, actor, "PublicJobActiveToggled", "PublicJobAnnouncement", id.ToString(), $"Kamu ilanı aktiflik={input.IsActive}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/ai-config", async (IAiProvider provider, IConfiguration config, CareerDbContext db, CancellationToken ct) =>
        {
            var dbLimit = await db.SystemConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Key == "Ai:MonthlyRequestLimit", ct);
            return Results.Ok(new
            {
                providerId = provider.Id,
                providerName = provider.DisplayName,
                configured = provider.IsConfigured,
                model = string.IsNullOrWhiteSpace(config["Ai:Model"]) ? null : config["Ai:Model"],
                embeddingModel = string.IsNullOrWhiteSpace(provider.EmbeddingModel) ? null : provider.EmbeddingModel,
                monthlyRequestLimit = dbLimit is not null && int.TryParse(dbLimit.Value, out var v)
                    ? v : config.GetValue("Ai:MonthlyRequestLimit", 200)
            });
        });

        admin.MapPut("/ai-config", async (AiConfigUpdateInput input, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            if (input.MonthlyRequestLimit is < 1 or > 10000) return Problem(400, "Aylık üst sınır 1–10000 arasında olmalıdır.");
            var entry = await db.SystemConfigs.SingleOrDefaultAsync(c => c.Key == "Ai:MonthlyRequestLimit", ct);
            if (entry is null) { entry = new SystemConfigEntry { Key = "Ai:MonthlyRequestLimit" }; db.SystemConfigs.Add(entry); }
            entry.Value = input.MonthlyRequestLimit.ToString();
            entry.UpdatedAt = DateTime.UtcNow;
            entry.UpdatedBy = actor.UserId();
            AddAudit(db, actor, "AiConfigUpdated", "SystemConfig", "Ai:MonthlyRequestLimit", $"Aylık üst sınır {input.MonthlyRequestLimit} yapıldı.");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/usage", async (CareerDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var byFeature = await db.AiUsageLogs.AsNoTracking()
                .Where(l => l.CreatedAt >= monthStart)
                .GroupBy(l => new { l.Feature, l.Status })
                .Select(g => new { g.Key.Feature, g.Key.Status, count = g.Count() })
                .ToListAsync(ct);
            return Results.Ok(new { period = now.ToString("yyyy-MM"), byFeature });
        });

        admin.MapGet("/audit-logs", async (CareerDbContext db, int? page, CancellationToken ct) =>
        {
            var p = Math.Max(1, page ?? 1);
            return Results.Ok(await db.AuditLogs.AsNoTracking().OrderByDescending(l => l.CreatedAt).Skip((p - 1) * 30).Take(30).ToListAsync(ct));
        });

        admin.MapGet("/system-logs", async (CareerDbContext db, CancellationToken ct) =>
        {
            var failedAi = await db.AiUsageLogs.AsNoTracking().Where(l => l.Status == "Failed").OrderByDescending(l => l.CreatedAt).Take(20)
                .Select(l => new { category = "AI", l.Id, detail = l.Operation + " (" + l.Feature + ")", createdAt = l.CreatedAt }).ToListAsync(ct);
            var failedSources = await db.JobSources.AsNoTracking().Where(s => s.LastSyncStatus == "Failed" || s.LastSyncStatus == "ProviderNotConfigured")
                .Select(s => new { category = "Kaynak", s.Id, detail = s.Name + ": " + s.LastSyncStatus, createdAt = s.LastSyncAt ?? DateTime.UtcNow }).ToListAsync(ct);
            var failedPayments = await db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Failed).OrderByDescending(p => p.UpdatedAt).Take(20)
                .Select(p => new { category = "Ödeme", p.Id, detail = p.Provider + ": " + (p.FailureReason ?? "Başarısız"), createdAt = p.UpdatedAt }).ToListAsync(ct);
            return Results.Ok(failedAi.Concat(failedSources).Concat(failedPayments).OrderByDescending(x => x.createdAt).Take(50));
        });

        admin.MapPost("/notifications", async (AdminNotificationInput input, ClaimsPrincipal actor, CareerDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 150 || string.IsNullOrWhiteSpace(input.Body) || input.Body.Length > 500)
                return Problem(400, "Başlık (<=150) ve mesaj (<=500) zorunludur.");
            var now = DateTime.UtcNow;
            var refId = Guid.NewGuid();
            if (input.UserId is Guid targetId)
            {
                if (!await db.Users.AnyAsync(u => u.Id == targetId, ct)) return Results.NotFound();
                db.Notifications.Add(new UserNotification
                {
                    UserId = targetId, Kind = "system", ReferenceId = refId,
                    Title = input.Title.Trim(), Body = input.Body.Trim(), CreatedAt = now
                });
                AddAudit(db, actor, "NotificationSent", "User", targetId.ToString(), $"Tekil bildirim: {input.Title.Trim()}");
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { sent = 1 });
            }
            // Satış kapalıyken doğrulanmış her hesap üyedir.
            var recipients = SalesTerms.Open(config)
                ? db.Subscriptions.AsNoTracking().Where(s => (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled) && s.StartDate <= now && s.EndDate > now).Select(s => s.UserId)
                : db.Users.AsNoTracking().Where(u => u.EmailConfirmed).Select(u => u.Id);
            var userIds = await recipients.Distinct().Take(1000).ToListAsync(ct);
            foreach (var uid in userIds)
                db.Notifications.Add(new UserNotification
                {
                    UserId = uid, Kind = "system", ReferenceId = refId,
                    Title = input.Title.Trim(), Body = input.Body.Trim(), CreatedAt = now
                });
            AddAudit(db, actor, "BroadcastNotificationSent", "System", refId.ToString(), $"Toplu bildirim ({userIds.Count} kullanıcı): {input.Title.Trim()}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { sent = userIds.Count });
        });
    }
}
