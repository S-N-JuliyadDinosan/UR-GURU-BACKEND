using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class QuestionConceptConfiguration : IEntityTypeConfiguration<QuestionConcept>
{
    public void Configure(EntityTypeBuilder<QuestionConcept> b)
    {
        b.ToTable("QuestionConcept", "questionbank");
        b.HasKey(e => e.QuestionId);
        b.Property(e => e.QuestionId).ValueGeneratedNever();
        b.Property(e => e.QuestionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PaperSourceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SyllabusId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TopicId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Difficulty).HasColumnType("nvarchar(16)");
        b.Property(e => e.ApprovalStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.SourceQuestionNumber).HasColumnType("nvarchar(16)");
        b.Property(e => e.Marks).HasColumnType("decimal(8,2)");
        b.Property(e => e.TagCodesJson).HasColumnType("nvarchar(max)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
        b.HasOne<PaperSource>().WithMany().HasForeignKey(e => e.PaperSourceId).OnDelete(DeleteBehavior.NoAction);
    }
}
