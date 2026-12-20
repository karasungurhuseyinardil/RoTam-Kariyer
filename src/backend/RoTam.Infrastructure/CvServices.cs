using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Microsoft.Extensions.Configuration;
using UglyToad.PdfPig;

namespace RoTam.Infrastructure;

public sealed class SecretBox(IConfiguration config)
{
    public bool IsConfigured
    {
        get { try { return Convert.FromBase64String(config["Storage:Key"] ?? "").Length == 32; } catch (FormatException) { return false; } }
    }
    private byte[] Key() => IsConfigured ? Convert.FromBase64String(config["Storage:Key"]!) :
        throw new InvalidOperationException("Şifreleme anahtarı yapılandırılmadı.");
    public byte[] Seal(byte[] data, string purpose)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16]; var cipher = new byte[data.Length];
        using var aes = new AesGcm(Key(), 16);
        aes.Encrypt(nonce, data, cipher, tag, Encoding.UTF8.GetBytes(purpose));
        return [.. nonce, .. tag, .. cipher];
    }
    public byte[] Open(byte[] data, string purpose)
    {
        if (data.Length < 28) throw new CryptographicException("Şifreli veri geçersiz.");
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(Key(), 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, Encoding.UTF8.GetBytes(purpose));
        return plain;
    }
    public byte[] SealText(string text, string purpose) => Seal(Encoding.UTF8.GetBytes(text), purpose);
    public string OpenText(byte[] data, string purpose) => Encoding.UTF8.GetString(Open(data, purpose));
    public string Fingerprint(string value, string purpose) =>
        Convert.ToHexString(HMACSHA256.HashData(Key(), Encoding.UTF8.GetBytes(purpose + ":" + value)));
}

public sealed class CvStorage(IConfiguration config, SecretBox box, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
{
    public bool IsConfigured => box.IsConfigured && Path.IsPathFullyQualified(config["Storage:CvRoot"] ?? "");
    private string FilePath(Guid id)
    {
        if (!IsConfigured) throw new InvalidOperationException("Özel CV depolaması yapılandırılmadı.");
        var root = Path.GetFullPath(config["Storage:CvRoot"]!);
        var web = string.IsNullOrWhiteSpace(env.WebRootPath) ? null : Path.GetFullPath(env.WebRootPath);
        if (web is not null && (string.Equals(root, web, StringComparison.OrdinalIgnoreCase)
            || root.StartsWith(web.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("CV deposu web kökünde olamaz.");
        return Path.Combine(root, id.ToString("N") + ".bin");
    }
    public async Task Save(Guid user, Guid id, byte[] data, CancellationToken ct)
    {
        var path = FilePath(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var cipher = box.Seal(data, $"cv:{user}:{id}");
        var created = false;
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
            created = true;
            await file.WriteAsync(cipher, ct);
        }
        catch
        {
            if (created) File.Delete(path);
            throw;
        }
    }
    public async Task<byte[]> Read(Guid user, Guid id, CancellationToken ct) =>
        box.Open(await File.ReadAllBytesAsync(FilePath(id), ct), $"cv:{user}:{id}");
    public void Delete(Guid id) => File.Delete(FilePath(id));
}

public interface ICvScanner
{
    bool IsConfigured { get; }
    Task<bool> IsCleanAsync(byte[] data, CancellationToken ct);
}
public sealed class ClamAvScanner(IConfiguration config) : ICvScanner
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["ClamAv:Host"]);
    public async Task<bool> IsCleanAsync(byte[] data, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Dosya tarayıcısı yapılandırılmadı.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var client = new TcpClient();
        await client.ConnectAsync(config["ClamAv:Host"]!, int.TryParse(config["ClamAv:Port"], out var port) ? port : 3310, timeout.Token);
        await using var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes("zINSTREAM\0"), timeout.Token);
        var length = new byte[4];
        for (var i = 0; i < data.Length; i += 8192)
        {
            var count = Math.Min(8192, data.Length - i);
            BinaryPrimitives.WriteInt32BigEndian(length, count);
            await stream.WriteAsync(length, timeout.Token);
            await stream.WriteAsync(data.AsMemory(i, count), timeout.Token);
        }
        Array.Clear(length);
        await stream.WriteAsync(length, timeout.Token);
        using var result = new MemoryStream();
        var buffer = new byte[256];
        while (result.Length < 4096)
        {
            var read = await stream.ReadAsync(buffer, timeout.Token);
            if (read == 0) break;
            var end = Array.IndexOf(buffer, (byte)0, 0, read);
            result.Write(buffer, 0, end < 0 ? read : end);
            if (end >= 0) return Encoding.ASCII.GetString(result.ToArray()).EndsWith(": OK", StringComparison.Ordinal);
        }
        return false;
    }
}

public static class CvTextExtractor
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public static bool HasSignature(byte[] bytes, string format) => format switch
    {
        "pdf" => bytes.Length >= 5 && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
        "docx" => bytes.Length >= 4 && bytes.AsSpan(0, 4).SequenceEqual(new byte[] { 0x50, 0x4b, 0x03, 0x04 }),
        _ => false
    };
    public static string Extract(byte[] data, string format)
    {
        if (data.Length > MaxBytes || !HasSignature(data, format)) throw new ArgumentException("Dosya biçimi geçersiz.");
        var text = new StringBuilder();
        if (format == "pdf")
        {
            using var pdf = PdfDocument.Open(data);
            if (pdf.NumberOfPages > 100) throw new ArgumentException("PDF en fazla 100 sayfa olabilir.");
            foreach (var page in pdf.GetPages())
            {
                if (text.Length + page.Text.Length > 50000) throw new ArgumentException("CV metni çok uzun.");
                text.AppendLine(page.Text);
            }
        }
        else
        {
            using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
            if (archive.Entries.Count > 1000 || archive.Entries.Sum(e => e.Length) > 20 * 1024 * 1024
                || archive.Entries.Any(e => e.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                    || e.Length > Math.Max(1, e.CompressedLength) * 100))
                throw new ArgumentException("DOCX arşiv sınırları aşıldı.");
            var entry = archive.GetEntry("word/document.xml");
            if (entry is null || archive.GetEntry("[Content_Types].xml") is null) throw new ArgumentException("DOCX yapısı geçersiz.");
            using var xml = XmlReader.Create(entry.Open(), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_000_000 });
            var inText = false;
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "t"
                    && xml.NamespaceURI == "http://schemas.openxmlformats.org/wordprocessingml/2006/main")
                    inText = !xml.IsEmptyElement;
                if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "t") inText = false;
                if (xml.NodeType == XmlNodeType.Text && inText)
                    text.Append(xml.Value);
                if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "p") text.AppendLine();
                if (text.Length > 50000) throw new ArgumentException("CV metni çok uzun.");
            }
        }
        if (string.IsNullOrWhiteSpace(text.ToString())) throw new ArgumentException("Metin bulunamadı. Taranmış CV için OCR gerekir.");
        return text.ToString().Trim();
    }
}
