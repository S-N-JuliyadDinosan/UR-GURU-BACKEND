using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> b)
    {
        b.ToTable("Offer", "commerce");
        b.HasKey(e => e.OfferId);
        b.Property(e => e.OfferId).ValueGeneratedNever();
        b.Property(e => e.OfferId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OfferType).HasColumnType("nvarchar(32)");
        b.Property(e => e.Name).HasColumnType("nvarchar(160)");
        b.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("char(3)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.StartsAt).HasColumnType("datetime");
        b.Property(e => e.EndsAt).HasColumnType("datetime");
        b.Property(e => e.TaxInclusive).HasColumnType("bit");
        b.Property(e => e.VersionNo).HasColumnType("int");
    }
}
