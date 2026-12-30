using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.IntegrationTests;

/// <summary>ROTAM_TEST_DB bağlantı dizesi yoksa test çalışmaz ve "atlandı" görünür.</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(TestApp.Connection)) Skip = "ROTAM_TEST_DB tanımlı değil.";
    }
}

[CollectionDefinition("db")]
public sealed class DbCollection : ICollectionFixture<TestApp>;

/// <summary>İlan servisinin yerine geçer; imzayı gerçek servis gibi doğrular.</summary>
public sealed class FakeHub : HttpMessageHandler
{
    public const string Key = "integration-test-service-key-0123456789";
    public readonly Dictionary<Guid, JsonObject> Jobs = [];
    public readonly List<(string Method, string Path, string Body)> Calls = [];
    public JsonArray Sources = [];
    public Guid Epoch = Guid.NewGuid();
    public bool Down;
    private long _revision;

    public void Reset() { Jobs.Clear(); Calls.Clear(); Sources = []; Epoch = Guid.NewGuid(); _revision = 0; Down = false; }

    public JsonObject Put(Guid id, Action<JsonObject>? change = null, params (string Code, string ExternalId, bool Active)[] sources)
    {
        if (!Jobs.TryGetValue(id, out var job))
            Jobs[id] = job = new JsonObject
            {
                ["id"] = id, ["state"] = "active", ["title"] = "Backend Developer", ["company"] = new JsonObject { ["id"] = Guid.NewGuid(), ["name"] = "Örnek", ["isVerified"] = false },
                ["description"] = "Açıklama", ["location"] = "İstanbul", ["city"] = "İstanbul", ["inTurkey"] = true, ["employmentType"] = "full_time", ["workModel"] = "hybrid",
                ["skills"] = new JsonArray("Python"), ["publishedAt"] = DateTime.UtcNow.AddDays(-1), ["firstSeenAt"] = DateTime.UtcNow, ["lastSeenAt"] = DateTime.UtcNow, ["isVerified"] = false
            };
        if (sources.Length > 0)
            job["sources"] = new JsonArray(sources.Select((s, i) => (JsonNode)new JsonObject
            {
                ["linkId"] = Guid.NewGuid(), ["code"] = s.Code, ["name"] = s.Code + " adı", ["url"] = $"https://{s.Code}.example.com/{s.ExternalId}",
                ["externalId"] = s.ExternalId, ["isActive"] = s.Active, ["isPrimary"] = i == 0
            }).ToArray());
        change?.Invoke(job);
        job["revision"] = ++_revision;
        return job;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("kapalı");
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct);
        string Header(string name) => request.Headers.GetValues(name).Single();
        var target = request.RequestUri!.PathAndQuery;
        Assert.Equal(JobHubClient.Sign(Key, Header("X-RoTam-Timestamp"), Header("X-RoTam-Nonce"), request.Method.Method, target, body), Header("X-RoTam-Signature"));
        var path = request.RequestUri.AbsolutePath[JobHubClient.Prefix.Length..];
        Calls.Add((request.Method.Method, path, Encoding.UTF8.GetString(body)));
        JsonNode? result = null;
        if (path == "/sources" && request.Method == HttpMethod.Get) result = Sources.DeepClone();
        else if (path == "/jobs/changes")
        {
            var cursor = long.Parse(target.Split("cursor=")[1].Split('&')[0]);
            var items = Jobs.Values.Where(j => (long)j["revision"]! > cursor).OrderBy(j => (long)j["revision"]!).ToList();
            result = new JsonObject { ["epoch"] = Epoch, ["cursor"] = items.Count == 0 ? cursor : (long)items[^1]["revision"]!, ["hasMore"] = false, ["items"] = new JsonArray(items.Select(i => i.DeepClone()).ToArray()) };
        }
        else if (path == "/jobs/heartbeat")
            result = new JsonObject { ["epoch"] = Epoch, ["items"] = new JsonArray(Jobs.Values.Where(j => (string)j["state"]! == "active").Select(j => (JsonNode)new JsonObject { ["id"] = (Guid)j["id"]!, ["revision"] = (long)j["revision"]!, ["lastSeenAt"] = DateTime.UtcNow }).ToArray()) };
        else if (path.StartsWith("/jobs/"))
        {
            var job = Jobs[Guid.Parse(path[6..])];
            if (request.Method == HttpMethod.Patch) Put((Guid)job["id"]!, j => j["state"] = (bool)JsonNode.Parse(body)!["isHidden"]! ? "hidden" : "active");
            if (request.Method == HttpMethod.Delete) Put((Guid)job["id"]!, j => j["state"] = "deleted");
            result = job.DeepClone();
        }
        else if (request.Method == HttpMethod.Get) result = new JsonObject { ["items"] = new JsonArray(), ["total"] = 0 };
        else result = new JsonObject();
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(result.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}

/// <summary>Brevo'ya giden e-postaları yakalar.</summary>
public sealed class FakeMail : HttpMessageHandler
{
    public readonly List<JsonNode> Sent = [];
    public bool Fail;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Fail) return new(HttpStatusCode.InternalServerError);
        Sent.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!);
        return new(HttpStatusCode.Created);
    }
}

