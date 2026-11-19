using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.AuditReporting;

public static class AuditReportingModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddAuditReportingModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("AuditReporting", "R0", "audit"));
        return services;
    }
}
