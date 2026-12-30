using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

public static class PrincipalExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException());
}

public sealed record FeatureRequirement(string Feature) : IAuthorizationRequirement;

public sealed class FeatureHandler(CareerDbContext db, IConfiguration config)
    : AuthorizationHandler<FeatureRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, FeatureRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return;
        var now = DateTime.UtcNow;
        var allowed = context.User.IsInRole("Admin") || SalesTerms.IsFree(config, requirement.Feature) || await db.Subscriptions.AnyAsync(s => s.UserId == id
            && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
            && s.StartDate <= now && now < s.EndDate
            && db.Features.Any(f => f.PlanId == s.PlanId && f.Feature == requirement.Feature));
        if (allowed) context.Succeed(requirement);
    }
}

/// <summary>Satış kapalıyken ilanları her üye görür. Satış açıkken geçerli bir paket veya yöneticilik gerekir.</summary>
public sealed record MembershipRequirement : IAuthorizationRequirement;

public sealed class MembershipHandler(CareerDbContext db, IConfiguration config) : AuthorizationHandler<MembershipRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, MembershipRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return;
        var now = DateTime.UtcNow;
        if (context.User.IsInRole("Admin") || !SalesTerms.Open(config) || await db.Subscriptions.AnyAsync(s => s.UserId == id
            && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Cancelled)
            && s.StartDate <= now && now < s.EndDate))
            context.Succeed(requirement);
    }
}

public sealed class TokenIssuer(SecurityKey key, string issuer, string audience)
{
    public string Issue(Guid userId, IEnumerable<string> roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()), new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()) };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var token = new JwtSecurityToken(issuer, audience,
            claims,
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed class SessionService(CareerDbContext db, TokenIssuer issuer, IWebHostEnvironment env, IConfiguration config, UserManager<AppUser> users)
{
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string RandomToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
    private SameSiteMode CookieSameSite => !env.IsDevelopment() && config.GetValue("Auth:CrossSiteCookies", false)
        ? SameSiteMode.None : SameSiteMode.Strict;
    private void Cookie(HttpContext context, string token, DateTime expiry) =>
        context.Response.Cookies.Append("rotam_refresh", token, new CookieOptions
        {
            HttpOnly = true, Secure = !env.IsDevelopment(), SameSite = CookieSameSite,
            Path = "/api/v1/auth", Expires = expiry, IsEssential = true
        });
    public void Clear(HttpContext context) => context.Response.Cookies.Delete("rotam_refresh",
        new CookieOptions { Path = "/api/v1/auth", Secure = !env.IsDevelopment(), HttpOnly = true, SameSite = CookieSameSite });
    public async Task<string> Create(Guid userId, HttpContext context, CancellationToken ct, Guid? family = null)
    {
        var token = RandomToken();
        var expires = DateTime.UtcNow.AddDays(14);
        db.RefreshSessions.Add(new RefreshSession { UserId = userId, TokenHash = Hash(token),
            FamilyId = family ?? Guid.NewGuid(), ExpiresAt = expires });
        await db.SaveChangesAsync(ct);
        Cookie(context, token, expires);
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new UnauthorizedAccessException();
        return issuer.Issue(userId, await users.GetRolesAsync(user));
    }
    public async Task<string?> Rotate(HttpContext context, CancellationToken ct)
    {
        if (!context.Request.Cookies.TryGetValue("rotam_refresh", out var token)) return null;
        var hash = Hash(token);
        var session = await db.RefreshSessions.AsNoTracking().SingleOrDefaultAsync(s => s.TokenHash == hash, ct);
        if (session is null) return null;
        var now = DateTime.UtcNow;
        if (session.RevokedAt is not null)
        {
            await RevokeFamily(session.FamilyId, ct);
            return null;
        }
        if (session.ExpiresAt <= now) return null;
        var updated = await db.RefreshSessions.Where(s => s.Id == session.Id && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), ct);
        if (updated != 1) { await RevokeFamily(session.FamilyId, ct); return null; }
        return await Create(session.UserId, context, ct, session.FamilyId);
    }
    private Task<int> RevokeFamily(Guid family, CancellationToken ct) =>
        db.RefreshSessions.Where(s => s.FamilyId == family && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, DateTime.UtcNow), ct);
    public async Task Logout(HttpContext context, CancellationToken ct)
    {
        if (context.Request.Cookies.TryGetValue("rotam_refresh", out var token))
        {
            var hash = Hash(token);
            var session = await db.RefreshSessions.AsNoTracking().SingleOrDefaultAsync(s => s.TokenHash == hash, ct);
            if (session is not null) await RevokeFamily(session.FamilyId, ct);
        }
        Clear(context);
    }
}

