using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.Infrastructure;

public static class FeedSanitizer
{
    private static readonly Regex HtmlTags = new("<.*?>", RegexOptions.Singleline | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));
    private static readonly Regex MultiSpace = new(@"\s{2,}", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));

    public static string PlainText(string? html, int maxLen = 12000)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var decoded = WebUtility.HtmlDecode(HtmlTags.Replace(html, " "));
        var clean = MultiSpace.Replace(decoded, " ").Trim();
        return clean.Length > maxLen ? clean[..maxLen] : clean;
    }

    public static string ShortId(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..32].ToLowerInvariant();
}

/// <summary>
/// Remotive resmi açık API adaptörü (https://remotive.com/api/remote-jobs).
/// Kimlik bilgisi gerektirmez; kaynak ve orijinal ilan bağlantısı korunur.
/// </summary>
public sealed class RemotiveJobProvider(HttpClient client) : IJobSourceProvider
{
    public string Code => "remotive";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var url = !string.IsNullOrWhiteSpace(source.FeedUrl) && JobRules.IsAllowedUrl(source.FeedUrl, source.AllowedHost)
            ? source.FeedUrl
            : "https://remotive.com/api/remote-jobs?limit=50";

        if (!JobRules.IsAllowedUrl(url, source.AllowedHost))
            throw new InvalidOperationException("Remotive kaynak adresi izinli alan adıyla eşleşmiyor.");

        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("jobs", out var jobsEl) || jobsEl.ValueKind != JsonValueKind.Array)
            return new SourceBatch([], []);

        var now = DateTimeOffset.UtcNow;
        var list = new List<JobInput>();
        foreach (var item in jobsEl.EnumerateArray().Take(50))
        {
            var jobUrl = item.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (!JobRules.IsAllowedUrl(jobUrl, source.AllowedHost)) continue;
            var title = item.TryGetProperty("title", out var t) ? t.GetString()?.Trim() : null;
            var company = item.TryGetProperty("company_name", out var c) ? c.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) continue;

            var externalId = item.TryGetProperty("id", out var idEl) ? idEl.ToString() : FeedSanitizer.ShortId(jobUrl!);
            var desc = FeedSanitizer.PlainText(item.TryGetProperty("description", out var d) ? d.GetString() : "");
            if (string.IsNullOrWhiteSpace(desc)) desc = title;
            var loc = item.TryGetProperty("candidate_required_location", out var l) && !string.IsNullOrWhiteSpace(l.GetString())
                ? l.GetString()!.Trim() : "Uzaktan / Küresel";
            var salary = item.TryGetProperty("salary", out var sal) && !string.IsNullOrWhiteSpace(sal.GetString())
                ? sal.GetString()!.Trim() : null;
            var empType = item.TryGetProperty("job_type", out var jt) && !string.IsNullOrWhiteSpace(jt.GetString())
                ? jt.GetString()!.Trim() : "Tam zamanlı";
            var category = item.TryGetProperty("category", out var cat) ? cat.GetString()?.Trim() : null;
            var tags = item.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array
                ? tg.EnumerateArray().Select(x => x.GetString()?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x) && x!.Length <= 80).Cast<string>().Take(15).ToArray()
                : [];
            var published = item.TryGetProperty("publication_date", out var pd) && DateTimeOffset.TryParse(pd.GetString(), out var parsedDate)
                ? parsedDate.ToUniversalTime() : now.AddDays(-1);
            if (published > now) published = now;

            list.Add(new JobInput(
                source.Id, externalId[..Math.Min(externalId.Length, 200)],
                title[..Math.Min(title.Length, 250)], company[..Math.Min(company.Length, 250)],
                desc, loc[..Math.Min(loc.Length, 250)], salary,
                empType[..Math.Min(empType.Length, 80)], "Uzaktan", null,
                tags, [], jobUrl!, published, now.AddDays(30), now, true, null, category?[..Math.Min(category.Length, 100)]));
        }
        return new SourceBatch(list, []);
    }
}

