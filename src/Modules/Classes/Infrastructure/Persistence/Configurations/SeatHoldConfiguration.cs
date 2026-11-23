using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class SeatHoldConfiguration : IEntityTypeConfiguration<SeatHold>
{
    public void Configure(EntityTypeBuilder<SeatHold> b)
    {
        b.ToTable("SeatHold", "classes");
        b.HasKey(e => e.SeatHoldId);
        b.Property(e => e.SeatHoldId).ValueGeneratedNever();
        b.Property(e => e.SeatHoldId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ExpiresAt).HasColumnType("datetime");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.HeldAt).HasColumnType("datetime");
        b.Property(e => e.ReleasedAt).HasColumnType("datetime");
        b.Property(e => e.HoldReasonCode).HasColumnType("nvarchar(40)");
        b.HasOne<ClassBatch>().WithMany().HasForeignKey(e => e.BatchId).OnDelete(DeleteBehavior.NoAction);
    }
}
