using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RoTam.Infrastructure;

public static class JobIngest
{
    private const int MaxBytes = 5 * 1024 * 1024;

    public static bool IsAuthorized(string? expected, string? given) =>
        expected is { Length: >= 32 } && !string.IsNullOrEmpty(given)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(given)));

    public static void MapJobIngest(this WebApplication app) =>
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
}
