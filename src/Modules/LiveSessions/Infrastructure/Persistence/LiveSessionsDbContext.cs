using Microsoft.EntityFrameworkCore;
using URGuru.Modules.LiveSessions.Domain.Entities;
using URGuru.Modules.LiveSessions.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.LiveSessions.Infrastructure.Persistence;

public sealed class LiveSessionsDbContext(DbContextOptions<LiveSessionsDbContext> options) : DbContext(options)
{
    public DbSet<LiveSession> LiveSession => Set<LiveSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("livesessions");
        modelBuilder.ApplyConfiguration(new LiveSessionConfiguration());
    }
}
