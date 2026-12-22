using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public static class JobSubmissionEndpoints
{
    public const string SourceCode = "isveren";
    private const int MaxPending = 500;

    public static void MapJobSubmissions(this WebApplication app)
    {
        app.MapPost("/api/v1/job-submissions", async (JobSubmissionInput input, CareerDbContext db, CancellationToken ct) =>
        {
            // İnsanların görmediği alan doluysa gönderen bottur; başarılı gibi yanıtlanır, kaydedilmez.
            if (!string.IsNullOrEmpty(input.Website)) return Results.Accepted();
            if (SubmissionRules.Validate(input) is { } error) return Results.BadRequest(new { error });
            if (await db.JobSubmissions.CountAsync(x => x.Status == SubmissionStatus.Pending, ct) >= MaxPending)
                return Results.Json(new { error = "Şu anda çok sayıda ilan onay bekliyor. Lütfen daha sonra tekrar dene." }, statusCode: 503);
            db.JobSubmissions.Add(SubmissionRules.Create(input, DateTime.UtcNow));
            await db.SaveChangesAsync(ct);
            return Results.Accepted();
        }).RequireRateLimiting("job-submit");

        app.MapGet("/api/v1/job-submissions/categories", () => JobCategories.Private.Select(c => new { c.Code, c.Name }));

        var admin = app.MapGroup("/api/v1/admin/job-submissions").RequireAuthorization(p => p.RequireRole("Admin"));
        admin.MapGet("", async (CareerDbContext db, CancellationToken ct) =>
            await db.JobSubmissions.AsNoTracking().Where(x => x.Status == SubmissionStatus.Pending)
                .OrderBy(x => x.CreatedAt).Take(100).ToListAsync(ct));
        admin.MapPost("/{id:guid}/review", async (Guid id, bool approve, ClaimsPrincipal actor, CareerDbContext db, CancellationToken ct) =>
        {
            var submission = await db.JobSubmissions.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (submission is null) return Results.NotFound();
            if (submission.Status != SubmissionStatus.Pending) return Results.Conflict(new { error = "Bu ilan daha önce sonuçlandırılmış." });
            var now = DateTime.UtcNow;
            submission.Status = approve ? SubmissionStatus.Approved : SubmissionStatus.Rejected;
            submission.ReviewedAt = now;
            if (approve)
            {
                var sourceId = await db.JobSources.Where(s => s.Code == SourceCode).Select(s => s.Id).SingleAsync(ct);
                db.Jobs.Add(SubmissionRules.Publish(submission, sourceId, now));
            }
            db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actor.UserId(), Action = approve ? "JobSubmissionApproved" : "JobSubmissionRejected",
                TargetType = "JobSubmission", TargetId = id.ToString(), Summary = $"İşveren ilanı {(approve ? "onaylandı" : "reddedildi")}."
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
