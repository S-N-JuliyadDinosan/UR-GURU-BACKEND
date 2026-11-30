using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Modules.LiveSessions.Infrastructure;

public sealed class LiveSessionsEntityConfigurations :
    IEntityTypeConfiguration<LiveSession>,
    IEntityTypeConfiguration<LiveAttendance>
{
    public void Configure(EntityTypeBuilder<LiveSession> builder)
    {
        builder.ToTable("LiveSessions", "live");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Title).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(1000).IsRequired();
        builder.Property(s => s.ProviderName).HasMaxLength(50).IsRequired().HasDefaultValue("LiveKit");
        builder.Property(s => s.ProviderSessionId).HasMaxLength(100);
        builder.Property(s => s.CancellationReason).HasMaxLength(500);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.HasMany(s => s.Attendances)
            .WithOne(a => a.LiveSession)
            .HasForeignKey(a => a.LiveSessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.BatchId, s.Status, s.ScheduledStartAtUtc });
        builder.HasIndex(s => s.ProviderSessionId);
        builder.Property(s => s.FlagReason).HasMaxLength(500);
    }

    public void Configure(EntityTypeBuilder<LiveAttendance> builder)
    {
        builder.ToTable("LiveAttendances", "live");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ProviderParticipantId).HasMaxLength(100);

        builder.ToTable(t => t.HasCheckConstraint("CK_LiveAttendance_Duration", "[DurationSeconds] >= 0"));

        builder.HasIndex(a => new { a.LiveSessionId, a.StudentId });
        builder.HasIndex(a => a.StudentId);
    }
}
