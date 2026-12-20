using Npgsql;

namespace RoTam.Infrastructure;

public static class ConnectionStringHelper
{
    public static string NormalizePostgres(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        var uri = new Uri(trimmed);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            SslMode = SslMode.Require
        };
        // URI sorgu parametreleri (ör. ?sslmode=require&Maximum%20Pool%20Size=10) Npgsql anahtarlarına aktarılır.
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var name = Uri.UnescapeDataString(parts[0].Replace('+', ' '));
            var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : "";
            if (string.Equals(name, "sslmode", StringComparison.OrdinalIgnoreCase)) name = "SSL Mode";
            try { builder[name] = value; }
            catch (ArgumentException) { /* Npgsql'in tanımadığı parametreler (ör. pgbouncer) yok sayılır. */ }
        }
        // Supabase transaction pooler (6543) sunucu tarafı hazırlanmış ifadeleri desteklemez.
        if (builder.Port == 6543 && uri.Host.EndsWith(".pooler.supabase.com", StringComparison.OrdinalIgnoreCase))
        {
            builder.NoResetOnClose = true;
            builder.MaxAutoPrepare = 0;
        }
        return builder.ConnectionString;
    }
}
