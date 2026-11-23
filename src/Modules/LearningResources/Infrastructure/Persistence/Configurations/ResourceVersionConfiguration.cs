using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LearningResources.Domain.Entities;

namespace URGuru.Modules.LearningResources.Infrastructure.Persistence.Configurations;

internal sealed class ResourceVersionConfiguration : IEntityTypeConfiguration<ResourceVersion>
{
    public void Configure(EntityTypeBuilder<ResourceVersion> b)
    {
        b.ToTable("ResourceVersion", "learningresources");
        b.HasKey(e => e.ResourceVersionId);
        b.Property(e => e.ResourceVersionId).ValueGeneratedNever();
        b.Property(e => e.ResourceVersionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ResourceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediaAssetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.OriginalFilename).HasColumnType("nvarchar(255)");
        b.Property(e => e.ChecksumSha256).HasColumnType("char(64)");
        b.Property(e => e.UploadedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.ArchivedAt).HasColumnType("datetime");
        b.HasOne<LearningResource>().WithMany().HasForeignKey(e => e.ResourceId).OnDelete(DeleteBehavior.NoAction);
    }
}
