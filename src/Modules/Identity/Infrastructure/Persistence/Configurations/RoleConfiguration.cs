using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain.Entities;

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("Role", "identity");
        b.HasKey(e => e.RoleId);
        b.Property(e => e.RoleId).ValueGeneratedNever();
        b.Property(e => e.RoleId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Code).HasColumnType("nvarchar(40)");
        b.HasIndex(e => e.Code).IsUnique();
        b.Property(e => e.Description).HasColumnType("nvarchar(200)");
        b.Property(e => e.IsActive).HasColumnType("bit");
    }
}
