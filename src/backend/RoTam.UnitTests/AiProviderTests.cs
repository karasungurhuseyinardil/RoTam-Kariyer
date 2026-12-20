using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class AiProviderTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, string> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(respond(request), Encoding.UTF8, "application/json") });
    }
    private static IConfiguration Config(bool enabled) => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["Ai:Enabled"] = enabled.ToString(), ["Ai:ApiKey"] = "test",
            ["Ai:Model"] = "test-model", ["Ai:EmbeddingModel"] = "test-embedding" }).Build();

    [Fact]
    public async Task StructuredDraftIsValidated()
    {
        var handler = new StubHandler(request =>
        {
            Assert.EndsWith("/responses", request.RequestUri!.AbsolutePath);
            return """{"status":"completed","output":[{"content":[{"type":"output_text","text":"{\"summary\":\"Yazılımcı\",\"skills\":[\"SQL\"],\"experienceMonths\":12,\"education\":\"\",\"goals\":[]}"}]}]}""";
        });
        using var client = new HttpClient(handler);
        var provider = new OpenAiProvider(client, Config(true));
        var draft = await provider.AnalyzeAsync("SQL deneyimi 12 ay", CancellationToken.None);
        Assert.Equal(12, draft.ExperienceMonths);
        Assert.Equal(["SQL"], draft.Skills);
    }

    [Fact]
    public async Task EmbeddingsAreOrderedAndValidated()
    {
        using var client = new HttpClient(new StubHandler(_ =>
            """{"data":[{"index":1,"embedding":[0,1]},{"index":0,"embedding":[1,0]}]}"""));
        var vectors = await new OpenAiProvider(client, Config(true)).EmbedAsync(["a", "b"], CancellationToken.None);
        Assert.Equal([1f, 0f], vectors[0]);
        Assert.Equal([0f, 1f], vectors[1]);
    }

    [Fact]
    public async Task InvalidProviderResponseIsRejected()
    {
        using var client = new HttpClient(new StubHandler(_ => """{"status":42,"output":[]}"""));
        var provider = new OpenAiProvider(client, Config(true));
        await Assert.ThrowsAsync<AiProviderException>(() => provider.ReplyAsync([], CancellationToken.None));
        Assert.False(new OpenAiProvider(client, Config(false)).IsConfigured);
    }
}
