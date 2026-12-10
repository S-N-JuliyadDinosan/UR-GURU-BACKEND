using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LearningResources.Domain;

namespace URGuru.Modules.LearningResources.Infrastructure;

public sealed class LearningResourcesEntityConfigurations :
    IEntityTypeConfiguration<LearningMaterial>,
    IEntityTypeConfiguration<CatalogResource>
{
    public void Configure(EntityTypeBuilder<LearningMaterial> builder)
    {
        builder.ToTable("LearningMaterials", "resources");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Title).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Description).HasMaxLength(1000).IsRequired();
        builder.Property(m => m.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(m => m.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(m => m.SecureStorageKey).HasMaxLength(500).IsRequired();
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.ToTable(t => t.HasCheckConstraint("CK_LearningMaterials_Size", "[FileSizeBytes] >= 0"));

        builder.HasIndex(m => m.ClassOfferingId);
        builder.HasIndex(m => m.BatchId);
        builder.HasIndex(m => m.UploadedByTeacherId);
    }

    public void Configure(EntityTypeBuilder<CatalogResource> builder)
    {
        builder.ToTable("CatalogResources", "resources");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Category).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(r => r.Medium).HasMaxLength(30).IsRequired();
        builder.Property(r => r.PublisherOrSource).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(1500);
        builder.Property(r => r.UnitRange).HasMaxLength(150);
        builder.Property(r => r.SyllabusEdition).HasMaxLength(100);
        builder.Property(r => r.SourceType).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(r => r.ExternalUrl).HasMaxLength(1000);
        builder.Property(r => r.SecureStorageKey).HasMaxLength(500);
        builder.Property(r => r.OriginalFileName).HasMaxLength(255);
        builder.Property(r => r.ContentType).HasMaxLength(100);
        builder.Property(r => r.RedistributionBasis).HasMaxLength(200);
        builder.Property(r => r.Version).HasDefaultValue(1).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(40).IsRequired();

        builder.ToTable(t => t.HasCheckConstraint(
            "CK_CatalogResources_Size",
            "[FileSizeBytes] IS NULL OR [FileSizeBytes] >= 0"));

        builder.HasIndex(r => new { r.Status, r.Category, r.SubjectId, r.Medium });
        builder.HasIndex(r => r.CreatedAtUtc);
    }
}
