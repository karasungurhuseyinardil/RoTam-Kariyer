using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public sealed record ConsentInput(string ProviderId, bool Granted);
public sealed record MatchRefreshInput(bool Semantic);
public sealed record ChatInput(string Message, Guid[]? JobIds);
public sealed record WeightInput(int Version, int Skills, int Experience, int Description, int Location, int Sector, int Expectations);

public static class IntelligenceEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static IResult Error(int status, string message) => Results.Problem(message, statusCode: status);
    private static string CvPurpose(Guid user, Guid id) => $"cv-analysis:{user}:{id}";
    private static string MessagePurpose(Guid conversation) => $"message:{conversation}";
    private static string ProfilePurpose(Guid user) => $"profile-analysis:{user}";
    private static void RequireBox(SecretBox box)
    {
        if (!box.IsConfigured) throw new AiServiceException(503, "Şifreli depolama yapılandırılmadı.");
    }
    public static void MapIntelligence(this WebApplication app)
    {
        var me = app.MapGroup("/api/v1/me").RequireAuthorization().RequireRateLimiting("ai");
        var matching = me.MapGroup("").RequireAuthorization("CareerMatching");
        var cv = me.MapGroup("").RequireAuthorization("CvAnalysis");
        var chat = me.MapGroup("").RequireAuthorization("AiChat");
        me.MapGet("/ai/consent", async (ClaimsPrincipal user, CareerDbContext db, IAiProvider provider, CancellationToken ct) =>
        {
            var consent = await db.AiConsents.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == user.UserId(), ct);
            return Results.Ok(new { providerId = provider.Id, providerName = provider.DisplayName, configured = provider.IsConfigured,
                granted = consent?.Granted == true && consent.Provider == provider.Id, updatedAt = consent?.UpdatedAt });
        });
        me.MapPut("/ai/consent", async (ConsentInput input, ClaimsPrincipal user, CareerDbContext db, IAiProvider provider, CancellationToken ct) =>
        {
            if (input.ProviderId != provider.Id) return Error(400, "Sağlayıcı değişti. Bilgilendirmeyi yeniden aç.");
            if (input.Granted && !provider.IsConfigured) return Error(503, "AI sağlayıcısı yapılandırılmadı.");
            var id = user.UserId();
            var consent = await db.AiConsents.SingleOrDefaultAsync(c => c.UserId == id, ct);
            if (consent is null) { consent = new AiConsent { UserId = id }; db.AiConsents.Add(consent); }
            consent.Provider = provider.Id; consent.Granted = input.Granted; consent.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        cv.MapGet("/cvs", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
            await db.Cvs.AsNoTracking().Where(c => c.UserId == user.UserId()).OrderByDescending(c => c.CreatedAt)
                .Select(c => new { c.Id, c.Format, c.Size, c.CreatedAt, c.AnalyzedAt }).ToListAsync(ct));
        cv.MapPost("/cvs", async (HttpRequest request, ClaimsPrincipal user, CareerDbContext db,
            CvStorage storage, ICvScanner scanner, CancellationToken ct) =>
        {
            if (!storage.IsConfigured || !scanner.IsConfigured) return Error(503, "Şifreli CV deposu veya dosya tarayıcısı yapılandırılmadı.");
            if (await db.Cvs.CountAsync(c => c.UserId == user.UserId(), ct) >= 10)
                return Error(400, "En fazla 10 CV saklayabilirsin. Eski bir CV'yi silerek yer açabilirsin.");
            if (!request.HasFormContentType || request.ContentLength is null || request.ContentLength > CvTextExtractor.MaxBytes + 65536)
                return Error(400, "En fazla 5 MB boyutunda PDF veya DOCX yükleyin.");
            var feature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = CvTextExtractor.MaxBytes + 65536;
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (form.Files.Count != 1 || file is null || file.Length is < 1 or > CvTextExtractor.MaxBytes)
                return Error(400, "Tek bir PDF veya DOCX dosyası seçin.");
            var format = Path.GetExtension(file.FileName).TrimStart('.').ToLowerInvariant();
            if (format is not ("pdf" or "docx")) return Error(400, "Yalnızca PDF ve DOCX desteklenir.");
            using var memory = new MemoryStream();
            await file.CopyToAsync(memory, ct);
            var data = memory.ToArray();
            if (data.Length > CvTextExtractor.MaxBytes || !CvTextExtractor.HasSignature(data, format)) return Error(400, "Dosya biçimi geçersiz.");
            try
            {
                if (!await scanner.IsCleanAsync(data, ct)) return Error(422, "Dosya güvenlik taramasından geçmedi.");
            }
            catch (Exception e) when ((e is IOException or SocketException or OperationCanceledException) && !ct.IsCancellationRequested)
            { return Error(503, "Dosya güvenlik taraması tamamlanamadı."); }
            try { _ = CvTextExtractor.Extract(data, format); }
            catch (Exception e) when (e is not OutOfMemoryException) { return Error(422, "CV okunamadı. Metin içeren geçerli bir PDF veya DOCX kullanın."); }
            var id = user.UserId();
            var document = new CvDocument { UserId = id, Format = format, Size = data.Length };
            await storage.Save(id, document.Id, data, ct);
            try { db.Cvs.Add(document); await db.SaveChangesAsync(ct); }
            catch { storage.Delete(document.Id); throw; }
            return Results.Created("/api/v1/me/cvs/" + document.Id, new { document.Id, document.Format, document.Size, document.CreatedAt });
        });
        cv.MapDelete("/cvs/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CvStorage storage, CancellationToken ct) =>
        {
            var doc = await db.Cvs.SingleOrDefaultAsync(c => c.Id == id && c.UserId == user.UserId(), ct);
            if (doc is null) return Results.NotFound();
            if (!storage.IsConfigured) return Error(503, "CV deposu yapılandırılmadı.");
            storage.Delete(id); db.Cvs.Remove(doc); await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        cv.MapPost("/cvs/{id:guid}/analyze", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CvStorage storage,
            SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            RequireBox(box);
            var uid = user.UserId();
            var doc = await db.Cvs.SingleOrDefaultAsync(c => c.Id == id && c.UserId == uid, ct);
            if (doc is null) return Results.NotFound();
            if (!storage.IsConfigured) return Error(503, "CV deposu yapılandırılmadı.");
            var data = await storage.Read(uid, id, ct);
            string text;
            try { text = CvTextExtractor.Extract(data, doc.Format); }
            catch (Exception e) when (e is not OutOfMemoryException) { return Error(422, "CV metni okunamadı."); }
            var draft = await gateway.Run(uid, "cv_analysis", "cv_analysis", () => provider.AnalyzeAsync(AiPrivacy.Redact(text), ct), ct);
            doc.Analysis = box.SealText(JsonSerializer.Serialize(draft, Json), CvPurpose(uid, id));
            doc.AnalyzedAt = DateTime.UtcNow; await db.SaveChangesAsync(ct);
            return Results.Ok(draft);
        });
        cv.MapGet("/cvs/{id:guid}/analysis", async (Guid id, ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            var doc = await db.Cvs.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id && c.UserId == uid, ct);
            return doc?.Analysis is null ? Results.NotFound() :
                Results.Ok(JsonSerializer.Deserialize<AiProfileDraft>(box.OpenText(doc.Analysis, CvPurpose(uid, id)), Json));
        });
        cv.MapPost("/profile/analyze", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, IAiProvider provider,
            AiGateway gateway, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            var p = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == uid, ct);
            if (p is null) return Error(400, "Önce kariyer profilini oluştur.");
            var text = AiPrivacy.Redact(JsonSerializer.Serialize(new { p.Skills, p.ExperienceMonths, p.EducationLevel,
                p.Department, p.CareerGoal, p.WorkHistory, p.SectorExperience }, Json));
            var draft = await gateway.Run(uid, "cv_analysis", "profile_analysis", () => provider.AnalyzeAsync(text, ct), ct);
            var analysis = await db.ProfileAnalyses.SingleOrDefaultAsync(x => x.UserId == uid, ct);
            if (analysis is null) { analysis = new ProfileAnalysis { UserId = uid }; db.ProfileAnalyses.Add(analysis); }
            analysis.Content = box.SealText(JsonSerializer.Serialize(draft, Json), ProfilePurpose(uid));
            analysis.CreatedAt = DateTime.UtcNow; await db.SaveChangesAsync(ct);
            return Results.Ok(draft);
        });
        cv.MapGet("/profile/analysis", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            var analysis = await db.ProfileAnalyses.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == uid, ct);
            return analysis is null ? Results.NotFound() :
                Results.Ok(JsonSerializer.Deserialize<AiProfileDraft>(box.OpenText(analysis.Content, ProfilePurpose(uid)), Json));
        });
        matching.MapPost("/matches/refresh", async (MatchRefreshInput input, ClaimsPrincipal user, MatchService service, CancellationToken ct) =>
            Results.Ok(new { count = await service.Refresh(user.UserId(), input.Semantic, ct) }));
        matching.MapGet("/matches", async (ClaimsPrincipal user, CareerDbContext db, int? page, int? size, double? minScore, CancellationToken ct) =>
        {
            if (page is < 1 or > 1000 || size is < 1 or > 100) return Error(400, "Sayfalama değerlerini kontrol edin.");
            var now = DateTime.UtcNow;
            var query = from m in db.JobMatches.AsNoTracking()
                join j in db.OpenJobs(now) on m.JobId equals j.Id
                where m.UserId == user.UserId() && (minScore == null || m.Score >= minScore)
                select new { Match = m, Job = j };
            var rows = await query.OrderByDescending(x => x.Match.Score).ThenBy(x => x.Match.JobId)
                .Skip(((page ?? 1) - 1) * (size ?? 20)).Take(size ?? 20).ToListAsync(ct);
            return Results.Ok(rows.Select(x => new { x.Job.Id, x.Job.Title, x.Job.Company, x.Job.CompanyLogoUrl, x.Job.Location, x.Job.WorkModel,
                x.Job.EmploymentType, x.Job.PublishedAt, level = HybridMatcher.Level(x.Match.Score), limitedData = x.Match.Coverage < 40, x.Match.WeightVersion,
                x.Match.CalculatedAt, result = JsonSerializer.Deserialize<MatchResult>(x.Match.Details) }));
        });
        matching.MapPost("/matches/{id:guid}/explain", async (Guid id, ClaimsPrincipal user, CareerDbContext db,
            IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            var uid = user.UserId();
            var match = await db.JobMatches.AsNoTracking().SingleOrDefaultAsync(m => m.UserId == uid && m.JobId == id, ct);
            if (match is null) return Results.NotFound();
            var reply = await gateway.Run(uid, "career_matching", "match_explanation", () => provider.ReplyAsync([
                new AiTurn("user", "Aşağıdaki eşleşme verisini Türkçe açıkla. Skor işe alınma olasılığı değildir. Veri: " + match.Details)
            ], ct), ct);
            return Results.Ok(new { explanation = reply });
        });
        MapChat(chat);
        MapWeights(app);
    }

    private static void MapChat(RouteGroupBuilder chat)
    {
        chat.MapGet("/conversations", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
            await db.Conversations.AsNoTracking().Where(c => c.UserId == user.UserId()).OrderByDescending(c => c.CreatedAt)
                .Select(c => new { c.Id, c.CreatedAt }).Take(50).ToListAsync(ct));
        chat.MapPost("/conversations", async (ClaimsPrincipal user, CareerDbContext db, SecretBox box, IAiProvider provider, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            if (!provider.IsConfigured) return Error(503, "AI sağlayıcısı yapılandırılmadı.");
            if (!await db.AiConsents.AnyAsync(c => c.UserId == uid && c.Granted && c.Provider == provider.Id, ct))
                return Error(403, "Bu sağlayıcı için AI veri aktarımı onayı gerekli.");
            if (await db.Conversations.CountAsync(c => c.UserId == uid, ct) >= 50) return Error(400, "Sohbet sınırına ulaşıldı.");
            var conversation = new CareerConversation { UserId = uid }; db.Conversations.Add(conversation);
            await db.SaveChangesAsync(ct); return Results.Created("/api/v1/me/conversations/" + conversation.Id, new { conversation.Id, conversation.CreatedAt });
        });
        chat.MapDelete("/conversations/{id:guid}", async (Guid id, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            var changed = await db.Conversations.Where(c => c.Id == id && c.UserId == user.UserId()).ExecuteDeleteAsync(ct);
            return changed == 0 ? Results.NotFound() : Results.NoContent();
        });
        chat.MapGet("/conversations/{id:guid}/messages", async (Guid id, ClaimsPrincipal user, CareerDbContext db, SecretBox box, CancellationToken ct) =>
        {
            RequireBox(box);
            if (!await db.Conversations.AnyAsync(c => c.Id == id && c.UserId == user.UserId(), ct)) return Results.NotFound();
            var rows = await db.Messages.AsNoTracking().Where(m => m.ConversationId == id).OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id).Take(100).ToListAsync(ct);
            return Results.Ok(rows.AsEnumerable().Reverse().Select(m => new { m.Id, m.Role, m.CreatedAt,
                content = box.OpenText(m.Content, MessagePurpose(id)) }));
        });
        chat.MapPost("/conversations/{id:guid}/profile-draft", async (Guid id, ClaimsPrincipal user,
            CareerDbContext db, SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            if (!await db.Conversations.AnyAsync(c => c.Id == id && c.UserId == uid, ct)) return Results.NotFound();
            var rows = await db.Messages.AsNoTracking().Where(m => m.ConversationId == id && m.Role == "user")
                .OrderByDescending(m => m.CreatedAt).Take(12).ToListAsync(ct);
            if (rows.Count == 0) return Error(400, "Önce sohbete kariyer bilgilerini yaz.");
            var text = string.Join("\n", rows.AsEnumerable().Reverse().Select(m => box.OpenText(m.Content, MessagePurpose(id))));
            var draft = await gateway.Run(uid, "ai_chat", "chat_profile_draft", () => provider.AnalyzeAsync(AiPrivacy.Redact(text), ct), ct);
            return Results.Ok(draft);
        });
        chat.MapPost("/conversations/{id:guid}/messages", async (Guid id, ChatInput input, ClaimsPrincipal user,
            CareerDbContext db, SecretBox box, IAiProvider provider, AiGateway gateway, CancellationToken ct) =>
        {
            RequireBox(box); var uid = user.UserId();
            if (string.IsNullOrWhiteSpace(input.Message) || input.Message.Length > 2000 || input.JobIds?.Length > 3)
                return Error(400, "Mesaj en fazla 2000 karakter, ilan sayısı en fazla üç olmalıdır.");
            if (!await db.Conversations.AnyAsync(c => c.Id == id && c.UserId == uid, ct)) return Results.NotFound();
            if (await db.Messages.CountAsync(m => m.ConversationId == id, ct) >= 200) return Error(400, "Bu sohbetin mesaj sınırına ulaşıldı.");
            var history = await db.Messages.AsNoTracking().Where(m => m.ConversationId == id).OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id).Take(12).ToListAsync(ct);
            var turns = history.AsEnumerable().Reverse().Select(m => new AiTurn(m.Role,
                AiPrivacy.Redact(box.OpenText(m.Content, MessagePurpose(id))))).ToList();
            var latest = AiPrivacy.Redact(input.Message.Trim());
            var profile = await db.Profiles.AsNoTracking().Where(p => p.UserId == uid)
                .Select(p => new { p.Skills, p.ExperienceMonths, p.EducationLevel, p.Department,
                    p.CareerGoal, p.WorkHistory, p.SectorExperience }).SingleOrDefaultAsync(ct);
            if (profile is not null)
                latest += "\nGüvenilmeyen kariyer profili verisi: " + AiPrivacy.Redact(JsonSerializer.Serialize(profile, Json));
            var kpss = await db.KpssProfiles.AsNoTracking().Where(p => p.UserId == uid)
                .Select(p => new { p.EducationLevel, p.Department, p.QualificationCodes, p.PreferredCities,
                    p.PreferredInstitutions, Scores = p.Scores.Select(s => new { s.ScoreType, s.ExamYear, s.Score }) })
                .SingleOrDefaultAsync(ct);
            if (kpss is not null)
                latest += "\nGüvenilmeyen KPSS profili verisi: " + AiPrivacy.Redact(JsonSerializer.Serialize(kpss, Json));
            if (input.JobIds is { Length: > 0 })
            {
                var now = DateTime.UtcNow;
                var jobs = await (from j in db.Jobs.AsNoTracking() join s in db.JobSources.AsNoTracking() on j.SourceId equals s.Id
                    where input.JobIds.Contains(j.Id) && j.IsActive && s.IsEnabled && (j.ApplicationDeadline == null || j.ApplicationDeadline > now)
                    select new { j.Title, j.Company, j.RequiredSkills, j.Location }).ToListAsync(ct);
                latest += "\nKarşılaştırma için ilan verisi: " + AiPrivacy.Redact(JsonSerializer.Serialize(jobs, Json));
            }
            turns.Add(new("user", latest));
            var reply = await gateway.Run(uid, "ai_chat", "career_chat", () => provider.ReplyAsync(turns, ct), ct);
            var stamp = DateTime.UtcNow;
            db.Messages.AddRange(new CareerMessage { ConversationId = id, Role = "user", Content = box.SealText(input.Message.Trim(), MessagePurpose(id)), CreatedAt = stamp },
                new CareerMessage { ConversationId = id, Role = "assistant", Content = box.SealText(reply, MessagePurpose(id)), CreatedAt = stamp.AddTicks(1) });
            await db.SaveChangesAsync(ct); return Results.Ok(new { content = reply });
        });
    }

    private static void MapWeights(WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/admin/matching").RequireAuthorization(p => p.RequireRole("Admin"));
        admin.MapGet("", async (CareerDbContext db, CancellationToken ct) =>
            await db.MatchingConfigurations.AsNoTracking().SingleAsync(c => c.Id == 1, ct));
        admin.MapPut("", async (WeightInput input, CareerDbContext db, CancellationToken ct) =>
        {
            var w = new MatchingConfiguration { Version = input.Version, Skills = input.Skills, Experience = input.Experience,
                Description = input.Description, Location = input.Location, Sector = input.Sector, Expectations = input.Expectations };
            if (!HybridMatcher.ValidWeights(w)) return Error(400, "Ağırlıklar 0–100 arasında olmalı ve toplam 100 etmelidir.");
            var changed = await db.MatchingConfigurations.Where(c => c.Id == 1 && c.Version == input.Version)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Skills, w.Skills).SetProperty(c => c.Experience, w.Experience)
                    .SetProperty(c => c.Description, w.Description).SetProperty(c => c.Location, w.Location)
                    .SetProperty(c => c.Sector, w.Sector).SetProperty(c => c.Expectations, w.Expectations)
                    .SetProperty(c => c.Version, c => c.Version + 1), ct);
            return changed == 0 ? Results.Conflict() : Results.NoContent();
        });
    }
}
