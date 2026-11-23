using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Api.Infrastructure.Persistence;

// Owns migration history for constraints whose two tables belong to different modules.
public sealed class CrossModuleDbContext(DbContextOptions<CrossModuleDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.HasDefaultSchema("integration");
}

public sealed class CrossModuleDbContextFactory : IDesignTimeDbContextFactory<CrossModuleDbContext>
{
    public CrossModuleDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<CrossModuleDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "integration"))
            .Options;
        return new CrossModuleDbContext(options);
    }
}
