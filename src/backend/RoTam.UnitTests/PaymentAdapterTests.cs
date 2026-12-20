using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using RoTam.Application;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class PaymentAdapterTests
{
    private static IConfiguration Config(bool enabled) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Payments:Iyzico:Enabled"] = enabled ? "true" : "false",
            ["Payments:Iyzico:BaseUrl"] = "https://sandbox-api.iyzipay.com",
            ["Payments:Iyzico:ApiKey"] = "sandbox-key",
            ["Payments:Iyzico:SecretKey"] = "sandbox-secret",
            ["Payments:Iyzico:WebhookSecret"] = "webhook-secret-123"
        }).Build();

    [Fact]
    public void UnconfiguredProviderDoesNotVerifyWebhooks()
    {
        var provider = new IyzicoPaymentProvider(new HttpClient(), Config(false));
        Assert.False(provider.IsConfigured);
        Assert.False(provider.VerifyWebhookSignature("{\"iyziEventId\":\"1\"}"u8.ToArray(), new Dictionary<string, string>()));
    }

    [Fact]
    public void ConfiguredIyzicoVerifiesValidHmacAndParsesWebhook()
    {
        var provider = new IyzicoPaymentProvider(new HttpClient(), Config(true));
        Assert.True(provider.IsConfigured);
        var json = """
        {
          "iyziEventId": "evt-900",
          "paymentConversationId": "pay-42",
          "iyziEventType": "PAYMENT_API",
          "status": "SUCCESS",
          "paidPrice": 299.50,
          "currency": "TRY",
          "subscriptionReferenceCode": "sub-77"
        }
        """;
        var bytes = Encoding.UTF8.GetBytes(json);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("webhook-secret-123"));
        var sig = Convert.ToHexString(hmac.ComputeHash(bytes)).ToLowerInvariant();

        Assert.True(provider.VerifyWebhookSignature(bytes, new Dictionary<string, string> { ["X-IYZ-SIGNATURE-V3"] = sig }));
        Assert.False(provider.VerifyWebhookSignature(bytes, new Dictionary<string, string> { ["X-IYZ-SIGNATURE-V3"] = "deadbeef" }));

        var parsed = provider.ParseWebhook(bytes);
        Assert.Equal("evt-900", parsed.ExternalEventId);
        Assert.Equal("pay-42", parsed.ExternalPaymentId);
        Assert.Equal("sub-77", parsed.ExternalSubscriptionId);
        Assert.Equal(PaymentWebhookKind.Succeeded, parsed.Kind);
        Assert.Equal(299.50m, parsed.Amount);
        Assert.Equal("TRY", parsed.Currency);
    }
}
