using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using RoTam.Application;
using RoTam.Domain;

namespace RoTam.Infrastructure;

/// <summary>Kaynak için gerekli anahtar girilmemiş. Eşitleme tekrar denenmez, durum ProviderNotConfigured olur.</summary>
public sealed class ProviderNotConfiguredException(string message) : InvalidOperationException(message);

internal static class ProviderText
{
    public static string Cut(string value, int max) => value.Length > max ? value[..max] : value;

    public static string? Get(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()!.Trim() : null;

    public static JsonElement Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value : default;

    public static (string Id, string Name)[] Companies(string? configured, string defaults) =>
        (string.IsNullOrWhiteSpace(configured) ? defaults : configured)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(parts => Regex.IsMatch(parts[0], "^[A-Za-z0-9_-]{1,80}$"))
            .Select(parts => (parts[0], parts.Length == 2 && parts[1].Length > 0 ? parts[1] : parts[0])).ToArray();

    public static DateTimeOffset PastDate(string? value, DateTimeOffset now) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) && date < now
            ? date.ToUniversalTime() : now;

    public static async Task<JsonDocument> ReadJson(HttpResponseMessage response, CancellationToken ct) =>
        await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
}

/// <summary>
/// Cumhurbaşkanlığı Strateji ve Bütçe Başkanlığı Kamu İlan Portalı (https://kamuilan.sbb.gov.tr).
/// Portal, Render sunucusunu reddettiği için ana sayfayı tools/kamu-ilan görevi Türkiye'den indirip /ingest/kamu-ilan ucuna gönderir.
/// Detay bağlantıları oturuma özel olduğu için portal adresi verilir.
/// </summary>
public static partial class KamuIlanParser
{
    private const string PortalUrl = "https://kamuilan.sbb.gov.tr/";
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] Months =
        ["ocak", "subat", "mart", "nisan", "mayis", "haziran", "temmuz", "agustos", "eylul", "ekim", "kasim", "aralik"];

    [GeneratedRegex(@"<p\s+class='alt_p1'>(?<org>.*?)</p>\s*<p\s+class='alt_p2'>(?<title>.*?)<em[^>]*>(?<dates>.*?)</em>",
        RegexOptions.Singleline, 5000)]
    private static partial Regex Listing();
    [GeneratedRegex(@"(\d{1,2})\s+(\p{L}+)\s*-\s*(\d{1,2})\s+(\p{L}+)", RegexOptions.None, 1000)]
    private static partial Regex DateRange();
    [GeneratedRegex(@"^(\d{1,6})(?![\d.])", RegexOptions.None, 1000)]
    private static partial Regex LeadingQuota();
    [GeneratedRegex(@"\b(iptal|duzeltme|sure uzatim)", RegexOptions.None, 1000)]
    private static partial Regex NotRecruitment();
    [GeneratedRegex(@"\p{L}+", RegexOptions.None, 1000)]
    private static partial Regex Word();

    public const string Code = "kamu-ilan";

    public static SourceBatch Parse(JobSource source, string html, DateTimeOffset now)
    {
        var jobs = new List<PublicJobInput>();
        foreach (Match match in Listing().Matches(html))
        {
            var institution = TitleCase(FeedSanitizer.PlainText(match.Groups["org"].Value, 250));
            var rawTitle = FeedSanitizer.PlainText(match.Groups["title"].Value, 230);
            if (institution.Length == 0 || rawTitle.Length == 0 || NotRecruitment().IsMatch(JobCategories.Fold(rawTitle))) continue;
            if (!TryParseDates(match.Groups["dates"].Value, now, out var start, out var end) || end <= now) continue;

            var quota = LeadingQuota().Match(rawTitle) is { Success: true } q && int.Parse(q.Value) > 0 ? int.Parse(q.Value) : (int?)null;
            var title = Regex.Replace(rawTitle, @"^(\d+)\s+ALACAK$", "$1 PERSONEL ALACAK");
            jobs.Add(new PublicJobInput(source.Id,
                FeedSanitizer.ShortId($"{JobCategories.Fold(institution)}|{JobCategories.Fold(rawTitle)}|{start:yyyyMMdd}|{end:yyyyMMdd}"),
                institution, TitleCase(title), quota, TurkishPlaces.FindProvince(institution) ?? "Türkiye",
                null, null, null, null, null, null, null, [],
                ["Öğrenim, KPSS puanı ve diğer başvuru şartları resmi ilan metnindedir. Kamu İlan Portalı'nda kurum adıyla ara."],
                false, start, end, PortalUrl, now, true));
        }
        return new SourceBatch([], jobs, true);
    }

    // Portal yıl bilgisi vermez. Bitiş tarihi, bir aydan eski kalmayacak en yakın yıla yerleştirilir.
    public static bool TryParseDates(string text, DateTimeOffset now, out DateTimeOffset start, out DateTimeOffset end)
    {
        start = end = default;
        var match = DateRange().Match(WebUtility.HtmlDecode(text));
        if (!match.Success) return false;
        int startDay = int.Parse(match.Groups[1].Value), endDay = int.Parse(match.Groups[3].Value);
        var startMonth = Array.IndexOf(Months, JobCategories.Fold(match.Groups[2].Value)) + 1;
        var endMonth = Array.IndexOf(Months, JobCategories.Fold(match.Groups[4].Value)) + 1;
        if (startMonth == 0 || endMonth == 0 || startDay == 0 || endDay == 0) return false;
        for (var year = now.Year - 1; year <= now.Year + 1; year++)
        {
            if (endDay > DateTime.DaysInMonth(year, endMonth)) continue;
            end = new DateTimeOffset(year, endMonth, endDay, 23, 59, 59, TurkeyOffset);
            if (end < now.AddDays(-30)) continue;
            var startYear = startMonth > endMonth || (startMonth == endMonth && startDay > endDay) ? year - 1 : year;
            if (startDay > DateTime.DaysInMonth(startYear, startMonth)) return false;
            start = new DateTimeOffset(startYear, startMonth, startDay, 0, 0, 0, TurkeyOffset);
            return true;
        }
        return false;
    }

    private static string TitleCase(string value) => Word().Replace(value, m =>
        m.Value.ToLower(Turkish) is "ve" ? "ve" : char.ToUpper(m.Value[0], Turkish) + m.Value[1..].ToLower(Turkish));
}

