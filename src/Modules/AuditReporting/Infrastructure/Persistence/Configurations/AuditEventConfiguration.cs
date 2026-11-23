using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.AuditReporting.Domain.Entities;

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> b)
    {
        b.ToTable("AuditEvent", "auditreporting");
        b.HasKey(e => e.AuditId);
        b.Property(e => e.AuditId).ValueGeneratedNever();
        b.Property(e => e.AuditId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ActorUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Action).HasColumnType("nvarchar(64)");
        b.Property(e => e.EntityType).HasColumnType("nvarchar(64)");
        b.Property(e => e.EntityId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OccurredAt).HasColumnType("datetime");
        b.Property(e => e.RestrictedMetaRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.CorrelationId).HasColumnType("nvarchar(100)");
        b.Property(e => e.IpAddressHash).HasColumnType("char(64)");
        b.Property(e => e.EventHash).HasColumnType("char(64)");
        b.Property(e => e.OutcomeCode).HasColumnType("nvarchar(24)");
        b.Property(e => e.SourceModule).HasColumnType("nvarchar(40)");
    }
}
