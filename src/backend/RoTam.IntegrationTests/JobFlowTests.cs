using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.IntegrationTests;

[Collection("db")]
public sealed class JobFlowTests(TestApp app) : IAsyncLifetime
{
    public Task InitializeAsync() => string.IsNullOrWhiteSpace(TestApp.Connection) ? Task.CompletedTask : app.Clean();
    public Task DisposeAsync() => Task.CompletedTask;

    private Task Sync() => app.Service<JobHubSync>(s => s.Run(default));
    private static async Task<int> Total(HttpClient client, string query) => (int)(await TestApp.Json(await client.GetAsync("/api/v1/jobs" + query)))["total"]!;

    [DbFact]
    public async Task ListingsNeedMembershipButOverviewShowsOnlyCounts()
    {
        await app.AddJob();
        var (_, guest) = await app.User();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/v1/jobs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync("/api/v1/jobs")).StatusCode);
        var overview = await app.CreateClient().GetStringAsync("/api/v1/jobs/overview");
        Assert.Contains("activeJobs", overview);
        Assert.DoesNotContain("Backend Developer", overview);
    }

    [DbFact]
    public async Task FiltersCombine()
    {
        var (_, member) = await app.User(TestApp.Starter);
        await app.AddJob();
        await app.AddJob(j => { j.Title = "Aşçı"; j.Location = "Ankara"; j.City = "Ankara"; j.District = null; j.WorkModel = "Yerinde"; j.PublishedAt = DateTime.UtcNow.AddDays(-20); });
        Assert.Equal(2, await Total(member, ""));
        Assert.Equal(1, await Total(member, "?city=istanbul"));
        Assert.Equal(1, await Total(member, "?city=ISTANBUL&workModel=Hibrit&q=backend&district=kad%C4%B1k%C3%B6y"));
        Assert.Equal(0, await Total(member, "?city=istanbul&workModel=Yerinde"));
        Assert.Equal(1, await Total(member, "?publishedWithinDays=7"));
        Assert.Equal(2, await Total(member, "?source=lever-tr"));
        Assert.Equal(0, await Total(member, "?source=jobicy"));
        var oldest = await TestApp.Json(await member.GetAsync("/api/v1/jobs?sort=oldest&size=1"));
        Assert.Equal("Aşçı", (string)oldest["items"]![0]!["title"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.GetAsync("/api/v1/jobs?sort=x")).StatusCode);
    }

    [DbFact]
    public async Task AdvancedFiltersStayPremium()
    {
        await app.AddJob(j => { j.Seniority = "senior"; j.MinimumSalary = 50000; j.MaximumSalary = 80000; j.Currency = "TRY"; j.RequiredSkills = ["Python"]; });
        await app.AddJob(j => { j.Seniority = "junior"; j.MinimumSalary = 5000; j.Currency = "USD"; });
        var (_, starter) = await app.User(TestApp.Starter);
        var (_, premium) = await app.User(TestApp.Premium);
        Assert.Equal(HttpStatusCode.Forbidden, (await starter.GetAsync("/api/v1/jobs?seniority=senior")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await starter.GetAsync("/api/v1/jobs/advanced")).StatusCode);
        async Task<int> Count(string q) => (int)(await TestApp.Json(await premium.GetAsync("/api/v1/jobs/advanced" + q)))["total"]!;
        Assert.Equal(1, await Count("?seniority=senior&skill=python&minSalary=70000"));
        Assert.Equal(0, await Count("?minSalary=90000"));
        Assert.Equal(1, await Count("?maxSalary=60000"));
    }

    [DbFact]
    public async Task DailyViewLimitCountsDistinctJobs()
    {
        await app.Use(db => db.Features.Where(f => f.PlanId == TestApp.Starter && f.Feature == "job_views").ExecuteUpdateAsync(s => s.SetProperty(f => f.MonthlyQuota, 1)));
        try
        {
            Guid first = await app.AddJob(), second = await app.AddJob();
            var (_, member) = await app.User(TestApp.Starter);
            var (_, premium) = await app.User(TestApp.Premium);
            await TestApp.Json(await member.GetAsync($"/api/v1/jobs/{first}"));
            await TestApp.Json(await member.GetAsync($"/api/v1/jobs/{first}"));
            Assert.Equal(HttpStatusCode.TooManyRequests, (await member.GetAsync($"/api/v1/jobs/{second}")).StatusCode);
            await TestApp.Json(await premium.GetAsync($"/api/v1/jobs/{second}"));
        }
        finally { await app.Use(db => db.Features.Where(f => f.Feature == "job_views").ExecuteUpdateAsync(s => s.SetProperty(f => f.MonthlyQuota, (int?)null))); }
    }

    [DbFact]
    public async Task MaintenanceDropsLongClosedHubJobsButKeepsFavourites()
    {
        await app.Use(db => db.JobSources.Where(s => s.Code == "lever-tr").ExecuteUpdateAsync(s => s.SetProperty(x => x.HubManaged, true)));
        Task<Guid> Add(string title, int days, bool hub = true) => app.AddJob(j =>
        { j.Title = title; j.HubJobId = hub ? Guid.NewGuid() : null; j.LastVerifiedAt = DateTime.UtcNow.AddDays(-days); });
        var saved = await Add("Favori", 40);
        foreach (var (title, days, hub) in new[] { ("Eski", 40, true), ("Yeni kapanan", 5, true), ("Servisten önceki", 40, false) }) await Add(title, days, hub);
        var (_, member) = await app.User(TestApp.Premium);
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-jobs", new { kind = "Private", jobId = saved }), HttpStatusCode.Created);
        await app.Use(db => db.Jobs.ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, false)));
        await app.Service<JobMaintenance>(m => m.Run(default));
        Assert.Equal(["Favori", "Servisten önceki", "Yeni kapanan"], await app.Use(db => db.Jobs.OrderBy(j => j.Title).Select(j => j.Title).ToListAsync()));
    }

    [DbFact]
    public async Task FavouriteLimitComesFromThePlan()
    {
        await app.Use(db => db.Features.Where(f => f.PlanId == TestApp.Starter && f.Feature == "saved_jobs").ExecuteUpdateAsync(s => s.SetProperty(f => f.MonthlyQuota, 1)));
        try
        {
            Guid first = await app.AddJob(), second = await app.AddJob();
            var (_, member) = await app.User(TestApp.Starter);
            Task<HttpResponseMessage> Save(Guid id) => member.PostAsJsonAsync("/api/v1/me/saved-jobs", new { kind = "Private", jobId = id });
            await TestApp.Json(await Save(first), HttpStatusCode.Created);
            Assert.Equal(HttpStatusCode.NoContent, (await Save(first)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Save(second)).StatusCode);
        }
        finally { await app.Use(db => db.Features.Where(f => f.Feature == "saved_jobs").ExecuteUpdateAsync(s => s.SetProperty(f => f.MonthlyQuota, (int?)null))); }
    }

    [DbFact]
    public async Task HubJobsAreProjectedOnceWithAllSources()
    {
        var id = Guid.NewGuid();
        app.Hub.Put(id, null, ("lever-tr", "a1", true), ("jobicy", "b1", true));
        await Sync(); await Sync();
        var (_, member) = await app.User(TestApp.Starter);
        var list = await TestApp.Json(await member.GetAsync("/api/v1/jobs"));
        Assert.Equal(1, (int)list["total"]!);
        Assert.Equal(2, (int)list["items"]![0]!["sourceCount"]!);
        var detail = await TestApp.Json(await member.GetAsync($"/api/v1/jobs/{list["items"]![0]!["id"]}"));
        Assert.Equal("Hibrit", (string)detail["job"]!["workModel"]!);
        Assert.Equal("https://lever-tr.example.com/a1", (string)detail["job"]!["originalUrl"]!);
        Assert.Equal(2, detail["sources"]!.AsArray().Count);
        app.Hub.Put(id, j => j["state"] = "closed");
        await Sync();
        Assert.Equal(0, await Total(member, ""));
        Assert.Equal(1, await Total(member, "?past=true"));
    }

    [DbFact]
    public async Task ExistingJobIsAdoptedAndFavouritesSurviveMerge()
    {
        var old = await app.AddJob(j => j.ExternalId = "a1");
        var (_, member) = await app.User(TestApp.Starter);
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-jobs", new { kind = "Private", jobId = old }), HttpStatusCode.Created);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        app.Hub.Put(a, null, ("lever-tr", "a1", true));
        app.Hub.Put(b, null, ("jobicy", "b1", true));
        await Sync();
        Assert.Equal(2, await app.Use(db => db.Jobs.CountAsync()));
        Assert.Equal(a, await app.Use(db => db.Jobs.Where(j => j.Id == old).Select(j => j.HubJobId!.Value).SingleAsync()));

        app.Hub.Put(a, j => { j["state"] = "merged"; j["mergedIntoId"] = b; });
        app.Hub.Put(b, null, ("jobicy", "b1", true), ("lever-tr", "a1", true));
        await Sync();
        Assert.Equal(1, await Total(member, ""));
        var saved = await TestApp.Json(await member.GetAsync("/api/v1/me/saved-jobs"));
        var target = await app.Use(db => db.Jobs.Where(j => j.HubJobId == b).Select(j => j.Id).SingleAsync());
        Assert.Equal(target, (Guid)saved[0]!["jobId"]!);
        var redirected = await TestApp.Json(await member.GetAsync($"/api/v1/jobs/{old}"));
        Assert.Equal(target, (Guid)redirected["job"]!["id"]!);
    }

    [DbFact]
    public async Task EmployerJobIsPushedAndKeepsItsOwnContent()
    {
        var mine = await app.AddJob(j => { j.ExternalId = "form-1"; j.Title = "Kasiyer"; j.OriginalUrl = ""; j.ApplyContact = "0555"; }, "isveren");
        await Sync();
        var push = app.Hub.Calls.Single(c => c.Path == "/sources/isveren/jobs");
        Assert.Contains("form-1", push.Body);
        Assert.Contains($"/ilanlar/ozel/{mine}", push.Body);
        Assert.DoesNotContain("0555", push.Body);
        app.Hub.Put(Guid.NewGuid(), j => j["title"] = "Başka başlık", ("lever-tr", "z", true), ("isveren", "form-1", true));
        await Sync();
        Assert.Single(app.Hub.Calls, c => c.Path == "/sources/isveren/jobs");
        var job = await app.Use(db => db.Jobs.SingleAsync());
        Assert.Equal((mine, "Kasiyer", "0555"), (job.Id, job.Title, job.ApplyContact));
        Assert.Equal(2, await app.Use(db => db.JobSourceLinks.CountAsync()));
    }

    [DbFact]
    public async Task HubResetRemapsJobsWithoutDuplicates()
    {
        app.Hub.Put(Guid.NewGuid(), null, ("lever-tr", "a1", true));
        await Sync();
        var before = await app.Use(db => db.Jobs.Select(j => j.Id).SingleAsync());
        app.Hub.Reset();
        app.Hub.Put(Guid.NewGuid(), null, ("lever-tr", "a1", true));
        await Sync();
        Assert.Equal(before, await app.Use(db => db.Jobs.Select(j => j.Id).SingleAsync()));
    }

    [DbFact]
    public async Task HubOutageKeepsJobsOnline()
    {
        app.Hub.Put(Guid.NewGuid(), null, ("lever-tr", "a1", true));
        await Sync();
        app.Hub.Down = true;
        await app.Service<JobHubWorker>(w => w.Run(default));
        var (_, member) = await app.User(TestApp.Starter);
        Assert.Equal(1, await Total(member, ""));
        var (_, admin) = await app.User(admin: true);
        Assert.Equal(HttpStatusCode.BadGateway, (await admin.GetAsync("/api/v1/admin/job-hub/stats")).StatusCode);
    }

    [DbFact]
    public async Task AdminActionsReachTheHubAndAreAudited()
    {
        var hubId = Guid.NewGuid();
        app.Hub.Put(hubId, null, ("lever-tr", "a1", true));
        await Sync();
        var (_, member) = await app.User(TestApp.Starter);
        var (_, admin) = await app.User(admin: true);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/admin/job-listings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/admin/job-hub/logs")).StatusCode);
        var id = (Guid)(await TestApp.Json(await admin.GetAsync("/api/v1/admin/job-listings?state=active")))["items"]![0]!["id"]!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PatchAsJsonAsync($"/api/v1/admin/job-listings/{id}/visibility", new { isActive = false })).StatusCode);
        Assert.Equal("hidden", (string)app.Hub.Jobs[hubId]["state"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/v1/jobs/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PatchAsJsonAsync($"/api/v1/admin/job-listings/{id}/visibility", new { isActive = true })).StatusCode);
        await TestApp.Json(await admin.PatchAsJsonAsync($"/api/v1/admin/job-listings/{id}/category", new { category = "egitim" }));
        app.Hub.Put(hubId, j => j["title"] = "Backend Developer 2");
        await Sync();
        Assert.Equal("egitim", await app.Use(db => db.Jobs.Select(j => j.Category).SingleAsync()));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/admin/job-listings/{id}")).StatusCode);
        await Sync();
        Assert.Equal(0, await Total(member, "?past=true"));
        Assert.True(await app.Use(db => db.AuditLogs.CountAsync(a => a.TargetId == id.ToString())) >= 4);
        await TestApp.Json(await admin.GetAsync("/api/v1/admin/job-stats"));
        await TestApp.Json(await admin.GetAsync("/api/v1/admin/job-categories"));
    }

    private static object Search(string frequency, string city = "İstanbul") => new { name = "İstanbul işleri", criteria = new { city }, emailFrequency = frequency };

    [DbFact]
    public async Task SavedSearchLimitsAndFrequenciesFollowThePlan()
    {
        var (_, none) = await app.User();
        var (_, starter) = await app.User(TestApp.Starter);
        Assert.Equal(HttpStatusCode.Forbidden, (await none.GetAsync("/api/v1/me/saved-searches")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await starter.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Instant"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await starter.PostAsJsonAsync("/api/v1/me/saved-searches", new { name = "Kıdemli", criteria = new { seniority = "senior" }, emailFrequency = "None" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await starter.PostAsJsonAsync("/api/v1/me/saved-searches", new { name = "Boş", criteria = new { }, emailFrequency = "None" })).StatusCode);
        for (var i = 0; i < 3; i++) await TestApp.Json(await starter.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Weekly")), HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Forbidden, (await starter.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Weekly"))).StatusCode);
        var list = await TestApp.Json(await starter.GetAsync("/api/v1/me/saved-searches"));
        Assert.Equal(["None", "Weekly"], list["frequencies"]!.AsArray().Select(x => (string)x!));
        Assert.Equal(HttpStatusCode.NotFound, (await none.DeleteAsync($"/api/v1/me/saved-searches/{list["items"]![0]!["id"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await starter.DeleteAsync($"/api/v1/me/saved-searches/{list["items"]![0]!["id"]}")).StatusCode);
    }

    [DbFact]
    public async Task NewMatchIsAnnouncedOnceAndMailRetriesAfterFailure()
    {
        var (uid, member) = await app.User(TestApp.Premium);
        await app.AddJob(j => j.FirstSeenAt = DateTime.UtcNow.AddDays(-3));
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Instant")), HttpStatusCode.Created);
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Daily")), HttpStatusCode.Created);
        await app.AddJob(j => j.Title = "Yeni ilan başlığı");
        await app.AddJob(j => { j.Location = "Ankara"; j.City = "Ankara"; });
        await app.AddJob(j => { j.Title = "Yeni kaynağın eski ilanı"; j.PublishedAt = DateTime.UtcNow.AddDays(-15); });
        app.Mail.Fail = true;
        await app.Service<JobAlertWorker>(w => w.Run(default));
        Assert.Empty(app.Mail.Sent);
        app.Mail.Fail = false;
        for (var i = 0; i < 2; i++) await app.Service<JobAlertWorker>(w => w.Run(default));
        await app.Service<JobAlertWorker>(w => w.SendDigest(EmailFrequency.Daily, default));
        var body = (string)Assert.Single(app.Mail.Sent)["textContent"]!;
        Assert.Contains("Yeni ilan başlığı", body);
        Assert.Contains("https://site.example/ilanlar/ozel/", body);
        Assert.Contains("Kayıtlı aramalarına uyan 1 yeni ilan", body);
        Assert.Equal(1, await app.Use(db => db.Notifications.CountAsync(n => n.UserId == uid)));

        var token = Uri.UnescapeDataString(body.Split("token=")[1].Trim());
        Assert.Equal(HttpStatusCode.BadRequest, (await app.CreateClient().PostAsJsonAsync("/api/v1/email/unsubscribe", new { token = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.CreateClient().PostAsJsonAsync("/api/v1/email/unsubscribe", new { token })).StatusCode);
        Assert.True(await app.Use(db => db.SavedSearches.AllAsync(s => s.EmailFrequency == EmailFrequency.None)));
    }

    [DbFact]
    public async Task ExpiredMembershipGetsNoAlerts()
    {
        var (uid, member) = await app.User(TestApp.Premium);
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Instant")), HttpStatusCode.Created);
        await app.Use(db => db.Subscriptions.Where(s => s.UserId == uid).ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, DateTime.UtcNow.AddMinutes(-1))));
        await app.AddJob();
        await app.Service<JobAlertWorker>(w => w.Run(default));
        Assert.Empty(app.Mail.Sent);
        Assert.Equal(0, await app.Use(db => db.JobAlerts.CountAsync()));
    }

    [DbFact]
    public async Task ProfileKeepsNewFieldsWhenOldClientsSave()
    {
        var (_, member) = await app.User(TestApp.Starter);
        await TestApp.Json(await member.PutAsJsonAsync("/api/v1/me/profile", new { fullName = "Test Kişi", city = "İstanbul", occupation = "Backend Developer", workPreference = "Hibrit" }));
        await TestApp.Json(await member.PutAsJsonAsync("/api/v1/me/profile", new { fullName = "Test Kişi", city = "İstanbul", workPreference = "Hibrit" }));
        Assert.Equal("Backend Developer", (string)(await TestApp.Json(await member.GetAsync("/api/v1/me/profile")))["occupation"]!);
        await app.AddJob();
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/matches/refresh", new { semantic = false }));
        var match = (await TestApp.Json(await member.GetAsync("/api/v1/me/matches")))[0]!;
        Assert.Equal("Çok yüksek", (string)match["level"]!);
        Assert.True((bool)match["limitedData"]!);
    }

    [DbFact]
    public async Task PlanFeaturesAreValidatedAndExposedWithUnits()
    {
        var (_, admin) = await app.User(admin: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/v1/admin/plans/{TestApp.Premium}/features", new { features = new[] { new { feature = "yok", monthlyQuota = 1 } } })).StatusCode);
        var features = (JsonArray)await TestApp.Json(await admin.GetAsync("/api/v1/features"));
        Assert.Equal("Daily", (string)features.Single(f => (string)f!["code"]! == "job_views")!["unit"]!);
        Assert.True(await app.Use(db => db.Features.CountAsync(f => f.PlanId == TestApp.Premium)) > 10);
    }

    [DbFact]
    public async Task PersonalDataExportAndDeletionCoverNewTables()
    {
        const string password = "Uzun-Parola-2026!";
        var (uid, member) = await app.User(TestApp.Premium);
        await app.Service<Microsoft.AspNetCore.Identity.UserManager<AppUser>>(async users => { var u = await users.FindByIdAsync(uid.ToString()); Assert.True((await users.AddPasswordAsync(u!, password)).Succeeded); });
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/saved-searches", Search("Daily")), HttpStatusCode.Created);
        await app.AddJob();
        await app.Service<JobAlertWorker>(w => w.Run(default));
        var export = await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/data-export", new { password }));
        Assert.Single(export["savedSearches"]!.AsArray()); Assert.Single(export["jobAlerts"]!.AsArray());
        var (_, admin) = await app.User(admin: true);
        async Task<int> Listed(string q) => (int)(await TestApp.Json(await admin.GetAsync("/api/v1/admin/users?q=" + q)))["total"]!;
        async Task<int> Counted(string page) => (int)(await TestApp.Json(await admin.GetAsync("/api/v1/admin/" + page)))["users"]!;
        Assert.Equal(1, await Listed(uid.ToString("N")));
        var (dashboard, stats) = (await Counted("dashboard"), await Counted("job-stats"));
        await TestApp.Json(await member.PostAsJsonAsync("/api/v1/me/deletion-request", new { password }));
        // Satır ödeme kayıtları için durur ama yönetici onu görmez, saymaz.
        Assert.Equal(DeletedAccounts.Email(uid), await app.Use(db => db.Users.Where(u => u.Id == uid).Select(u => u.Email).SingleAsync()));
        Assert.Equal(0, await Listed(uid.ToString("N")));
        Assert.Equal((dashboard - 1, stats - 1), (await Counted("dashboard"), await Counted("job-stats")));
        Assert.Equal(0, await app.Use(async db => await db.SavedSearches.CountAsync(s => s.UserId == uid) + await db.JobAlerts.CountAsync(a => a.UserId == uid)));
    }
}
