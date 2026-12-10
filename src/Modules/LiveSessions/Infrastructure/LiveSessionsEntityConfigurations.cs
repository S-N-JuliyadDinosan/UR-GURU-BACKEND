using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Modules.LiveSessions.Infrastructure;

public sealed class LiveSessionsEntityConfigurations :
    IEntityTypeConfiguration<LiveSession>,
    IEntityTypeConfiguration<LiveAttendance>,
    IEntityTypeConfiguration<LiveSessionChangeLog>,
    IEntityTypeConfiguration<LiveSessionParticipantState>,
    IEntityTypeConfiguration<LiveWebhookEvent>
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
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasMany(s => s.Attendances)
            .WithOne(a => a.LiveSession)
            .HasForeignKey(a => a.LiveSessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(s => s.ChangeLogs)
            .WithOne(c => c.LiveSession)
            .HasForeignKey(c => c.LiveSessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.ParticipantStates)
            .WithOne(p => p.LiveSession)
            .HasForeignKey(p => p.LiveSessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.BatchId, s.Status, s.ScheduledStartAtUtc });
        builder.HasIndex(s => s.ProviderSessionId)
            .IsUnique()
            .HasFilter("[ProviderSessionId] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<LiveAttendance> builder)
    {
        builder.ToTable("LiveAttendances", "live");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ProviderParticipantId).HasMaxLength(100);
        builder.Property(a => a.ProviderJoinEventId).HasMaxLength(150);
        builder.Property(a => a.ProviderLeaveEventId).HasMaxLength(150);
        builder.Property(a => a.ClosedReason).HasMaxLength(100);
        builder.Property(a => a.IsReconciled).HasDefaultValue(false);

        builder.ToTable(t => t.HasCheckConstraint("CK_LiveAttendance_Duration", "[DurationSeconds] >= 0"));

        builder.HasIndex(a => new { a.LiveSessionId, a.StudentId });
        builder.HasIndex(a => a.StudentId);
        builder.HasIndex(a => a.ProviderJoinEventId);
    }

    public void Configure(EntityTypeBuilder<LiveSessionChangeLog> builder)
    {
        builder.ToTable("LiveSessionChangeLogs", "live");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.ChangeType).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Reason).HasMaxLength(500);
        builder.HasIndex(c => new { c.LiveSessionId, c.CreatedAtUtc });
    }

    public void Configure(EntityTypeBuilder<LiveSessionParticipantState> builder)
    {
        builder.ToTable("LiveSessionParticipantStates", "live");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Role).HasMaxLength(20).IsRequired();
        builder.Property(p => p.RemovedReason).HasMaxLength(500);
        builder.HasIndex(p => new { p.LiveSessionId, p.UserId }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<LiveWebhookEvent> builder)
    {
        builder.ToTable("LiveWebhookEvents", "live");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ProviderEventId).HasMaxLength(150).IsRequired();
        builder.Property(e => e.EventType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.RoomName).HasMaxLength(150);
        builder.Property(e => e.ParticipantIdentity).HasMaxLength(150);
        builder.Property(e => e.Outcome).HasMaxLength(50).IsRequired();
        builder.HasIndex(e => e.ProviderEventId).IsUnique();
        builder.HasIndex(e => e.ReceivedAtUtc);
    }
}