/// <summary>
/// SmartRecruiters herkese açık Posting API'si. Şirketlerin kendi kariyer sayfalarında yayınladığı Türkiye ilanlarını getirir.
/// Şirket listesi Providers:SmartRecruiters:Companies ile değiştirilebilir ("kimlik=Görünen Ad;...").
/// </summary>
public sealed class SmartRecruitersJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private const string DefaultCompanies = "AccorHotel=Accor Otelleri;BoschGroup=Bosch;DeliveryHero=Delivery Hero;Securitas=Securitas;"
        + "AveryDennison=Avery Dennison;HMGroup=H&M;Kronospan=Kronospan;AbbVie=AbbVie;NielsenIQ=NielsenIQ;Eurofins=Eurofins;SGS=SGS;Veolia=Veolia";
    private const string Api = "https://api.smartrecruiters.com/v1/companies/";

    public string Code => "smartrecruiters-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var jobs = new List<JobInput>();
        var complete = true;
        foreach (var (company, name) in ProviderText.Companies(config["Providers:SmartRecruiters:Companies"], DefaultCompanies))
        {
            var ids = new List<string>();
            var companyOk = true;
            for (var offset = 0; offset < 500; offset += 100)
            {
                using var response = await client.GetAsync($"{Api}{company}/postings?country=tr&limit=100&offset={offset}", ct);
                if (!response.IsSuccessStatusCode) { complete = false; companyOk = false; break; }
                using var doc = await ProviderText.ReadJson(response, ct);
                if (!doc.RootElement.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) break;
                var page = content.EnumerateArray().Select(x => ProviderText.Get(x, "id")).OfType<string>().ToList();
                ids.AddRange(page);
                if (page.Count < 100) break;
            }
            if (!companyOk) continue;
            foreach (var chunk in ids.Distinct().Chunk(4))
                jobs.AddRange((await Task.WhenAll(chunk.Select(id => Detail(source, company, name, id, ct)))).OfType<JobInput>());
        }
        return new SourceBatch(jobs, [], complete);
    }

    private async Task<JobInput?> Detail(JobSource source, string company, string name, string id, CancellationToken ct)
    {
        using var response = await client.GetAsync($"{Api}{company}/postings/{Uri.EscapeDataString(id)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = await ProviderText.ReadJson(response, ct);
        return ParseDetail(source, name, doc.RootElement, DateTimeOffset.UtcNow);
    }

    public static JobInput? ParseDetail(JobSource source, string companyName, JsonElement item, DateTimeOffset now)
    {
        var id = ProviderText.Get(item, "id");
        var title = ProviderText.Get(item, "name");
        var url = ProviderText.Get(item, "postingUrl");
        if (id is null || title is null || !JobRules.IsAllowedUrl(url, source.AllowedHost)) return null;
        var location = ProviderText.Child(item, "location");
        var sections = ProviderText.Child(ProviderText.Child(item, "jobAd"), "sections");
        var description = string.Join("\n\n", new[] { "jobDescription", "qualifications", "additionalInformation" }
            .Select(s => FeedSanitizer.PlainText(ProviderText.Get(ProviderText.Child(sections, s), "text"), 6000)).Where(s => s.Length > 0));
        bool Flag(string name) => ProviderText.Child(location, name).ValueKind == JsonValueKind.True;
        var published = DateTimeOffset.TryParse(ProviderText.Get(item, "releasedDate"), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var date) && date < now ? date.ToUniversalTime() : now;
        return new JobInput(source.Id, id, ProviderText.Cut(title, 250), companyName, description.Length > 0 ? description : title,
            ProviderText.Cut(ProviderText.Get(location, "fullLocation") ?? ProviderText.Get(location, "city") ?? "Türkiye", 250), null,
            ProviderText.Cut(ProviderText.Get(ProviderText.Child(item, "typeOfEmployment"), "label") ?? "Tam zamanlı", 80),
            Flag("remote") ? "Uzaktan" : Flag("hybrid") ? "Hibrit" : "Yerinde",
            ProviderText.Get(ProviderText.Child(item, "experienceLevel"), "label"), [], [], url!, published, null, now, true,
            InTurkey: true);
    }
}

