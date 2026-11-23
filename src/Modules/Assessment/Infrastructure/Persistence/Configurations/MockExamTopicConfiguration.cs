using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class MockExamTopicConfiguration : IEntityTypeConfiguration<MockExamTopic>
{
    public void Configure(EntityTypeBuilder<MockExamTopic> b)
    {
        b.ToTable("MockExamTopic", "assessment");
        b.HasKey(e => e.MockExamTopicId);
        b.Property(e => e.MockExamTopicId).ValueGeneratedNever();
        b.Property(e => e.MockExamTopicId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MockExamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TopicId).HasColumnType("uniqueidentifier");
        b.Property(e => e.QuestionWeight).HasColumnType("decimal(5,2)");
        b.Property(e => e.SelectedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.MockExamId, e.TopicId }).IsUnique();
        b.HasOne<MockExam>().WithMany().HasForeignKey(e => e.MockExamId).OnDelete(DeleteBehavior.NoAction);
    }
}
