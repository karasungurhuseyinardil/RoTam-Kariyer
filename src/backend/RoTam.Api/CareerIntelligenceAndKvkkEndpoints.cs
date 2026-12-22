using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record InterviewRequest(Guid? JobId, string? TargetRole, string? Focus);
public sealed record ChangePasswordInput(string CurrentPassword, string NewPassword);
public sealed record PasswordConfirmInput(string Password);
public sealed record KpssSimulationRequest(string? ScoreType, decimal? SimulatedScore, string? City);

public static class CareerIntelligenceAndKvkkEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static IResult Problem(int status, string message) => Results.Problem(message, statusCode: status);
    private static string RecPurpose(Guid user, Guid id) => $"recommendation:{user}:{id}";
    private static string Pattern(string value) => "%" + value.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    public static void MapCareerIntelligenceAndKvkk(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");
        var me = api.MapGroup("/me").RequireAuthorization();

        // Hesap özeti: aktif yetkiler ve roller (UI görünürlüğü için; güvenlik sunucu tarafında uygulanır)
        me.MapGet("/account", async (ClaimsPrincipal user, UserManager<AppUser> users, CareerDbContext db, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var appUser = await users.FindByIdAsync(uid.ToString());
            if (appUser is null) return Results.Unauthorized();
            var roles = await users.GetRolesAsync(appUser);
            var now = DateTime.UtcNow;
            var activeSub = await db.Subscriptions.AsNoTracking()
                .Where(s => s.UserId == uid && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
                    && s.StartDate <= now && now < s.EndDate)
                .OrderByDescending(s => s.EndDate)
                .FirstOrDefaultAsync(ct);

            string? planCode = null;
            string? planName = null;
            string[] features = [];
            if (activeSub is not null)
            {
                var plan = await db.Plans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == activeSub.PlanId, ct);
                planCode = plan?.Code;
                planName = plan?.Name;
                features = await db.Features.AsNoTracking().Where(f => f.PlanId == activeSub.PlanId)
                    .Select(f => f.Feature).ToArrayAsync(ct);
            }

            return Results.Ok(new
            {
                userId = uid,
                email = appUser.Email,
                emailConfirmed = appUser.EmailConfirmed,
                roles,
                activePlan = activeSub is null ? null : new { activeSub.PlanId, code = planCode, name = planName, status = activeSub.Status.ToString(), activeSub.EndDate },
                features
            });
        });

        // Gelişmiş özel sektör ilan filtresi (advanced_filters yetkisi gerektirir)
        api.MapGet("/jobs/advanced", async (
            CareerDbContext db,
            string? q, string? city, string? workModel, string? employmentType,
            decimal? minSalary, string? skill, string? category, bool? inTurkey, bool? past, int? page, int? size,
            CancellationToken ct) =>
        {
            if (q?.Length > 150 || city?.Length > 100 || workModel?.Length > 80 || employmentType?.Length > 80
                || skill?.Length > 100 || minSalary is < 0 || page is < 1 or > 100000 || size is < 1 or > 100)
                return Problem(400, "Arama ve filtre değerlerini kontrol edin.");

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
            if (!string.IsNullOrWhiteSpace(workModel)) { var p = Pattern(workModel); query = query.Where(x => EF.Functions.ILike(x.Job.WorkModel, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(employmentType)) { var p = Pattern(employmentType); query = query.Where(x => EF.Functions.ILike(x.Job.EmploymentType, p, "\\")); }
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Job.Category == category);
            if (inTurkey is not null) query = query.Where(x => x.Job.InTurkey == inTurkey);
            if (minSalary is not null) query = query.Where(x => x.Job.MaximumSalary == null || x.Job.MaximumSalary >= minSalary);
            if (!string.IsNullOrWhiteSpace(skill))
            {
                var target = skill.Trim().ToLowerInvariant();
                query = query.Where(x => x.Job.RequiredSkills.Any(sk => sk.ToLower() == target) || x.Job.PreferredSkills.Any(sk => sk.ToLower() == target));
            }

            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.Job.PublishedAt).ThenBy(x => x.Job.Id)
                .Skip(((page ?? 1) - 1) * (size ?? 20)).Take(size ?? 20)
                .Select(x => new
                {
                    x.Job.Id, x.Job.Title, x.Job.Company, x.Job.Location, x.Job.WorkModel,
                    x.Job.EmploymentType, x.Job.SalaryRange, x.Job.RequiredSkills,
                    x.Job.PublishedAt, x.Job.ApplicationDeadline, x.Job.LastVerifiedAt, x.Job.OriginalUrl, x.Source
                }).ToListAsync(ct);
            return Results.Ok(new { items, total, page = page ?? 1, size = size ?? 20 });
        }).RequireAuthorization("AdvancedFilters");

        // KPSS tercih simülasyonu ön değerlendirmesi (geçmiş taban puanı garanti olarak sunulmaz)
        me.MapPost("/kpss-simulation", async (KpssSimulationRequest input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var profile = await db.KpssProfiles.AsNoTracking().Include(x => x.Scores).SingleOrDefaultAsync(x => x.UserId == user.UserId(), ct);
            if (profile is null) return Problem(400, "Önce KPSS profilini oluştur.");
            if (input.SimulatedScore is < 0 or > 100) return Problem(400, "Simülasyon puanı 0–100 arasında olmalıdır.");

            var simProfile = new KpssProfile
            {
                UserId = profile.UserId,
                EducationLevel = profile.EducationLevel,
                Department = profile.Department,
                QualificationCodes = profile.QualificationCodes,
                QualificationCodesComplete = profile.QualificationCodesComplete,
                PreferredCities = string.IsNullOrWhiteSpace(input.City) ? profile.PreferredCities : [input.City.Trim()],
                PreferredInstitutions = profile.PreferredInstitutions,
                Scores = !string.IsNullOrWhiteSpace(input.ScoreType) && input.SimulatedScore is not null
                    ? [new KpssExamScore { ScoreType = input.ScoreType.Trim().ToUpperInvariant(), ExamYear = DateTime.UtcNow.Year, Score = input.SimulatedScore.Value }]
                    : profile.Scores
            };

            var now = DateTime.UtcNow;
            var query = from j in db.PublicJobs.AsNoTracking()
                join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                where j.IsActive && s.IsEnabled && j.StartDate <= now && j.ApplicationDeadline > now
                select j;
            if (simProfile.PreferredCities.Length > 0)
            {
                var cities = simProfile.PreferredCities.Select(c => c.ToUpperInvariant()).ToArray();
                query = query.Where(j => cities.Contains(j.City.ToUpper()));
            }
            var announcements = await query.OrderBy(j => j.ApplicationDeadline).Take(100).ToListAsync(ct);
            var evaluated = announcements.Select(j =>
            {
                var res = JobRules.Evaluate(simProfile, j, now);
                return new
                {
                    j.Id, j.Institution, j.Title, j.City, j.Quota, j.ScoreType,
                    j.MinimumScore, j.HistoricalBaseScore, j.ApplicationDeadline,
                    status = res.Status.ToString(),
                    checks = res.Checks
                };
            }).Where(x => x.status != nameof(EligibilityStatus.Ineligible)).ToList();

            return Results.Ok(new
            {
                disclaimer = "Geçmiş dönem taban puanları bilgilendirme amaçlıdır ve gelecekte atanma garantisi vermez. Son karar resmi ÖSYM kılavuzuna aittir.",
                count = evaluated.Count,
                items = evaluated
            });
        }).RequireAuthorization("KpssEligibility");

        // Kariyer Yol Haritası (roadmap)
        var roadmap = me.MapGroup("/roadmap").RequireAuthorization("Roadmap").RequireRateLimiting("ai");
        roadmap.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            var uid = user.UserId();
            var rows = await db.CareerRecommendations.AsNoTracking()
                .Where(r => r.UserId == uid && r.Kind == RecommendationKind.Roadmap)
                .OrderByDescending(r => r.CreatedAt).Take(10).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new { r.Id, r.Title, r.CreatedAt, content = box.OpenText(r.EncryptedContent, RecPurpose(uid, r.Id)) }));
        });
        roadmap.MapPost("", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            var uid = user.UserId();
            var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == uid, ct);
            if (profile is null) return Problem(400, "Yol haritası için önce kariyer profilini oluştur.");
            var topMatches = await db.JobMatches.AsNoTracking().Where(m => m.UserId == uid)
                .OrderByDescending(m => m.Score).Take(5).Select(m => m.Details).ToListAsync(ct);
            var prompt = "Kullanıcının kariyer profili ve hedef ilanlardaki eksik becerilere göre 30-60-90 günlük somut, gerçekçi Türkçe kariyer yol haritası hazırla. Başarı garantisi verme.\n"
                + "Profil: " + AiPrivacy.Redact(JsonSerializer.Serialize(new { profile.EducationLevel, profile.Department, profile.ExperienceMonths, profile.Skills, profile.CareerGoal, profile.SectorExperience }, Json))
                + (topMatches.Count > 0 ? "\nEşleşme özeti: " + AiPrivacy.Redact(string.Join(" | ", topMatches)) : "");
            var content = await gateway.Run(uid, "roadmap", "career_roadmap",
                () => provider.ReplyAsync([new AiTurn("user", prompt)], ct), ct);
            var rec = new CareerRecommendation { UserId = uid, Kind = RecommendationKind.Roadmap, Title = "Kariyer Yol Haritası" };
            rec.EncryptedContent = box.SealText(content, RecPurpose(uid, rec.Id));
            db.CareerRecommendations.Add(rec);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/roadmap", new { rec.Id, rec.Title, rec.CreatedAt, content });
        });

        // Mülakat Simülasyonu (interview)
        var interview = me.MapGroup("/interviews").RequireAuthorization("Interview").RequireRateLimiting("ai");
        interview.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            var uid = user.UserId();
            var rows = await db.CareerRecommendations.AsNoTracking()
                .Where(r => r.UserId == uid && r.Kind == RecommendationKind.InterviewPrep)
                .OrderByDescending(r => r.CreatedAt).Take(10).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new { r.Id, r.Title, r.CreatedAt, content = box.OpenText(r.EncryptedContent, RecPurpose(uid, r.Id)) }));
        });
        interview.MapPost("/simulate", async (InterviewRequest input, ClaimsPrincipal user, CareerDbContext db, SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            if (input.TargetRole?.Length > 150 || input.Focus?.Length > 400) return Problem(400, "Hedef rol veya odak alanı çok uzun.");
            var uid = user.UserId();
            var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == uid, ct);
            JobListing? job = input.JobId is Guid jid ? await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jid, ct) : null;
            var title = job?.Title ?? input.TargetRole?.Trim() ?? profile?.CareerGoal ?? "Genel Kariyer Mülakatı";
            if (title.Length > 180) title = title[..180];
            var prompt = "Aşağıdaki hedef rol ve aday profili için 5 teknik ve 3 davranışsal mülakat sorusu, beklenen güçlü yanıt ipuçları ve kısa değerlendirme rubriği üret (Türkçe).\n"
                + "Hedef: " + AiPrivacy.Redact(title)
                + (string.IsNullOrWhiteSpace(input.Focus) ? "" : "\nOdak: " + AiPrivacy.Redact(input.Focus))
                + (job is null ? "" : "\nİlan: " + AiPrivacy.Redact($"{job.Title} @ {job.Company} ({string.Join(", ", job.RequiredSkills)})"))
                + (profile is null ? "" : "\nAday: " + AiPrivacy.Redact($"{profile.ExperienceMonths} ay deneyim, beceriler: {profile.Skills}"));
            var content = await gateway.Run(uid, "interview", "interview_simulation",
                () => provider.ReplyAsync([new AiTurn("user", prompt)], ct), ct);
            var rec = new CareerRecommendation { UserId = uid, Kind = RecommendationKind.InterviewPrep, Title = "Mülakat · " + title };
            rec.EncryptedContent = box.SealText(content, RecPurpose(uid, rec.Id));
            db.CareerRecommendations.Add(rec);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/interviews", new { rec.Id, rec.Title, rec.CreatedAt, content });
        });

        // Detaylı Kariyer Raporu (career_report)
        var report = me.MapGroup("/career-report").RequireAuthorization("CareerReport").RequireRateLimiting("ai");
        report.MapGet("", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            var uid = user.UserId();
            var rows = await db.CareerRecommendations.AsNoTracking()
                .Where(r => r.UserId == uid && r.Kind == RecommendationKind.CareerReport)
                .OrderByDescending(r => r.CreatedAt).Take(5).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new { r.Id, r.Title, r.CreatedAt, content = box.OpenText(r.EncryptedContent, RecPurpose(uid, r.Id)) }));
        });
        report.MapPost("", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            if (!box.IsConfigured) return Problem(503, "Şifreli depolama yapılandırılmadı.");
            var uid = user.UserId();
            var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == uid, ct);
            if (profile is null) return Problem(400, "Kariyer raporu için önce profilini oluştur.");
            var matchAvg = await db.JobMatches.AsNoTracking().Where(m => m.UserId == uid).Select(m => (double?)m.Score).AverageAsync(ct);
            var appCount = await db.Applications.AsNoTracking().CountAsync(a => a.UserId == uid, ct);
            var kpss = await db.KpssProfiles.AsNoTracking().Include(k => k.Scores).SingleOrDefaultAsync(k => k.UserId == uid, ct);
            var prompt = "Kullanıcının güçlü yönlerini, geliştirilmesi gereken alanlarını, özel sektör & KPSS hazırlık durumunu özetleyen profesyonel Türkçe kariyer raporu oluştur. İşe alınma/atanma garantisi verme.\n"
                + AiPrivacy.Redact(JsonSerializer.Serialize(new { profile.EducationLevel, profile.Department, profile.ExperienceMonths, profile.Skills, profile.CareerGoal, matchAvg, appCount, kpss }, Json));
            var content = await gateway.Run(uid, "career_report", "career_report",
                () => provider.ReplyAsync([new AiTurn("user", prompt)], ct), ct);
            var rec = new CareerRecommendation { UserId = uid, Kind = RecommendationKind.CareerReport, Title = $"Kariyer Raporu ({DateTime.UtcNow:dd.MM.yyyy})" };
            rec.EncryptedContent = box.SealText(content, RecPurpose(uid, rec.Id));
            db.CareerRecommendations.Add(rec);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/v1/me/career-report", new { rec.Id, rec.Title, rec.CreatedAt, content });
        });

        // Hesap güvenliği & KVKK veri hakları
        me.MapPost("/change-password", async (ChangePasswordInput input, ClaimsPrincipal user, UserManager<AppUser> users, CareerDbContext db, CancellationToken ct) =>
        {
            var appUser = await users.FindByIdAsync(user.UserId().ToString());
            if (appUser is null) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(appUser, input.CurrentPassword, input.NewPassword);
            if (!result.Succeeded) return Results.BadRequest(new { errors = result.Errors.Select(x => x.Description) });
            await db.RefreshSessions.Where(s => s.UserId == appUser.Id && s.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            return Results.NoContent();
        });

        me.MapPost("/data-export", async (PasswordConfirmInput input, ClaimsPrincipal user, UserManager<AppUser> users, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var appUser = await users.FindByIdAsync(uid.ToString());
            if (appUser is null || !await users.CheckPasswordAsync(appUser, input.Password))
                return Problem(401, "İşlem için mevcut parolanızı doğrulamalısınız.");

            var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == uid, ct);
            var kpss = await db.KpssProfiles.AsNoTracking().Include(k => k.Scores).SingleOrDefaultAsync(k => k.UserId == uid, ct);
            var cvs = await db.Cvs.AsNoTracking().Where(c => c.UserId == uid).Select(c => new { c.Id, c.Format, c.Size, c.CreatedAt, c.AnalyzedAt }).ToListAsync(ct);
            var subs = await db.Subscriptions.AsNoTracking().Where(s => s.UserId == uid).ToListAsync(ct);
            var payments = await db.Payments.AsNoTracking().Where(p => p.UserId == uid)
                .Select(p => new { p.Id, p.Amount, p.Currency, Status = p.Status.ToString(), p.Provider, p.CreatedAt }).ToListAsync(ct);
            var saved = await db.SavedJobs.AsNoTracking().Where(s => s.UserId == uid).ToListAsync(ct);
            var apps = await db.Applications.AsNoTracking().Where(a => a.UserId == uid).ToListAsync(ct);
            var notifications = await db.Notifications.AsNoTracking().Where(n => n.UserId == uid).ToListAsync(ct);

            var convRows = await db.Conversations.AsNoTracking().Include(c => c.Messages).Where(c => c.UserId == uid).ToListAsync(ct);
            var conversations = box.IsConfigured
                ? convRows.Select(c => new
                {
                    c.Id, c.CreatedAt,
                    messages = c.Messages.OrderBy(m => m.CreatedAt).Select(m => new { m.Role, m.CreatedAt, content = box.OpenText(m.Content, $"message:{c.Id}") })
                }).Cast<object>().ToList()
                : convRows.Select(c => new { c.Id, c.CreatedAt, messageCount = c.Messages.Count }).Cast<object>().ToList();
            var recRows = await db.CareerRecommendations.AsNoTracking().Where(r => r.UserId == uid).ToListAsync(ct);
            var recommendations = box.IsConfigured
                ? recRows.Select(r => new { r.Id, Kind = r.Kind.ToString(), r.Title, r.CreatedAt, content = box.OpenText(r.EncryptedContent, RecPurpose(uid, r.Id)) }).Cast<object>().ToList()
                : recRows.Select(r => new { r.Id, Kind = r.Kind.ToString(), r.Title, r.CreatedAt }).Cast<object>().ToList();
            var profileAnalysisRow = await db.ProfileAnalyses.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == uid, ct);
            var profileAnalysis = profileAnalysisRow is null ? null
                : box.IsConfigured ? (object)new { profileAnalysisRow.CreatedAt, content = box.OpenText(profileAnalysisRow.Content, $"profile-analysis:{uid}") }
                : new { profileAnalysisRow.CreatedAt };

            var req = new DataRightsRequest { UserId = uid, Type = DataRightsType.Export, Status = DataRightsStatus.Completed, CompletedAt = DateTime.UtcNow };
            db.DataRightsRequests.Add(req);
            await db.SaveChangesAsync(ct);

            return Results.Ok(new
            {
                exportedAt = DateTime.UtcNow,
                account = new { appUser.Id, appUser.Email, appUser.EmailConfirmed },
                profile,
                kpss,
                cvs,
                profileAnalysis,
                recommendations,
                subscriptions = subs.Select(s => new { s.Id, s.PlanId, Status = s.Status.ToString(), s.StartDate, s.EndDate, s.AutoRenew }),
                payments,
                savedJobs = saved,
                applications = apps,
                conversations,
                notifications
            });
        });

        me.MapPost("/deletion-request", async (PasswordConfirmInput input, ClaimsPrincipal user, UserManager<AppUser> users, CareerDbContext db, CvStorage cvStorage, HttpContext http, SessionService sessions, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var appUser = await users.FindByIdAsync(uid.ToString());
            if (appUser is null || !await users.CheckPasswordAsync(appUser, input.Password))
                return Problem(401, "Hesap ve veri silme talebi için parolanızı doğrulamalısınız.");

            var cvs = await db.Cvs.Where(c => c.UserId == uid).ToListAsync(ct);
            if (cvStorage.IsConfigured)
                foreach (var cv in cvs) cvStorage.Delete(cv.Id);

            await db.Cvs.Where(c => c.UserId == uid).ExecuteDeleteAsync(ct);
            await db.Conversations.Where(c => c.UserId == uid).ExecuteDeleteAsync(ct);
            await db.ProfileAnalyses.Where(p => p.UserId == uid).ExecuteDeleteAsync(ct);
            await db.CareerRecommendations.Where(r => r.UserId == uid).ExecuteDeleteAsync(ct);
            await db.JobMatches.Where(m => m.UserId == uid).ExecuteDeleteAsync(ct);
            await db.SavedJobs.Where(s => s.UserId == uid).ExecuteDeleteAsync(ct);
            await db.Applications.Where(a => a.UserId == uid).ExecuteDeleteAsync(ct);
            await db.WhatsAppAccounts.Where(w => w.UserId == uid).ExecuteDeleteAsync(ct);
            await db.Notifications.Where(n => n.UserId == uid).ExecuteDeleteAsync(ct);
            await db.NotificationPreferences.Where(p => p.UserId == uid).ExecuteDeleteAsync(ct);
            await db.PushDevices.Where(d => d.UserId == uid).ExecuteDeleteAsync(ct);
            await db.KpssProfiles.Where(k => k.UserId == uid).ExecuteDeleteAsync(ct);
            await db.Profiles.Where(p => p.UserId == uid).ExecuteDeleteAsync(ct);
            await db.AiConsents.Where(a => a.UserId == uid).ExecuteDeleteAsync(ct);
            await db.RefreshSessions.Where(s => s.UserId == uid).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);

            // Anonimleştirilmiş hesap kilidi (finansal/ödeme kayıtları yasal saklama kapsamında korunur)
            var anon = $"deleted-{uid:N}@deleted.rotam.local";
            appUser.Email = anon;
            appUser.UserName = anon;
            appUser.NormalizedEmail = anon.ToUpperInvariant();
            appUser.NormalizedUserName = anon.ToUpperInvariant();
            appUser.EmailConfirmed = false;
            appUser.LockoutEnabled = true;
            appUser.LockoutEnd = DateTimeOffset.MaxValue;
            await users.UpdateAsync(appUser);

            db.DataRightsRequests.Add(new DataRightsRequest
            {
                UserId = uid, Type = DataRightsType.Deletion, Status = DataRightsStatus.Completed, CompletedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
            sessions.Clear(http);
            return Results.Ok(new { message = "Kişisel kariyer verileriniz silindi ve hesabınız kapatıldı." });
        });
    }
}
