using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Payouts;

public static class PayoutsModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddPayoutsModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("Payouts", "R1", "payouts"));
        return services;
    }
}
