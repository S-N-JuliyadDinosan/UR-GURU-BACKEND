using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.LiveSessions;

public static class LiveSessionsModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddLiveSessionsModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("LiveSessions", "R1", "livesessions"));
        return services;
    }
}