public sealed class VerificationMailer(IConfiguration config, IHttpClientFactory http, ILogger<VerificationMailer> log)
{
    private string? From => config["Email:From"] ?? config["Smtp:From"];
    private bool UseBrevo => !string.IsNullOrWhiteSpace(config["Email:Brevo:ApiKey"]);
    public bool Configured => (UseBrevo || !string.IsNullOrWhiteSpace(config["Smtp:Host"]))
        && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(config["Client:BaseUrl"]);
    public async Task Send(string email, string token, string purpose)
    {
        if (!Configured) throw new InvalidOperationException("E-posta servisi yapılandırılmadı.");
        var url = QueryHelpers.AddQueryString(config["Client:BaseUrl"]!.TrimEnd('/') + "/" + purpose,
            new Dictionary<string, string?> { ["email"] = email, ["token"] = token });
        await SendText(email, "RoTam Kariyer hesap işlemi", "İşlemi tamamlamak için bağlantıyı açın: " + url);
    }

    public async Task SendText(string email, string subject, string body)
    {
        if (!Configured) throw new InvalidOperationException("E-posta servisi yapılandırılmadı.");
        if (UseBrevo) { await SendViaBrevo(email, subject, body); return; }
        using var smtp = new System.Net.Mail.SmtpClient(config["Smtp:Host"], int.Parse(config["Smtp:Port"] ?? "587"))
        { EnableSsl = true, Timeout = 20000 };
        if (!string.IsNullOrEmpty(config["Smtp:Username"]))
            smtp.Credentials = new System.Net.NetworkCredential(config["Smtp:Username"], config["Smtp:Password"]);
        using var message = new System.Net.Mail.MailMessage(From!, email) { Subject = subject, Body = body };
        await smtp.SendMailAsync(message);
    }

    // Render free planı SMTP portlarını (25/465/587) engeller; Brevo HTTPS API'si 443 üzerinden çalışır.
    private async Task SendViaBrevo(string email, string subject, string body)
    {
        var client = http.CreateClient("brevo");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = JsonContent.Create(new
            {
                sender = new { email = From, name = config["Email:FromName"] ?? "RoTam Kariyer" },
                to = new[] { new { email } },
                subject,
                textContent = body
            })
        };
        request.Headers.Add("api-key", config["Email:Brevo:ApiKey"]);
        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            log.LogError("Brevo e-posta gönderimi başarısız: {Status}", (int)response.StatusCode);
            throw new InvalidOperationException("E-posta gönderilemedi.");
        }
    }
}

