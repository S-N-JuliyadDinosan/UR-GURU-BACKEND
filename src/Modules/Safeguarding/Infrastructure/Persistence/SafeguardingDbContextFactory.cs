using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence;

public sealed class SafeguardingDbContextFactory : IDesignTimeDbContextFactory<SafeguardingDbContext>
{
    public SafeguardingDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<SafeguardingDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "safeguarding"))
            .Options;
        return new SafeguardingDbContext(options);
    }
}
