using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Assessment;

public static class AssessmentModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddAssessmentModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Assessment", "R2", "assessment"));
        return services;
    }
}
