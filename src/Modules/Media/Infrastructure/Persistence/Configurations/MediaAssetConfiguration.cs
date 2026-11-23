using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Media.Domain.Entities;

namespace URGuru.Modules.Media.Infrastructure.Persistence.Configurations;

internal sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> b)
    {
        b.ToTable("MediaAsset", "media");
        b.HasKey(e => e.MediaAssetId);
        b.Property(e => e.MediaAssetId).ValueGeneratedNever();
        b.Property(e => e.MediaAssetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OwnerUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StorageKey).HasColumnType("nvarchar(256)");
        b.Property(e => e.ContentType).HasColumnType("nvarchar(80)");
        b.Property(e => e.ProcessingStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.Visibility).HasColumnType("nvarchar(24)");
        b.Property(e => e.ByteSize).HasColumnType("bigint");
        b.Property(e => e.ChecksumSha256).HasColumnType("char(64)");
        b.Property(e => e.OriginalFilename).HasColumnType("nvarchar(255)");
        b.Property(e => e.DurationSeconds).HasColumnType("int");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.TranscodeJobRef).HasColumnType("nvarchar(160)");
    }
}
