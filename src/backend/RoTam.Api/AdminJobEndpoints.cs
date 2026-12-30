using System.Security.Claims;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record JobCategoryInput(string? Category);

/// <summary>Yönetim panelindeki "İş İlanları Yönetimi" bölümü. Servise ait işlemler imzalı istekle iletilir, anahtar tarayıcıya gitmez.</summary>
public static class AdminJobEndpoints
{
    private static IResult Problem(int status, string message) => Results.Problem(message, statusCode: status);

    private static async Task Audit(CareerDbContext db, ClaimsPrincipal actor, string action, string type, string id, string summary, CancellationToken ct)
    {
        db.AuditLogs.Add(new AuditLog { ActorUserId = actor.UserId(), Action = action, TargetType = type, TargetId = id.Length > 80 ? id[..80] : id, Summary = summary[..Math.Min(summary.Length, 500)] });
        await db.SaveChangesAsync(ct);
    }

    public static void MapAdminJobs(this WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization(p => p.RequireRole("Admin"));

        admin.MapGet("/job-listings", async (CareerDbContext db, string? q, string? source, string? category, string? state, int? page, CancellationToken ct) =>
        {
            if (q?.Length > 150 || page is < 1 or > 100000) return Problem(400, "Arama değerlerini kontrol edin.");
            var now = DateTime.UtcNow;
            var jobs = db.Jobs.AsNoTracking().Where(j => j.MergedIntoId == null && !j.IsDeleted);
            jobs = state switch
            {
                "active" => jobs.Where(j => j.IsActive && !j.IsHidden), "closed" => jobs.Where(j => !j.IsActive && !j.IsHidden),
                "hidden" => jobs.Where(j => j.IsHidden), _ => jobs
            };
            jobs = category == "none" ? jobs.Where(j => j.Category == null).Search(db, new JobSearchCriteria(Q: q, Source: source).Clean(), now)
                : jobs.Search(db, new JobSearchCriteria(Q: q, Source: source, Category: category).Clean(), now);
            var p = page ?? 1;
            var total = await jobs.CountAsync(ct);
            var items = await jobs.OrderByDescending(j => j.FirstSeenAt).ThenBy(j => j.Id).Skip((p - 1) * 20).Take(20).Select(j => new
            {
                j.Id, j.Title, j.Company, j.Location, j.Category, j.CategoryLocked, j.IsActive, j.IsHidden, j.PublishedAt, j.FirstSeenAt, j.LastVerifiedAt,
                source = db.JobSources.Where(s => s.Id == j.SourceId).Select(s => s.Name).First(),
                sources = db.JobSourceLinks.Where(l => l.JobId == j.Id).OrderBy(l => l.SourceName).Select(l => new { l.SourceCode, l.SourceName, l.Url, l.IsActive }).ToList()
            }).ToListAsync(ct);
            return Results.Ok(new { items, total, page = p, size = 20 });
        });

        admin.MapPatch("/job-listings/{id:guid}/visibility", async (Guid id, ActiveToggleInput input, ClaimsPrincipal actor, CareerDbContext db, JobHubClient hub, CancellationToken ct) =>
        {
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && !j.IsDeleted && j.MergedIntoId == null, ct);
            if (job is null) return Results.NotFound();
            await SetVisible(db, hub, job, input.IsActive, ct);
            await Audit(db, actor, input.IsActive ? "JobShown" : "JobHidden", "JobListing", id.ToString(), $"{job.Title} {(input.IsActive ? "yayına alındı" : "yayından kaldırıldı")}.", ct);
            return Results.NoContent();
        });

