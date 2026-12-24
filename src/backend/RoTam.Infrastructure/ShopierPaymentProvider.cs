using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using RoTam.Application;

namespace RoTam.Infrastructure;

/// <summary>
/// Shopier ödeme adaptörü. Her ödeme için tek stoklu bir dijital ürün açar; ürün kimliği ödemenin dış kimliğidir.
/// Bildirim gövdesine güvenilmez: sipariş her zaman erişim anahtarıyla Shopier API'sinden yeniden okunur.
/// Payments:Shopier:AccessToken (Shopier > Hesabım > Kişisel Erişim Anahtarı) girilene kadar kapalıdır.
/// </summary>
public sealed partial class ShopierPaymentProvider(HttpClient client, IConfiguration config) : IPaymentProvider
{
    public const string ProviderCode = "shopier";
    private static readonly string[] WebhookEvents = ["order.created", "refund.updated"];

    public string Code => ProviderCode;
    public string DisplayName => "Shopier";
    private string BaseUrl => (config["Payments:Shopier:BaseUrl"] ?? "https://api.shopier.com/v1").TrimEnd('/');
    private string Token => config["Payments:Shopier:AccessToken"]?.Trim() ?? "";
    private string ImageUrl => config["Payments:Shopier:ImageUrl"] ?? (config["Client:BaseUrl"]?.TrimEnd('/') + "/rotam-uyelik.png");
    public bool IsConfigured => Token.Length > 0;

    [GeneratedRegex("^[0-9A-Za-z_-]{1,60}$")]
    private static partial Regex IdPattern();

    public static string ProductUrl(string productId) => "https://www.shopier.com/" + productId;

    public async Task<CheckoutSession> CreateCheckoutAsync(
        Guid userId, string email, Guid paymentId, decimal amount, string currency,
        string period, string planCode, string returnUrl, CancellationToken ct)
    {
        var plan = planCode switch { "starter" => "Başlangıç", "professional" => "Profesyonel", "premium" => "Premium", _ => planCode };
        var length = period switch { "yearly" => "1 yıl", "one_time" => "30 gün", _ => "1 ay" };
        var product = new
        {
            title = $"RoTam Kariyer {plan} üyelik ({length})",
            description = $"RoTam Kariyer {plan} üyeliği, {length}. Kargo yoktur. Ödemeden sonra üyelik hesabında birkaç dakika içinde açılır. "
                + $"Otomatik yenilenmez. Sipariş no: {paymentId:N}",
            type = "digital",
            media = new[] { new { type = "image", url = ImageUrl, placement = 1 } },
            priceData = new { currency = currency.ToUpperInvariant(), price = amount.ToString("0.00", CultureInfo.InvariantCulture) },
            stockQuantity = 1,
            shippingPayer = "sellerPays",
            customListing = true
        };
        using var doc = await Send(HttpMethod.Post, "/products", product, ct)
            ?? throw new PaymentProviderException("Ödeme sayfası açılamadı.");
        var id = Text(doc.RootElement, "id");
        if (id is null || !IdPattern().IsMatch(id)) throw new PaymentProviderException("Ödeme sağlayıcısı geçersiz yanıt döndürdü.");
        return new CheckoutSession(Code, id, ProductUrl(id));
    }

    /// <summary>Ürünü satıştan kaldırır; ürün zaten yoksa da başarılı sayılır.</summary>
    public async Task DeleteProductAsync(string productId, CancellationToken ct)
    {
        using var _ = await Send(HttpMethod.Delete, "/products/" + Uri.EscapeDataString(productId), null, ct);
    }

    /// <summary>Bildirimin işaret ettiği siparişi Shopier'den okur; sipariş yoksa boş döner.</summary>
    public async Task<IReadOnlyList<VerifiedPaymentEvent>> ReadOrderAsync(string orderId, CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/orders/" + Uri.EscapeDataString(orderId), null, ct);
        return doc is null ? [] : ToEvents(doc.RootElement);
    }

