using Stream = URGuru.Modules.Catalog.Domain.Entities.Stream;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class StreamConfiguration : IEntityTypeConfiguration<Stream>
{
    public void Configure(EntityTypeBuilder<Stream> b)
    {
        b.ToTable("Stream", "catalog");
        b.HasKey(e => e.StreamId);
        b.Property(e => e.StreamId).ValueGeneratedNever();
        b.Property(e => e.StreamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Code).HasColumnType("nvarchar(32)");
        b.HasIndex(e => e.Code).IsUnique();
        b.Property(e => e.Name).HasColumnType("nvarchar(120)");
        b.Property(e => e.LaunchEnabled).HasColumnType("bit");
        b.Property(e => e.Description).HasColumnType("nvarchar(256)");
        b.Property(e => e.SortOrder).HasColumnType("int");
        b.Property(e => e.IsActive).HasColumnType("bit");
    }
}