/// <summary>
/// Lever herkese açık Postings API'si. Türkiye'de ekip kuran teknoloji şirketlerinin kendi ilanlarını getirir.
/// Şirket listesi Providers:Lever:Companies ile değiştirilebilir.
/// </summary>
public sealed class LeverJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private const string DefaultCompanies = "trendyol=Trendyol;insiderone=Insider One;getmidas=Midas;dreamgames=Dream Games;commencis=Commencis;"
        + "loopgames=Loop Games;picus=Picus Security;iyzico=iyzico;appsamurai=AppSamurai;cypher-games=Cypher Games;spyke-games=Spyke Games";

    public string Code => "lever-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var jobs = new List<JobInput>();
        var complete = true;
        foreach (var (company, name) in ProviderText.Companies(config["Providers:Lever:Companies"], DefaultCompanies))
        {
            using var response = await client.GetAsync($"https://api.lever.co/v0/postings/{company}?mode=json", ct);
            if (!response.IsSuccessStatusCode) { complete = false; continue; }
            using var doc = await ProviderText.ReadJson(response, ct);
            jobs.AddRange(Parse(source, name, doc.RootElement, DateTimeOffset.UtcNow));
        }
        return new SourceBatch(jobs, [], complete);
    }

    public static IEnumerable<JobInput> Parse(JobSource source, string companyName, JsonElement root, DateTimeOffset now)
    {
        var jobs = new List<JobInput>();
        if (root.ValueKind != JsonValueKind.Array) return jobs;
        foreach (var item in root.EnumerateArray())
        {
            var categories = ProviderText.Child(item, "categories");
            var location = ProviderText.Get(categories, "location") ?? "Türkiye";
            var country = ProviderText.Get(item, "country");
            if (country is null ? !TurkishPlaces.IsInTurkey(location) : country != "TR") continue;
            var id = ProviderText.Get(item, "id");
            var title = ProviderText.Get(item, "text");
            var url = ProviderText.Get(item, "hostedUrl");
            if (id is null || title is null || !JobRules.IsAllowedUrl(url, source.AllowedHost)) continue;
            var parts = new List<string> { FeedSanitizer.PlainText(ProviderText.Get(item, "descriptionPlain"), 6000) };
            if (ProviderText.Child(item, "lists") is { ValueKind: JsonValueKind.Array } lists)
                parts.AddRange(lists.EnumerateArray().Select(l =>
                    FeedSanitizer.PlainText(ProviderText.Get(l, "text") + ": " + ProviderText.Get(l, "content"), 5000)));
            var description = string.Join("\n\n", parts.Where(p => p.Length > 1));
            var published = ProviderText.Child(item, "createdAt") is { ValueKind: JsonValueKind.Number } created && created.TryGetInt64(out var ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : now;
            jobs.Add(new JobInput(source.Id, id, ProviderText.Cut(title, 250), companyName, description.Length > 0 ? description : title,
                ProviderText.Cut(location, 250), null, ProviderText.Cut(ProviderText.Get(categories, "commitment") ?? "Tam zamanlı", 80),
                ProviderText.Get(item, "workplaceType") switch { "remote" => "Uzaktan", "hybrid" => "Hibrit", _ => "Yerinde" }, null,
                [], [], url!, published > now ? now : published, null, now, true, InTurkey: true));
        }
        return jobs;
    }
}