public sealed record Credentials(string Email, string Password);
public sealed record EmailToken(string Email, string Token);
public sealed record EmailInput(string Email);
public sealed record ResetInput(string Email, string Token, string Password);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/v1/auth").RequireRateLimiting("auth");
        auth.MapPost("/register", async (Credentials input, UserManager<AppUser> users, VerificationMailer mail) =>
        {
            if (!mail.Configured) return Results.Problem("E-posta servisi yapılandırılmadı.", statusCode: 503);
            if (string.IsNullOrWhiteSpace(input.Email) || input.Email.Length > 254)
                return Results.BadRequest(new { error = "E-posta adresini kontrol edin." });
            var user = new AppUser { Id = Guid.NewGuid(), UserName = input.Email.Trim(), Email = input.Email.Trim() };
            var result = await users.CreateAsync(user, input.Password);
            if (!result.Succeeded) return Results.BadRequest(new { errors = result.Errors.Select(x => x.Description) });
            try { await mail.Send(user.Email!, await users.GenerateEmailConfirmationTokenAsync(user), "email-verify"); }
            catch (Exception)
            {
                return Results.Problem("Hesap oluşturuldu ancak doğrulama e-postası gönderilemedi. Doğrulama e-postasını yeniden gönderin.", statusCode: 503);
            }
            return Results.Accepted();
        });
        auth.MapPost("/verify-email", async (EmailToken input, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, IConfiguration config) =>
        {
            var user = await users.FindByEmailAsync(input.Email);
            if (user is null) return Results.BadRequest();
            var result = await users.ConfirmEmailAsync(user, input.Token);
            if (result.Succeeded)
            {
                var bootstrap = config["Admin:BootstrapEmail"];
                if (!string.IsNullOrWhiteSpace(bootstrap)
                    && string.Equals(user.Email, bootstrap.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    if (!await roles.RoleExistsAsync("Admin")) await roles.CreateAsync(new IdentityRole<Guid>("Admin"));
                    if (!await users.IsInRoleAsync(user, "Admin")) await users.AddToRoleAsync(user, "Admin");
                }
            }
            return result.Succeeded ? Results.Ok() : Results.BadRequest();
        });
        auth.MapPost("/resend-verification", async (EmailInput input, UserManager<AppUser> users, VerificationMailer mail) =>
        {
            var user = await users.FindByEmailAsync(input.Email);
            if (user is not null && !await users.IsEmailConfirmedAsync(user) && mail.Configured)
                await mail.Send(user.Email!, await users.GenerateEmailConfirmationTokenAsync(user), "email-verify");
            return Results.Accepted();
        });
        auth.MapPost("/login", async (Credentials input, UserManager<AppUser> users, SessionService sessions,
            HttpContext context, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(input.Email);
            if (user is null || !await users.IsEmailConfirmedAsync(user) || await users.IsLockedOutAsync(user))
                return Results.Unauthorized();
            if (!await users.CheckPasswordAsync(user, input.Password))
            {
                await users.AccessFailedAsync(user);
                return Results.Unauthorized();
            }
            await users.ResetAccessFailedCountAsync(user);
            return Results.Ok(new { accessToken = await sessions.Create(user.Id, context, ct), expiresIn = 600 });
        });
        auth.MapPost("/refresh", async (HttpContext context, SessionService sessions, CancellationToken ct) =>
        {
            if (context.Request.Headers["X-Requested-With"] != "RoTam") return Results.BadRequest();
            var token = await sessions.Rotate(context, ct);
            return token is null ? Results.Unauthorized() : Results.Ok(new { accessToken = token, expiresIn = 600 });
        });
        auth.MapPost("/logout", async (HttpContext context, SessionService sessions, CancellationToken ct) =>
        {
            if (context.Request.Headers["X-Requested-With"] != "RoTam") return Results.BadRequest();
            await sessions.Logout(context, ct);
            return Results.NoContent();
        });
        auth.MapGet("/sessions", async (ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
            await db.RefreshSessions.AsNoTracking().Where(s => s.UserId == user.UserId() && s.RevokedAt == null && s.ExpiresAt > DateTime.UtcNow)
                .Select(s => new { s.Id, s.FamilyId, s.ExpiresAt }).ToListAsync(ct)).RequireAuthorization();
        auth.MapDelete("/sessions/{family:guid}", async (Guid family, ClaimsPrincipal user, CareerDbContext db, CancellationToken ct) =>
        {
            await db.RefreshSessions.Where(s => s.UserId == user.UserId() && s.FamilyId == family && s.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, DateTime.UtcNow), ct);
            return Results.NoContent();
        }).RequireAuthorization();
        auth.MapPost("/forgot-password", async (EmailInput input, UserManager<AppUser> users, VerificationMailer mail) =>
        {
            var user = await users.FindByEmailAsync(input.Email);
            if (user is not null && await users.IsEmailConfirmedAsync(user) && mail.Configured)
                await mail.Send(user.Email!, await users.GeneratePasswordResetTokenAsync(user), "reset-password");
            return Results.Accepted();
        });
        auth.MapPost("/reset-password", async (ResetInput input, UserManager<AppUser> users, CareerDbContext db, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(input.Email);
            if (user is null) return Results.BadRequest();
            var result = await users.ResetPasswordAsync(user, input.Token, input.Password);
            if (result.Succeeded)
                await db.RefreshSessions.Where(s => s.UserId == user.Id && s.RevokedAt == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, DateTime.UtcNow), ct);
            return result.Succeeded ? Results.Ok() : Results.BadRequest(new { errors = result.Errors.Select(x => x.Description) });
        });
    }
}