        admin.MapDelete("/job-listings/{id:guid}", async (Guid id, ClaimsPrincipal actor, CareerDbContext db, JobHubClient hub, CancellationToken ct) =>
        {
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && !j.IsDeleted, ct);
            if (job is null) return Results.NotFound();
            if (job.HubJobId is { } hubId && hub.IsConfigured) await hub.Execute(HttpMethod.Delete, $"/jobs/{hubId}", null, ct);
            job.IsDeleted = true; job.IsActive = false;
            await Audit(db, actor, "JobDeleted", "JobListing", id.ToString(), $"{job.Title} silindi.", ct);
            return Results.NoContent();
        });

        admin.MapPatch("/job-listings/{id:guid}/category", async (Guid id, JobCategoryInput input, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            if (input.Category is not null && !JobCategories.IsKnown(JobKind.Private, input.Category)) return Problem(400, "Meslek grubu geçersiz.");
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && !j.IsDeleted, ct);
            if (job is null) return Results.NotFound();
            // Boş seçim, kategoriyi yeniden başlıktan otomatik belirler.
            job.CategoryLocked = input.Category is not null;
            job.Category = input.Category ?? JobCategories.Classify(JobKind.Private, job.Title);
            await Audit(db, actor, "JobCategoryChanged", "JobListing", id.ToString(), $"{job.Title}: meslek grubu {job.Category ?? "yok"}.", ct);
            return Results.Ok(new { job.Category, job.CategoryLocked });
        });

        admin.MapGet("/job-categories", async (CareerDbContext db, CancellationToken ct) =>
        {
            var counts = await db.OpenJobs(DateTime.UtcNow).GroupBy(j => j.Category).Select(g => new { g.Key, Count = g.Count(), Locked = g.Count(j => j.CategoryLocked) }).ToListAsync(ct);
            var none = counts.SingleOrDefault(c => c.Key == null);
            return Results.Ok(new
            {
                items = JobCategories.Private.Select(c => { var row = counts.SingleOrDefault(x => x.Key == c.Code); return new { c.Code, c.Name, count = row?.Count ?? 0, locked = row?.Locked ?? 0 }; }),
                uncategorized = none?.Count ?? 0
            });
        });

        admin.MapGet("/job-stats", async (CareerDbContext db, JobHubClient hub, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow; var today = PlanLimits.StartOfTodayUtc();
            var all = db.Jobs.AsNoTracking().Where(j => j.MergedIntoId == null && !j.IsDeleted);
            var daily = await all.Where(j => j.FirstSeenAt >= today.AddDays(-13)).Select(j => j.FirstSeenAt).ToListAsync(ct);
            var bySource = await db.OpenJobs(now).GroupBy(j => j.SourceId).Select(g => new { g.Key, Count = g.Count(), Today = g.Count(j => j.FirstSeenAt >= today) }).ToListAsync(ct);
            var names = await db.JobSources.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
            return Results.Ok(new
            {
                hubConfigured = hub.IsConfigured,
                totalJobs = await all.CountAsync(ct), activeJobs = await db.OpenJobs(now).CountAsync(ct), newToday = await all.CountAsync(j => j.FirstSeenAt >= today, ct),
                multiSourceJobs = await db.OpenJobs(now).CountAsync(j => db.JobSourceLinks.Count(l => l.JobId == j.Id && l.IsActive) > 1, ct),
                users = await db.Users.Existing().CountAsync(ct), savedSearches = await db.SavedSearches.CountAsync(ct), savedJobs = await db.SavedJobs.CountAsync(ct),
                alertsToday = await db.JobAlerts.CountAsync(a => a.CreatedAt >= today, ct),
                daily = Enumerable.Range(0, 14).Select(i => today.AddDays(i - 13)).Select(d => new { day = d.AddHours(12).ToString("yyyy-MM-dd"), count = daily.Count(x => x >= d && x < d.AddDays(1)) }),
                sources = bySource.Select(s => new { name = names[s.Key], count = s.Count, newToday = s.Today }).OrderByDescending(s => s.count),
                topSearches = await JobListingQueries.TopTerms(db, 30, 1, 15, ct)
            });
        });

        MapHub(admin.MapGroup("/job-hub"));
    }

    public static async Task SetVisible(CareerDbContext db, JobHubClient hub, JobListing job, bool visible, CancellationToken ct)
    {
        if (job.HubJobId is { } hubId && hub.IsConfigured)
            job.IsActive = (await hub.Call<HubJob>(HttpMethod.Patch, $"/jobs/{hubId}", new { IsHidden = !visible }, ct)).State == "active";
        else job.IsActive = visible;
        job.IsHidden = !visible;
        await db.SaveChangesAsync(ct);
    }

    private static void MapHub(RouteGroupBuilder group)
    {
        // Yalnızca aşağıdaki yollar iletilir; istemci servis üzerinde rastgele adres çağıramaz.
        static async Task Forward(HttpContext context, JobHubClient hub, HttpMethod method, string path, CancellationToken ct)
        {
            byte[]? body = null;
            if (method != HttpMethod.Get && context.Request.ContentLength is > 0)
            {
                if (context.Request.ContentLength > 256 * 1024) throw new JobHubException(413, "İstek çok büyük.");
                using var buffer = new MemoryStream();
                await context.Request.Body.CopyToAsync(buffer, ct);
                body = buffer.ToArray();
            }
            using var response = await hub.Send(method, path + (method == HttpMethod.Get ? context.Request.QueryString.ToUriComponent() : ""), body, ct);
            await JobHubClient.EnsureSuccess(response, ct);
            context.Response.StatusCode = (int)response.StatusCode;
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return;
            context.Response.ContentType = "application/json";
            await response.Content.CopyToAsync(context.Response.Body, ct);
        }

        foreach (var name in new[] { "sources", "duplicates", "companies", "sync-history", "logs", "stats" })
            group.MapGet("/" + name, (HttpContext context, JobHubClient hub, CancellationToken ct) => Forward(context, hub, HttpMethod.Get, "/" + name, ct));

        void Action(HttpMethod method, string pattern, Func<RouteValueDictionary, string> path, string action, string type)
        {
            group.MapMethods(pattern, [method.Method], async (HttpContext context, JobHubClient hub, CareerDbContext db, IBackgroundJobClient jobs, CancellationToken ct) =>
            {
                var target = path(context.Request.RouteValues);
                await Forward(context, hub, method, target, ct);
                await Audit(db, context.User, action, type, context.Request.RouteValues.Values.LastOrDefault()?.ToString() ?? "", $"İlan servisi: {method.Method} {target}", CancellationToken.None);
                jobs.Enqueue<JobHubWorker>(w => w.Run(CancellationToken.None));
            });
        }
        static string Value(RouteValueDictionary values, string key) => Uri.EscapeDataString(values[key]!.ToString()!);
        Action(HttpMethod.Post, "/sources", _ => "/sources", "JobSourceCreated", "JobSource");
        Action(HttpMethod.Patch, "/sources/{code}", v => $"/sources/{Value(v, "code")}", "JobSourceUpdated", "JobSource");
        Action(HttpMethod.Post, "/sources/{code}/sync", v => $"/sources/{Value(v, "code")}/sync", "JobSourceSyncStarted", "JobSource");
        Action(HttpMethod.Post, "/links/{id:guid}/split", v => $"/links/{Value(v, "id")}/split", "JobSplit", "JobSourceLink");
        Action(HttpMethod.Post, "/duplicates/{id:guid}/merge", v => $"/duplicates/{Value(v, "id")}/merge", "JobsMerged", "DuplicateCandidate");
        Action(HttpMethod.Post, "/duplicates/{id:guid}/reject", v => $"/duplicates/{Value(v, "id")}/reject", "DuplicateRejected", "DuplicateCandidate");
        Action(HttpMethod.Patch, "/companies/{id:guid}", v => $"/companies/{Value(v, "id")}", "CompanyUpdated", "Company");
        Action(HttpMethod.Post, "/companies/{id:guid}/merge", v => $"/companies/{Value(v, "id")}/merge", "CompaniesMerged", "Company");
    }
}