/// <summary>
/// Arbeitnow resmi açık API adaptörü (https://www.arbeitnow.com/api/job-board-api).
/// Kimlik bilgisi gerektirmez; özellikle uzaktan ve uluslararası teknoloji ilanlarını getirir.
/// </summary>
public sealed class ArbeitnowJobProvider(HttpClient client) : IJobSourceProvider
{
    public string Code => "arbeitnow";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var url = !string.IsNullOrWhiteSpace(source.FeedUrl) && JobRules.IsAllowedUrl(source.FeedUrl, source.AllowedHost)
            ? source.FeedUrl
            : "https://www.arbeitnow.com/api/job-board-api";

        if (!JobRules.IsAllowedUrl(url, source.AllowedHost))
            throw new InvalidOperationException("Arbeitnow kaynak adresi izinli alan adıyla eşleşmiyor.");

        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("data", out var dataEl) || dataEl.ValueKind != JsonValueKind.Array)
            return new SourceBatch([], []);

        var now = DateTimeOffset.UtcNow;
        var list = new List<JobInput>();
        foreach (var item in dataEl.EnumerateArray().Take(50))
        {
            var jobUrl = item.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (!JobRules.IsAllowedUrl(jobUrl, source.AllowedHost)) continue;
            var title = item.TryGetProperty("title", out var t) ? t.GetString()?.Trim() : null;
            var company = item.TryGetProperty("company_name", out var c) ? c.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) continue;

            var slug = item.TryGetProperty("slug", out var sl) && !string.IsNullOrWhiteSpace(sl.GetString())
                ? sl.GetString()! : FeedSanitizer.ShortId(jobUrl!);
            var desc = FeedSanitizer.PlainText(item.TryGetProperty("description", out var d) ? d.GetString() : "");
            if (string.IsNullOrWhiteSpace(desc)) desc = title;
            var remote = item.TryGetProperty("remote", out var rm) && rm.ValueKind == JsonValueKind.True;
            var loc = item.TryGetProperty("location", out var l) && !string.IsNullOrWhiteSpace(l.GetString())
                ? l.GetString()!.Trim() : (remote ? "Uzaktan" : "Avrupa");
            var tags = item.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array
                ? tg.EnumerateArray().Select(x => x.GetString()?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x) && x!.Length <= 80).Cast<string>().Take(15).ToArray()
                : [];
            var published = item.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.Number && ca.TryGetInt64(out var unix)
                ? DateTimeOffset.FromUnixTimeSeconds(unix) : now.AddDays(-1);
            if (published > now) published = now;

            list.Add(new JobInput(
                source.Id, slug[..Math.Min(slug.Length, 200)],
                title[..Math.Min(title.Length, 250)], company[..Math.Min(company.Length, 250)],
                desc, loc[..Math.Min(loc.Length, 250)], null,
                "Tam zamanlı", remote ? "Uzaktan" : "Yerinde / Hibrit", null,
                tags, [], jobUrl!, published, now.AddDays(30), now, true));
        }
        return new SourceBatch(list, []);
    }
}

/// <summary>
/// Resmi kurum veya duyuru portallarının yayınladığı izinli RSS 2.0 / Atom XML akışları için genel adaptör.
/// </summary>
public sealed class OfficialRssJobProvider(HttpClient client) : IJobSourceProvider
{
    public string Code => "rss";

