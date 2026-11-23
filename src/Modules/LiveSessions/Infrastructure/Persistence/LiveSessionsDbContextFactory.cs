using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.LiveSessions.Infrastructure.Persistence;

public sealed class LiveSessionsDbContextFactory : IDesignTimeDbContextFactory<LiveSessionsDbContext>
{
    public LiveSessionsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<LiveSessionsDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "livesessions"))
            .Options;
        return new LiveSessionsDbContext(options);
    }
}
