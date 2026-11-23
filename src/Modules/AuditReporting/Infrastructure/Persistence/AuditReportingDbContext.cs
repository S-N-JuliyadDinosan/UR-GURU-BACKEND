using Microsoft.EntityFrameworkCore;
using URGuru.Modules.AuditReporting.Domain.Entities;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence;

public sealed class AuditReportingDbContext(DbContextOptions<AuditReportingDbContext> options) : DbContext(options)
{
    public DbSet<AuditReason> AuditReason => Set<AuditReason>();
    public DbSet<AuditEvent> AuditEvent => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("auditreporting");
        modelBuilder.ApplyConfiguration(new AuditReasonConfiguration());
        modelBuilder.ApplyConfiguration(new AuditEventConfiguration());
    }
}
