using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> b)
    {
        b.ToTable("Assignment", "assessment");
        b.HasKey(e => e.AssignmentId);
        b.Property(e => e.AssignmentId).ValueGeneratedNever();
        b.Property(e => e.AssignmentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PaperVersionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OpensAt).HasColumnType("datetime");
        b.Property(e => e.DueAt).HasColumnType("datetime");
        b.Property(e => e.AttemptLimit).HasColumnType("int");
        b.Property(e => e.Title).HasColumnType("nvarchar(200)");
        b.Property(e => e.InstructionsRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.TimeLimitMinutes).HasColumnType("int");
        b.Property(e => e.AllowLate).HasColumnType("bit");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasOne<TeacherPaperVersion>().WithMany().HasForeignKey(e => e.PaperVersionId).OnDelete(DeleteBehavior.NoAction);
    }
}
