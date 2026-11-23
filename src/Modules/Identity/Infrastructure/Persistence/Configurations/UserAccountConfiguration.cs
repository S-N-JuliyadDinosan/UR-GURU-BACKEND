using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain.Entities;

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> b)
    {
        b.ToTable("UserAccount", "identity");
        b.HasKey(e => e.UserId);
        b.Property(e => e.UserId).ValueGeneratedNever();
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Email).HasColumnType("nvarchar(256)");
        b.HasIndex(e => e.Email).IsUnique();
        b.Property(e => e.Phone).HasColumnType("nvarchar(32)");
        b.Property(e => e.PasswordHash).HasColumnType("nvarchar(512)");
        b.Property(e => e.AccountStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.DisplayName).HasColumnType("nvarchar(160)");
        b.Property(e => e.EmailVerifiedAt).HasColumnType("datetime");
        b.Property(e => e.PhoneVerifiedAt).HasColumnType("datetime");
        b.Property(e => e.LastLoginAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
        b.Property(e => e.DeactivatedAt).HasColumnType("datetime");
        b.Property(e => e.LockoutUntil).HasColumnType("datetime");
    }
}
