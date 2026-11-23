using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class MockExamConfiguration : IEntityTypeConfiguration<MockExam>
{
    public void Configure(EntityTypeBuilder<MockExam> b)
    {
        b.ToTable("MockExam", "assessment");
        b.HasKey(e => e.MockExamId);
        b.Property(e => e.MockExamId).ValueGeneratedNever();
        b.Property(e => e.MockExamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PresetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PaperSourceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ExamMode).HasColumnType("nvarchar(24)");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.DifficultyMixJson).HasColumnType("nvarchar(max)");
        b.Property(e => e.TimeLimitSeconds).HasColumnType("int");
        b.Property(e => e.AttemptLimit).HasColumnType("int");
        b.Property(e => e.GeneratedAt).HasColumnType("datetime");
        b.Property(e => e.ExpiresAt).HasColumnType("datetime");
        b.Property(e => e.ScoringPolicyVersion).HasColumnType("nvarchar(32)");
        b.Property(e => e.ItemCount).HasColumnType("int");
        b.HasOne<MockPreset>().WithMany().HasForeignKey(e => e.PresetId).OnDelete(DeleteBehavior.NoAction);
    }
}
