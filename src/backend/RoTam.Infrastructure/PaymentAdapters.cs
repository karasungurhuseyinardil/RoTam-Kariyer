using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RoTam.Application;

namespace RoTam.Infrastructure;

public sealed class PaymentProviderException(string message) : Exception(message);

/// <summary>
/// Türkiye pazarı için iyzico ödeme ve abonelik adaptörü.
/// Gerekli kimlik bilgileri yapılandırılmadığında dış çağrı yapmaz ve 503 döndürülmesini sağlar.
/// </summary>
public sealed class IyzicoPaymentProvider(HttpClient client, IConfiguration config) : IPaymentProvider
{
    public string Code => "iyzico";
    public string DisplayName => "iyzico";

    private string BaseUrl => (config["Payments:Iyzico:BaseUrl"] ?? "https://api.iyzipay.com").TrimEnd('/');
    private string ApiKey => config["Payments:Iyzico:ApiKey"] ?? "";
    private string SecretKey => config["Payments:Iyzico:SecretKey"] ?? "";
    private string WebhookSecret => config["Payments:Iyzico:WebhookSecret"] ?? "";

    public bool IsConfigured =>
        config.GetValue("Payments:Iyzico:Enabled", false)
        && !string.IsNullOrWhiteSpace(ApiKey)
        && !string.IsNullOrWhiteSpace(SecretKey)
        && !string.IsNullOrWhiteSpace(WebhookSecret)
        && Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps;

    public async Task<CheckoutSession> CreateCheckoutAsync(
        Guid userId, string email, Guid paymentId, decimal amount, string currency,
        string period, string planCode, string returnUrl, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Ödeme sağlayıcısı yapılandırılmadı.");
        var payload = new
        {
            locale = "tr",
            conversationId = paymentId.ToString("N"),
            price = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            paidPrice = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            currency = currency.ToUpperInvariant(),
            basketId = $"{planCode}-{period}-{paymentId:N}",
            callbackUrl = returnUrl,
            buyer = new { id = userId.ToString("N"), email }
        };
        var json = JsonSerializer.Serialize(payload);
        var path = "/payment/iyzipos/checkoutform/initialize/auth/ecom";
        var rnd = Guid.NewGuid().ToString("N");
        var signature = SignRequest(rnd, path, json);
        using var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path);
        req.Headers.Add("Authorization", $"IYZWSv2 {signature}");
        req.Headers.Add("x-iyzi-rnd", rnd);
        req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new PaymentProviderException("Ödeme oturumu başlatılamadı.");
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
        var root = doc.RootElement;
        if (!root.TryGetProperty("status", out var st) || st.GetString() != "success"
            || !root.TryGetProperty("token", out var tok)
            || !root.TryGetProperty("paymentPageUrl", out var url))
            throw new PaymentProviderException("Ödeme sağlayıcısı geçersiz yanıt döndürdü.");
        return new CheckoutSession(Code, tok.GetString()!, url.GetString());
    }

    public bool VerifyWebhookSignature(byte[] body, IReadOnlyDictionary<string, string> headers)
    {
        if (!IsConfigured) return false;
        var sigHeader = headers.FirstOrDefault(h => h.Key.Equals("X-IYZ-SIGNATURE-V3", StringComparison.OrdinalIgnoreCase)).Value;
        if (string.IsNullOrWhiteSpace(sigHeader)) return false;
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(WebhookSecret));
        var computed = hmac.ComputeHash(body);
        try
        {
            var supplied = Convert.FromHexString(sigHeader.Trim());
            return CryptographicOperations.FixedTimeEquals(computed, supplied);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public VerifiedPaymentEvent ParseWebhook(byte[] body)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var eventId = root.GetProperty("iyziEventId").GetString()
            ?? throw new JsonException("iyziEventId missing");
        var paymentId = root.GetProperty("paymentConversationId").GetString()
            ?? root.GetProperty("token").GetString()
            ?? throw new JsonException("payment reference missing");
        var eventType = root.GetProperty("iyziEventType").GetString() ?? "";
        var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
        var amount = root.TryGetProperty("paidPrice", out var p) && p.TryGetDecimal(out var dec) ? dec : 0m;
        var currency = root.TryGetProperty("currency", out var c) ? c.GetString() ?? "TRY" : "TRY";
        var subId = root.TryGetProperty("subscriptionReferenceCode", out var sub) ? sub.GetString() : null;
        var kind = (eventType.ToUpperInvariant(), status.ToUpperInvariant()) switch
        {
            ("SUBSCRIPTION_ORDER_SUCCESS", _) or (_, "SUCCESS") when eventType.Contains("RENEW", StringComparison.OrdinalIgnoreCase)
                => PaymentWebhookKind.Renewed,
            (_, "SUCCESS") => PaymentWebhookKind.Succeeded,
            ("SUBSCRIPTION_CANCELLED", _) => PaymentWebhookKind.Cancelled,
            ("PAYMENT_REFUNDED", _) or (_, "REFUNDED") => PaymentWebhookKind.Refunded,
            _ => PaymentWebhookKind.Failed
        };
        return new VerifiedPaymentEvent(Code, eventId, paymentId, subId, kind, amount, currency, DateTime.UtcNow,
            kind == PaymentWebhookKind.Failed ? "Sağlayıcı ödemeyi onaylamadı." : null);
    }

    private string SignRequest(string rnd, string path, string body)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SecretKey));
        var data = Encoding.UTF8.GetBytes(rnd + path + body);
        var sig = Convert.ToHexString(hmac.ComputeHash(data)).ToLowerInvariant();
        var raw = $"apiKey:{ApiKey}&randomKey:{rnd}&signature:{sig}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }
}

public sealed class AppleAppStoreValidator(IConfiguration config) : IStoreReceiptValidator
{
    public string Platform => "ios";
    public bool IsConfigured =>
        config.GetValue("StoreBilling:Apple:Enabled", false)
        && !string.IsNullOrWhiteSpace(config["StoreBilling:Apple:KeyId"])
        && !string.IsNullOrWhiteSpace(config["StoreBilling:Apple:IssuerId"])
        && !string.IsNullOrWhiteSpace(config["StoreBilling:Apple:PrivateKey"]);

    public Task<VerifiedPaymentEvent> VerifyAsync(StoreReceiptInput input, CancellationToken ct) =>
        !IsConfigured
            ? throw new InvalidOperationException("Apple App Store doğrulaması yapılandırılmadı.")
            : throw new NotSupportedException("Apple App Store Server API JWS doğrulama kimlikleri canlı ortamda etkinleştirilmelidir.");
}

public sealed class GooglePlayValidator(IConfiguration config) : IStoreReceiptValidator
{
    public string Platform => "android";
    public bool IsConfigured =>
        config.GetValue("StoreBilling:Google:Enabled", false)
        && !string.IsNullOrWhiteSpace(config["StoreBilling:Google:PackageName"])
        && !string.IsNullOrWhiteSpace(config["StoreBilling:Google:ServiceAccountJson"]);

    public Task<VerifiedPaymentEvent> VerifyAsync(StoreReceiptInput input, CancellationToken ct) =>
        !IsConfigured
            ? throw new InvalidOperationException("Google Play Billing doğrulaması yapılandırılmadı.")
            : throw new NotSupportedException("Google Play Developer API servis hesabı canlı ortamda etkinleştirilmelidir.");
}
