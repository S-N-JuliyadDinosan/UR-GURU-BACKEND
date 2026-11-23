using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Notifications.Domain.Entities;

namespace URGuru.Modules.Notifications.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("OutboxMessage", "notifications");
        b.HasKey(e => e.OutboxId);
        b.Property(e => e.OutboxId).ValueGeneratedNever();
        b.Property(e => e.OutboxId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OwningModule).HasColumnType("nvarchar(32)");
        b.Property(e => e.EventType).HasColumnType("nvarchar(60)");
        b.Property(e => e.AggregateId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PayloadRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.ProcessedAt).HasColumnType("datetime");
        b.Property(e => e.OccurredAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.RetryCount).HasColumnType("int");
        b.Property(e => e.NextAttemptAt).HasColumnType("datetime");
        b.Property(e => e.CorrelationId).HasColumnType("nvarchar(100)");
        b.Property(e => e.LastErrorRef).HasColumnType("nvarchar(256)");
    }
}
