using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Identity;

public static class IdentityModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddDbContext<IdentityDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "identity"));
        });
        services.AddSingleton(new ModuleInfo("Identity", "R0", "identity"));
        return services;
    }
}
