using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> b)
    {
        b.ToTable("Refund", "commerce");
        b.HasKey(e => e.RefundId);
        b.Property(e => e.RefundId).ValueGeneratedNever();
        b.Property(e => e.RefundId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PaymentAttemptId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ApprovedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReasonCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.RequestedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RequestedAt).HasColumnType("datetime");
        b.Property(e => e.DecisionAt).HasColumnType("datetime");
        b.Property(e => e.ProviderRefundRef).HasColumnType("nvarchar(160)");
        b.Property(e => e.ProcessedAt).HasColumnType("datetime");
        b.Property(e => e.DecisionReasonRef).HasColumnType("nvarchar(256)");
        b.HasOne<OrderItem>().WithMany().HasForeignKey(e => e.OrderItemId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<PaymentAttempt>().WithMany().HasForeignKey(e => e.PaymentAttemptId).OnDelete(DeleteBehavior.NoAction);
    }
}
