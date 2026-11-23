using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.LearningResources.Infrastructure.Persistence;

public sealed class LearningResourcesDbContextFactory : IDesignTimeDbContextFactory<LearningResourcesDbContext>
{
    public LearningResourcesDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<LearningResourcesDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "learningresources"))
            .Options;
        return new LearningResourcesDbContext(options);
    }
}