/// <summary>
/// Greenhouse herkese açık Job Board API'si. Şirket listesi Providers:Greenhouse:Companies ile değiştirilebilir.
/// </summary>
public sealed class GreenhouseJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private const string DefaultCompanies = "rollic=Rollic;bybit=Bybit;binance=Binance;okx=OKX;tripledotstudios=Tripledot Studios";

    public string Code => "greenhouse-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var jobs = new List<JobInput>();
        var complete = true;
        foreach (var (company, name) in ProviderText.Companies(config["Providers:Greenhouse:Companies"], DefaultCompanies))
        {
            // Açıklamalı tam liste büyük şirketlerde 8 MB'ı aşıyor; önce kısa liste, sonra yalnızca Türkiye ilanları okunur.
            var board = $"https://boards-api.greenhouse.io/v1/boards/{company}/jobs";
            using var response = await client.GetAsync(board, ct);
            if (!response.IsSuccessStatusCode) { complete = false; continue; }
            using var doc = await ProviderText.ReadJson(response, ct);
            foreach (var chunk in TurkeyIds(doc.RootElement).Chunk(4))
                jobs.AddRange((await Task.WhenAll(chunk.Select(id => Detail(source, company, name, $"{board}/{id}", ct)))).OfType<JobInput>());
        }
        return new SourceBatch(jobs, [], complete);
    }

    private async Task<JobInput?> Detail(JobSource source, string company, string name, string url, CancellationToken ct)
    {
        using var response = await client.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = await ProviderText.ReadJson(response, ct);
        return ParseDetail(source, company, name, doc.RootElement, DateTimeOffset.UtcNow);
    }

    public static List<long> TurkeyIds(JsonElement root) =>
        ProviderText.Child(root, "jobs") is not { ValueKind: JsonValueKind.Array } items ? [] :
            items.EnumerateArray()
                .Where(x => ProviderText.Get(ProviderText.Child(x, "location"), "name") is { } place && TurkishPlaces.IsInTurkey(place))
                .Select(x => ProviderText.Child(x, "id")).Where(id => id.ValueKind == JsonValueKind.Number)
                .Select(id => id.GetInt64()).Distinct().ToList();

    public static JobInput? ParseDetail(JobSource source, string company, string companyName, JsonElement item, DateTimeOffset now)
    {
        var location = ProviderText.Get(ProviderText.Child(item, "location"), "name");
        var title = ProviderText.Get(item, "title");
        if (title is null || location is null || ProviderText.Child(item, "id") is not { ValueKind: JsonValueKind.Number } id) return null;
        // İçerik HTML olarak kodlanmış gelir; önce çözülür, sonra etiketler ayıklanır.
        var description = FeedSanitizer.PlainText(WebUtility.HtmlDecode(ProviderText.Get(item, "content") ?? ""));
        return new JobInput(source.Id, $"{company}-{id}", ProviderText.Cut(title, 250), companyName, description.Length > 0 ? description : title,
            ProviderText.Cut(location, 250), null, "Tam zamanlı", location.Contains("remote", StringComparison.OrdinalIgnoreCase) ? "Uzaktan" : "Belirtilmedi",
            null, [], [], $"https://{source.AllowedHost}/{company}/jobs/{id}",
            ProviderText.PastDate(ProviderText.Get(item, "first_published") ?? ProviderText.Get(item, "updated_at"), now),
            null, now, true, InTurkey: true);
    }
}

