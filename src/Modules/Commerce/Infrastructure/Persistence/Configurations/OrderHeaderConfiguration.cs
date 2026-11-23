using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class OrderHeaderConfiguration : IEntityTypeConfiguration<OrderHeader>
{
    public void Configure(EntityTypeBuilder<OrderHeader> b)
    {
        b.ToTable("OrderHeader", "commerce");
        b.HasKey(e => e.OrderId);
        b.Property(e => e.OrderId).ValueGeneratedNever();
        b.Property(e => e.OrderId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Reference).HasColumnType("nvarchar(80)");
        b.HasIndex(e => e.Reference).IsUnique();
        b.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("char(3)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.SubtotalAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.DiscountAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.IdempotencyKey).HasColumnType("nvarchar(120)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.PaidAt).HasColumnType("datetime");
        b.Property(e => e.CustomerSnapshotRef).HasColumnType("nvarchar(256)");
    }
}
