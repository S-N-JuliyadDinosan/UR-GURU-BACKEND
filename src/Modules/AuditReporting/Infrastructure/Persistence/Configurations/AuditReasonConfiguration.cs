using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.AuditReporting.Domain.Entities;

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence.Configurations;

internal sealed class AuditReasonConfiguration : IEntityTypeConfiguration<AuditReason>
{
    public void Configure(EntityTypeBuilder<AuditReason> b)
    {
        b.ToTable("AuditReason", "auditreporting");
        b.HasKey(x => x.AuditId);
        b.Property(x => x.AuditId).ValueGeneratedNever();
        b.Property(x => x.ProtectedText).HasColumnType("nvarchar(max)").IsRequired();
        b.HasOne<AuditEvent>().WithOne().HasForeignKey<AuditReason>(x => x.AuditId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
