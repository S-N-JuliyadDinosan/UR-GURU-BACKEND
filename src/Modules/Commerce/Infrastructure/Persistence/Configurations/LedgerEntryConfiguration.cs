using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> b)
    {
        b.ToTable("LedgerEntry", "commerce");
        b.HasKey(e => e.LedgerEntryId);
        b.Property(e => e.LedgerEntryId).ValueGeneratedNever();
        b.Property(e => e.LedgerEntryId).HasColumnType("uniqueidentifier");
        b.Property(e => e.LedgerTransactionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RefundId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AccountCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.Debit).HasColumnType("decimal(18,2)");
        b.Property(e => e.Credit).HasColumnType("decimal(18,2)");
        b.Property(e => e.OccurredAt).HasColumnType("datetime");
        b.Property(e => e.Currency).HasColumnType("nvarchar(3)");
        b.Property(e => e.EntryMemo).HasColumnType("nvarchar(255)");
        b.Property(e => e.ReversalReference).HasColumnType("nvarchar(120)");
        b.HasOne<LedgerTransaction>().WithMany().HasForeignKey(e => e.LedgerTransactionId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<OrderItem>().WithMany().HasForeignKey(e => e.OrderItemId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Refund>().WithMany().HasForeignKey(e => e.RefundId).OnDelete(DeleteBehavior.NoAction);
    }
}
