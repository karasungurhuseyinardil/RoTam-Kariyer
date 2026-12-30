using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.IntegrationTests;

/// <summary>Shopier API'sinin yerine geçer.</summary>
public sealed class FakeShopier : HttpMessageHandler
{
    public int Products;
    public JsonObject? Order;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        JsonNode body = request.Method == HttpMethod.Post ? new JsonObject { ["id"] = "urun" + ++Products + Guid.NewGuid().ToString("N")[..8] } : Order!.DeepClone();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") });
    }
}

[Collection("db")]
public sealed class SalesTests(TestApp app)
{
    private static readonly Guid Price = Guid.Parse("30000000-0000-0000-0000-000000000001");

    [DbFact]
    public async Task Contract_is_accepted_stored_and_mailed_once_after_payment()
    {
        await app.Clean();
        var (id, client) = await app.User();
        var contract = await TestApp.Json(await client.GetAsync($"/api/v1/legal/sales-contract?planPriceId={Price}"));
        var text = contract["documents"]!.ToJsonString();
        Assert.True((bool)contract["complete"]!);
        Assert.Contains($"{id:N}@example.com", text);
        Assert.Contains("79,00 TL", contract["documents"]![0]!["sections"]![2]!["text"]!.ToString());

        Task<HttpResponseMessage> Checkout(string? version) => client.PostAsJsonAsync("/api/v1/billing/checkout", new { planPriceId = Price, returnUrl = (string?)null, acceptedContractVersion = version });
        await TestApp.Json(await Checkout(null), HttpStatusCode.Conflict);
        await TestApp.Json(await Checkout("eski"), HttpStatusCode.Conflict);
        Assert.False(await app.Use(db => db.Payments.AnyAsync(p => p.UserId == id)));
        var paid = await TestApp.Json(await Checkout(SalesDocuments.Version));
        var again = await TestApp.Json(await Checkout(SalesDocuments.Version));
        Assert.Equal(paid["paymentId"]!.ToString(), again["paymentId"]!.ToString());

        var payment = await app.Use(db => db.Payments.AsNoTracking().SingleAsync(p => p.UserId == id));
        app.Shopier.Order = new JsonObject
        {
            ["id"] = "s" + Guid.NewGuid().ToString("N"), ["paymentStatus"] = "paid", ["currency"] = "TRY",
            ["lineItems"] = new JsonArray(new JsonObject { ["productId"] = payment.ExternalPaymentId, ["price"] = "79.00" })
        };
        Task<HttpResponseMessage> Notify() => app.CreateClient().PostAsJsonAsync("/webhooks/payments/shopier", new { id = app.Shopier.Order["id"]!.ToString() });

        // E-posta servisi hata verse de üyelik açılır; sözleşme sonraki turda gönderilir.
        app.Mail.Fail = true;
        Assert.Equal(HttpStatusCode.OK, (await Notify()).StatusCode);
        Assert.Equal(SubscriptionStatus.Active, await app.Use(db => db.Subscriptions.Where(s => s.UserId == id).Select(s => s.Status).SingleAsync()));
        app.Mail.Fail = false;
        await Notify(); await Notify();
        var mail = Assert.Single(app.Mail.Sent);
        Assert.Contains("MESAFELİ SATIŞ SÖZLEŞMESİ", mail["textContent"]!.ToString());
        Assert.Contains("Test Satıcı", mail["textContent"]!.ToString());

        var stored = await client.GetStringAsync($"/api/v1/me/billing/{payment.Id}/contract");
        Assert.Contains(SalesDocuments.Version, stored);
        var (_, stranger) = await app.User();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/me/billing/{payment.Id}/contract")).StatusCode);
        Assert.DoesNotContain(SalesTerms.Accepted, (await TestApp.Json(await client.GetAsync("/api/v1/me/billing"))).ToJsonString());
    }

    [DbFact]
    public async Task Private_seller_details_are_shown_only_to_the_buyer()
    {
        var visitor = app.CreateClient();
        foreach (var path in new[] { "/api/v1/legal/seller", "/api/v1/legal/sales-contract" })
        {
            var text = await visitor.GetStringAsync(path);
            Assert.Contains("satici@example.com", text);
            foreach (var hidden in new[] { "1111111111", "Test adresi", "05550000000" }) Assert.DoesNotContain(hidden, text);
        }
        var order = $"/api/v1/legal/sales-contract?planPriceId={Price}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(order)).StatusCode);
        var (_, member) = await app.User();
        var shown = await member.GetStringAsync(order);
        foreach (var detail in new[] { "1111111111", "Test adresi", "05550000000" }) Assert.Contains(detail, shown);
    }

