using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class ExplanationTextConfiguration : IEntityTypeConfiguration<ExplanationText>
{
    public void Configure(EntityTypeBuilder<ExplanationText> b)
    {
        b.ToTable("ExplanationText", "questionbank");
        b.HasKey(e => e.ExplanationTextId);
        b.Property(e => e.ExplanationTextId).ValueGeneratedNever();
        b.Property(e => e.ExplanationTextId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AnswerKeyId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.BodyRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ReviewedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReviewedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.RichTextFormat).HasColumnType("nvarchar(24)");
        b.HasOne<QuestionTranslation>().WithMany().HasForeignKey(e => e.TranslationId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<AnswerKeyVersion>().WithMany().HasForeignKey(e => e.AnswerKeyId).OnDelete(DeleteBehavior.NoAction);
    }
}