/// <summary>
/// Ashby herkese açık Job Postings API'si. Şirket listesi Providers:Ashby:Companies ile değiştirilebilir.
/// </summary>
public sealed class AshbyJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private const string DefaultCompanies = "voodoo=Voodoo;circlegames=Circle Games;agavegames=Agave Games;fal-ai=fal";

    public string Code => "ashby-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var jobs = new List<JobInput>();
        var complete = true;
        foreach (var (company, name) in ProviderText.Companies(config["Providers:Ashby:Companies"], DefaultCompanies))
        {
            using var response = await client.GetAsync($"https://api.ashbyhq.com/posting-api/job-board/{company}", ct);
            if (!response.IsSuccessStatusCode) { complete = false; continue; }
            using var doc = await ProviderText.ReadJson(response, ct);
            jobs.AddRange(Parse(source, name, doc.RootElement, DateTimeOffset.UtcNow));
        }
        return new SourceBatch(jobs, [], complete);
    }

    public static IEnumerable<JobInput> Parse(JobSource source, string companyName, JsonElement root, DateTimeOffset now)
    {
        var jobs = new List<JobInput>();
        if (ProviderText.Child(root, "jobs") is not { ValueKind: JsonValueKind.Array } items) return jobs;
        foreach (var item in items.EnumerateArray())
        {
            var locations = new List<string?> { ProviderText.Get(item, "location") };
            if (ProviderText.Child(item, "secondaryLocations") is { ValueKind: JsonValueKind.Array } more)
                locations.AddRange(more.EnumerateArray().Select(l => ProviderText.Get(l, "location")));
            var location = locations.FirstOrDefault(l => l is not null && TurkishPlaces.IsInTurkey(l));
            var id = ProviderText.Get(item, "id");
            var title = ProviderText.Get(item, "title");
            var url = ProviderText.Get(item, "jobUrl");
            if (location is null || id is null || title is null || ProviderText.Child(item, "isListed").ValueKind == JsonValueKind.False
                || !JobRules.IsAllowedUrl(url, source.AllowedHost)) continue;
            var description = FeedSanitizer.PlainText(ProviderText.Get(item, "descriptionPlain"));
            jobs.Add(new JobInput(source.Id, id, ProviderText.Cut(title, 250), companyName, description.Length > 0 ? description : title,
                ProviderText.Cut(location, 250), null,
                ProviderText.Get(item, "employmentType") switch { "PartTime" => "Yarı zamanlı", "Intern" => "Staj", "Contract" or "Temporary" => "Sözleşmeli", _ => "Tam zamanlı" },
                ProviderText.Get(item, "workplaceType") switch { "Remote" => "Uzaktan", "Hybrid" => "Hibrit", "OnSite" => "Yerinde", _ => "Belirtilmedi" },
                null, [], [], url!, ProviderText.PastDate(ProviderText.Get(item, "publishedAt"), now), null, now, true, InTurkey: true));
        }
        return jobs;
    }
}

