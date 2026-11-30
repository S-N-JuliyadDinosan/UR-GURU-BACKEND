using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Notifications.Domain;

namespace URGuru.Modules.Notifications.Infrastructure;

public sealed class CommunicationEntityConfigurations :
    IEntityTypeConfiguration<Announcement>, IEntityTypeConfiguration<TutorMessage>, IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.ToTable("Announcements", "notifications");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Title).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Body).HasMaxLength(4000).IsRequired();
        builder.Property(a => a.Audience).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(a => new { a.Status, a.PublishedAtUtc });
    }

    public void Configure(EntityTypeBuilder<TutorMessage> builder)
    {
        builder.ToTable("TutorMessages", "notifications");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Body).HasMaxLength(4000).IsRequired();
        builder.HasIndex(m => new { m.TeacherProfileId, m.CreatedAtUtc });
    }

    public void Configure(EntityTypeBuilder<PlatformSetting> builder)
    {
        builder.ToTable("PlatformSettings", "notifications");
        builder.HasKey(s => s.Key);
        builder.Property(s => s.Key).HasMaxLength(100);
        builder.Property(s => s.Value).HasMaxLength(2000).IsRequired();
    }
}