    public async Task<IReadOnlyList<VerifiedPaymentEvent>> ReadOrdersSinceAsync(DateTime sinceUtc, CancellationToken ct)
    {
        const int size = 50;
        var since = Uri.EscapeDataString(sinceUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'", CultureInfo.InvariantCulture));
        var events = new List<VerifiedPaymentEvent>();
        for (var page = 1; page <= 20; page++)
        {
            using var doc = await Send(HttpMethod.Get, $"/orders?dateStart={since}&limit={size}&page={page}", null, ct);
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Array) break;
            foreach (var order in doc.RootElement.EnumerateArray()) events.AddRange(ToEvents(order));
            if (doc.RootElement.GetArrayLength() < size) break;
        }
        return events;
    }

    /// <summary>Eksik bildirim aboneliklerini açar.</summary>
    public async Task EnsureWebhooksAsync(string notificationUrl, CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/webhooks?limit=50", null, ct);
        var existing = doc is null || doc.RootElement.ValueKind != JsonValueKind.Array ? []
            : doc.RootElement.EnumerateArray().Where(w => Text(w, "url") == notificationUrl).Select(w => Text(w, "event")).ToHashSet();
        foreach (var name in WebhookEvents.Where(e => !existing.Contains(e)))
        {
            using var _ = await Send(HttpMethod.Post, "/webhooks", new { @event = name, url = notificationUrl }, ct);
        }
    }

    /// <summary>Sipariş bildirimi siparişi, iade bildirimi iadeyi taşır; ikisinden de sipariş kimliğini çıkarır.</summary>
    public static string? OrderIdFrom(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var id = Text(doc.RootElement, "orderId") ?? Text(doc.RootElement, "id");
            return id is not null && IdPattern().IsMatch(id) ? id : null;
        }
        catch (JsonException) { return null; }
    }

    public static IReadOnlyList<VerifiedPaymentEvent> ToEvents(JsonElement order)
    {
        var orderId = Text(order, "id");
        if (orderId is null || Text(order, "paymentStatus") != "paid" || !order.TryGetProperty("lineItems", out var items)
            || items.ValueKind != JsonValueKind.Array) return [];
        var currency = Text(order, "currency") ?? "";
        var refunded = order.TryGetProperty("refunds", out var refunds) && refunds.ValueKind == JsonValueKind.Array
            && refunds.EnumerateArray().Any(r => Text(r, "type") == "full" && Text(r, "status") == "succeeded");
        var events = new List<VerifiedPaymentEvent>();
        foreach (var item in items.EnumerateArray())
        {
            if (Text(item, "productId") is not { } product
                || !decimal.TryParse(Text(item, "price"), NumberStyles.Number, CultureInfo.InvariantCulture, out var price)) continue;
            VerifiedPaymentEvent Event(string prefix, PaymentWebhookKind kind) => new(ProviderCode, $"{prefix}:{orderId}:{product}", product,
                null, kind, price, currency, DateTime.UtcNow, Recurring: false);
            events.Add(Event("order", PaymentWebhookKind.Succeeded));
            if (refunded) events.Add(Event("refund", PaymentWebhookKind.Refunded));
        }
        return events;
    }

    // Genel imzalı bildirim yolu Shopier için kullanılmaz; /webhooks/payments/shopier siparişi API'den doğrular.
    public bool VerifyWebhookSignature(byte[] body, IReadOnlyDictionary<string, string> headers) => false;
    public VerifiedPaymentEvent ParseWebhook(byte[] body) => throw new NotSupportedException();

    private static string? Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        } : null;

    private async Task<JsonDocument?> Send(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Shopier yapılandırılmadı.");
        using var request = new HttpRequestMessage(method, BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        request.Headers.Accept.ParseAdd("application/json");
        if (body is not null) request.Content = JsonContent.Create(body);
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode)
                throw new PaymentProviderException($"Shopier isteği kabul etmedi ({(int)response.StatusCode}).");
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length == 0 ? null : JsonDocument.Parse(bytes);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new PaymentProviderException("Shopier'e şu anda ulaşılamıyor.");
        }
    }
}
