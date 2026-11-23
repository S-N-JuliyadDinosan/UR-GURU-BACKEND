using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Identity.Domain.Entities;
using URGuru.Modules.Identity.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<AuthSession> AuthSession => Set<AuthSession>();
    public DbSet<AuthChallenge> AuthChallenge => Set<AuthChallenge>();
    public DbSet<MfaCredential> MfaCredential => Set<MfaCredential>();
    public DbSet<MfaRecoveryCode> MfaRecoveryCode => Set<MfaRecoveryCode>();
    public DbSet<UserAccount> UserAccount => Set<UserAccount>();
    public DbSet<Role> Role => Set<Role>();
    public DbSet<UserRole> UserRole => Set<UserRole>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("identity");
        modelBuilder.ApplyConfiguration(new AuthSessionConfiguration());
        modelBuilder.ApplyConfiguration(new AuthChallengeConfiguration());
        modelBuilder.ApplyConfiguration(new MfaCredentialConfiguration());
        modelBuilder.ApplyConfiguration(new MfaRecoveryCodeConfiguration());
        modelBuilder.ApplyConfiguration(new UserAccountConfiguration());
        modelBuilder.ApplyConfiguration(new RoleConfiguration());
        modelBuilder.ApplyConfiguration(new UserRoleConfiguration());
    }
}
