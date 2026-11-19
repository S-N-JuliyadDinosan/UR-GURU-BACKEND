using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Catalog;

public static class CatalogModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Catalog", "R0", "catalog"));
        return services;
    }
}
