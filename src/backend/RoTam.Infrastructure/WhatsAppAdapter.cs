using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace RoTam.Infrastructure;

public sealed record IncomingWhatsApp(string Id, string Phone, string Text, DateTime ReceivedAt);

public static class WhatsAppProtocol
{
    public static bool ValidPhone(string? phone) => phone is not null && Regex.IsMatch(phone, @"\A[0-9]{8,15}\z");
    public static bool ValidNumberId(string? id) => id is not null && Regex.IsMatch(id, @"\A[0-9]{1,30}\z");
    public static bool InWindow(DateTime received, DateTime now) => received <= now.AddMinutes(5) && received > now.AddHours(-24);
    public static bool ValidSignature(byte[] body, string? signature, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || signature is null || !signature.StartsWith("sha256=", StringComparison.Ordinal)
            || signature.Length != 71) return false;
        try
        {
            var supplied = Convert.FromHexString(signature[7..]);
            return CryptographicOperations.FixedTimeEquals(supplied, HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));
        }
        catch (FormatException) { return false; }
    }
    private static string? StringProperty(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static IEnumerable<JsonElement> ArrayProperty(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().ToArray() : [];
    public static IReadOnlyList<IncomingWhatsApp> Parse(byte[] body, string phoneNumberId)
    {
        using var doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
        var result = new List<IncomingWhatsApp>();
        foreach (var entry in ArrayProperty(doc.RootElement, "entry"))
        foreach (var change in ArrayProperty(entry, "changes"))
        {
            if (change.ValueKind != JsonValueKind.Object || !change.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("metadata", out var metadata)
                || StringProperty(metadata, "phone_number_id") != phoneNumberId) continue;
            foreach (var message in ArrayProperty(value, "messages"))
            {
                var id = StringProperty(message, "id");
                var phone = StringProperty(message, "from");
                var stamp = StringProperty(message, "timestamp");
                if (StringProperty(message, "type") != "text" || message.ValueKind != JsonValueKind.Object
                    || !message.TryGetProperty("text", out var text)) continue;
                var content = StringProperty(text, "body");
                if (string.IsNullOrWhiteSpace(id) || id.Length > 250 || !ValidPhone(phone)
                    || string.IsNullOrWhiteSpace(content) || content.Length > 2000 || !long.TryParse(stamp, out var seconds)
                    || seconds is < 946684800 or > 4102444800) continue;
                result.Add(new(id, phone!, content.Trim(), DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime));
            }
        }
        return result;
    }
}

public interface IWhatsAppSender
{
    bool IsConfigured { get; }
    Task Send(string phone, string text, CancellationToken ct);
}
public sealed class MetaWhatsAppSender(HttpClient client, IConfiguration config) : IWhatsAppSender
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["WhatsApp:AccessToken"])
        && !string.IsNullOrWhiteSpace(config["WhatsApp:AppSecret"]) && !string.IsNullOrWhiteSpace(config["WhatsApp:VerifyToken"])
        && WhatsAppProtocol.ValidNumberId(config["WhatsApp:PhoneNumberId"])
        && Regex.IsMatch(config["WhatsApp:GraphVersion"] ?? "", @"\Av[0-9]{1,2}\.[0-9]{1,2}\z");
    public async Task Send(string phone, string text, CancellationToken ct)
    {
        if (!IsConfigured || !WhatsAppProtocol.ValidPhone(phone) || string.IsNullOrWhiteSpace(text) || text.Length > 4000)
            throw new InvalidOperationException("WhatsApp gönderimi yapılandırılmadı veya geçersiz.");
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://graph.facebook.com/{config["WhatsApp:GraphVersion"]}/{config["WhatsApp:PhoneNumberId"]}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config["WhatsApp:AccessToken"]);
        request.Content = JsonContent.Create(new { messaging_product = "whatsapp", to = phone, type = "text", text = new { body = text } });
        using var response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException("WhatsApp gönderimi başarısız.", null, response.StatusCode);
    }
}
