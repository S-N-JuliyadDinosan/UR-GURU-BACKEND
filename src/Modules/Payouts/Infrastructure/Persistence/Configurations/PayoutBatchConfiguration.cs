using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Payouts.Domain.Entities;

namespace URGuru.Modules.Payouts.Infrastructure.Persistence.Configurations;

internal sealed class PayoutBatchConfiguration : IEntityTypeConfiguration<PayoutBatch>
{
    public void Configure(EntityTypeBuilder<PayoutBatch> b)
    {
        b.ToTable("PayoutBatch", "payouts");
        b.HasKey(e => e.PayoutBatchId);
        b.Property(e => e.PayoutBatchId).ValueGeneratedNever();
        b.Property(e => e.PayoutBatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ApprovedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ApprovedAt).HasColumnType("datetime");
        b.Property(e => e.Currency).HasColumnType("nvarchar(3)");
        b.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.ScheduledAt).HasColumnType("datetime");
        b.Property(e => e.ReleasedAt).HasColumnType("datetime");
        b.Property(e => e.ProviderBatchRef).HasColumnType("nvarchar(160)");
        b.Property(e => e.FailureReasonCode).HasColumnType("nvarchar(48)");
    }
}
