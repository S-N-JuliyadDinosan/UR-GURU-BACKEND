using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Media.Domain.Entities;

namespace URGuru.Modules.Media.Infrastructure.Persistence.Configurations;

internal sealed class ExplanationVideoConfiguration : IEntityTypeConfiguration<ExplanationVideo>
{
    public void Configure(EntityTypeBuilder<ExplanationVideo> b)
    {
        b.ToTable("ExplanationVideo", "media");
        b.HasKey(e => e.ExplanationVideoId);
        b.Property(e => e.ExplanationVideoId).ValueGeneratedNever();
        b.Property(e => e.ExplanationVideoId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediaAssetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubmittedByTeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.ReviewStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.SubmittedAt).HasColumnType("datetime");
        b.Property(e => e.ReviewedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ApprovedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.SpokenLanguageCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.SubtitleAssetRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.RightsStatus).HasColumnType("nvarchar(24)");
        b.HasOne<MediaAsset>().WithMany().HasForeignKey(e => e.MediaAssetId).OnDelete(DeleteBehavior.NoAction);
    }
}
