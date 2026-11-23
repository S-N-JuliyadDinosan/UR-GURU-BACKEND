using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Community;

public static class CommunityModule
{
    /// <summary>
    /// Foundation only. Register subject forum use cases, repositories, and EF configurations here.
    /// In accordance with UR GURU rules: Subject-based discussion forums only. No direct private messaging.
    /// </summary>
    public static IServiceCollection AddCommunityModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Community", "R0", "community"));
        return services;
    }
}
