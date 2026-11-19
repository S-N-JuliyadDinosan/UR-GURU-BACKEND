using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Commerce;

public static class CommerceModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddCommerceModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Commerce", "R1", "commerce"));
        return services;
    }
}
