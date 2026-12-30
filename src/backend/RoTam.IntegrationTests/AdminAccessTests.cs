using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace RoTam.IntegrationTests;

[Collection("db")]
public sealed class AdminAccessTests(TestApp app)
{
    /// <summary>Uçlar uygulamadan okunur; sonradan eklenen yönetici ucu da kendiliğinden denenir.</summary>
    [DbFact]
    public async Task Every_admin_endpoint_rejects_visitors_and_members()
    {
        var visitor = app.CreateClient();
        var (_, free) = await app.User();
        var (_, premium) = await app.User(TestApp.Premium);
        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/v1/admin", StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(m => (Method: m, Route: e.RoutePattern.RawText!)))
            .ToList();
        Assert.True(endpoints.Count > 40, $"Yalnızca {endpoints.Count} yönetici ucu bulundu.");
        var open = new List<string>();
        foreach (var (method, route) in endpoints)
        {
            var path = "/" + Regex.Replace(route, @"\{[^}]*\}", m => m.Value.Contains(":int") ? "1" : Guid.NewGuid().ToString()).TrimStart('/');
            foreach (var (client, expected) in new[] { (visitor, HttpStatusCode.Unauthorized), (free, HttpStatusCode.Forbidden), (premium, HttpStatusCode.Forbidden) })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                if (method is not ("GET" or "DELETE")) request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                var status = (await client.SendAsync(request)).StatusCode;
                if (status != expected) open.Add($"{method} {path}: {(int)status}, beklenen {(int)expected}");
            }
        }
        Assert.True(open.Count == 0, string.Join("\n", open));
    }
}
