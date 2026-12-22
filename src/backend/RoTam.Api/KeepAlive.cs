/// <summary>
/// Render ücretsiz planı 15 dakika dış istek almayan servisi uyutur. Servis kendi genel adresine düzenli istek atarak uyanık kalır.
/// Uyku yine de olursa .github/workflows/keep-alive.yml dışarıdan uyandırır.
/// </summary>
public sealed class KeepAliveService(IHttpClientFactory http, IConfiguration config, ILogger<KeepAliveService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var baseUrl = config["KeepAlive:Url"] ?? config["RENDER_EXTERNAL_URL"];
        if (!config.GetValue("KeepAlive:Enabled", true) || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var root)) return;
        var target = new Uri(root, "/health/live");
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { using var response = await http.CreateClient("keep-alive").GetAsync(target, stoppingToken); }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { log.LogWarning(ex, "Uyanık tutma isteği başarısız."); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
