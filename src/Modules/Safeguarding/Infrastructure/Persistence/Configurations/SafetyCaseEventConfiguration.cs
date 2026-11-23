using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Safeguarding.Domain.Entities;

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence.Configurations;

internal sealed class SafetyCaseEventConfiguration : IEntityTypeConfiguration<SafetyCaseEvent>
{
    public void Configure(EntityTypeBuilder<SafetyCaseEvent> b)
    {
        b.ToTable("SafetyCaseEvent", "safeguarding");
        b.HasKey(e => e.CaseEventId);
        b.Property(e => e.CaseEventId).ValueGeneratedNever();
        b.Property(e => e.CaseEventId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReportId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ActorUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ActionCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.OccurredAt).HasColumnType("datetime");
        b.Property(e => e.RestrictedNoteRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.PreviousStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.NewStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.ActionReasonCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.RestrictedEvidenceRef).HasColumnType("nvarchar(256)");
        b.HasOne<SafetyReport>().WithMany().HasForeignKey(e => e.ReportId).OnDelete(DeleteBehavior.NoAction);
    }
}
