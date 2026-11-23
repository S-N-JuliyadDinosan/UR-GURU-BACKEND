using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class EntitlementConfiguration : IEntityTypeConfiguration<Entitlement>
{
    public void Configure(EntityTypeBuilder<Entitlement> b)
    {
        b.ToTable("Entitlement", "commerce");
        b.HasKey(e => e.EntitlementId);
        b.Property(e => e.EntitlementId).ValueGeneratedNever();
        b.Property(e => e.EntitlementId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ScopeType).HasColumnType("nvarchar(24)");
        b.Property(e => e.ValidFrom).HasColumnType("datetime");
        b.Property(e => e.ValidUntil).HasColumnType("datetime");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ScopeId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AccessPolicyVersion).HasColumnType("nvarchar(32)");
        b.Property(e => e.RevokedAt).HasColumnType("datetime");
        b.Property(e => e.GrantedAt).HasColumnType("datetime");
        b.Property(e => e.RevocationReasonCode).HasColumnType("nvarchar(48)");
        b.HasOne<OrderItem>().WithMany().HasForeignKey(e => e.OrderItemId).OnDelete(DeleteBehavior.NoAction);
    }
}
