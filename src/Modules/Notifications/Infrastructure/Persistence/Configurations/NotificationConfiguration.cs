using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Notifications.Domain.Entities;

namespace URGuru.Modules.Notifications.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notification", "notifications");
        b.HasKey(e => e.NotificationId);
        b.Property(e => e.NotificationId).ValueGeneratedNever();
        b.Property(e => e.NotificationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.EventCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.PayloadRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.TemplateCode).HasColumnType("nvarchar(64)");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.ReadAt).HasColumnType("datetime");
        b.Property(e => e.ExpiresAt).HasColumnType("datetime");
    }
}
