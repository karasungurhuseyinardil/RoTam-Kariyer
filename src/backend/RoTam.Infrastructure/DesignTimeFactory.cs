using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RoTam.Infrastructure;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<CareerDbContext>
{
    public CareerDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Career")
            ?? Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? "Host=localhost;Database=rotam;Username=rotam";
        return new CareerDbContext(new DbContextOptionsBuilder<CareerDbContext>()
            .UseNpgsql(ConnectionStringHelper.NormalizePostgres(connection)).Options);
    }
}
