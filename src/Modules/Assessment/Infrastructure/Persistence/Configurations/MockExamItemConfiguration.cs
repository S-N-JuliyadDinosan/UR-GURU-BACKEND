using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class MockExamItemConfiguration : IEntityTypeConfiguration<MockExamItem>
{
    public void Configure(EntityTypeBuilder<MockExamItem> b)
    {
        b.ToTable("MockExamItem", "assessment");
        b.HasKey(e => e.ExamItemId);
        b.Property(e => e.ExamItemId).ValueGeneratedNever();
        b.Property(e => e.ExamItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MockExamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AnswerKeyId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ItemOrder).HasColumnType("smallint");
        b.Property(e => e.Marks).HasColumnType("decimal(8,2)");
        b.Property(e => e.ContentSnapshotHash).HasColumnType("char(64)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.MockExamId, e.ItemOrder }).IsUnique();
        b.HasIndex(e => new { e.MockExamId, e.TranslationId }).IsUnique();
        b.HasOne<MockExam>().WithMany().HasForeignKey(e => e.MockExamId).OnDelete(DeleteBehavior.NoAction);
    }
}
