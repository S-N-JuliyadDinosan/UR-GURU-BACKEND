using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Safeguarding;

public static class SafeguardingModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddSafeguardingModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Safeguarding", "R0", "safeguarding"));
        return services;
    }
}
