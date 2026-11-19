using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.LearningResources;

public static class LearningResourcesModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddLearningResourcesModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("LearningResources", "R1", "resources"));
        return services;
    }
}
