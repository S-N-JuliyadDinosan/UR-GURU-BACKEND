using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class AttemptAnswerConfiguration : IEntityTypeConfiguration<AttemptAnswer>
{
    public void Configure(EntityTypeBuilder<AttemptAnswer> b)
    {
        b.ToTable("AttemptAnswer", "assessment");
        b.HasKey(e => e.AttemptAnswerId);
        b.Property(e => e.AttemptAnswerId).ValueGeneratedNever();
        b.Property(e => e.AttemptAnswerId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AttemptId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ExamItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherPaperItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CanonicalOptionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SavedAt).HasColumnType("datetime");
        b.Property(e => e.ResponseState).HasColumnType("nvarchar(24)");
        b.Property(e => e.SaveSequence).HasColumnType("int");
        b.Property(e => e.IsFlagged).HasColumnType("bit");
        b.Property(e => e.OptionSnapshotRef).HasColumnType("nvarchar(256)");
        b.HasOne<ExamAttempt>().WithMany().HasForeignKey(e => e.AttemptId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<MockExamItem>().WithMany().HasForeignKey(e => e.ExamItemId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<TeacherPaperItem>().WithMany().HasForeignKey(e => e.TeacherPaperItemId).OnDelete(DeleteBehavior.NoAction);
    }
}