    private static readonly string[] PublicRecruitmentKeywords =
        ["personel", "memur", "sözleşmeli", "kadro", "alım", "öğretim", "uzman", "müfettiş", "sınav", "işçi"];

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(source.FeedUrl) || !JobRules.IsAllowedUrl(source.FeedUrl, source.AllowedHost))
            throw new InvalidOperationException("RSS kaynağı için geçerli ve izinli HTTPS FeedUrl gereklidir.");

        using var response = await client.GetAsync(source.FeedUrl, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, Async = true };
        using var reader = XmlReader.Create(stream, settings);
        var doc = await XDocument.LoadAsync(reader, LoadOptions.None, ct);

        return ParseFeed(source, doc, DateTimeOffset.UtcNow);
    }

    public static SourceBatch ParseFeed(JobSource source, XDocument doc, DateTimeOffset now)
    {
        var items = doc.Descendants().Where(e => e.Name.LocalName is "item" or "entry").Take(60);
        var jobs = new List<JobInput>();
        var publicJobs = new List<PublicJobInput>();

        foreach (var el in items)
        {
            var title = el.Elements().FirstOrDefault(x => x.Name.LocalName == "title")?.Value.Trim();
            var linkEl = el.Elements().FirstOrDefault(x => x.Name.LocalName == "link");
            var link = linkEl?.Attribute("href")?.Value.Trim() ?? linkEl?.Value.Trim();
            if (string.IsNullOrWhiteSpace(title) || !JobRules.IsAllowedUrl(link, source.AllowedHost)) continue;

            var summary = FeedSanitizer.PlainText(
                el.Elements().FirstOrDefault(x => x.Name.LocalName is "description" or "summary" or "content")?.Value);
            var guid = el.Elements().FirstOrDefault(x => x.Name.LocalName is "guid" or "id")?.Value.Trim()
                ?? FeedSanitizer.ShortId(link!);
            var dateStr = el.Elements().FirstOrDefault(x => x.Name.LocalName is "pubDate" or "published" or "updated")?.Value.Trim();
            var published = DateTimeOffset.TryParse(dateStr, out var d) ? d.ToUniversalTime() : now.AddHours(-1);
            if (published > now) published = now;

            if (source.TargetKind == JobKind.Public)
            {
                if (source.Code == "resmi-gazete")
                {
                    var haystack = (title + " " + summary).ToLowerInvariant();
                    if (!PublicRecruitmentKeywords.Any(k => haystack.Contains(k))) continue;
                }
                publicJobs.Add(new PublicJobInput(
                    source.Id, guid[..Math.Min(guid.Length, 200)],
                    source.Name[..Math.Min(source.Name.Length, 250)],
                    title[..Math.Min(title.Length, 250)],
                    null, "Türkiye", null, null, null, null, null, null, null,
                    [], string.IsNullOrWhiteSpace(summary) ? [] : [summary[..Math.Min(summary.Length, 900)]],
                    false, published, now.AddDays(15), link!, now, true));
            }
            else
            {
                jobs.Add(new JobInput(
                    source.Id, guid[..Math.Min(guid.Length, 200)],
                    title[..Math.Min(title.Length, 250)],
                    source.Name[..Math.Min(source.Name.Length, 250)],
                    string.IsNullOrWhiteSpace(summary) ? title : summary,
                    "Türkiye", null, "Tam zamanlı", "Belirtilmedi", null,
                    [], [], link!, published, now.AddDays(30), now, true));
            }
        }
        return new SourceBatch(jobs, publicJobs);
    }
}

/// <summary>
/// Jobicy resmi açık API adaptörü (https://jobicy.com/api/v2/remote-jobs).
/// Kimlik bilgisi gerektirmez; orijinal ilan bağlantısı korunur.
/// </summary>
public sealed class JobicyJobProvider(HttpClient client) : IJobSourceProvider
{
    public string Code => "jobicy";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var url = !string.IsNullOrWhiteSpace(source.FeedUrl) && JobRules.IsAllowedUrl(source.FeedUrl, source.AllowedHost)
            ? source.FeedUrl
            : "https://jobicy.com/api/v2/remote-jobs?count=50";

