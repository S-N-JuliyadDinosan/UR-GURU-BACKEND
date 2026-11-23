using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class ExamAttemptConfiguration : IEntityTypeConfiguration<ExamAttempt>
{
    public void Configure(EntityTypeBuilder<ExamAttempt> b)
    {
        b.ToTable("ExamAttempt", "assessment");
        b.HasKey(e => e.AttemptId);
        b.Property(e => e.AttemptId).ValueGeneratedNever();
        b.Property(e => e.AttemptId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MockExamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AssignmentRecipientId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StartedAt).HasColumnType("datetime");
        b.Property(e => e.SubmittedAt).HasColumnType("datetime");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.LastAutosaveAt).HasColumnType("datetime");
        b.Property(e => e.ExpiresAt).HasColumnType("datetime");
        b.Property(e => e.TimeSpentSeconds).HasColumnType("int");
        b.Property(e => e.SubmittedReasonCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.AttemptNumber).HasColumnType("int");
        b.Property(e => e.GradingVersion).HasColumnType("int");
        b.HasOne<MockExam>().WithMany().HasForeignKey(e => e.MockExamId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<AssignmentRecipient>().WithMany().HasForeignKey(e => e.AssignmentRecipientId).OnDelete(DeleteBehavior.NoAction);
    }
}
