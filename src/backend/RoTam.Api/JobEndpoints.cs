using System.Security.Claims;
using System.Text.RegularExpressions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public static class JobEndpoints
{
    private static string Pattern(string value) => "%" + value.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    private static bool ValidStrings(string[]? values, int count, int length) =>
        values is not null && values.Length <= count && values.All(s => !string.IsNullOrWhiteSpace(s) && s.Length <= length);
    private static IResult Invalid(string message) => Results.BadRequest(new { error = message });

    public static void MapJobEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");
        api.MapGet("/jobs", async (CareerDbContext db, string? q, string? city, string? category, bool? inTurkey, bool? past, int? page, int? size, CancellationToken ct) =>
        {
            if (q?.Length > 150 || city?.Length > 100 || page is < 1 or > 100000 || size is < 1 or > 100)
                return Invalid("Arama ve sayfalama değerlerini kontrol edin.");
            var now = DateTime.UtcNow;
            var query = from j in db.Jobs.AsNoTracking()
                        join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                        where s.IsEnabled && !j.IsHidden
                        select new { Job = j, Source = s.Name };
            query = past == true
                ? query.Where(x => !x.Job.IsActive || x.Job.ApplicationDeadline <= now)
                : query.Where(x => x.Job.IsActive && (x.Job.ApplicationDeadline == null || x.Job.ApplicationDeadline > now));
            if (!string.IsNullOrWhiteSpace(q)) { var p = Pattern(q); query = query.Where(x => EF.Functions.ILike(x.Job.Title, p, "\\") || EF.Functions.ILike(x.Job.Company, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(city)) { var p = Pattern(city); query = query.Where(x => EF.Functions.ILike(x.Job.Location, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Job.Category == category);
            if (inTurkey is not null) query = query.Where(x => x.Job.InTurkey == inTurkey);
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.Job.PublishedAt).ThenBy(x => x.Job.Id)
                .Skip(((page ?? 1) - 1) * (size ?? 20)).Take(size ?? 20)
                .Select(x => new { x.Job.Id, x.Job.Title, x.Job.Company, x.Job.Location,
                x.Job.WorkModel, x.Job.EmploymentType, x.Job.PublishedAt, x.Job.ApplicationDeadline, x.Job.LastVerifiedAt,
                x.Job.OriginalUrl, x.Source }).ToListAsync(ct);
            return Results.Ok(new { items, total = count, page = page ?? 1, size = size ?? 20 });
        }).RequireAuthorization("JobListings");
        api.MapGet("/jobs/{id:guid}", async (Guid id, CareerDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var item = await (from j in db.Jobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.Id == id && s.IsEnabled && !j.IsHidden
                select new { job = j, source = s.Name, isOpen = j.IsActive && (j.ApplicationDeadline == null || j.ApplicationDeadline > now) }).SingleOrDefaultAsync(ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        }).RequireAuthorization("JobListings");
        api.MapGet("/jobs/categories", async (CareerDbContext db, JobKind? kind, bool? inTurkey, bool? past, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var target = kind ?? JobKind.Private;
            var enabled = db.JobSources.Where(s => s.IsEnabled).Select(s => s.Id);
            var codes = target == JobKind.Public
                ? db.PublicJobs.Where(j => !j.IsHidden && enabled.Contains(j.SourceId)
                    && (past == true ? !j.IsActive || j.ApplicationDeadline <= now : j.IsActive && j.ApplicationDeadline > now)).Select(j => j.Category)
                : db.Jobs.Where(j => !j.IsHidden && enabled.Contains(j.SourceId)
                    && (past == true ? !j.IsActive || j.ApplicationDeadline <= now : j.IsActive && (j.ApplicationDeadline == null || j.ApplicationDeadline > now))
                    && (inTurkey == null || j.InTurkey == inTurkey)).Select(j => j.Category);
            var counts = await codes.Where(c => c != null).GroupBy(c => c!).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            return Results.Ok(JobCategories.For(target).Where(c => counts.ContainsKey(c.Code))
                .Select(c => new { c.Code, c.Name, Count = counts[c.Code] }));
        });
        api.MapGet("/public-jobs", async (CareerDbContext db, string? q, string? city, string? category, bool? past, int? page, int? size, CancellationToken ct) =>
        {
            if (q?.Length > 150 || city?.Length > 100 || page is < 1 or > 100000 || size is < 1 or > 100)
                return Invalid("Arama ve sayfalama değerlerini kontrol edin.");
            var now = DateTime.UtcNow;
            var query = from j in db.PublicJobs.AsNoTracking()
                        join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                        where s.IsEnabled && !j.IsHidden
                        select new { Job = j, Source = s.Name };
            query = past == true
                ? query.Where(x => !x.Job.IsActive || x.Job.ApplicationDeadline <= now)
                : query.Where(x => x.Job.IsActive && x.Job.ApplicationDeadline > now);
            if (!string.IsNullOrWhiteSpace(q)) { var p = Pattern(q); query = query.Where(x => EF.Functions.ILike(x.Job.Title, p, "\\") || EF.Functions.ILike(x.Job.Institution, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(city)) { var p = Pattern(city); query = query.Where(x => EF.Functions.ILike(x.Job.City, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Job.Category == category);
            var count = await query.CountAsync(ct);
            var items = await (past == true ? query.OrderByDescending(x => x.Job.ApplicationDeadline) : query.OrderBy(x => x.Job.ApplicationDeadline)).ThenBy(x => x.Job.Id)
                .Skip(((page ?? 1) - 1) * (size ?? 20)).Take(size ?? 20)
                .Select(x => new { x.Job.Id, x.Job.Title, x.Job.Institution, x.Job.City,
                x.Job.EducationLevel, x.Job.Quota, x.Job.StartDate, x.Job.ApplicationDeadline, x.Job.LastVerifiedAt, x.Job.OriginalUrl, x.Source }).ToListAsync(ct);
            return Results.Ok(new { items,
                total = count, page = page ?? 1, size = size ?? 20 });
        }).RequireAuthorization("JobListings");
        api.MapGet("/public-jobs/{id:guid}", async (Guid id, CareerDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var item = await (from j in db.PublicJobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.Id == id && s.IsEnabled && !j.IsHidden
                select new { job = j, source = s.Name, isOpen = j.IsActive && j.ApplicationDeadline > now }).SingleOrDefaultAsync(ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        }).RequireAuthorization("JobListings");
        var kpss = api.MapGroup("/me").RequireAuthorization("KpssEligibility");
        kpss.MapGet("/kpss-profile", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var id = user.UserId();
            var profile = await db.KpssProfiles.AsNoTracking().Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == id, ct);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });
        kpss.MapPut("/kpss-profile", async (KpssInput input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            if ((input.EducationLevel is not null && !Enum.IsDefined(input.EducationLevel.Value))
                || input.Department?.Length > 250 || !ValidStrings(input.QualificationCodes, 200, 20)
                || !ValidStrings(input.PreferredCities, 81, 100) || !ValidStrings(input.PreferredInstitutions, 100, 250)
                || input.Scores is null || input.Scores.Length > 50
                || input.Scores.Any(s => s is null || string.IsNullOrWhiteSpace(s.ScoreType) || !Regex.IsMatch(s.ScoreType, "^P[0-9]{1,3}$")
                    || s.ExamYear < 2000 || s.ExamYear > DateTime.UtcNow.Year || s.Score is < 0 or > 100)
                || input.Scores.Select(s => (s.ScoreType, s.ExamYear)).Distinct().Count() != input.Scores.Length)
                return Invalid("KPSS profil bilgilerini kontrol edin.");
            var id = user.UserId();
            var profile = await db.KpssProfiles.Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == id, ct);
            if (profile is null) { profile = new KpssProfile { UserId = id }; db.KpssProfiles.Add(profile); }
            else { db.KpssScores.RemoveRange(profile.Scores); profile.Scores.Clear(); }
            profile.EducationLevel = input.EducationLevel; profile.Department = input.Department;
            profile.QualificationCodes = input.QualificationCodes; profile.QualificationCodesComplete = input.QualificationCodesComplete;
            profile.PreferredCities = input.PreferredCities; profile.PreferredInstitutions = input.PreferredInstitutions;
            profile.Scores = input.Scores.Select(s => new KpssExamScore { UserId = id, ScoreType = s.ScoreType, ExamYear = s.ExamYear, Score = s.Score }).ToList();
            await db.SaveChangesAsync(ct);
            return Results.Ok(profile);
        });
        kpss.MapGet("/kpss-eligibility/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var profile = await db.KpssProfiles.AsNoTracking().Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == user.UserId(), ct);
            if (profile is null) return Invalid("Önce KPSS profilini oluştur.");
            var job = await (from j in db.PublicJobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.Id == id && s.IsEnabled select j).SingleOrDefaultAsync(ct);
            return job is null ? Results.NotFound() : Results.Ok(JobRules.Evaluate(profile, job, DateTime.UtcNow));
        });
        MapAdmin(api);
    }

    private static void MapAdmin(RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").RequireAuthorization(p => p.RequireRole("Admin"));
        admin.MapGet("/sources", async (CareerDbContext db, CancellationToken ct) =>
            await db.JobSources.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct));
        admin.MapGet("/sources/{id:guid}", async (Guid id, CareerDbContext db, CancellationToken ct) =>
        {
            var source = await db.JobSources.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
            return source is null ? Results.NotFound() : Results.Ok(source);
        });
        admin.MapPost("/sources", async (SourceInput input, CareerDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(input.Code) || !Regex.IsMatch(input.Code, "^[a-z0-9-]{1,80}$")
                || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 250
                || string.IsNullOrWhiteSpace(input.AllowedHost) || input.AllowedHost.Length > 253
                || Uri.CheckHostName(input.AllowedHost) != UriHostNameType.Dns || !input.AllowedHost.Contains('.')
                || !Enum.IsDefined(input.Mode) || !Enum.IsDefined(input.TargetKind)) return Invalid("Kaynak bilgilerini kontrol edin.");
            var host = input.AllowedHost.ToLowerInvariant();
            string? feedUrl = null;
            if (!string.IsNullOrWhiteSpace(input.FeedUrl))
            {
                if (input.FeedUrl.Trim().Length > 500 || !JobRules.IsAllowedUrl(input.FeedUrl.Trim(), host))
                    return Invalid("Besleme URL adresi HTTPS olmalı ve izinli alan adıyla eşleşmelidir.");
                feedUrl = input.FeedUrl.Trim();
            }
            if (await db.JobSources.AnyAsync(s => s.Code == input.Code, ct)) return Results.Conflict();
            var source = new JobSource { Code = input.Code, Name = input.Name.Trim(), AllowedHost = host,
                FeedUrl = feedUrl, TargetKind = input.TargetKind, Mode = input.Mode, IsEnabled = input.IsEnabled };
            db.JobSources.Add(source); await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/admin/sources/" + source.Id, source);
        });
        admin.MapPatch("/sources/{id:guid}/enabled", async (Guid id, bool enabled, CareerDbContext db, CancellationToken ct) =>
        {
            var code = await db.JobSources.Where(s => s.Id == id).Select(s => s.Code).SingleOrDefaultAsync(ct);
            if (enabled && code is not null && JobRules.NeedsPartnerAccess(code))
                return Invalid("Bu kaynak resmî iş ortağı API erişimi olmadan açılamaz.");
            var changed = await db.JobSources.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsEnabled, enabled), ct);
            return changed == 0 ? Results.NotFound() : Results.NoContent();
        });
        admin.MapPost("/sources/{id:guid}/sync", async (Guid id, CareerDbContext db, IBackgroundJobClient jobs,
            IEnumerable<IJobSourceProvider> providers, IConfiguration config, CancellationToken ct) =>
        {
            var source = await db.JobSources.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
            if (source is null) return Results.NotFound();
            if (!source.IsEnabled || source.Mode != JobSourceMode.AuthorizedApi) return Invalid("Etkin yetkili API kaynağı gerekli.");
            var hasProvider = providers.Any(p => p.Code == source.Code || (!string.IsNullOrWhiteSpace(source.FeedUrl) && p.Code == "rss"));
            if (!config.GetValue("Jobs:Enabled", true) || !hasProvider)
                return Results.Problem("İşleyici veya izinli kaynak adaptörü yapılandırılmadı.", statusCode: 503);
            var jobId = jobs.Enqueue<JobSyncWorker>(w => w.Run(id, CancellationToken.None));
            return Results.Accepted(value: new { jobId });
        });
        admin.MapPost("/jobs", async (JobInput input, CareerDbContext db, JobIngestion ingestion, CancellationToken ct) =>
        {
            var source = await db.JobSources.SingleOrDefaultAsync(s => s.Id == input.SourceId && s.Mode == JobSourceMode.Manual, ct);
            if (source is null) return Invalid("Elle yönetilen kaynak bulunamadı.");
            try { await ingestion.Upsert(source, input, ct); await db.SaveChangesAsync(ct); return Results.NoContent(); }
            catch (ArgumentException e) { return Invalid(e.Message); }
            catch (DbUpdateException) { return Results.Conflict(); }
        });
        admin.MapPost("/public-jobs", async (PublicJobInput input, CareerDbContext db, JobIngestion ingestion, CancellationToken ct) =>
        {
            var source = await db.JobSources.SingleOrDefaultAsync(s => s.Id == input.SourceId && s.Mode == JobSourceMode.Manual, ct);
            if (source is null) return Invalid("Elle yönetilen kaynak bulunamadı.");
            try { await ingestion.Upsert(source, input, ct); await db.SaveChangesAsync(ct); return Results.NoContent(); }
            catch (ArgumentException e) { return Invalid(e.Message); }
            catch (DbUpdateException) { return Results.Conflict(); }
        });
    }
}
