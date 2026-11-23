using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class TeacherPaperVersionConfiguration : IEntityTypeConfiguration<TeacherPaperVersion>
{
    public void Configure(EntityTypeBuilder<TeacherPaperVersion> b)
    {
        b.ToTable("TeacherPaperVersion", "assessment");
        b.HasKey(e => e.PaperVersionId);
        b.Property(e => e.PaperVersionId).ValueGeneratedNever();
        b.Property(e => e.PaperVersionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherPaperId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.TotalQuestions).HasColumnType("int");
        b.Property(e => e.DurationMinutes).HasColumnType("int");
        b.Property(e => e.ScoringPolicyVersion).HasColumnType("nvarchar(32)");
        b.Property(e => e.PublishedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasOne<TeacherPaper>().WithMany().HasForeignKey(e => e.TeacherPaperId).OnDelete(DeleteBehavior.NoAction);
    }
}
