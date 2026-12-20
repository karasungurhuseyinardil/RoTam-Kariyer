using System.Net;
using System.Text;
using System.Xml.Linq;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class JobProvidersTests
{
    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }
    [Fact]
    public void RssProviderFiltersPublicRecruitmentAndRejectsForeignHosts()
    {
        var source = new JobSource
        {
            Id = Guid.NewGuid(),
            Code = "resmi-gazete",
            Name = "Resmî Gazete",
            AllowedHost = "www.resmigazete.gov.tr",
            TargetKind = JobKind.Public,
            Mode = JobSourceMode.AuthorizedApi,
            IsEnabled = true
        };

        var xml = XDocument.Parse("""
        <rss version="2.0">
          <channel>
            <item>
              <title>Sözleşmeli Personel Alım İlanı</title>
              <link>https://www.resmigazete.gov.tr/ilanlar/1</link>
              <description>&lt;p&gt;Bilişim uzmanı alımı yapılacaktır.&lt;/p&gt;</description>
              <guid>rg-1</guid>
            </item>
            <item>
              <title>Yönetmelik Değişikliği</title>
              <link>https://www.resmigazete.gov.tr/ilanlar/2</link>
              <description>Genel düzenleme.</description>
              <guid>rg-2</guid>
            </item>
            <item>
              <title>Memur Alım Duyurusu</title>
              <link>https://evil.example/ilan</link>
              <description>Sahte bağlantı</description>
              <guid>rg-3</guid>
            </item>
          </channel>
        </rss>
        """);

        var batch = OfficialRssJobProvider.ParseFeed(source, xml, new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        Assert.Empty(batch.Jobs);
        var pub = Assert.Single(batch.PublicJobs);
        Assert.Equal("rg-1", pub.ExternalId);
        Assert.Equal("Sözleşmeli Personel Alım İlanı", pub.Title);
        Assert.False(pub.RequirementsVerified);
        Assert.Contains("Bilişim uzmanı alımı yapılacaktır.", pub.SpecialConditions);
    }

    [Fact]
    public void PlainTextSanitizerStripsHtmlAndEntities()
    {
        var clean = FeedSanitizer.PlainText("<div>Merhaba &amp; <b>C#</b>   Geliştirici</div>");
        Assert.Equal("Merhaba & C# Geliştirici", clean);
    }

    [Fact]
    public async Task RemotiveProviderParsesValidJobsAndSkipsInvalidHosts()
    {
        var json = """
        {
          "jobs": [
            {
              "id": 101,
              "url": "https://remotive.com/remote-jobs/software-dev/dotnet-engineer-101",
              "title": "Senior .NET Engineer",
              "company_name": "Acme Remote",
              "description": "<p>Build <b>ASP.NET</b> APIs.</p>",
              "candidate_required_location": "Europe / Turkey",
              "salary": "$60k",
              "job_type": "full_time",
              "category": "Software Development",
              "tags": ["C#", ".NET", "PostgreSQL"],
              "publication_date": "2026-12-10T10:00:00"
            },
            {
              "id": 102,
              "url": "https://untrusted.example/job/102",
              "title": "Should Be Skipped",
              "company_name": "Bad Host"
            }
          ]
        }
        """;
        var source = new JobSource { Id = Guid.NewGuid(), Code = "remotive", Name = "Remotive", AllowedHost = "remotive.com", Mode = JobSourceMode.AuthorizedApi, IsEnabled = true };
        var provider = new RemotiveJobProvider(new HttpClient(new StubHandler(json)));

        var batch = await provider.FetchAsync(source, CancellationToken.None);
        var job = Assert.Single(batch.Jobs);
        Assert.Equal("101", job.ExternalId);
        Assert.Equal("Senior .NET Engineer", job.Title);
        Assert.Equal("Build ASP.NET APIs.", job.Description);
        Assert.Equal("Uzaktan", job.WorkModel);
        Assert.Contains("C#", job.RequiredSkills);
    }

    [Fact]
    public async Task ArbeitnowProviderParsesRemoteAndSkills()
    {
        var json = """
        {
          "data": [
            {
              "slug": "react-dev-1",
              "url": "https://www.arbeitnow.com/view/react-dev-1",
              "title": "React Frontend Developer",
              "company_name": "EuroTech",
              "description": "<p>TypeScript &amp; React</p>",
              "location": "Berlin",
              "remote": true,
              "tags": ["React", "TypeScript"],
              "created_at": 1766000000
            }
          ]
        }
        """;
        var source = new JobSource { Id = Guid.NewGuid(), Code = "arbeitnow", Name = "Arbeitnow", AllowedHost = "www.arbeitnow.com", Mode = JobSourceMode.AuthorizedApi, IsEnabled = true };
        var provider = new ArbeitnowJobProvider(new HttpClient(new StubHandler(json)));

        var batch = await provider.FetchAsync(source, CancellationToken.None);
        var job = Assert.Single(batch.Jobs);
        Assert.Equal("react-dev-1", job.ExternalId);
        Assert.Equal("Uzaktan", job.WorkModel);
        Assert.Equal("TypeScript & React", job.Description);
    }

    [Fact]
    public async Task JobicyAndHimalayasProvidersParseListings()
    {
        var jobicyJson = """
        {
          "jobs": [
            {
              "id": 500,
              "url": "https://jobicy.com/jobs/500-cloud-engineer",
              "jobTitle": "Cloud Engineer",
              "companyName": "SkyOps",
              "jobIndustry": ["DevOps"],
              "jobType": ["Full-Time"],
              "jobGeo": "Europe",
              "jobLevel": "Senior",
              "jobDescription": "<p>Kubernetes &amp; Terraform</p>",
              "pubDate": "2026-12-19T12:00:00+00:00"
            }
          ]
        }
        """;
        var jobicySource = new JobSource { Id = Guid.NewGuid(), Code = "jobicy", Name = "Jobicy", AllowedHost = "jobicy.com", Mode = JobSourceMode.AuthorizedApi, IsEnabled = true };
        var jobicy = new JobicyJobProvider(new HttpClient(new StubHandler(jobicyJson)));
        var jobicyBatch = await jobicy.FetchAsync(jobicySource, CancellationToken.None);
        var j = Assert.Single(jobicyBatch.Jobs);
        Assert.Equal("500", j.ExternalId);
        Assert.Equal("Kubernetes & Terraform", j.Description);
        Assert.Equal("DevOps", j.Sector);

        var himalayasJson = """
        {
          "jobs": [
            {
              "guid": "him-1",
              "applicationLink": "https://himalayas.app/companies/acme/jobs/backend",
              "title": "Backend Developer",
              "companyName": "Acme",
              "description": "<p>Go &amp; Postgres</p>",
              "locationRestrictions": ["Turkey", "Europe"],
              "categories": ["Engineering", "Backend"],
              "employmentType": "Full Time",
              "minSalary": 50000,
              "maxSalary": 70000,
              "currency": "USD",
              "pubDate": 1766000000,
              "expiryDate": 1800000000
            }
          ]
        }
        """;
        var himalayasSource = new JobSource { Id = Guid.NewGuid(), Code = "himalayas", Name = "Himalayas", AllowedHost = "himalayas.app", Mode = JobSourceMode.AuthorizedApi, IsEnabled = true };
        var himalayas = new HimalayasJobProvider(new HttpClient(new StubHandler(himalayasJson)));
        var himBatch = await himalayas.FetchAsync(himalayasSource, CancellationToken.None);
        var h = Assert.Single(himBatch.Jobs);
        Assert.Equal("him-1", h.ExternalId);
        Assert.Equal("50000-70000 USD", h.SalaryRange);
        Assert.Equal("Turkey, Europe", h.Location);
    }

    [Fact]
    public async Task CredentialGatedPartnerProvidersThrowWhenUnconfigured()
    {
        var emptyConfig = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var linkedin = new LinkedInJobProvider(emptyConfig);
        var iskur = new IskurJobProvider(emptyConfig);
        var kariyernet = new KariyerNetJobProvider(emptyConfig);

        await Assert.ThrowsAsync<InvalidOperationException>(() => linkedin.FetchAsync(new JobSource { Code = "linkedin" }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => iskur.FetchAsync(new JobSource { Code = "iskur" }, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => kariyernet.FetchAsync(new JobSource { Code = "kariyer-net" }, CancellationToken.None));
    }
}
