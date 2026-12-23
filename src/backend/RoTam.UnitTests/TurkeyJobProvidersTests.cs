using System.Text.Json;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class TurkeyJobProvidersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static JobSource Source(string code, string host) =>
        new() { Code = code, Name = code, AllowedHost = host, Mode = JobSourceMode.AuthorizedApi, IsEnabled = true };

    [Fact]
    public void KamuIlanParsesOpenRecruitmentsAndSkipsCancellations()
    {
        static string Row(string org, string title, string dates) =>
            $"<a href='ilanDetay.aspx?kod=x'><div><p class='alt_p1'>{org}</p><p class='alt_p2'> {title}<em style='color: #ff3d00' > ( {dates}) </em> </p></div></a>";
        var html = Row("KONYA BÜYÜKŞEHİR BELEDİYE BAŞKANLIĞI", "100 İTFAİYE ERİ ALACAK", "25 Ocak - 29 Ocak")
            + Row("T.C.DEVLET DEMİRYOLLARI", "77 SüREKLİ İŞÇİ ALACAK", "21 Aralık - 5 Ocak")
            + Row("MERSİN ÜNİVERSİTESİ", "İPTAL İLANI", "22 Aralık - 29 Aralık")
            + Row("EGE ÜNİVERSİTESİ", "2 MEMUR ALACAK", "1 Aralık - 10 Aralık");

        var batch = KamuIlanParser.Parse(Source("kamu-ilan", "kamuilan.sbb.gov.tr"), html, Now);

        Assert.True(batch.IsFullSnapshot);
        Assert.Equal(2, batch.PublicJobs.Count);
        var fire = batch.PublicJobs[0];
        Assert.Equal("Konya Büyükşehir Belediye Başkanlığı", fire.Institution);
        Assert.Equal("100 İtfaiye Eri Alacak", fire.Title);
        Assert.Equal((100, "Konya"), (fire.Quota, fire.City));
        Assert.Equal(new DateTimeOffset(2027, 1, 29, 23, 59, 59, TimeSpan.FromHours(3)), fire.ApplicationDeadline);
        var rail = batch.PublicJobs[1];
        Assert.Equal("T.C.Devlet Demiryolları", rail.Institution);
        Assert.Equal("77 Sürekli İşçi Alacak", rail.Title);
        Assert.Equal((2026, 2027), (rail.StartDate.Year, rail.ApplicationDeadline.Year));
        Assert.False(rail.RequirementsVerified);
    }

    [Theory]
    [InlineData(JobKind.Private, "Aşçıbaşı", "asci-mutfak")]
    [InlineData(JobKind.Private, "Chef De Partie - Pastry", "asci-mutfak")]
    [InlineData(JobKind.Private, "WAITER", "garson-otel")]
    [InlineData(JobKind.Private, "Kat Şefi", "garson-otel")]
    [InlineData(JobKind.Private, "Senior Software Engineer", "yazilim")]
    [InlineData(JobKind.Private, "YAZILIM GELİŞTİRİCİ", "yazilim")]
    [InlineData(JobKind.Private, "Trendyol Express - Şube Lideri - Edirne", "surucu-lojistik")]
    [InlineData(JobKind.Private, "Bayan Kuaförü", "kuafor-guzellik")]
    [InlineData(JobKind.Private, "Gazaltı Kaynakçı", "teknik-uretim")]
    [InlineData(JobKind.Private, "Çağrı Merkezi Temsilcisi", "ofis-idari")]
    [InlineData(JobKind.Private, "Zxq", null)]
    [InlineData(JobKind.Public, "44 ÖĞRETİM ÜYESİ ALACAK", "akademik")]
    [InlineData(JobKind.Public, "9 SÖZLEŞMELİ BİLİŞİM PERSONELİ ALACAK", "yazilim")]
    [InlineData(JobKind.Public, "31 ZABITA MEMURU ALACAK", "guvenlik-itfaiye")]
    [InlineData(JobKind.Public, "146 MEMUR ALACAK", "memur")]
    public void ClassifiesTitles(JobKind kind, string title, string? expected) =>
        Assert.Equal(expected, JobCategories.Classify(kind, title));

    [Theory]
    [InlineData("Istanbul, İstanbul, Türkiye", true)]
    [InlineData("Turkey, Germany", true)]
    [InlineData("Nuremberg", false)]
    public void DetectsTurkey(string location, bool expected) => Assert.Equal(expected, TurkishPlaces.IsInTurkey(location));

    [Fact]
    public void LeverKeepsOnlyTurkishPostings()
    {
        using var doc = JsonDocument.Parse("""
        [{"id":"1","text":"Data Engineer","country":"TR","hostedUrl":"https://jobs.lever.co/trendyol/1","createdAt":1791874258373,
          "descriptionPlain":"Ekip","workplaceType":"hybrid","categories":{"location":"Istanbul / Maslak","commitment":"Full-time"},
          "lists":[{"text":"Görevler","content":"<li>SQL</li>"}]},
         {"id":"2","text":"Lead","country":"GR","hostedUrl":"https://jobs.lever.co/trendyol/2","categories":{"location":"Athens"}},
         {"id":"3","text":"Sahte","country":"TR","hostedUrl":"https://evil.example/3","categories":{"location":"Istanbul"}}]
        """);
        var job = Assert.Single(LeverJobProvider.Parse(Source("lever-tr", "jobs.lever.co"), "Trendyol", doc.RootElement, Now));
        Assert.Equal(("Trendyol", "Hibrit", true), (job.Company, job.WorkModel, job.InTurkey));
        Assert.Contains("Görevler: SQL", job.Description);
    }

    [Fact]
    public void SmartRecruitersMapsPosting()
    {
        using var doc = JsonDocument.Parse("""
        {"id":"744","name":"Chef De Partie","postingUrl":"https://jobs.smartrecruiters.com/AccorHotel/744-chef","releasedDate":"2026-12-20T10:00:00Z",
         "location":{"city":"Istanbul","fullLocation":"Istanbul, Türkiye","remote":false,"hybrid":false},"typeOfEmployment":{"label":"Full-time"},
         "jobAd":{"sections":{"jobDescription":{"text":"<p>Mutfak</p>"}}}}
        """);
        var job = SmartRecruitersJobProvider.ParseDetail(Source("smartrecruiters-tr", "jobs.smartrecruiters.com"), "Accor", doc.RootElement, Now);
        Assert.NotNull(job);
        Assert.Equal(("Mutfak", "Yerinde", "Istanbul, Türkiye"), (job.Description, job.WorkModel, job.Location));
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
    }

    [Fact]
    public async Task HimalayasAcceptsNullSalary()
    {
        using var client = new HttpClient(new StubHandler("""
        {"jobs":[{"title":"Engineer","companyName":"Acme","applicationLink":"https://himalayas.app/jobs/1","guid":"1","minSalary":null,"maxSalary":null,"pubDate":null,"expiryDate":null}]}
        """));
        var batch = await new HimalayasJobProvider(client).FetchAsync(Source("himalayas", "himalayas.app"), CancellationToken.None);
        Assert.Null(Assert.Single(batch.Jobs).MinimumSalary);
    }

    [Fact]
    public void JoobleMapsJobsAndDropsStaleOrForeignLinks()
    {
        using var doc = JsonDocument.Parse("""
        {"totalCount":3,"jobs":[
         {"id":-123,"title":"<b>Aşçı</b>","location":"İzmir","snippet":"Restoran","salary":"","link":"https://tr.jooble.org/desc/1","company":"Lokanta","updated":"2026-12-20T00:00:00.0000000"},
         {"id":2,"title":"Aşçı","link":"https://tr.jooble.org/desc/2","updated":"2026-01-01T00:00:00"},
         {"id":3,"title":"Aşçı","link":"https://evil.example/3","updated":"2026-12-20T00:00:00"}]}
        """);
        var job = Assert.Single(JoobleJobProvider.Parse(Source("jooble-tr", "tr.jooble.org"), "asci-mutfak", doc.RootElement, Now));
        Assert.Equal(("-123", "Aşçı", "asci-mutfak", null), (job.ExternalId, job.Title, job.Category, job.SalaryRange));
    }

    [Fact]
    public void GreenhouseKeepsTurkeyJobsAndDecodesContent()
    {
        using var doc = JsonDocument.Parse("""
            {"jobs":[
              {"id":12,"title":"Game Developer","location":{"name":"Istanbul, Turkey"},"content":"&lt;p&gt;Oyun geliştir&lt;/p&gt;","first_published":"2026-12-01T10:00:00-05:00"},
              {"id":13,"title":"Artist","location":{"name":"Paris"},"content":""}]}
            """);
        Assert.Equal([12L], GreenhouseJobProvider.TurkeyIds(doc.RootElement));
        var job = GreenhouseJobProvider.ParseDetail(Source("greenhouse-tr", "job-boards.greenhouse.io"), "rollic", "Rollic",
            doc.RootElement.GetProperty("jobs")[0], Now)!;
        Assert.Equal("https://job-boards.greenhouse.io/rollic/jobs/12", job.OriginalUrl);
        Assert.Equal("Oyun geliştir", job.Description.Trim());
        Assert.True(job.PublishedAt < Now);
    }

    [Fact]
    public void AshbyUsesSecondaryLocationAndSkipsUnlistedOrForeignLinks()
    {
        using var doc = JsonDocument.Parse("""
            {"jobs":[
              {"id":"a","title":"Engineer","location":"Paris","secondaryLocations":[{"location":"Istanbul"}],"isListed":true,"workplaceType":"Hybrid","jobUrl":"https://jobs.ashbyhq.com/voodoo/a","descriptionPlain":"Metin"},
              {"id":"b","title":"Hidden","location":"Istanbul","isListed":false,"jobUrl":"https://jobs.ashbyhq.com/voodoo/b"},
              {"id":"c","title":"Foreign","location":"Istanbul","isListed":true,"jobUrl":"https://example.com/c"}]}
            """);
        var job = Assert.Single(AshbyJobProvider.Parse(Source("ashby-tr", "jobs.ashbyhq.com"), "Voodoo", doc.RootElement, Now));
        Assert.Equal(("a", "Istanbul", "Hibrit"), (job.ExternalId, job.Location, job.WorkModel));
    }

    [Fact]
    public void WorkableKeepsTurkeyJobsAndMapsLocationsAndRemote()
    {
        using var doc = JsonDocument.Parse("""
            {"name":"Vertigo Games","jobs":[
              {"title":"Unity Developer","shortcode":"2B5F012F37","employment_type":"Full-time","telecommuting":false,"url":"https://apply.workable.com/j/2B5F012F37","published_on":"2026-12-01","description":"<p>Oyun ekibi</p>","locations":[{"country":"Turkey","countryCode":"TR","city":"Istanbul","region":"İstanbul"}]},
              {"title":"Remote QA","shortcode":"REM1","employment_type":"Part-time","telecommuting":true,"url":"https://apply.workable.com/j/REM1","country":"Germany","city":"Berlin","locations":[{"country":"Germany","countryCode":"DE","city":"Berlin"}]},
              {"title":"Sahte","shortcode":"BAD1","url":"https://evil.example/j/BAD1","locations":[{"country":"Turkey","countryCode":"TR"}]}]}
            """);
        var job = Assert.Single(WorkableJobProvider.Parse(Source("workable-tr", "apply.workable.com"), "Vertigo", doc.RootElement, Now));
        Assert.Equal(("2B5F012F37", "Vertigo Games", "Tam zamanlı", "Belirtilmedi", true),
            (job.ExternalId, job.Company, job.EmploymentType, job.WorkModel, job.InTurkey));
        Assert.Equal("Istanbul, İstanbul, Turkey", job.Location);
        Assert.Equal("Oyun ekibi", job.Description);
    }

    private sealed class MultiResponseHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class MapConfig(IReadOnlyDictionary<string, string?> values) : Microsoft.Extensions.Configuration.IConfiguration
    {
        public string? this[string key] { get => values.TryGetValue(key, out var v) ? v : null; set { } }
        public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotImplementedException();
        public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string key) => throw new NotImplementedException();
    }

    [Fact]
    public async Task LeverSkipsFailingCompanyAndMarksPartialSnapshot()
    {
        using var client = new HttpClient(new MultiResponseHandler(req =>
            req.RequestUri!.AbsoluteUri.Contains("broken")
                ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("""[{"id":"1","text":"Backend","country":"TR","hostedUrl":"https://jobs.lever.co/good/1","descriptionPlain":"API","categories":{"location":"Istanbul"}}]""")
                }));
        var config = new MapConfig(new Dictionary<string, string?> { ["Providers:Lever:Companies"] = "broken=Broken;good=Good" });
        var batch = await new LeverJobProvider(client, config).FetchAsync(Source("lever-tr", "jobs.lever.co"), CancellationToken.None);
        Assert.False(batch.IsFullSnapshot);
        Assert.Equal("Good", Assert.Single(batch.Jobs).Company);
    }
}
