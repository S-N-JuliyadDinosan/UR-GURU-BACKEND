using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.Notifications;

public static class NotificationsModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddDbContext<NotificationsDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()
                .GetConnectionString("SqlServer");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:SqlServer is required.");
            options.UseSqlServer(connection, sql =>
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications"));
        });
        services.AddSingleton(new ModuleInfo("Notifications", "R0", "notifications"));
        return services;
    }
}
