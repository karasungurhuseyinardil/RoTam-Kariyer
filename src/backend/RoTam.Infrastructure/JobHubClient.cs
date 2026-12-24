using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace RoTam.Infrastructure;

public sealed record HubCompany(Guid Id, string Name, string? LogoUrl, bool IsVerified);
public sealed record HubJobSource(Guid LinkId, string Code, string Name, string Url, string ExternalId, bool IsActive, bool IsPrimary);
public sealed record HubJob(Guid Id, long Revision, string State, Guid? MergedIntoId, string Title, HubCompany? Company, string Description,
    string Location, string? City, string? District, bool InTurkey, string? EmploymentType, string? WorkModel, string? Seniority,
    decimal? SalaryMin, decimal? SalaryMax, string? Currency, string? SalaryText, int? ExperienceMonths, string? EducationLevel,
    string[] Skills, string? Sector, string? CategoryHint, DateTimeOffset PublishedAt, DateTimeOffset? ExpiresAt, DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt, bool IsVerified, HubJobSource[] Sources);
public sealed record HubChanges(Guid Epoch, long Cursor, bool HasMore, HubJob[] Items);
public sealed record HubBeat(Guid Id, long Revision, DateTimeOffset LastSeenAt);
public sealed record HubHeartbeat(Guid Epoch, HubBeat[] Items);
public sealed record HubSource(string Code, string Name, string Adapter, string[] AllowedHosts, bool IsEnabled, string AccessStatus,
    DateTimeOffset? LastSuccessAt, DateTimeOffset? LastFailureAt, string? LastError, int ActiveJobs);

/// <summary>İlan servisi yanıt vermedi veya isteği reddetti. Message kullanıcıya gösterilebilir.</summary>
public sealed class JobHubException(int status, string message, Exception? inner = null) : Exception(message, inner)
{
    public int Status { get; } = status;
}

/// <summary>src/jobhub servisinin imzalı istemcisi. Anahtar ağda taşınmaz; istekler HMAC-SHA256 ile imzalanır.</summary>
public sealed class JobHubClient(HttpClient http, IConfiguration config)
{
    public const string Prefix = "/internal/v1";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static bool Configured(IConfiguration config) =>
        Uri.TryCreate(config["JobHub:BaseUrl"], UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.IsLoopback || config.GetValue("JobHub:AllowHttp", false))
        && config["JobHub:ServiceKey"] is { Length: >= 32 };
    public bool IsConfigured => Configured(config);

    public static string Sign(string key, string timestamp, string nonce, string method, string target, byte[] body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(
            string.Join('\n', timestamp, nonce, method.ToUpperInvariant(), target, Convert.ToHexStringLower(SHA256.HashData(body))))));

    /// <summary>path sorguyu da içerir ve kaçışlanmış olmalıdır. Servis hatası JobHubException olur.</summary>
    public async Task<HttpResponseMessage> Send(HttpMethod method, string path, byte[]? body, CancellationToken ct)
    {
        if (!IsConfigured) throw new JobHubException(503, "İlan servisi yapılandırılmadı.");
        var uri = new Uri(new Uri(config["JobHub:BaseUrl"]!), Prefix + path);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new("application/json");
        }
        request.Headers.Add("X-RoTam-Timestamp", timestamp);
        request.Headers.Add("X-RoTam-Nonce", nonce);
        request.Headers.Add("X-RoTam-Signature", Sign(config["JobHub:ServiceKey"]!, timestamp, nonce, method.Method, uri.PathAndQuery, body ?? []));
        try { return await http.SendAsync(request, ct); }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested)
        { throw new JobHubException(502, "İlan servisine ulaşılamadı.", e); }
    }

    public async Task<T> Call<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await Send(method, path, body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body, Json), ct);
        await EnsureSuccess(response, ct);
        try { return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new JsonException(); }
        catch (JsonException e) { throw new JobHubException(502, "İlan servisi beklenmeyen yanıt verdi.", e); }
    }

    public Task<T> Get<T>(string path, CancellationToken ct) => Call<T>(HttpMethod.Get, path, null, ct);

    public async Task Execute(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await Send(method, path, body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body, Json), ct);
        await EnsureSuccess(response, ct);
    }

    public static async Task EnsureSuccess(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var status = (int)response.StatusCode;
        if (status == 401) throw new JobHubException(502, "İlan servisi anahtarı kabul etmedi. JobHub:ServiceKey iki tarafta aynı olmalı.");
        string? detail = null;
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (json.RootElement.TryGetProperty("detail", out var value))
                detail = value.ValueKind == JsonValueKind.String ? value.GetString() : "Girilen değerleri kontrol edin.";
        }
        catch (JsonException) { }
        throw new JobHubException(status is 404 or 409 or 422 or 413 ? status : 502, detail ?? "İlan servisi isteği tamamlayamadı.");
    }
}
