using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Identity.Domain;

namespace URGuru.Modules.Identity.Infrastructure;

public sealed class IdentityEntityConfigurations :
    IEntityTypeConfiguration<ApplicationUser>,
    IEntityTypeConfiguration<ApplicationRole>,
    IEntityTypeConfiguration<UserSession>,
    IEntityTypeConfiguration<EmailVerificationOtp>,
    IEntityTypeConfiguration<AdminBootstrapState>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.ToTable("Users", "identity");
        builder.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        builder.Property(u => u.SuspensionReason).HasMaxLength(500);

        builder.HasMany(u => u.Sessions)
            .WithOne(s => s.User)
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.ToTable("Roles", "identity");
        builder.Property(r => r.Description).HasMaxLength(256);
    }

    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSessions", "identity");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.RefreshTokenHash).HasMaxLength(256).IsRequired();
        builder.Property(s => s.SecurityStampHash).HasMaxLength(64).IsRequired();
        builder.Property(s => s.ReplacedBySessionId).HasMaxLength(100);
        builder.HasIndex(s => s.RefreshTokenHash);
    }

    public void Configure(EntityTypeBuilder<EmailVerificationOtp> builder)
    {
        builder.ToTable("EmailVerificationOtps", "identity");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Purpose).HasMaxLength(50).IsRequired();
        builder.Property(o => o.Nonce).HasMaxLength(64).IsRequired();
        builder.Property(o => o.CodeHash).HasMaxLength(128).IsRequired();
        builder.Property(o => o.FailedAttempts).IsRequired().HasDefaultValue(0);

        builder.HasOne(o => o.User)
            .WithMany()
            .HasForeignKey(o => o.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.UserId, o.Purpose, o.CreatedAtUtc });
        builder.HasIndex(o => o.ExpiresAtUtc);
    }

    public void Configure(EntityTypeBuilder<AdminBootstrapState> builder)
    {
        builder.ToTable("AdminBootstrapStates", "identity");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.IsCompleted).IsRequired();
        builder.Property(s => s.CompletionSource).HasMaxLength(100).IsRequired();
        builder.Property(s => s.RowVersion).IsRowVersion();
    }
}
