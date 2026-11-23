using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class OfferClassBatchConfiguration : IEntityTypeConfiguration<OfferClassBatch>
{
    public void Configure(EntityTypeBuilder<OfferClassBatch> b)
    {
        b.ToTable("OfferClassBatch", "commerce");
        b.HasKey(e => e.OfferClassBatchId);
        b.Property(e => e.OfferClassBatchId).ValueGeneratedNever();
        b.Property(e => e.OfferClassBatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OfferId).HasColumnType("uniqueidentifier");
        b.HasIndex(e => e.OfferId).IsUnique();
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.IsActive).HasColumnType("bit");
        b.Property(e => e.AddedAt).HasColumnType("datetime");
        b.HasOne<Offer>().WithMany().HasForeignKey(e => e.OfferId).OnDelete(DeleteBehavior.NoAction);
    }
}
