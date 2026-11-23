using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class AssignmentRecipientConfiguration : IEntityTypeConfiguration<AssignmentRecipient>
{
    public void Configure(EntityTypeBuilder<AssignmentRecipient> b)
    {
        b.ToTable("AssignmentRecipient", "assessment");
        b.HasKey(e => e.AssignmentRecipientId);
        b.Property(e => e.AssignmentRecipientId).ValueGeneratedNever();
        b.Property(e => e.AssignmentRecipientId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AssignmentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AccessStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.AssignedAt).HasColumnType("datetime");
        b.Property(e => e.StartedAt).HasColumnType("datetime");
        b.Property(e => e.SubmittedAt).HasColumnType("datetime");
        b.Property(e => e.LastNotifiedAt).HasColumnType("datetime");
        b.Property(e => e.StatusReasonCode).HasColumnType("nvarchar(48)");
        b.HasIndex(e => new { e.AssignmentId, e.StudentId }).IsUnique();
        b.HasOne<Assignment>().WithMany().HasForeignKey(e => e.AssignmentId).OnDelete(DeleteBehavior.NoAction);
    }
}
