using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Profiles;

public static class ProfilesModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddProfilesModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Profiles", "R0", "profiles"));
        return services;
    }
}
