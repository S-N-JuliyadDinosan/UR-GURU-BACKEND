using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain.Entities;

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class MfaRecoveryCodeConfiguration : IEntityTypeConfiguration<MfaRecoveryCode>
{
    public void Configure(EntityTypeBuilder<MfaRecoveryCode> b)
    {
        b.ToTable("MfaRecoveryCode", "identity");
        b.HasKey(x => x.RecoveryCodeId);
        b.Property(x => x.RecoveryCodeId).ValueGeneratedNever();
        b.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.UserId, x.CodeHash }).IsUnique();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}
