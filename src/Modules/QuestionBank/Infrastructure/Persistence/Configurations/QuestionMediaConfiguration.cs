using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class QuestionMediaConfiguration : IEntityTypeConfiguration<QuestionMedia>
{
    public void Configure(EntityTypeBuilder<QuestionMedia> b)
    {
        b.ToTable("QuestionMedia", "questionbank");
        b.HasKey(e => e.QuestionMediaId);
        b.Property(e => e.QuestionMediaId).ValueGeneratedNever();
        b.Property(e => e.QuestionMediaId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediaAssetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.DisplayOrder).HasColumnType("smallint");
        b.Property(e => e.AltTextRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.CaptionRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.MediaRole).HasColumnType("nvarchar(32)");
        b.HasOne<QuestionTranslation>().WithMany().HasForeignKey(e => e.TranslationId).OnDelete(DeleteBehavior.NoAction);
    }
}