/// <summary>
/// Jooble resmi REST API'si (tr.jooble.org). Birçok kariyer portalının ilanlarını tek kaynakta toplar.
/// Ücretsiz anahtar ülke başına günde 100 istek verir; her eşitleme meslek grubu başına bir istek kullanır.
/// </summary>
public sealed class JoobleJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private static readonly (string Category, string Keywords)[] Searches =
    [
        ("yazilim", "yazılım geliştirici"), ("yazilim", "software developer"), ("asci-mutfak", "aşçı"), ("asci-mutfak", "mutfak personeli"),
        ("garson-otel", "garson"), ("garson-otel", "resepsiyonist"), ("satis-magaza", "satış danışmanı"), ("satis-magaza", "kasiyer"),
        ("surucu-lojistik", "şoför"), ("surucu-lojistik", "kurye"), ("surucu-lojistik", "depo elemanı"), ("muhasebe-finans", "muhasebe elemanı"),
        ("saglik", "hemşire"), ("guvenlik-temizlik", "güvenlik görevlisi"), ("guvenlik-temizlik", "temizlik personeli"),
        ("teknik-uretim", "teknisyen"), ("teknik-uretim", "üretim operatörü"), ("teknik-uretim", "mühendis"), ("egitim", "öğretmen"),
        ("ofis-idari", "ofis asistanı"), ("ofis-idari", "müşteri temsilcisi"), ("pazarlama-tasarim", "grafik tasarımcı"),
        ("kuafor-guzellik", "kuaför"), ("teknik-uretim", "kaynakçı"), ("ofis-idari", "çağrı merkezi")
    ];

    public string Code => "jooble-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var key = config["Providers:Jooble:ApiKey"]?.Trim();
        if (string.IsNullOrEmpty(key)) throw new ProviderNotConfiguredException("Jooble API anahtarı (Providers:Jooble:ApiKey) girilmedi.");
        var jobs = new List<JobInput>();
        foreach (var (category, keywords) in Searches)
        {
            using var response = await client.PostAsJsonAsync($"https://{source.AllowedHost}/api/{Uri.EscapeDataString(key)}",
                new { keywords, location = "Türkiye", ResultOnPage = 50 }, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests && jobs.Count > 0) break; // Günlük kota doldu; toplananlar kaydedilir.
            response.EnsureSuccessStatusCode();
            using var doc = await ProviderText.ReadJson(response, ct);
            jobs.AddRange(Parse(source, category, doc.RootElement, DateTimeOffset.UtcNow));
        }
        return new SourceBatch(jobs, []);
    }

    public static IEnumerable<JobInput> Parse(JobSource source, string category, JsonElement root, DateTimeOffset now)
    {
        var jobs = new List<JobInput>();
        if (ProviderText.Child(root, "jobs") is not { ValueKind: JsonValueKind.Array } items) return jobs;
        foreach (var item in items.EnumerateArray())
        {
            var url = ProviderText.Get(item, "link");
            var title = FeedSanitizer.PlainText(ProviderText.Get(item, "title"), 250);
            if (title.Length == 0 || !JobRules.IsAllowedUrl(url, source.AllowedHost)) continue;
            var id = ProviderText.Child(item, "id") is { ValueKind: JsonValueKind.Number or JsonValueKind.String } raw ? raw.ToString() : "";
            if (id.Length == 0) id = FeedSanitizer.ShortId(url!);
            var snippet = FeedSanitizer.PlainText(ProviderText.Get(item, "snippet"), 6000);
            var published = DateTimeOffset.TryParse(ProviderText.Get(item, "updated"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var date) && date < now ? date.ToUniversalTime() : now;
            if (published < now.AddDays(-45)) continue;
            jobs.Add(new JobInput(source.Id, ProviderText.Cut(id, 200), title,
                ProviderText.Cut(ProviderText.Get(item, "company") ?? "Şirket belirtilmedi", 250), snippet.Length > 0 ? snippet : title,
                ProviderText.Cut(ProviderText.Get(item, "location") ?? "Türkiye", 250), ProviderText.Get(item, "salary"),
                ProviderText.Cut(ProviderText.Get(item, "type") ?? "Belirtilmedi", 80), "Belirtilmedi", null, [], [], url!,
                published, now.AddDays(14), now, true, Category: category, InTurkey: true));
        }
        return jobs;
    }
}

/// <summary>
/// Workable herkese açık Widget API'si. Şirket listesi Providers:Workable:Companies ile değiştirilebilir ("kimlik=Görünen Ad;...").
/// </summary>
public sealed class WorkableJobProvider(HttpClient client, IConfiguration config) : IJobSourceProvider
{
    private const string DefaultCompanies = "vertigogames=Vertigo Games;wingie-enuygun-group=Wingie Enuygun;enuygun=Enuygun;"
        + "papara=Papara;getir=Getir;hepsiburada=Hepsiburada;peak=Peak;iyzico=iyzico";

    public string Code => "workable-tr";

