using Stream = URGuru.Modules.Catalog.Domain.Entities.Stream;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Catalog.Domain.Entities;
using URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Stream> Stream => Set<Stream>();
    public DbSet<Subject> Subject => Set<Subject>();
    public DbSet<StreamSubject> StreamSubject => Set<StreamSubject>();
    public DbSet<SyllabusVersion> SyllabusVersion => Set<SyllabusVersion>();
    public DbSet<Topic> Topic => Set<Topic>();
    public DbSet<CatalogTranslation> CatalogTranslation => Set<CatalogTranslation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("catalog");
        modelBuilder.ApplyConfiguration(new StreamConfiguration());
        modelBuilder.ApplyConfiguration(new SubjectConfiguration());
        modelBuilder.ApplyConfiguration(new StreamSubjectConfiguration());
        modelBuilder.ApplyConfiguration(new SyllabusVersionConfiguration());
        modelBuilder.ApplyConfiguration(new TopicConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogTranslationConfiguration());
    }
}
