using RoTam.Infrastructure;

namespace RoTam.UnitTests;

public sealed class ConnectionStringTests
{
    [Fact]
    public void NormalizesPostgresUriWithSslRequire()
    {
        var uri = "postgresql://postgres.abcd:s3cr%40t@aws-0-eu-central-1.pooler.supabase.com:5432/postgres";
        var normalized = ConnectionStringHelper.NormalizePostgres(uri);

        Assert.Contains("Host=aws-0-eu-central-1.pooler.supabase.com", normalized);
        Assert.Contains("Port=5432", normalized);
        Assert.Contains("Database=postgres", normalized);
        Assert.Contains("Username=postgres.abcd", normalized);
        Assert.Contains("Password=s3cr@t", normalized);
        Assert.Contains("SSL Mode=Require", normalized);
    }

    [Fact]
    public void AppliesQueryParametersAndIgnoresUnknownOnes()
    {
        var uri = "postgresql://postgres.abcd:pw@aws-0-eu-central-1.pooler.supabase.com:6543/postgres?Maximum%20Pool%20Size=8&pgbouncer=true";
        var normalized = ConnectionStringHelper.NormalizePostgres(uri);

        Assert.Contains("Maximum Pool Size=8", normalized);
        Assert.Contains("No Reset On Close=True", normalized);
        Assert.DoesNotContain("pgbouncer", normalized);
    }

    [Fact]
    public void PreservesStandardKeyValueConnectionString()
    {
        const string standard = "Host=localhost;Port=5432;Database=rotam;Username=rotam;Password=pass";
        Assert.Equal(standard, ConnectionStringHelper.NormalizePostgres(standard));
    }
}
