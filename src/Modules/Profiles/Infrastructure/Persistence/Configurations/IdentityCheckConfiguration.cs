using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class IdentityCheckConfiguration : IEntityTypeConfiguration<IdentityCheck>
{
    public void Configure(EntityTypeBuilder<IdentityCheck> b)
    {
        b.ToTable("IdentityCheck", "profiles");
        b.HasKey(e => e.IdentityCheckId);
        b.Property(e => e.IdentityCheckId).ValueGeneratedNever();
        b.Property(e => e.IdentityCheckId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CheckType).HasColumnType("nvarchar(32)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ProviderRef).HasColumnType("nvarchar(200)");
        b.Property(e => e.VerifiedAt).HasColumnType("datetime");
        b.Property(e => e.RequestedAt).HasColumnType("datetime");
        b.Property(e => e.CompletedAt).HasColumnType("datetime");
        b.Property(e => e.VerificationMethod).HasColumnType("nvarchar(32)");
        b.Property(e => e.FailureReasonCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.RestrictedEvidenceRef).HasColumnType("nvarchar(256)");
    }
}
