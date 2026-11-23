using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.ToTable("Subject", "catalog");
        b.HasKey(e => e.SubjectId);
        b.Property(e => e.SubjectId).ValueGeneratedNever();
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Code).HasColumnType("nvarchar(32)");
        b.HasIndex(e => e.Code).IsUnique();
        b.Property(e => e.Name).HasColumnType("nvarchar(120)");
        b.Property(e => e.Description).HasColumnType("nvarchar(256)");
        b.Property(e => e.IsActive).HasColumnType("bit");
    }
}