        if (!JobRules.IsAllowedUrl(url, source.AllowedHost))
            throw new InvalidOperationException("Jobicy kaynak adresi izinli alan adıyla eşleşmiyor.");

        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("jobs", out var jobsEl) || jobsEl.ValueKind != JsonValueKind.Array)
            return new SourceBatch([], []);

        var now = DateTimeOffset.UtcNow;
        var list = new List<JobInput>();
        foreach (var item in jobsEl.EnumerateArray().Take(50))
        {
            var jobUrl = item.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (!JobRules.IsAllowedUrl(jobUrl, source.AllowedHost)) continue;
            var title = FeedSanitizer.PlainText(item.TryGetProperty("jobTitle", out var t) ? t.GetString() : "", 250);
            var company = FeedSanitizer.PlainText(item.TryGetProperty("companyName", out var c) ? c.GetString() : "", 250);
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) continue;

            var externalId = item.TryGetProperty("id", out var idEl) ? idEl.ToString() : FeedSanitizer.ShortId(jobUrl!);
            var desc = FeedSanitizer.PlainText(item.TryGetProperty("jobDescription", out var d) ? d.GetString() : "");
            if (string.IsNullOrWhiteSpace(desc)) desc = title;
            var loc = item.TryGetProperty("jobGeo", out var l) && !string.IsNullOrWhiteSpace(l.GetString())
                ? l.GetString()!.Trim() : "Uzaktan / Küresel";
            var level = item.TryGetProperty("jobLevel", out var lv) ? lv.GetString()?.Trim() : null;
            var empType = item.TryGetProperty("jobType", out var jt) && jt.ValueKind == JsonValueKind.Array
                ? jt.EnumerateArray().FirstOrDefault().GetString()?.Trim() ?? "Tam zamanlı" : "Tam zamanlı";
            var sector = item.TryGetProperty("jobIndustry", out var ind) && ind.ValueKind == JsonValueKind.Array
                ? FeedSanitizer.PlainText(ind.EnumerateArray().FirstOrDefault().GetString(), 100) : null;
            var published = item.TryGetProperty("pubDate", out var pd) && DateTimeOffset.TryParse(pd.GetString(), out var parsedDate)
                ? parsedDate.ToUniversalTime() : now.AddHours(-1);
            if (published > now) published = now;

            list.Add(new JobInput(
                source.Id, externalId[..Math.Min(externalId.Length, 200)],
                title, company, desc, loc[..Math.Min(loc.Length, 250)], null,
                empType[..Math.Min(empType.Length, 80)], "Uzaktan", level,
                [], [], jobUrl!, published, now.AddDays(30), now, true, null,
                string.IsNullOrWhiteSpace(sector) ? null : sector));
        }
        return new SourceBatch(list, []);
    }
}

/// <summary>
/// Himalayas resmi açık API adaptörü (https://himalayas.app/jobs/api).
/// Kimlik bilgisi gerektirmez; maaş ve deneyim seviyesi bilgisini korur.
/// </summary>
public sealed class HimalayasJobProvider(HttpClient client) : IJobSourceProvider
{
    public string Code => "himalayas";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var url = !string.IsNullOrWhiteSpace(source.FeedUrl) && JobRules.IsAllowedUrl(source.FeedUrl, source.AllowedHost)
            ? source.FeedUrl
            : "https://himalayas.app/jobs/api?limit=50";

        if (!JobRules.IsAllowedUrl(url, source.AllowedHost))
            throw new InvalidOperationException("Himalayas kaynak adresi izinli alan adıyla eşleşmiyor.");

        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("jobs", out var jobsEl) || jobsEl.ValueKind != JsonValueKind.Array)
            return new SourceBatch([], []);

        var now = DateTimeOffset.UtcNow;
        var list = new List<JobInput>();
        foreach (var item in jobsEl.EnumerateArray().Take(50))
        {
            var jobUrl = item.TryGetProperty("applicationLink", out var u) ? u.GetString() : null;
            if (!JobRules.IsAllowedUrl(jobUrl, source.AllowedHost)) continue;
            var title = FeedSanitizer.PlainText(item.TryGetProperty("title", out var t) ? t.GetString() : "", 250);
            var company = FeedSanitizer.PlainText(item.TryGetProperty("companyName", out var c) ? c.GetString() : "", 250);
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(company)) continue;

            var externalId = item.TryGetProperty("guid", out var g) && !string.IsNullOrWhiteSpace(g.GetString())
                ? g.GetString()! : FeedSanitizer.ShortId(jobUrl!);
            var desc = FeedSanitizer.PlainText(item.TryGetProperty("description", out var d) ? d.GetString() : "");
            if (string.IsNullOrWhiteSpace(desc)) desc = title;
            var locList = item.TryGetProperty("locationRestrictions", out var lr) && lr.ValueKind == JsonValueKind.Array
                ? lr.EnumerateArray().Select(x => x.GetString()?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).Take(3).ToArray()
                : [];
            var loc = locList.Length > 0 ? string.Join(", ", locList) : "Uzaktan / Küresel";
            var categories = item.TryGetProperty("categories", out var cat) && cat.ValueKind == JsonValueKind.Array
                ? cat.EnumerateArray().Select(x => x.GetString()?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x) && x!.Length <= 80).Cast<string>().Take(10).ToArray()
                : [];
            var empType = item.TryGetProperty("employmentType", out var et) && !string.IsNullOrWhiteSpace(et.GetString())
                ? et.GetString()!.Trim() : "Tam zamanlı";
            var minSal = item.TryGetProperty("minSalary", out var mins) && mins.ValueKind == JsonValueKind.Number && mins.TryGetDecimal(out var minDec) && minDec >= 0 ? minDec : (decimal?)null;
            var maxSal = item.TryGetProperty("maxSalary", out var maxs) && maxs.ValueKind == JsonValueKind.Number && maxs.TryGetDecimal(out var maxDec) && maxDec >= 0 ? maxDec : (decimal?)null;
            if (minSal > maxSal) maxSal = minSal;
            var curr = item.TryGetProperty("currency", out var cr) ? cr.GetString() ?? "" : "";
            string? salaryRange = minSal is not null || maxSal is not null
                ? $"{minSal?.ToString("0") ?? "?"}-{maxSal?.ToString("0") ?? "?"} {curr}".Trim() : null;
            var published = item.TryGetProperty("pubDate", out var pd) && pd.ValueKind == JsonValueKind.Number && pd.TryGetInt64(out var pubUnix)
                ? DateTimeOffset.FromUnixTimeSeconds(pubUnix) : now.AddHours(-1);
            if (published > now) published = now;
            var deadline = item.TryGetProperty("expiryDate", out var ed) && ed.ValueKind == JsonValueKind.Number && ed.TryGetInt64(out var expUnix)
                ? DateTimeOffset.FromUnixTimeSeconds(expUnix) : now.AddDays(30);
            if (deadline <= published) deadline = now.AddDays(30);

            list.Add(new JobInput(
                source.Id, externalId[..Math.Min(externalId.Length, 200)],
                title, company, desc, loc[..Math.Min(loc.Length, 250)], salaryRange,
                empType[..Math.Min(empType.Length, 80)], "Uzaktan", null,
                categories, [], jobUrl!, published, deadline, now, true, null,
                categories.FirstOrDefault(), minSal, maxSal));
        }
        return new SourceBatch(list, []);
    }
}

