using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
// Jooble anahtarı istek yolunda taşınır; istek adresleri günlüğe yazılmasın.
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
void AddJobProvider<T>() where T : class, IJobSourceProvider
{
    builder.Services.AddHttpClient<T>(c =>
    {
        c.Timeout = TimeSpan.FromSeconds(30);
        c.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<T>());
}
var rawConnection = builder.Configuration.GetConnectionString("Career")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? throw new InvalidOperationException("ConnectionStrings:Career veya DATABASE_URL yapılandırılmalıdır.");
var connection = ConnectionStringHelper.NormalizePostgres(rawConnection);
var key = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
    throw new InvalidOperationException("Jwt:Key en az 32 bayt olmalıdır.");
var issuer = builder.Configuration["Jwt:Issuer"] ?? "RoTam";
var audience = builder.Configuration["Jwt:Audience"] ?? "RoTamClients";
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
builder.Services.AddDbContext<CareerDbContext>(options => options.UseNpgsql(connection));
// Identity e-posta doğrulama / parola sıfırlama belirteçleri DataProtection anahtarlarıyla imzalanır.
// Render gibi kalıcı disk olmayan ortamlarda anahtarlar veritabanında tutulmazsa yeniden başlatmada bağlantılar geçersizleşir.
builder.Services.AddDataProtection().SetApplicationName("RoTam").PersistKeysToDbContext<CareerDbContext>();
builder.Services.AddHttpClient("brevo", client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddScoped<JobIngestion>();
builder.Services.AddScoped<JobSyncWorker>();
builder.Services.AddScoped<JobScheduledSyncWorker>();
builder.Services.AddScoped<JobMaintenance>();
builder.Services.AddScoped<PlanLimits>();
builder.Services.AddHttpClient<JobHubClient>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(60);
    c.MaxResponseContentBufferSize = 32 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<JobHubSync>();
builder.Services.AddScoped<JobHubWorker>();
builder.Services.AddScoped<JobAlertWorker>();
builder.Services.AddHttpClient<RemotiveJobProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<RemotiveJobProvider>());
builder.Services.AddHttpClient<ArbeitnowJobProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<ArbeitnowJobProvider>());
builder.Services.AddHttpClient<OfficialRssJobProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<OfficialRssJobProvider>());
builder.Services.AddHttpClient<JobicyJobProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<JobicyJobProvider>());
builder.Services.AddHttpClient<HimalayasJobProvider>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    c.DefaultRequestHeaders.UserAgent.ParseAdd("RoTamKariyerBot/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IJobSourceProvider>(sp => sp.GetRequiredService<HimalayasJobProvider>());
AddJobProvider<SmartRecruitersJobProvider>();
AddJobProvider<LeverJobProvider>();
AddJobProvider<GreenhouseJobProvider>();
AddJobProvider<AshbyJobProvider>();
AddJobProvider<WorkableJobProvider>();
AddJobProvider<JoobleJobProvider>();
builder.Services.AddHttpClient("keep-alive", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHostedService<KeepAliveService>();
builder.Services.AddScoped<IJobSourceProvider, LinkedInJobProvider>();
builder.Services.AddScoped<IJobSourceProvider, IskurJobProvider>();
builder.Services.AddScoped<IJobSourceProvider, KariyerNetJobProvider>();
builder.Services.AddHttpClient<OpenAiProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
    client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IAiProvider>(sp => sp.GetRequiredService<OpenAiProvider>());
builder.Services.AddSingleton<SecretBox>();
builder.Services.AddScoped<CvStorage>();
builder.Services.AddScoped<ICvScanner, ClamAvScanner>();
builder.Services.AddScoped<AiGateway>();
builder.Services.AddScoped<FeatureStatus>();
builder.Services.AddScoped<MatchService>();
builder.Services.AddHttpClient<MetaWhatsAppSender>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 65536;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IWhatsAppSender>(sp => sp.GetRequiredService<MetaWhatsAppSender>());
builder.Services.AddHttpClient<IyzicoPaymentProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.MaxResponseContentBufferSize = 256 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IPaymentProvider>(sp => sp.GetRequiredService<IyzicoPaymentProvider>());
builder.Services.AddHttpClient<ShopierPaymentProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IPaymentProvider>(sp => sp.GetRequiredService<ShopierPaymentProvider>());
builder.Services.AddScoped<PaymentProcessor>();
builder.Services.AddScoped<SalesTerms>();
builder.Services.AddScoped<ShopierSyncWorker>();
builder.Services.AddScoped<IStoreReceiptValidator, AppleAppStoreValidator>();
builder.Services.AddScoped<IStoreReceiptValidator, GooglePlayValidator>();
builder.Services.AddScoped<WhatsAppWorker>();
builder.Services.AddScoped<WhatsAppDispatcher>();
builder.Services.AddScoped<JobNotificationWorker>();
builder.Services.AddScoped<CommunicationRetentionWorker>();
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = CvTextExtractor.MaxBytes + 65536);
builder.Services.AddHangfire(config => config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer().UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(connection)));
if (builder.Configuration.GetValue("Jobs:Enabled", true))
{
    builder.Services.AddHangfireServer(options => options.WorkerCount = builder.Configuration.GetValue("Jobs:WorkerCount", 2));
    builder.Services.AddHostedService<RecurringJobSetup>();
}
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddIdentityCore<AppUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = true;
    options.Password.RequiredLength = 12;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<CareerDbContext>().AddDefaultTokenProviders();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = issuer, ValidateAudience = true, ValidAudience = audience,
        ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey,
        ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = ClaimTypes.NameIdentifier
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("JobListings", policy => policy.RequireAuthenticatedUser().AddRequirements(new MembershipRequirement()));
    options.AddPolicy("ProfileAccess", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("profile")));
    options.AddPolicy("CareerMatching", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("career_matching")));
    options.AddPolicy("KpssEligibility", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("kpss_eligibility")));
    options.AddPolicy("CvAnalysis", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("cv_analysis")));
    options.AddPolicy("AiChat", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("ai_chat")));
    options.AddPolicy("WhatsAppAccess", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("whatsapp")));
    options.AddPolicy("Applications", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("applications")));
    options.AddPolicy("Roadmap", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("roadmap")));
    options.AddPolicy("Interview", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("interview")));
    options.AddPolicy("AdvancedFilters", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("advanced_filters")));
    options.AddPolicy("SavedSearches", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement(PlanCatalog.SavedSearches)));
    options.AddPolicy("CareerReport", policy => policy.RequireAuthenticatedUser().AddRequirements(new FeatureRequirement("career_report")));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, FeatureHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, MembershipHandler>();
