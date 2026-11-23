using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Payouts.Domain.Entities;

namespace URGuru.Modules.Payouts.Infrastructure.Persistence.Configurations;

internal sealed class PayoutItemConfiguration : IEntityTypeConfiguration<PayoutItem>
{
    public void Configure(EntityTypeBuilder<PayoutItem> b)
    {
        b.ToTable("PayoutItem", "payouts");
        b.HasKey(e => e.PayoutItemId);
        b.Property(e => e.PayoutItemId).ValueGeneratedNever();
        b.Property(e => e.PayoutItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PayoutBatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.EarningId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        b.Property(e => e.BankReference).HasColumnType("nvarchar(120)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.PaidAt).HasColumnType("datetime");
        b.Property(e => e.FailureCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.PayeeSnapshotRef).HasColumnType("nvarchar(256)");
        b.HasOne<PayoutBatch>().WithMany().HasForeignKey(e => e.PayoutBatchId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<TeacherEarning>().WithMany().HasForeignKey(e => e.EarningId).OnDelete(DeleteBehavior.NoAction);
    }
}
