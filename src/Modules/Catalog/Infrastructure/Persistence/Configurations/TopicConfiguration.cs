using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> b)
    {
        b.ToTable("Topic", "catalog");
        b.HasKey(e => e.TopicId);
        b.Property(e => e.TopicId).ValueGeneratedNever();
        b.Property(e => e.TopicId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SyllabusId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ParentTopicId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Code).HasColumnType("nvarchar(60)");
        b.Property(e => e.Name).HasColumnType("nvarchar(180)");
        b.Property(e => e.Description).HasColumnType("nvarchar(256)");
        b.Property(e => e.SortOrder).HasColumnType("int");
        b.Property(e => e.IsActive).HasColumnType("bit");
        b.HasOne<SyllabusVersion>().WithMany().HasForeignKey(e => e.SyllabusId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Topic>().WithMany().HasForeignKey(e => e.ParentTopicId).OnDelete(DeleteBehavior.NoAction);
    }
}
