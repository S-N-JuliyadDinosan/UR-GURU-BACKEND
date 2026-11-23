using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence;

public sealed class CommerceDbContextFactory : IDesignTimeDbContextFactory<CommerceDbContext>
{
    public CommerceDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<CommerceDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "commerce"))
            .Options;
        return new CommerceDbContext(options);
    }
}