builder.Services.AddSingleton(new TokenIssuer(signingKey, issuer, audience));
builder.Services.AddScoped<SessionService>();
builder.Services.AddScoped<VerificationMailer>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddDistributedMemoryCache();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
}
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("ai", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("communications", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("whatsapp-hook", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("job-submit", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
    options.AddPolicy("ingest", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("billing", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();
if (args.Length > 0 && args[0] == "--migrate")
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CareerDbContext>();
    await db.Database.MigrateAsync();
    Console.WriteLine("Veritabanı migrationları uygulandı.");
    return;
}
if (builder.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CareerDbContext>().Database.MigrateAsync();
}
var bootstrapAdminEmail = builder.Configuration["Admin:BootstrapEmail"];
if (!string.IsNullOrWhiteSpace(bootstrapAdminEmail))
{
    await using var scope = app.Services.CreateAsyncScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    var candidate = await users.FindByEmailAsync(bootstrapAdminEmail.Trim());
    if (candidate is not null && await users.IsEmailConfirmedAsync(candidate))
    {
        if (!await roles.RoleExistsAsync("Admin")) await roles.CreateAsync(new IdentityRole<Guid>("Admin"));
        if (!await users.IsInRoleAsync(candidate, "Admin")) await users.AddToRoleAsync(candidate, "Admin");
    }
}
if (args.Length > 0 && args[0] == "--provision-admin")
{
    if (args.Length != 2) { Console.Error.WriteLine("Doğrulanmış hesap e-postası gerekli."); Environment.ExitCode = 1; return; }
    await using var scope = app.Services.CreateAsyncScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    var user = await users.FindByEmailAsync(args[1]);
    if (user is null || !await users.IsEmailConfirmedAsync(user))
    { Console.Error.WriteLine("Doğrulanmış hesap bulunamadı."); Environment.ExitCode = 1; return; }
    if (!await roles.RoleExistsAsync("Admin"))
    {
        var created = await roles.CreateAsync(new IdentityRole<Guid>("Admin"));
        if (!created.Succeeded) { Console.Error.WriteLine("Rol oluşturulamadı."); Environment.ExitCode = 1; return; }
    }
    if (!await users.IsInRoleAsync(user, "Admin") && !(await users.AddToRoleAsync(user, "Admin")).Succeeded)
    { Console.Error.WriteLine("Rol atanamadı."); Environment.ExitCode = 1; return; }
    Console.WriteLine("Yönetici rolü atandı. Kullanıcı yeniden giriş yapmalıdır.");
    return;
}
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (AiServiceException e) when (!context.Response.HasStarted)
    {
        context.Response.StatusCode = e.Status;
        await context.Response.WriteAsJsonAsync(new { error = e.Message });
    }
    catch (JobHubException e) when (!context.Response.HasStarted)
    {
        context.Response.StatusCode = e.Status;
        await context.Response.WriteAsJsonAsync(new { detail = e.Message, status = e.Status });
    }
});
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
if (allowedOrigins.Length > 0) app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapGet("/", () => Results.Ok(new { service = "RoTam Kariyer API", status = "ok", health = "/health/ready" }));
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (CareerDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapAuthEndpoints();
app.MapJobEndpoints();
app.MapJobIngest();
app.MapJobSubmissions();
app.MapIntelligence();
app.MapCommunications();
app.MapBillingAndTracking();
app.MapCareerIntelligenceAndKvkk();
app.MapAdminPanel();
app.MapAdminJobs();
app.MapSavedSearches();
var api = app.MapGroup("/api/v1");
SalesTerms.Map(api);
api.MapGet("/plans", async (CareerDbContext db, Microsoft.Extensions.Caching.Distributed.IDistributedCache cache, FeatureStatus status, SalesTerms terms, CancellationToken ct) =>
{
    // Satış kapalıyken paket ve fiyat yayımlanmaz.
    if (!terms.IsOpen) return Results.Ok(Array.Empty<object>());
    var cached = await cache.GetStringAsync("public:plans", ct);
    if (!string.IsNullOrEmpty(cached)) return Results.Content(cached, "application/json");
    var plans = await db.Plans.AsNoTracking().Where(p => p.IsActive).Select(p => new
    {
        p.Id, p.Code, p.Name, Prices = p.Prices.Where(x => x.IsActive).Select(x => new { x.Id, x.Period, x.Amount, x.Currency }),
        Features = p.Features.Select(x => new { x.Feature, x.MonthlyQuota })
    }).ToListAsync(ct);
    var result = plans.Select(p => new
    {
        p.Id, p.Code, p.Name, p.Prices,
        Features = p.Features.Select(x => new { x.Feature, x.MonthlyQuota, Unit = PlanCatalog.UnitOf(x.Feature).ToString(),
            Name = PlanCatalog.All.FirstOrDefault(f => f.Code == x.Feature)?.Name ?? x.Feature, Available = status.IsAvailable(x.Feature) })
    });
    var json = System.Text.Json.JsonSerializer.Serialize(result, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
    await cache.SetStringAsync("public:plans", json, new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
    }, ct);
    return Results.Content(json, "application/json");
});
api.MapGet("/me/profile", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
{
    var id = user.UserId();
    var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == id, ct);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
}).RequireAuthorization();
api.MapPut("/me/profile", async (ProfileInput input, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
{
    if (!ProfileValidation.IsValid(input, DateTime.UtcNow.Year))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = ["Profil alanlarını ve sayısal değerleri kontrol edin."] });
    var id = user.UserId();
    var profile = await db.Profiles.SingleOrDefaultAsync(x => x.UserId == id, ct);
    if (profile is null) { profile = new UserProfile { UserId = id }; db.Profiles.Add(profile); }
    profile.FullName = input.FullName.Trim(); profile.City = input.City; profile.Phone = input.Phone;
    profile.EducationLevel = input.EducationLevel; profile.University = input.University;
    profile.Department = input.Department; profile.GraduationYear = input.GraduationYear;
    profile.ExperienceMonths = input.ExperienceMonths; profile.CareerGoal = input.CareerGoal;
    profile.WorkPreference = input.WorkPreference; profile.SalaryExpectation = input.SalaryExpectation;
    profile.Skills = input.Skills; profile.Languages = input.Languages; profile.WorkHistory = input.WorkHistory;
    profile.SectorExperience = input.SectorExperience;
    static string? Optional(string? value, string? current) => value is null ? current : string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    profile.Occupation = Optional(input.Occupation, profile.Occupation);
    profile.Certifications = Optional(input.Certifications, profile.Certifications);
    profile.EmploymentPreference = Optional(input.EmploymentPreference, profile.EmploymentPreference);
    profile.PreferredSectors = Optional(input.PreferredSectors, profile.PreferredSectors);
    await db.SaveChangesAsync(ct);
    return Results.Ok(profile);
}).RequireAuthorization();
api.MapGet("/me/subscription", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
    await db.Subscriptions.AsNoTracking().Where(x => x.UserId == user.UserId())
        .OrderByDescending(x => x.CreatedAt).Select(x => new { x.Id, x.PlanId, PlanName = db.Plans.Where(p => p.Id == x.PlanId).Select(p => p.Name).FirstOrDefault(), Status = x.Status.ToString(),
            x.StartDate, x.EndDate, x.RenewalDate, x.AutoRenew }).ToListAsync(ct)).RequireAuthorization();
app.Run();

public partial class Program { }
