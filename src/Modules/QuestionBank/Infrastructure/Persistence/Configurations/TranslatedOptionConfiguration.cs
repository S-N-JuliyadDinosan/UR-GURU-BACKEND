using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class TranslatedOptionConfiguration : IEntityTypeConfiguration<TranslatedOption>
{
    public void Configure(EntityTypeBuilder<TranslatedOption> b)
    {
        b.ToTable("TranslatedOption", "questionbank");
        b.HasKey(e => e.TranslatedOptionId);
        b.Property(e => e.TranslatedOptionId).ValueGeneratedNever();
        b.Property(e => e.TranslatedOptionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CanonicalOptionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.DisplayOrder).HasColumnType("smallint");
        b.Property(e => e.TextRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.ContentFormat).HasColumnType("nvarchar(24)");
        b.Property(e => e.MathMarkupRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.TranslationId, e.CanonicalOptionId }).IsUnique();
        b.HasIndex(e => new { e.TranslationId, e.DisplayOrder }).IsUnique();
        b.HasOne<QuestionTranslation>().WithMany().HasForeignKey(e => e.TranslationId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<CanonicalOption>().WithMany().HasForeignKey(e => e.CanonicalOptionId).OnDelete(DeleteBehavior.NoAction);
    }
}
