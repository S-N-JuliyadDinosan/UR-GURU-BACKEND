using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain.Entities;

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class MfaCredentialConfiguration : IEntityTypeConfiguration<MfaCredential>
{
    public void Configure(EntityTypeBuilder<MfaCredential> b)
    {
        b.ToTable("MfaCredential", "identity");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).ValueGeneratedNever();
        b.Property(x => x.ProtectedSecret).HasMaxLength(1024).IsRequired();
        b.HasOne<UserAccount>().WithOne().HasForeignKey<MfaCredential>(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
