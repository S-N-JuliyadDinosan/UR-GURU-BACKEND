using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class ContentReviewEventConfiguration : IEntityTypeConfiguration<ContentReviewEvent>
{
    public void Configure(EntityTypeBuilder<ContentReviewEvent> b)
    {
        b.ToTable("ContentReviewEvent", "questionbank");
        b.HasKey(e => e.ReviewEventId);
        b.Property(e => e.ReviewEventId).ValueGeneratedNever();
        b.Property(e => e.ReviewEventId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VideoId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReviewerUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Decision).HasColumnType("nvarchar(24)");
        b.Property(e => e.ReviewedAt).HasColumnType("datetime");
        b.Property(e => e.PreviousStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.NewStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.ReviewNotesRef).HasColumnType("nvarchar(256)");
        b.HasOne<QuestionTranslation>().WithMany().HasForeignKey(e => e.TranslationId).OnDelete(DeleteBehavior.NoAction);
    }
}
