using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class QuestionTranslationConfiguration : IEntityTypeConfiguration<QuestionTranslation>
{
    public void Configure(EntityTypeBuilder<QuestionTranslation> b)
    {
        b.ToTable("QuestionTranslation", "questionbank");
        b.HasKey(e => e.TranslationId);
        b.Property(e => e.TranslationId).ValueGeneratedNever();
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.QuestionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.ContentRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ApprovedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ApprovedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.ContentChecksum).HasColumnType("char(64)");
        b.Property(e => e.ReviewerCommentRef).HasColumnType("nvarchar(256)");
        b.HasIndex(e => new { e.QuestionId, e.MediumCode, e.VersionNo }).IsUnique();
        b.HasOne<QuestionConcept>().WithMany().HasForeignKey(e => e.QuestionId).OnDelete(DeleteBehavior.NoAction);
    }
}
