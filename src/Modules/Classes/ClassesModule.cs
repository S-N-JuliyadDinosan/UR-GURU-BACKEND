using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Classes;

public static class ClassesModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddClassesModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Classes", "R1", "classes"));
        return services;
    }
}