    [DbFact]
    public async Task Site_is_free_for_members_while_sales_are_closed()
    {
        var job = await app.AddJob(j => { j.Seniority = "senior"; j.RequiredSkills = ["Python"]; });
        using var closed = app.WithWebHostBuilder(b => b.UseSetting("Legal:SalesOpen", "false"));
        var (uid, member) = await app.User();
        var client = closed.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/jobs")).StatusCode);
        client.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        foreach (var path in new[] { "jobs", "jobs/advanced?seniority=senior", "public-jobs", "me/saved-jobs", "me/applications", "me/matches" })
            Assert.True((await client.GetAsync("/api/v1/" + path)).IsSuccessStatusCode, path);
        var searches = await TestApp.Json(await client.GetAsync("/api/v1/me/saved-searches"));
        Assert.Equal(10, (int)searches["limit"]!);
        Assert.Equal(["None", "Weekly", "Daily"], searches["frequencies"]!.AsArray().Select(f => (string)f!));
        Assert.True((await client.PutAsJsonAsync("/api/v1/me/notification-preferences", new { jobAlerts = true })).IsSuccessStatusCode);
        var account = await TestApp.Json(await client.GetAsync("/api/v1/me/account"));
        Assert.True((bool)account["freeMembership"]!);
        Assert.Null(account["activePlan"]);
        // Asistanlar ücretli kalır; paket olmadan açılmaz.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/me/conversations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/me/whatsapp/link", new { consent = true })).StatusCode);
        Assert.DoesNotContain(account["features"]!.AsArray(), f => (string)f! is "whatsapp" or "ai_chat");
        // Satış açılınca aynı üye için paket yeniden gerekir.
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/jobs")).StatusCode);
        Assert.False((bool)(await TestApp.Json(await member.GetAsync("/api/v1/me/account")))["freeMembership"]!);

        // Profiline uyan ilan, paketi olmayan üyeye de bildirilir.
        await app.Use(async db => { db.Profiles.Add(new UserProfile { UserId = uid, FullName = "Üye", Skills = "Python", City = "İstanbul" }); return await db.SaveChangesAsync(); });
        await using var scope = closed.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<JobNotificationWorker>().Run(default);
        Assert.True(await app.Use(db => db.Notifications.AnyAsync(n => n.UserId == uid && n.ReferenceId == job)));
    }

    [DbFact]
    public async Task Free_member_gets_new_listings_in_the_daily_mail()
    {
        await app.Clean();
        using var closed = app.WithWebHostBuilder(b => b.UseSetting("Legal:SalesOpen", "false"));
        var (_, member) = await app.User();
        var client = closed.CreateClient();
        client.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        object Search(string frequency) => new { name = "Deneme", criteria = new { publishedWithinDays = 7 }, emailFrequency = frequency };
        Assert.False((await client.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Instant"))).IsSuccessStatusCode);
        await TestApp.Json(await client.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Daily")), HttpStatusCode.Created);
        await app.AddJob(j => j.Title = "Ücretsiz üyeye yeni ilan");
        await app.AddJob(j => { j.Title = "Yurt dışı ilanı"; j.Location = "Berlin"; j.City = null; j.InTurkey = false; });

        async Task Run(Func<JobAlertWorker, Task> work)
        {
            await using var scope = closed.Services.CreateAsyncScope();
            await work(scope.ServiceProvider.GetRequiredService<JobAlertWorker>());
        }
        await Run(w => w.Run(default));
        Assert.Empty(app.Mail.Sent);
        await Run(w => w.SendDigest(EmailFrequency.Daily, default));
        await Run(w => w.SendDigest(EmailFrequency.Daily, default));
        var body = Assert.Single(app.Mail.Sent)["textContent"]!.ToString();
        Assert.Contains("Ücretsiz üyeye yeni ilan", body);
        // Ülke seçilmediyse yalnızca Türkiye; yurt dışı açıkça istenince gelir.
        Assert.DoesNotContain("Yurt dışı ilanı", body);
        await TestApp.Json(await client.PostAsJsonAsync("/api/v1/me/saved-searches", new { name = "Yurt dışı", criteria = new { inTurkey = false, publishedWithinDays = 7 }, emailFrequency = "Daily" }), HttpStatusCode.Created);
        await app.AddJob(j => { j.Title = "İstenen yurt dışı ilanı"; j.Location = "Berlin"; j.City = null; j.InTurkey = false; });
        app.Mail.Sent.Clear();
        await Run(w => w.Run(default));
        await Run(w => w.SendDigest(EmailFrequency.Daily, default));
        body = Assert.Single(app.Mail.Sent)["textContent"]!.ToString();
        Assert.Contains("İstenen yurt dışı ilanı", body);
    }

    [DbTheory]
    [InlineData("Legal:Seller:Address", " ")]
    [InlineData("Legal:SalesOpen", "false")]
    public async Task Closed_sales_take_no_payment_and_reveal_nothing(string key, string value)
    {
        using var closed = app.WithWebHostBuilder(b => b.UseSetting(key, value));
        var (_, member) = await app.User();
        var client = closed.CreateClient();
        client.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        foreach (var path in new[] { "/api/v1/legal/seller", "/api/v1/legal/sales-contract", $"/api/v1/legal/sales-contract?planPriceId={Price}" })
        {
            var text = await client.GetStringAsync(path);
            Assert.Contains("\"complete\":false", text);
            foreach (var hidden in new[] { "Test Sat", "1111111111", "Test adresi", "05550000000", "satici@example.com" }) Assert.DoesNotContain(hidden, text);
        }
        Assert.Equal("[]", await client.GetStringAsync("/api/v1/plans"));
        Assert.Contains(Price.ToString(), await (await app.User()).Item2.GetStringAsync("/api/v1/plans"));
        await TestApp.Json(await client.PostAsJsonAsync("/api/v1/billing/checkout", new { planPriceId = Price, acceptedContractVersion = SalesDocuments.Version }), HttpStatusCode.ServiceUnavailable);
    }
}

public sealed class DbTheoryAttribute : TheoryAttribute
{
    public DbTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(TestApp.Connection)) Skip = "ROTAM_TEST_DB tanımlı değil.";
    }
}