    public async Task<SourceBatch> FetchAsync(JobSource source, CancellationToken ct)
    {
        var jobs = new List<JobInput>();
        var complete = true;
        foreach (var (company, name) in ProviderText.Companies(config["Providers:Workable:Companies"], DefaultCompanies))
        {
            using var response = await client.GetAsync($"https://apply.workable.com/api/v1/widget/accounts/{company}?details=true", ct);
            if (!response.IsSuccessStatusCode) { complete = false; continue; }
            using var doc = await ProviderText.ReadJson(response, ct);
            jobs.AddRange(Parse(source, name, doc.RootElement, DateTimeOffset.UtcNow));
        }
        return new SourceBatch(jobs, [], complete);
    }

    public static IEnumerable<JobInput> Parse(JobSource source, string companyName, JsonElement root, DateTimeOffset now)
    {
        var jobs = new List<JobInput>();
        if (ProviderText.Child(root, "jobs") is not { ValueKind: JsonValueKind.Array } items) return jobs;
        var resolvedName = ProviderText.Get(root, "name") ?? companyName;
        foreach (var item in items.EnumerateArray())
        {
            var title = ProviderText.Get(item, "title");
            var url = ProviderText.Get(item, "url") ?? ProviderText.Get(item, "application_url");
            if (title is null || !JobRules.IsAllowedUrl(url, source.AllowedHost)) continue;

            var place = ResolveTurkeyLocation(item);
            if (place is null) continue;

            var id = ProviderText.Get(item, "shortcode") ?? ProviderText.Get(item, "code") ?? FeedSanitizer.ShortId(url!);
            var description = FeedSanitizer.PlainText(ProviderText.Get(item, "description"));
            var empType = ProviderText.Get(item, "employment_type")?.ToLowerInvariant() switch
            {
                "part-time" or "part_time" => "Yarı zamanlı",
                "contract" or "temporary" => "Sözleşmeli",
                "internship" or "intern" => "Staj",
                _ => "Tam zamanlı"
            };
            var workplace = ProviderText.Get(item, "workplace_type")?.ToLowerInvariant() switch
            {
                "remote" => "Uzaktan",
                "hybrid" => "Hibrit",
                "on_site" => "Yerinde",
                _ => ProviderText.Child(item, "telecommuting").ValueKind == JsonValueKind.True ? "Uzaktan" : "Belirtilmedi"
            };
            var published = ProviderText.PastDate(ProviderText.Get(item, "published_on") ?? ProviderText.Get(item, "created_at"), now);
            jobs.Add(new JobInput(source.Id, ProviderText.Cut(id, 200), ProviderText.Cut(title, 250),
                ProviderText.Cut(resolvedName, 250), description.Length > 0 ? description : title,
                ProviderText.Cut(place, 250), null, empType, workplace, ProviderText.Get(item, "experience"),
                [], [], url!, published, null, now, true, InTurkey: true));
        }
        return jobs;
    }

    private static string? ResolveTurkeyLocation(JsonElement item)
    {
        if (ProviderText.Child(item, "locations") is { ValueKind: JsonValueKind.Array } locs)
        {
            foreach (var l in locs.EnumerateArray())
            {
                var cc = ProviderText.Get(l, "countryCode") ?? ProviderText.Get(l, "country_code");
                var country = ProviderText.Get(l, "country");
                var city = ProviderText.Get(l, "city");
                var region = ProviderText.Get(l, "region");
                var joined = string.Join(", ", new[] { city, region, country }.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (string.Equals(cc, "TR", StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(joined) && TurkishPlaces.IsInTurkey(joined)))
                    return string.IsNullOrEmpty(joined) ? "Türkiye" : joined;
            }
        }
        var flatLoc = ProviderText.Child(item, "location");
        var flatCc = ProviderText.Get(flatLoc, "country_code") ?? ProviderText.Get(flatLoc, "countryCode");
        var flatStr = ProviderText.Get(flatLoc, "location_str")
            ?? string.Join(", ", new[] { ProviderText.Get(item, "city") ?? ProviderText.Get(flatLoc, "city"),
                ProviderText.Get(item, "state") ?? ProviderText.Get(flatLoc, "region"),
                ProviderText.Get(item, "country") ?? ProviderText.Get(flatLoc, "country") }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (string.Equals(flatCc, "TR", StringComparison.OrdinalIgnoreCase) || (!string.IsNullOrEmpty(flatStr) && TurkishPlaces.IsInTurkey(flatStr)))
            return string.IsNullOrEmpty(flatStr) ? "Türkiye" : flatStr;
        return null;
    }
}
