using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.AuditReporting.Domain;

namespace URGuru.Modules.AuditReporting.Infrastructure;

public sealed class AuditReportingEntityConfigurations : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs", "audit");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.ActionType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(a => a.EntityType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(a => a.EntityId)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(a => a.Description)
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(a => a.BeforeData)
            .HasColumnType("nvarchar(max)");

        builder.Property(a => a.AfterData)
            .HasColumnType("nvarchar(max)");

        builder.Property(a => a.CorrelationId)
            .HasMaxLength(100);

        builder.Property(a => a.IpAddress)
            .HasMaxLength(50);

        builder.HasIndex(a => new { a.EntityType, a.EntityId });
        builder.HasIndex(a => new { a.ActorUserId, a.CreatedAtUtc });
        builder.HasIndex(a => a.CreatedAtUtc);
    }
}
