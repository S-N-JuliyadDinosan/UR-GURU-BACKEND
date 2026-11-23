using Stream = URGuru.Modules.Catalog.Domain.Entities.Stream;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class StreamSubjectConfiguration : IEntityTypeConfiguration<StreamSubject>
{
    public void Configure(EntityTypeBuilder<StreamSubject> b)
    {
        b.ToTable("StreamSubject", "catalog");
        b.HasKey(e => e.StreamSubjectId);
        b.Property(e => e.StreamSubjectId).ValueGeneratedNever();
        b.Property(e => e.StreamSubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StreamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.IsMandatory).HasColumnType("bit");
        b.Property(e => e.LaunchEnabled).HasColumnType("bit");
        b.HasIndex(e => new { e.StreamId, e.SubjectId }).IsUnique();
        b.HasOne<Stream>().WithMany().HasForeignKey(e => e.StreamId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Subject>().WithMany().HasForeignKey(e => e.SubjectId).OnDelete(DeleteBehavior.NoAction);
    }
}
