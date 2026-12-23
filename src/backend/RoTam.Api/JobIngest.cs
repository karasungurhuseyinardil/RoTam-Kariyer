using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record PrivateIngestJobItem(
    string? ExternalId,
    string Title,
    string Company,
    string? Description,
    string? Location,
    string? SalaryRange,
    string? EmploymentType,
    string? WorkModel,
    string? ExperienceLevel,
    string[]? RequiredSkills,
    string[]? PreferredSkills,
    string OriginalUrl,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ApplicationDeadline,
    string? Sector,
    string? Category,
    bool? InTurkey);

public sealed record PrivateJobsIngestInput(
    string SourceCode,
    string? SourceName,
    string? AllowedHost,
    bool IsFullSnapshot,
    PrivateIngestJobItem[] Jobs);

public static class JobIngest
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxBatchItems = 500;
    private static readonly Regex SourceCodePattern = new("^[a-z0-9-]{1,80}$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));

    public static bool IsAuthorized(string? expected, string? given) =>
        expected is { Length: >= 32 } && !string.IsNullOrEmpty(given)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(given)));

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;

    public static void MapJobIngest(this WebApplication app)
    {
        app.MapPost("/api/v1/ingest/kamu-ilan", async (HttpRequest request, IConfiguration config, CareerDbContext db, JobSyncWorker worker, CancellationToken ct) =>
        {
            if (!IsAuthorized(config["Ingest:Key"], request.Headers["X-Ingest-Key"])) return Results.Unauthorized();
            if (request.ContentLength is null or > MaxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            var source = await db.JobSources.SingleOrDefaultAsync(s => s.Code == KamuIlanParser.Code && s.IsEnabled, ct);
            if (source is null) return Results.NotFound();
            var started = DateTime.UtcNow;
            using var reader = new StreamReader(request.Body, Encoding.UTF8);
            var batch = KamuIlanParser.Parse(source, await reader.ReadToEndAsync(ct), DateTimeOffset.UtcNow);
            // Sayfa yapısı değişirse mevcut ilanlar korunur ve görev hata alır.
            if (batch.PublicJobs.Count == 0) return Results.UnprocessableEntity(new { error = "Kamu ilanı listesi okunamadı." });
            return Results.Ok(new { saved = await worker.Apply(source, batch, started, ct) });
        }).RequireRateLimiting("ingest");

        app.MapPost("/api/v1/ingest/private-jobs", async (
            HttpRequest request,
            PrivateJobsIngestInput input,
            IConfiguration config,
            CareerDbContext db,
            JobSyncWorker worker,
            CancellationToken ct) =>
        {
            if (!IsAuthorized(config["Ingest:Key"], request.Headers["X-Ingest-Key"])) return Results.Unauthorized();
            if (request.ContentLength is > MaxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            if (string.IsNullOrWhiteSpace(input.SourceCode) || !SourceCodePattern.IsMatch(input.SourceCode))
                return Results.BadRequest(new { error = "Geçerli bir SourceCode (küçük harf, rakam, tire) gereklidir." });
            if (input.Jobs is null || input.Jobs.Length == 0 || input.Jobs.Length > MaxBatchItems)
                return Results.BadRequest(new { error = $"İlan listesi 1 ile {MaxBatchItems} arasında kayıt içermelidir." });

            var source = await db.JobSources.SingleOrDefaultAsync(s => s.Code == input.SourceCode, ct);
            if (source is null)
            {
                var host = input.AllowedHost?.Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(host) || host.Length > 253
                    || Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.')
                    || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
                    return Results.NotFound(new { error = "Kaynak bulunamadı ve geçerli genel DNS AllowedHost verilmedi." });

                var name = string.IsNullOrWhiteSpace(input.SourceName) ? input.SourceCode : Cut(input.SourceName.Trim(), 250);
                source = new JobSource
                {
                    Code = input.SourceCode,
                    Name = name,
                    AllowedHost = host,
                    TargetKind = JobKind.Private,
                    Mode = JobSourceMode.Manual,
                    IsEnabled = true
                };
                db.JobSources.Add(source);
                await db.SaveChangesAsync(ct);
            }
            if (!source.IsEnabled || source.TargetKind != JobKind.Private) return Results.NotFound();

            var now = DateTimeOffset.UtcNow;
            var started = now.UtcDateTime;
            var normalized = new List<JobInput>(input.Jobs.Length);
            foreach (var item in input.Jobs)
            {
                if (string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.Company)
                    || !JobRules.IsAllowedUrl(item.OriginalUrl, source.AllowedHost)) continue;
                var title = Cut(FeedSanitizer.PlainText(item.Title, 250), 250);
                var company = Cut(FeedSanitizer.PlainText(item.Company, 250), 250);
                if (title.Length == 0 || company.Length == 0) continue;
                var extId = !string.IsNullOrWhiteSpace(item.ExternalId)
                    ? Cut(item.ExternalId.Trim(), 200)
                    : FeedSanitizer.ShortId(item.OriginalUrl);
                var desc = FeedSanitizer.PlainText(item.Description, 12000);
                if (desc.Length == 0) desc = title;
                var published = item.PublishedAt is { } p && p <= now ? p.ToUniversalTime() : now;
                var deadline = item.ApplicationDeadline is { } d && d > published ? d.ToUniversalTime() : (DateTimeOffset?)null;
                normalized.Add(new JobInput(
                    source.Id, extId, title, company, desc,
                    Cut(string.IsNullOrWhiteSpace(item.Location) ? "Türkiye" : item.Location.Trim(), 250),
                    string.IsNullOrWhiteSpace(item.SalaryRange) ? null : Cut(item.SalaryRange.Trim(), 120),
                    Cut(string.IsNullOrWhiteSpace(item.EmploymentType) ? "Tam zamanlı" : item.EmploymentType.Trim(), 80),
                    Cut(string.IsNullOrWhiteSpace(item.WorkModel) ? "Belirtilmedi" : item.WorkModel.Trim(), 80),
                    string.IsNullOrWhiteSpace(item.ExperienceLevel) ? null : Cut(item.ExperienceLevel.Trim(), 100),
                    item.RequiredSkills?.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Cut(s.Trim(), 100)).Take(25).ToArray() ?? [],
                    item.PreferredSkills?.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Cut(s.Trim(), 100)).Take(25).ToArray() ?? [],
                    item.OriginalUrl, published, deadline, now, true,
                    Sector: string.IsNullOrWhiteSpace(item.Sector) ? null : Cut(item.Sector.Trim(), 100),
                    Category: item.Category is not null && JobCategories.IsKnown(JobKind.Private, item.Category) ? item.Category : null,
                    InTurkey: item.InTurkey));
            }

            if (normalized.Count == 0)
                return Results.UnprocessableEntity(new { error = "Geçerli ve izinli alan adıyla eşleşen ilan bulunamadı." });
            var saved = await worker.Apply(source, new SourceBatch(normalized, [], input.IsFullSnapshot), started, ct);
            return Results.Ok(new { saved, received = input.Jobs.Length, accepted = normalized.Count });
        }).RequireRateLimiting("ingest");
    }
}
