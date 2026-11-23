using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class XactPackageConfiguration : IEntityTypeConfiguration<XactPackage>
{
    public void Configure(EntityTypeBuilder<XactPackage> b)
    {
        b.ToTable("XactPackage", "commerce");
        b.HasKey(e => e.PackageId);
        b.Property(e => e.PackageId).ValueGeneratedNever();
        b.Property(e => e.PackageId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Code).HasColumnType("nvarchar(50)");
        b.HasIndex(e => e.Code).IsUnique();
        b.Property(e => e.AccessDays).HasColumnType("int");
        b.Property(e => e.MockAllowance).HasColumnType("int");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.DisplayName).HasColumnType("nvarchar(150)");
        b.Property(e => e.Description).HasColumnType("nvarchar(500)");
        b.Property(e => e.FeatureFlagsJson).HasColumnType("nvarchar(max)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
    }
}
