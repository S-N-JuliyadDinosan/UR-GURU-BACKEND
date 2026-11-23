using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> b)
    {
        b.ToTable("OrderItem", "commerce");
        b.HasKey(e => e.OrderItemId);
        b.Property(e => e.OrderItemId).ValueGeneratedNever();
        b.Property(e => e.OrderItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OfferId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("char(3)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ItemType).HasColumnType("nvarchar(32)");
        b.Property(e => e.Quantity).HasColumnType("int");
        b.Property(e => e.UnitPrice).HasColumnType("decimal(18,2)");
        b.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.RefundedAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.DescriptionSnapshot).HasColumnType("nvarchar(255)");
        b.HasOne<OrderHeader>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Offer>().WithMany().HasForeignKey(e => e.OfferId).OnDelete(DeleteBehavior.NoAction);
    }
}
