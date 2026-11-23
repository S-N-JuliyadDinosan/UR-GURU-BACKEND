using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain.Entities;

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("UserRole", "identity");
        b.HasKey(e => e.UserRoleId);
        b.Property(e => e.UserRoleId).ValueGeneratedNever();
        b.Property(e => e.UserRoleId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RoleId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AssignedAt).HasColumnType("datetime");
        b.Property(e => e.AssignedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.RevokedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.UserId, e.RoleId }).IsUnique();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Role>().WithMany().HasForeignKey(e => e.RoleId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(e => e.AssignedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
