using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Notifications.Domain.Entities;

namespace URGuru.Modules.Notifications.Infrastructure.Persistence.Configurations;

internal sealed class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    public void Configure(EntityTypeBuilder<NotificationDelivery> b)
    {
        b.ToTable("NotificationDelivery", "notifications");
        b.HasKey(e => e.DeliveryId);
        b.Property(e => e.DeliveryId).ValueGeneratedNever();
        b.Property(e => e.DeliveryId).HasColumnType("uniqueidentifier");
        b.Property(e => e.NotificationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Channel).HasColumnType("nvarchar(16)");
        b.Property(e => e.ProviderRef).HasColumnType("nvarchar(120)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.AttemptCount).HasColumnType("int");
        b.Property(e => e.NextRetryAt).HasColumnType("datetime");
        b.Property(e => e.LastAttemptAt).HasColumnType("datetime");
        b.Property(e => e.DeliveredAt).HasColumnType("datetime");
        b.Property(e => e.FailureCode).HasColumnType("nvarchar(48)");
        b.HasOne<Notification>().WithMany().HasForeignKey(e => e.NotificationId).OnDelete(DeleteBehavior.NoAction);
    }
}