public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string? Connection = Environment.GetEnvironmentVariable("ROTAM_TEST_DB");
    public readonly FakeHub Hub = new();
    public readonly FakeMail Mail = new();
    public readonly FakeShopier Shopier = new();
    public static readonly Guid Starter = Guid.Parse("10000000-0000-0000-0000-000000000001"), Professional = Guid.Parse("10000000-0000-0000-0000-000000000002"), Premium = Guid.Parse("10000000-0000-0000-0000-000000000003");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["ConnectionStrings:Career"] = Connection!, ["Jwt:Key"] = new string('k', 40), ["Jobs:Enabled"] = "false", ["KeepAlive:Enabled"] = "false",
            ["JobHub:BaseUrl"] = "http://localhost:1", ["JobHub:ServiceKey"] = FakeHub.Key, ["Client:BaseUrl"] = "https://site.example",
            ["Email:From"] = "test@example.com", ["Email:Brevo:ApiKey"] = "test", ["Payments:Shopier:AccessToken"] = "test", ["Legal:SalesOpen"] = "true", ["Legal:Seller:Name"] = "Test Satıcı", ["Legal:Seller:TaxId"] = "1111111111",
            ["Legal:Seller:Address"] = "Test adresi", ["Legal:Seller:Phone"] = "05550000000", ["Legal:Seller:Email"] = "satici@example.com"
        }) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<JobHubClient>().ConfigurePrimaryHttpMessageHandler(() => Hub).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
            services.AddHttpClient<ShopierPaymentProvider>().ConfigurePrimaryHttpMessageHandler(() => Shopier).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
            services.AddHttpClient("brevo").ConfigurePrimaryHttpMessageHandler(() => Mail).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        });
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Connection)) return;
        // Veritabanı her çalıştırmada silinip kurulur; gerçek veritabanı verilirse durulur.
        if (new NpgsqlConnectionStringBuilder(Connection).Database?.Contains("test", StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidOperationException("ROTAM_TEST_DB adı 'test' içeren bir veritabanı olmalı.");
        await Use(async db => { await db.Database.EnsureDeletedAsync(); await db.Database.MigrateAsync(); return 0; });
    }

    async Task IAsyncLifetime.DisposeAsync() => await base.DisposeAsync();

    public async Task<T> Use<T>(Func<CareerDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<CareerDbContext>());
    }

    public async Task Service<T>(Func<T, Task> action) where T : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<T>());
    }

    /// <summary>İlanları ve servis durumunu temizler; her test kendi verisiyle başlar.</summary>
    public async Task Clean()
    {
        Hub.Reset(); Mail.Sent.Clear(); Mail.Fail = false;
        await Use(db => db.Database.ExecuteSqlRawAsync("""TRUNCATE "Jobs", "SystemConfigs", "SearchStats", "SavedSearches", "Notifications" CASCADE"""));
    }

    public async Task<(Guid Id, HttpClient Client)> User(Guid? plan = null, bool admin = false)
    {
        var id = Guid.NewGuid();
        await Use(async db =>
        {
            db.Users.Add(new AppUser { Id = id, Email = $"{id:N}@example.com", NormalizedEmail = $"{id:N}@EXAMPLE.COM", UserName = id.ToString("N"), NormalizedUserName = id.ToString("N").ToUpperInvariant(), EmailConfirmed = true });
            if (plan is { } p)
                db.Subscriptions.Add(new Subscription { UserId = id, PlanId = p, Status = SubscriptionStatus.Active, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(30), PaymentProvider = "test", ExternalSubscriptionId = id.ToString() });
            return await db.SaveChangesAsync();
        });
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Services.GetRequiredService<TokenIssuer>().Issue(id, admin ? ["Admin"] : []));
        return (id, client);
    }

    public Task<Guid> AddJob(Action<JobListing>? change = null, string source = "lever-tr") => Use(async db =>
    {
        var id = await db.JobSources.Where(s => s.Code == source).Select(s => s.Id).SingleAsync();
        var job = new JobListing
        {
            SourceId = id, ExternalId = Guid.NewGuid().ToString(), Title = "Backend Developer", Company = "Örnek", Description = "Açıklama", Location = "Kadıköy, İstanbul", City = "İstanbul",
            District = "Kadıköy", InTurkey = true, WorkModel = "Hibrit", EmploymentType = "Tam zamanlı", OriginalUrl = "https://jobs.lever.co/x/1", PublishedAt = DateTime.UtcNow.AddHours(-2),
            LastVerifiedAt = DateTime.UtcNow, IsActive = true, Category = "yazilim"
        };
        change?.Invoke(job);
        db.Jobs.Add(job);
        await db.SaveChangesAsync();
        return job.Id;
    });

    public static async Task<JsonNode> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }
}
