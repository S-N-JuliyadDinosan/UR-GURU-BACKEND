using Microsoft.EntityFrameworkCore;
using URGuru.Modules.LearningResources.Domain.Entities;
using URGuru.Modules.LearningResources.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.LearningResources.Infrastructure.Persistence;

public sealed class LearningResourcesDbContext(DbContextOptions<LearningResourcesDbContext> options) : DbContext(options)
{
    public DbSet<LearningResource> LearningResource => Set<LearningResource>();
    public DbSet<ResourceVersion> ResourceVersion => Set<ResourceVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("learningresources");
        modelBuilder.ApplyConfiguration(new LearningResourceConfiguration());
        modelBuilder.ApplyConfiguration(new ResourceVersionConfiguration());
    }
}
