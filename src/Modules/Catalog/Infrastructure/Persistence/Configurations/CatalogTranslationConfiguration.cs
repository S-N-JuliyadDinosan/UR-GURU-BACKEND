using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class CatalogTranslationConfiguration : IEntityTypeConfiguration<CatalogTranslation>
{
    public void Configure(EntityTypeBuilder<CatalogTranslation> b)
    {
        b.ToTable("CatalogTranslation", "catalog");
        b.HasKey(e => e.CatalogTranslationId);
        b.Property(e => e.CatalogTranslationId).ValueGeneratedNever();
        b.Property(e => e.CatalogTranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.EntityType).HasColumnType("nvarchar(24)");
        b.Property(e => e.EntityId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.DisplayName).HasColumnType("nvarchar(200)");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.ApprovalStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
    }
}
