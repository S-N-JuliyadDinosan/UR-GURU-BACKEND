using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Notifications.Domain.Entities;
using URGuru.Modules.Notifications.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notification => Set<Notification>();
    public DbSet<NotificationDelivery> NotificationDelivery => Set<NotificationDelivery>();
    public DbSet<OutboxMessage> OutboxMessage => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("notifications");
        modelBuilder.ApplyConfiguration(new NotificationConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationDeliveryConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
    }
}
