using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class CvSecurityTests
{
    [Fact]
    public void DocxTextIsExtractedFromWordRuns()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using (var types = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open()))
                types.Write("<Types/>");
            using var document = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
            document.Write("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Yazılım</w:t></w:r></w:p><w:p><w:r><w:t>SQL</w:t></w:r></w:p></w:body></w:document>""");
        }
        Assert.Equal("Yazılım" + Environment.NewLine + "SQL", CvTextExtractor.Extract(stream.ToArray(), "docx"));
    }

    [Fact]
    public void InvalidSignatureIsRejected()
    {
        Assert.False(CvTextExtractor.HasSignature(Encoding.UTF8.GetBytes("örnek"), "pdf"));
        Assert.Throws<ArgumentException>(() => CvTextExtractor.Extract([1, 2, 3], "docx"));
    }

    [Fact]
    public void EncryptionAuthenticatesPurposeAndDetectsTampering()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Storage:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }).Build();
        var box = new SecretBox(config);
        var cipher = box.SealText("Gizli CV", "user:1");
        Assert.Equal("Gizli CV", box.OpenText(cipher, "user:1"));
        Assert.ThrowsAny<CryptographicException>(() => box.OpenText(cipher, "user:2"));
        cipher[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => box.OpenText(cipher, "user:1"));
    }

    [Fact]
    public void PrivacyRedactsContactDetails()
    {
        var redacted = AiPrivacy.Redact("iletisim@example.com +90 555 123 45 67");
        Assert.DoesNotContain("example.com", redacted);
        Assert.DoesNotContain("555", redacted);
    }
}
