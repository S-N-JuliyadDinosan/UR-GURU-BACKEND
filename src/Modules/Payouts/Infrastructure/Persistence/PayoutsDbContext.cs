using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Payouts.Domain.Entities;
using URGuru.Modules.Payouts.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Payouts.Infrastructure.Persistence;

public sealed class PayoutsDbContext(DbContextOptions<PayoutsDbContext> options) : DbContext(options)
{
    public DbSet<TeacherEarning> TeacherEarning => Set<TeacherEarning>();
    public DbSet<PayoutBatch> PayoutBatch => Set<PayoutBatch>();
    public DbSet<PayoutItem> PayoutItem => Set<PayoutItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("payouts");
        modelBuilder.ApplyConfiguration(new TeacherEarningConfiguration());
        modelBuilder.ApplyConfiguration(new PayoutBatchConfiguration());
        modelBuilder.ApplyConfiguration(new PayoutItemConfiguration());
    }
}
