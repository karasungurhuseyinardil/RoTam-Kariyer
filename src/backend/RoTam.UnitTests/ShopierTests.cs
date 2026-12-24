using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RoTam.Application;
using RoTam.Domain;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class ShopierTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private sealed class StubHandler(HttpStatusCode status, string json) : HttpMessageHandler
    {
        public string? Body; public HttpRequestMessage? Request;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request; Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(json) };
        }
    }

    private static ShopierPaymentProvider Provider(HttpMessageHandler handler, string? token = "test-token") =>
        new(new HttpClient(handler), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Payments:Shopier:AccessToken"] = token, ["Client:BaseUrl"] = "https://site.example"
        }).Build());

    private static IReadOnlyList<VerifiedPaymentEvent> Events(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ShopierPaymentProvider.ToEvents(doc.RootElement);
    }

    [Fact]
    public async Task CheckoutCreatesSingleStockDigitalProduct()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"id":"696547"}""");
        var session = await Provider(handler).CreateCheckoutAsync(Guid.NewGuid(), "uye@example.com", Guid.NewGuid(), 149m, "try", "monthly", "professional", "", default);

        Assert.Equal(("696547", "https://www.shopier.com/696547"), (session.ExternalPaymentId, session.RedirectUrl));
        Assert.Equal("Bearer test-token", handler.Request!.Headers.Authorization!.ToString());
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("digital", body.RootElement.GetProperty("type").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("stockQuantity").GetInt32());
        Assert.Equal("149.00", body.RootElement.GetProperty("priceData").GetProperty("price").GetString());
        Assert.DoesNotContain("uye@example.com", handler.Body);
    }

    [Fact]
    public async Task RejectedCheckoutAndMissingTokenAreReported()
    {
        Assert.False(Provider(new StubHandler(HttpStatusCode.OK, "{}"), "").IsConfigured);
        await Assert.ThrowsAsync<PaymentProviderException>(() => Provider(new StubHandler(HttpStatusCode.Unauthorized, "{}"))
            .CreateCheckoutAsync(Guid.NewGuid(), "a@b.c", Guid.NewGuid(), 1m, "TRY", "monthly", "starter", "", default));
    }

    [Fact]
    public void MapsPaidRefundedAndUnpaidOrders()
    {
        const string line = "\"currency\":\"TRY\",\"lineItems\":[{\"productId\":\"696547\",\"price\":\"149.00\"}]";
        var paid = Assert.Single(Events("{\"id\":\"9\",\"paymentStatus\":\"paid\"," + line + "}"));
        Assert.Equal((PaymentWebhookKind.Succeeded, "696547", 149m, false), (paid.Kind, paid.ExternalPaymentId, paid.Amount, paid.Recurring));
        Assert.Equal([PaymentWebhookKind.Succeeded, PaymentWebhookKind.Refunded],
            Events("{\"id\":\"9\",\"paymentStatus\":\"paid\",\"refunds\":[{\"type\":\"full\",\"status\":\"succeeded\"}]," + line + "}").Select(e => e.Kind));
        Assert.Single(Events("{\"id\":\"9\",\"paymentStatus\":\"paid\",\"refunds\":[{\"type\":\"full\",\"status\":\"pending\"}]," + line + "}"));
        Assert.Empty(Events("{\"id\":\"9\",\"paymentStatus\":\"unpaid\"," + line + "}"));
    }

    [Theory]
    [InlineData("""{"id":"123"}""", "123")]
    [InlineData("""{"id":"5","orderId":"123"}""", "123")]
    [InlineData("""{"id":"../webhooks"}""", null)]
    [InlineData("""[]""", null)]
    [InlineData("bozuk", null)]
    public void ReadsOnlySafeOrderIds(string body, string? expected) =>
        Assert.Equal(expected, ShopierPaymentProvider.OrderIdFrom(Encoding.UTF8.GetBytes(body)));

    [Fact]
    public void ManualRenewalExtendsRemainingDaysAndUsesCheckoutAmount()
    {
        var price = new PlanPrice { Period = "monthly", Amount = 199m, Currency = "TRY" };
        var payment = new Payment { Amount = 149m, Currency = "TRY" };
        var sub = new Subscription { Status = SubscriptionStatus.Pending, StartDate = Now, EndDate = Now };
        var ev = new VerifiedPaymentEvent("shopier", "order:9:1", "1", null, PaymentWebhookKind.Succeeded, 149m, "TRY", Now, Recurring: false);
        SubscriptionLifecycle.ApplyPaymentEvent(sub, payment, price, ev, Now, Now.AddDays(10));

        Assert.Equal((Now, Now.AddDays(10).AddMonths(1), false), (sub.StartDate, sub.EndDate, sub.AutoRenew));
        Assert.True(sub.HasAccess(Now));
    }
}
