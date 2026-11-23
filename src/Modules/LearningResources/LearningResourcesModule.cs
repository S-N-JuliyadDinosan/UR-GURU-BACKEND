using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.LearningResources.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.LearningResources;

public static class LearningResourcesModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddLearningResourcesModule(this IServiceCollection services)
    {
        services.AddDbContext<LearningResourcesDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "learningresources"));
        });
        services.AddSingleton(new ModuleInfo("LearningResources", "R1", "resources"));
        return services;
    }
}
