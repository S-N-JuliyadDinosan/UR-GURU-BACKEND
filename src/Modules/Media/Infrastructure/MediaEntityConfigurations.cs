using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Media.Domain;

namespace URGuru.Modules.Media.Infrastructure;

public sealed class MediaEntityConfigurations :
    IEntityTypeConfiguration<DemoVideo>
{
    public void Configure(EntityTypeBuilder<DemoVideo> builder)
    {
        builder.ToTable("DemoVideos", "media");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Title).HasMaxLength(200).IsRequired();
        builder.Property(v => v.Description).HasMaxLength(1000).IsRequired();
        builder.Property(v => v.SecureStorageKey).HasMaxLength(500).IsRequired();
        builder.Property(v => v.ProviderAssetId).HasMaxLength(200);
        builder.Property(v => v.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(v => v.RejectionReason).HasMaxLength(500);
        builder.Property(v => v.RightsEvidence).HasMaxLength(1000);
        builder.Property(v => v.ProcessingStatus).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(v => v.ModerationStatus).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_DemoVideos_Duration", "[DurationSeconds] >= 0");
            t.HasCheckConstraint("CK_DemoVideos_Size", "[FileSizeBytes] >= 0");
        });

        builder.HasIndex(v => new { v.ClassOfferingId, v.ModerationStatus });
        builder.HasIndex(v => v.TeacherProfileId);
    }
}
