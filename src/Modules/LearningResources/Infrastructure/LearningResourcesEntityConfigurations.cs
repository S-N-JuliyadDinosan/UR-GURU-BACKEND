using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LearningResources.Domain;

namespace URGuru.Modules.LearningResources.Infrastructure;

public sealed class LearningResourcesEntityConfigurations :
    IEntityTypeConfiguration<LearningMaterial>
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
}