/// <summary>
/// LinkedIn resmi iş ortağı API entegrasyon adaptörü (izinsiz scraping yapmaz).
/// Etkinleşmesi için Providers:LinkedIn:AccessToken ve Providers:LinkedIn:ApiBaseUrl gerekir.
/// </summary>
public sealed class LinkedInJobProvider(IConfiguration config) : IJobSourceProvider
{
    public string Code => "linkedin";
    public Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config["Providers:LinkedIn:AccessToken"])
            || string.IsNullOrWhiteSpace(config["Providers:LinkedIn:ApiBaseUrl"]))
            throw new InvalidOperationException("LinkedIn resmi API kimlik bilgileri (Providers:LinkedIn:AccessToken) yapılandırılmadı.");
        throw new NotSupportedException("LinkedIn Partner API uç eşlemesi kurumsal onay sonrası etkinleştirilir.");
    }
}

/// <summary>
/// İŞKUR resmi veri paylaşımı / API entegrasyon adaptörü (izinsiz scraping yapmaz).
/// Etkinleşmesi için Providers:Iskur:ApiKey ve Providers:Iskur:ApiBaseUrl gerekir.
/// </summary>
public sealed class IskurJobProvider(IConfiguration config) : IJobSourceProvider
{
    public string Code => "iskur";
    public Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config["Providers:Iskur:ApiKey"])
            || string.IsNullOrWhiteSpace(config["Providers:Iskur:ApiBaseUrl"]))
            throw new InvalidOperationException("İŞKUR resmi API kimlik bilgileri (Providers:Iskur:ApiKey) yapılandırılmadı.");
        throw new NotSupportedException("İŞKUR kurumlar arası servis erişimi onay sonrası etkinleştirilir.");
    }
}

/// <summary>
/// Kariyer.net / özel kariyer portalı resmi API entegrasyon adaptörü (izinsiz scraping yapmaz).
/// </summary>
public sealed class KariyerNetJobProvider(IConfiguration config) : IJobSourceProvider
{
    public string Code => "kariyer-net";
    public Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config["Providers:KariyerNet:ApiKey"])
            || string.IsNullOrWhiteSpace(config["Providers:KariyerNet:ApiBaseUrl"]))
            throw new InvalidOperationException("Kariyer.net resmi API kimlik bilgileri (Providers:KariyerNet:ApiKey) yapılandırılmadı.");
        throw new NotSupportedException("Kariyer.net iş ortağı API erişimi onay sonrası etkinleştirilir.");
    }
}
