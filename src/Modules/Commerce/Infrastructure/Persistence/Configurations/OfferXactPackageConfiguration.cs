using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class OfferXactPackageConfiguration : IEntityTypeConfiguration<OfferXactPackage>
{
    public void Configure(EntityTypeBuilder<OfferXactPackage> b)
    {
        b.ToTable("OfferXactPackage", "commerce");
        b.HasKey(e => e.OfferXactPackageId);
        b.Property(e => e.OfferXactPackageId).ValueGeneratedNever();
        b.Property(e => e.OfferXactPackageId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OfferId).HasColumnType("uniqueidentifier");
        b.HasIndex(e => e.OfferId).IsUnique();
        b.Property(e => e.PackageId).HasColumnType("uniqueidentifier");
        b.Property(e => e.IsActive).HasColumnType("bit");
        b.Property(e => e.AddedAt).HasColumnType("datetime");
        b.HasOne<Offer>().WithMany().HasForeignKey(e => e.OfferId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<XactPackage>().WithMany().HasForeignKey(e => e.PackageId).OnDelete(DeleteBehavior.NoAction);
    }
}
