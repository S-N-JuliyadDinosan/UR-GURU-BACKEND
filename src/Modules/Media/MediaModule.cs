using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Media;

public static class MediaModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddMediaModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Media", "R2", "media"));
        return services;
    }
}
