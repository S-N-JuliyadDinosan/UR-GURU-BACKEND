using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class ExamResultConfiguration : IEntityTypeConfiguration<ExamResult>
{
    public void Configure(EntityTypeBuilder<ExamResult> b)
    {
        b.ToTable("ExamResult", "assessment");
        b.HasKey(e => e.ResultId);
        b.Property(e => e.ResultId).ValueGeneratedNever();
        b.Property(e => e.ResultId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AttemptId).HasColumnType("uniqueidentifier");
        b.HasIndex(e => e.AttemptId).IsUnique();
        b.Property(e => e.ScoringPolicyVersion).HasColumnType("nvarchar(24)");
        b.Property(e => e.CorrectCount).HasColumnType("int");
        b.Property(e => e.IncorrectCount).HasColumnType("int");
        b.Property(e => e.UnansweredCount).HasColumnType("int");
        b.Property(e => e.Score).HasColumnType("decimal(10,2)");
        b.Property(e => e.FinalizedAt).HasColumnType("datetime");
        b.Property(e => e.TotalQuestions).HasColumnType("int");
        b.Property(e => e.MaximumScore).HasColumnType("decimal(10,2)");
        b.Property(e => e.Percentage).HasColumnType("decimal(6,2)");
        b.Property(e => e.TopicBreakdownRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.RegradedAt).HasColumnType("datetime");
        b.Property(e => e.IsFinal).HasColumnType("bit");
        b.HasOne<ExamAttempt>().WithMany().HasForeignKey(e => e.AttemptId).OnDelete(DeleteBehavior.NoAction);
    }
}
