using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class LedgerTransactionConfiguration : IEntityTypeConfiguration<LedgerTransaction>
{
    public void Configure(EntityTypeBuilder<LedgerTransaction> b)
    {
        b.ToTable("LedgerTransaction", "commerce");
        b.HasKey(e => e.LedgerTransactionId);
        b.Property(e => e.LedgerTransactionId).ValueGeneratedNever();
        b.Property(e => e.LedgerTransactionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RefundId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Reference).HasColumnType("nvarchar(80)");
        b.HasIndex(e => e.Reference).IsUnique();
        b.Property(e => e.OccurredAt).HasColumnType("datetime");
        b.Property(e => e.TransactionType).HasColumnType("nvarchar(32)");
        b.Property(e => e.Currency).HasColumnType("nvarchar(3)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.IdempotencyKey).HasColumnType("nvarchar(120)");
        b.HasOne<OrderHeader>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Refund>().WithMany().HasForeignKey(e => e.RefundId).OnDelete(DeleteBehavior.NoAction);
    }
}
