using System.Xml.Linq;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class JobProvidersTests
{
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
}
