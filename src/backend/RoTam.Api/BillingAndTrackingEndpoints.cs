using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public static class BillingAndTrackingEndpoints
{
    private static IResult Problem(int status, string message) => Results.Problem(message, statusCode: status);

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<JobReference?> ResolveJobReference(CareerDbContext db, JobKind kind, Guid jobId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (kind == JobKind.Private)
        {
            var exists = await (from j in db.Jobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.Id == jobId && j.IsActive && s.IsEnabled && (j.ApplicationDeadline == null || j.ApplicationDeadline > now)
                select j.Id).AnyAsync(ct);
            if (!exists) return null;
            var existing = await db.JobReferences.SingleOrDefaultAsync(r => r.PrivateJobId == jobId, ct);
            if (existing is not null) return existing;
            var created = new JobReference { Kind = JobKind.Private, PrivateJobId = jobId };
            db.JobReferences.Add(created);
            return created;
        }
        else
        {
            var exists = await (from j in db.PublicJobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.Id == jobId && j.IsActive && s.IsEnabled && j.ApplicationDeadline > now
                select j.Id).AnyAsync(ct);
            if (!exists) return null;
            var existing = await db.JobReferences.SingleOrDefaultAsync(r => r.PublicJobId == jobId, ct);
            if (existing is not null) return existing;
            var created = new JobReference { Kind = JobKind.Public, PublicJobId = jobId };
            db.JobReferences.Add(created);
            return created;
        }
    }

    public static void MapBillingAndTracking(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");

        api.MapGet("/features", (FeatureStatus status) => Results.Ok(new[]
        {
            new { code = "profile", name = "Kariyer profili", category = "Temel", description = "Kariyer profili oluşturma ve kaydetme" },
            new { code = "career_matching", name = "AI iş eşleştirme", category = "AI", description = "Hibrit beceri, deneyim ve anlamsal iş eşleştirme" },
            new { code = "cv_analysis", name = "CV analizi", category = "AI", description = "Şifreli CV saklama ve AI tabanlı profil çıkarımı" },
            new { code = "kpss_eligibility", name = "KPSS uygunluk analizi", category = "Kamu", description = "KPSS puan, öğrenim ve nitelik kodu uygunluk kontrolü" },
            new { code = "applications", name = "Başvuru takip sistemi", category = "Takip", description = "Başvuruları aşama ve notlarla takip etme" },
            new { code = "roadmap", name = "Kariyer yol haritası", category = "AI", description = "Eksik becerilere göre adım adım gelişim planı" },
            new { code = "ai_chat", name = "RoTam AI asistan", category = "AI", description = "Kişiselleştirilmiş yapay zekâ kariyer danışmanı" },
            new { code = "whatsapp", name = "WhatsApp asistanı", category = "İletişim", description = "Doğrulanmış WhatsApp üzerinden kariyer asistanı" },
            new { code = "notifications", name = "Yeni ilan bildirimleri", category = "İletişim", description = "Uyumlu özel ve kamu ilanları için akıllı bildirimler" },
            new { code = "interview", name = "Mülakat simülasyonu", category = "Premium AI", description = "Pozisyona özel mülakat soruları ve geri bildirim" },
            new { code = "advanced_filters", name = "Gelişmiş ilan filtreleme", category = "Keşif", description = "Çalışma modeli, maaş aralığı ve beceri bazlı gelişmiş arama" },
            new { code = "career_report", name = "Detaylı kariyer raporu", category = "Premium AI", description = "Profil, piyasa ve KPSS özet kariyer değerlendirme raporu" }
        }.Select(f => new { f.code, f.name, f.category, f.description, available = status.IsAvailable(f.code) })));

        var me = api.MapGroup("/me").RequireAuthorization();

        me.MapGet("/billing", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var payments = await (from p in db.Payments.AsNoTracking()
                join pp in db.Prices.AsNoTracking() on p.PlanPriceId equals pp.Id
                join pl in db.Plans.AsNoTracking() on pp.PlanId equals pl.Id
                where p.UserId == uid
                orderby p.CreatedAt descending
                select new
                {
                    p.Id, p.SubscriptionId, PlanName = pl.Name, pp.Period,
                    p.Provider, p.Amount, p.Currency, Status = p.Status.ToString(),
                    p.FailureReason, p.CreatedAt, p.UpdatedAt
                }).Take(50).ToListAsync(ct);

            var events = await (from e in db.SubscriptionEvents.AsNoTracking()
                join s in db.Subscriptions.AsNoTracking() on e.SubscriptionId equals s.Id
                where s.UserId == uid
                orderby e.OccurredAt descending
                select new { e.Id, e.SubscriptionId, e.EventType, e.Detail, e.OccurredAt })
                .Take(50).ToListAsync(ct);

            return Results.Ok(new { payments, events });
        });

        me.MapPost("/subscription/cancel", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var sub = await db.Subscriptions.Where(s => s.UserId == uid && s.Status == SubscriptionStatus.Active)
                .OrderByDescending(s => s.EndDate).FirstOrDefaultAsync(ct);
            if (sub is null) return Problem(404, "Aktif abonelik bulunamadı.");

            var ev = SubscriptionLifecycle.CancelAutoRenew(sub, DateTime.UtcNow);
            db.SubscriptionEvents.Add(ev);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { sub.Id, Status = sub.Status.ToString(), sub.EndDate, sub.AutoRenew });
        });

        api.MapPost("/billing/checkout", async (
            CheckoutRequest input,
            ClaimsPrincipal user,
            CareerDbContext db,
            UserManager<AppUser> users,
            IEnumerable<IPaymentProvider> providers,
            IConfiguration config,
            CancellationToken ct) =>
        {
            var provider = providers.FirstOrDefault(p => p.IsConfigured);
            if (provider is null)
                return Problem(503, "Ödeme sağlayıcısı henüz yapılandırılmadı.");

            var uid = user.UserId();
            var appUser = await users.FindByIdAsync(uid.ToString());
            if (appUser?.Email is null) return Results.Unauthorized();

            var price = await (from pp in db.Prices.AsNoTracking()
                join pl in db.Plans.AsNoTracking() on pp.PlanId equals pl.Id
                where pp.Id == input.PlanPriceId && pp.IsActive && pl.IsActive
                select new { Price = pp, Plan = pl }).SingleOrDefaultAsync(ct);
            if (price is null || price.Price.Amount <= 0)
                return Problem(400, "Geçerli ve fiyatlandırılmış bir üyelik paketi seçin.");

            var clientBase = config["Client:BaseUrl"]?.TrimEnd('/') ?? "";
            var returnUrl = !string.IsNullOrWhiteSpace(input.ReturnUrl)
                && Uri.TryCreate(input.ReturnUrl, UriKind.Absolute, out var retUri)
                && (retUri.Scheme == Uri.UriSchemeHttps || retUri.Host is "localhost" or "127.0.0.1")
                ? retUri.ToString()
                : (!string.IsNullOrWhiteSpace(clientBase) ? clientBase + "/panel/abonelik" : throw new InvalidOperationException("Client:BaseUrl eksik."));

            var now = DateTime.UtcNow;
            var sub = new Subscription
            {
                UserId = uid, PlanId = price.Plan.Id, Status = SubscriptionStatus.Pending,
                StartDate = now, EndDate = now, PaymentProvider = provider.Code, AutoRenew = false
            };
            var payment = new Payment
            {
                UserId = uid, SubscriptionId = sub.Id, PlanPriceId = price.Price.Id,
                Provider = provider.Code, ExternalPaymentId = "pending:" + Guid.NewGuid().ToString("N"),
                Amount = price.Price.Amount, Currency = price.Price.Currency, Status = PaymentStatus.Pending
            };

            CheckoutSession session;
            try
            {
                session = await provider.CreateCheckoutAsync(uid, appUser.Email, payment.Id,
                    price.Price.Amount, price.Price.Currency, price.Price.Period, price.Plan.Code, returnUrl, ct);
            }
            catch (PaymentProviderException ex)
            {
                return Problem(502, ex.Message);
            }

            payment.ExternalPaymentId = session.ExternalPaymentId;
            db.Subscriptions.Add(sub);
            db.Payments.Add(payment);
            db.SubscriptionEvents.Add(new SubscriptionEvent
            {
                SubscriptionId = sub.Id, EventType = "CheckoutInitiated",
                Detail = $"{price.Plan.Name} ({price.Price.Period}) için ödeme oturumu başlatıldı.", OccurredAt = now
            });
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { paymentId = payment.Id, provider = session.Provider, redirectUrl = session.RedirectUrl });
        }).RequireAuthorization().RequireRateLimiting("billing");

        api.MapPost("/billing/mobile/verify", async (
            StoreReceiptInput input,
            ClaimsPrincipal user,
            CareerDbContext db,
            IEnumerable<IStoreReceiptValidator> validators,
            CancellationToken ct) =>
        {
            var validator = validators.FirstOrDefault(v => string.Equals(v.Platform, input.Platform, StringComparison.OrdinalIgnoreCase));
            if (validator is null) return Problem(400, "Desteklenmeyen mağaza platformu.");
            if (!validator.IsConfigured) return Problem(503, "Mağaza abonelik doğrulaması henüz yapılandırılmadı.");
            if (input.PlanPriceId is null) return Problem(400, "Paket fiyat kimliği (PlanPriceId) gereklidir.");

            var price = await (from pp in db.Prices.AsNoTracking()
                join pl in db.Plans.AsNoTracking() on pp.PlanId equals pl.Id
                where pp.Id == input.PlanPriceId && pp.IsActive && pl.IsActive
                select new { Price = pp, Plan = pl }).SingleOrDefaultAsync(ct);
            if (price is null || price.Price.Amount <= 0) return Problem(400, "Geçerli paket fiyatı bulunamadı.");

            var verified = await validator.VerifyAsync(input, ct);
            var uid = user.UserId();
            var now = DateTime.UtcNow;

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (await db.PaymentTransactions.AnyAsync(t => t.Provider == verified.Provider && t.ExternalEventId == verified.ExternalEventId, ct))
            {
                await tx.CommitAsync(ct);
                return Results.Ok(new { status = "AlreadyProcessed", verified.ExternalEventId });
            }

            var sub = new Subscription
            {
                UserId = uid, PlanId = price.Plan.Id, Status = SubscriptionStatus.Pending,
                StartDate = now, EndDate = now, PaymentProvider = verified.Provider,
                ExternalSubscriptionId = verified.ExternalSubscriptionId
            };
            var payment = new Payment
            {
                UserId = uid, SubscriptionId = sub.Id, PlanPriceId = price.Price.Id,
                Provider = verified.Provider, ExternalPaymentId = verified.ExternalPaymentId,
                Amount = verified.Amount, Currency = verified.Currency, Status = PaymentStatus.Pending
            };
            var subEvent = SubscriptionLifecycle.ApplyPaymentEvent(sub, payment, price.Price, verified, now);
            db.Subscriptions.Add(sub);
            db.Payments.Add(payment);
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                PaymentId = payment.Id, Provider = verified.Provider, ExternalEventId = verified.ExternalEventId,
                EventType = verified.Kind.ToString(), Status = payment.Status, Amount = verified.Amount,
                Currency = verified.Currency, PayloadHash = SubscriptionLifecycle.PayloadHash(Encoding.UTF8.GetBytes(input.ReceiptData)),
                OccurredAt = verified.OccurredAt
            });
            db.SubscriptionEvents.Add(subEvent);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { subscriptionId = sub.Id, status = sub.Status.ToString(), sub.EndDate });
        }).RequireAuthorization().RequireRateLimiting("billing");

        app.MapPost("/webhooks/payments/{provider}", async (
            string provider,
            HttpRequest request,
            IEnumerable<IPaymentProvider> providers,
            CareerDbContext db,
            CancellationToken ct) =>
        {
            var adapter = providers.FirstOrDefault(p => string.Equals(p.Code, provider, StringComparison.OrdinalIgnoreCase));
            if (adapter is null) return Results.NotFound();
            if (!adapter.IsConfigured) return Problem(503, "Ödeme sağlayıcısı yapılandırılmadı.");

            const int maxBytes = 256 * 1024;
            if (request.ContentLength > maxBytes) return Results.StatusCode(413);
            using var ms = new MemoryStream();
            await request.Body.CopyToAsync(ms, ct);
            if (ms.Length > maxBytes) return Results.StatusCode(413);
            var body = ms.ToArray();

            var headers = request.Headers.ToDictionary(k => k.Key, v => v.Value.ToString(), StringComparer.OrdinalIgnoreCase);
            if (!adapter.VerifyWebhookSignature(body, headers)) return Results.StatusCode(403);

            VerifiedPaymentEvent ev;
            try { ev = adapter.ParseWebhook(body); }
            catch (JsonException) { return Results.BadRequest(); }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734215902::bigint)", ct);

            if (await db.PaymentTransactions.AnyAsync(t => t.Provider == adapter.Code && t.ExternalEventId == ev.ExternalEventId, ct))
            {
                await tx.CommitAsync(ct);
                return Results.Ok();
            }

            var payment = await db.Payments.SingleOrDefaultAsync(p =>
                p.Provider == adapter.Code && p.ExternalPaymentId == ev.ExternalPaymentId, ct);
            if (payment is null || payment.SubscriptionId is null)
            {
                await tx.CommitAsync(ct);
                return Results.NotFound();
            }

            var sub = await db.Subscriptions.SingleOrDefaultAsync(s => s.Id == payment.SubscriptionId, ct);
            var price = await db.Prices.AsNoTracking().SingleOrDefaultAsync(p => p.Id == payment.PlanPriceId, ct);
            if (sub is null || price is null)
            {
                await tx.CommitAsync(ct);
                return Results.NotFound();
            }

            SubscriptionEvent subEvent;
            try { subEvent = SubscriptionLifecycle.ApplyPaymentEvent(sub, payment, price, ev, DateTime.UtcNow); }
            catch (InvalidOperationException ex)
            {
                await tx.RollbackAsync(ct);
                return Problem(400, ex.Message);
            }

            db.PaymentTransactions.Add(new PaymentTransaction
            {
                PaymentId = payment.Id,
                Provider = adapter.Code,
                ExternalEventId = ev.ExternalEventId,
                EventType = ev.Kind.ToString(),
                Status = payment.Status,
                Amount = ev.Amount,
                Currency = ev.Currency,
                PayloadHash = SubscriptionLifecycle.PayloadHash(body),
                OccurredAt = ev.OccurredAt
            });
            db.SubscriptionEvents.Add(subEvent);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok();
        }).RequireRateLimiting("billing");

        // Kayıtlı ilanlar (aktif herhangi bir üye paketi ile erişilebilir)
        var saved = me.MapGroup("/saved-jobs").RequireAuthorization("ProfileAccess");
        saved.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var rows = await (from s in db.SavedJobs.AsNoTracking()
                join r in db.JobReferences.AsNoTracking() on s.JobReferenceId equals r.Id
                join pj in db.Jobs.AsNoTracking() on r.PrivateJobId equals pj.Id into pjJoin
                from pj in pjJoin.DefaultIfEmpty()
                join pub in db.PublicJobs.AsNoTracking() on r.PublicJobId equals pub.Id into pubJoin
                from pub in pubJoin.DefaultIfEmpty()
                where s.UserId == uid
                orderby s.CreatedAt descending
                select new
                {
                    s.Id,
                    Kind = r.Kind.ToString(),
                    JobId = r.Kind == JobKind.Private ? r.PrivateJobId : r.PublicJobId,
                    Title = r.Kind == JobKind.Private ? (pj != null ? pj.Title : "") : (pub != null ? pub.Title : ""),
                    Organization = r.Kind == JobKind.Private ? (pj != null ? pj.Company : "") : (pub != null ? pub.Institution : ""),
                    Location = r.Kind == JobKind.Private ? (pj != null ? pj.Location : "") : (pub != null ? pub.City : ""),
                    ApplicationDeadline = r.Kind == JobKind.Private ? (pj != null ? pj.ApplicationDeadline : null) : (pub != null ? (DateTime?)pub.ApplicationDeadline : null),
                    IsActive = r.Kind == JobKind.Private ? (pj != null && pj.IsActive) : (pub != null && pub.IsActive),
                    s.CreatedAt
                }).ToListAsync(ct);
            return Results.Ok(rows);
        });

        saved.MapPost("", async (SavedJobInput input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(input.Kind)) return Problem(400, "Geçersiz ilan türü.");
            var uid = user.UserId();
            var reference = await ResolveJobReference(db, input.Kind, input.JobId, ct);
            if (reference is null) return Problem(404, "İlan bulunamadı veya artık aktif değil.");
            if (await db.SavedJobs.AnyAsync(s => s.UserId == uid && s.JobReferenceId == reference.Id, ct))
                return Results.NoContent();
            var row = new SavedJob { UserId = uid, JobReferenceId = reference.Id };
            db.SavedJobs.Add(row);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/saved-jobs/" + row.Id, new { row.Id, row.CreatedAt });
        });

        saved.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var changed = await db.SavedJobs.Where(s => s.Id == id && s.UserId == user.UserId()).ExecuteDeleteAsync(ct);
            return changed == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Başvuru takip sistemi (applications özelliği gerekli)
        var apps = me.MapGroup("/applications").RequireAuthorization("Applications");
        apps.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var rows = await (from a in db.Applications.AsNoTracking()
                join r in db.JobReferences.AsNoTracking() on a.JobReferenceId equals r.Id
                join pj in db.Jobs.AsNoTracking() on r.PrivateJobId equals pj.Id into pjJoin
                from pj in pjJoin.DefaultIfEmpty()
                join pub in db.PublicJobs.AsNoTracking() on r.PublicJobId equals pub.Id into pubJoin
                from pub in pubJoin.DefaultIfEmpty()
                where a.UserId == uid
                orderby a.UpdatedAt descending
                select new
                {
                    a.Id,
                    Kind = r.Kind.ToString(),
                    JobId = r.Kind == JobKind.Private ? r.PrivateJobId : r.PublicJobId,
                    Title = r.Kind == JobKind.Private ? (pj != null ? pj.Title : "") : (pub != null ? pub.Title : ""),
                    Organization = r.Kind == JobKind.Private ? (pj != null ? pj.Company : "") : (pub != null ? pub.Institution : ""),
                    Status = a.Status.ToString(),
                    a.Notes,
                    a.AppliedAt,
                    a.UpdatedAt
                }).ToListAsync(ct);
            return Results.Ok(rows);
        });

        apps.MapPost("", async (ApplicationCreateInput input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(input.Kind) || !Enum.IsDefined(input.Status) || input.Notes?.Length > 2000)
                return Problem(400, "Başvuru bilgilerini kontrol edin.");
            var uid = user.UserId();
            var reference = await ResolveJobReference(db, input.Kind, input.JobId, ct);
            if (reference is null) return Problem(404, "İlan bulunamadı veya artık aktif değil.");
            if (await db.Applications.AnyAsync(a => a.UserId == uid && a.JobReferenceId == reference.Id, ct))
                return Problem(409, "Bu ilan için zaten bir başvuru kaydın bulunuyor.");

            var now = DateTime.UtcNow;
            var item = new JobApplication
            {
                UserId = uid, JobReferenceId = reference.Id, Status = input.Status,
                Notes = input.Notes?.Trim(),
                AppliedAt = input.Status == ApplicationStatus.Applied ? now : null,
                UpdatedAt = now
            };
            db.Applications.Add(item);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/applications/" + item.Id,
                new { item.Id, Status = item.Status.ToString(), item.Notes, item.AppliedAt, item.UpdatedAt });
        });

        apps.MapPatch("/{id:guid}", async (Guid id, ApplicationUpdateInput input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(input.Status) || input.Notes?.Length > 2000)
                return Problem(400, "Başvuru durumu veya not geçersiz.");
            var item = await db.Applications.SingleOrDefaultAsync(a => a.Id == id && a.UserId == user.UserId(), ct);
            if (item is null) return Results.NotFound();
            var now = DateTime.UtcNow;
            if (item.AppliedAt is null && input.Status == ApplicationStatus.Applied) item.AppliedAt = now;
            item.Status = input.Status;
            item.Notes = input.Notes?.Trim();
            item.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { item.Id, Status = item.Status.ToString(), item.Notes, item.AppliedAt, item.UpdatedAt });
        });

        apps.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var changed = await db.Applications.Where(a => a.Id == id && a.UserId == user.UserId()).ExecuteDeleteAsync(ct);
            return changed == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Mobil push cihaz kaydı (Flutter PushService ile uyumlu)
        me.MapPost("/push-devices", async (PushDeviceInput input, ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            if (string.IsNullOrWhiteSpace(input.Token) || input.Token.Length > 4096)
                return Problem(400, "Geçersiz cihaz belirteci.");
            if (!Enum.TryParse<PushPlatform>(input.Platform, true, out var platform))
                return Problem(400, "Geçersiz cihaz platformu.");
            var uid = user.UserId();
            var hash = HashToken(input.Token.Trim());
            var existing = await db.PushDevices.SingleOrDefaultAsync(d => d.TokenHash == hash, ct);
            if (existing is null)
            {
                existing = new PushDevice
                {
                    UserId = uid, Platform = platform, TokenHash = hash,
                    EncryptedToken = box.SealText(input.Token.Trim(), $"push:{uid}"), UpdatedAt = DateTime.UtcNow
                };
                db.PushDevices.Add(existing);
            }
            else
            {
                existing.UserId = uid;
                existing.Platform = platform;
                existing.EncryptedToken = box.SealText(input.Token.Trim(), $"push:{uid}");
                existing.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        me.MapDelete("/push-devices/current", async (HttpRequest request, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            string? token = null;
            if (request.ContentLength is > 0 and < 8192)
            {
                var body = await request.ReadFromJsonAsync<Dictionary<string, string>>(ct);
                body?.TryGetValue("token", out token);
            }
            if (string.IsNullOrWhiteSpace(token)) return Results.BadRequest();
            var hash = HashToken(token.Trim());
            await db.PushDevices.Where(d => d.UserId == user.UserId() && d.TokenHash == hash).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
    }
}
