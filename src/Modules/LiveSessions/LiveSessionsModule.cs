using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.LiveSessions.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.LiveSessions;

public static class LiveSessionsModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddLiveSessionsModule(this IServiceCollection services)
    {
        services.AddDbContext<LiveSessionsDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "livesessions"));
        });
        services.AddSingleton(new ModuleInfo("LiveSessions", "R1", "livesessions"));
        return services;
    }
}
