using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Safeguarding.Domain.Entities;
using URGuru.Modules.Safeguarding.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence;

public sealed class SafeguardingDbContext(DbContextOptions<SafeguardingDbContext> options) : DbContext(options)
{
    public DbSet<ConsentRecord> ConsentRecord => Set<ConsentRecord>();
    public DbSet<SafetyReport> SafetyReport => Set<SafetyReport>();
    public DbSet<SafetyCaseEvent> SafetyCaseEvent => Set<SafetyCaseEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("safeguarding");
        modelBuilder.ApplyConfiguration(new ConsentRecordConfiguration());
        modelBuilder.ApplyConfiguration(new SafetyReportConfiguration());
        modelBuilder.ApplyConfiguration(new SafetyCaseEventConfiguration());
    }
}
