using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence;

public sealed class AuditReportingDbContextFactory : IDesignTimeDbContextFactory<AuditReportingDbContext>
{
    public AuditReportingDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<AuditReportingDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "auditreporting"))
            .Options;
        return new AuditReportingDbContext(options);
    }
}
