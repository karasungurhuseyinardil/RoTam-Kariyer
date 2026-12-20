using System.Security.Cryptography;
using System.Text;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class WhatsAppTests
{
    [Fact]
    public void SignatureMustMatchExactBodyAndSecret()
    {
        var body = Encoding.UTF8.GetBytes("örnek");
        var signature = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("secret"), body)).ToLowerInvariant();
        Assert.True(WhatsAppProtocol.ValidSignature(body, signature, "secret"));
        Assert.False(WhatsAppProtocol.ValidSignature(body, signature, "other"));
        Assert.False(WhatsAppProtocol.ValidSignature([1, 2], signature, "secret"));
        Assert.False(WhatsAppProtocol.ValidSignature(body, "sha256=" + new string('z', 64), "secret"));
        Assert.False(WhatsAppProtocol.ValidSignature(body, null, "secret"));
    }
    [Fact]
    public void OnlyTextForConfiguredBusinessNumberIsAccepted()
    {
        var body = Encoding.UTF8.GetBytes("""
            {"entry":[{"changes":[{"value":{"metadata":{"phone_number_id":"123"},"messages":[
            {"id":"m1","from":"905551234567","timestamp":"1800000000","type":"text","text":{"body":"Merhaba"}},
            {"id":"m2","from":"905551234567","timestamp":"1800000000","type":"image"},
            {"id":"m3","from":"bad","timestamp":"1800000000","type":"text","text":{"body":"Merhaba"}}]}}]}]}
            """);
        var messages = WhatsAppProtocol.Parse(body, "123");
        Assert.Single(messages);
        Assert.Equal("m1", messages[0].Id);
        Assert.Empty(WhatsAppProtocol.Parse(body, "456"));
    }
    [Fact]
    public void FreeTextRequiresRecentInboundMessage()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(WhatsAppProtocol.InWindow(now.AddHours(-23), now));
        Assert.False(WhatsAppProtocol.InWindow(now.AddHours(-24), now));
        Assert.False(WhatsAppProtocol.InWindow(now.AddMinutes(6), now));
    }
}
