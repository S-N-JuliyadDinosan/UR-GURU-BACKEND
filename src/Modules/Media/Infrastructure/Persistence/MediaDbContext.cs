using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Media.Domain.Entities;
using URGuru.Modules.Media.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Media.Infrastructure.Persistence;

public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : DbContext(options)
{
    public DbSet<MediaAsset> MediaAsset => Set<MediaAsset>();
    public DbSet<ExplanationVideo> ExplanationVideo => Set<ExplanationVideo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("media");
        modelBuilder.ApplyConfiguration(new MediaAssetConfiguration());
        modelBuilder.ApplyConfiguration(new ExplanationVideoConfiguration());
    }
}
