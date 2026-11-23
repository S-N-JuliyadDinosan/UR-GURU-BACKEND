using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Safeguarding.Domain.Entities;

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence.Configurations;

internal sealed class SafetyReportConfiguration : IEntityTypeConfiguration<SafetyReport>
{
    public void Configure(EntityTypeBuilder<SafetyReport> b)
    {
        b.ToTable("SafetyReport", "safeguarding");
        b.HasKey(e => e.ReportId);
        b.Property(e => e.ReportId).ValueGeneratedNever();
        b.Property(e => e.ReportId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReporterUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Category).HasColumnType("nvarchar(48)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.RestrictedEvidenceRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.AssignedToUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RestrictedDescriptionRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.PriorityCode).HasColumnType("nvarchar(16)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.ResolvedAt).HasColumnType("datetime");
        b.Property(e => e.OutcomeCode).HasColumnType("nvarchar(40)");
    }
}
