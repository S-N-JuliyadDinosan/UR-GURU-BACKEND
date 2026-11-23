using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LiveSessions.Domain.Entities;

namespace URGuru.Modules.LiveSessions.Infrastructure.Persistence.Configurations;

internal sealed class LiveSessionConfiguration : IEntityTypeConfiguration<LiveSession>
{
    public void Configure(EntityTypeBuilder<LiveSession> b)
    {
        b.ToTable("LiveSession", "livesessions");
        b.HasKey(e => e.SessionId);
        b.Property(e => e.SessionId).ValueGeneratedNever();
        b.Property(e => e.SessionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StartsAt).HasColumnType("datetime");
        b.Property(e => e.EndsAt).HasColumnType("datetime");
        b.Property(e => e.ProviderRef).HasColumnType("nvarchar(200)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.Title).HasColumnType("nvarchar(200)");
        b.Property(e => e.ProviderCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.JoinOpensAt).HasColumnType("datetime");
        b.Property(e => e.JoinClosesAt).HasColumnType("datetime");
        b.Property(e => e.CancellationReasonCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.RecordingPolicyCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
    }
}
