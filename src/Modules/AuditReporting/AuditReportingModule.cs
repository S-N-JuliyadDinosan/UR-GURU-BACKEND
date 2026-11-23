using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.AuditReporting;

public static class AuditReportingModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddAuditReportingModule(this IServiceCollection services)
    {
        services.AddDbContext<AuditReportingDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "auditreporting"));
        });
        services.AddSingleton(new ModuleInfo("AuditReporting", "R0", "audit"));
        return services;
    }
}
