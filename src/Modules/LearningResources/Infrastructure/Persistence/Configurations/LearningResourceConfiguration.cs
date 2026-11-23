using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.LearningResources.Domain.Entities;

namespace URGuru.Modules.LearningResources.Infrastructure.Persistence.Configurations;

internal sealed class LearningResourceConfiguration : IEntityTypeConfiguration<LearningResource>
{
    public void Configure(EntityTypeBuilder<LearningResource> b)
    {
        b.ToTable("LearningResource", "learningresources");
        b.HasKey(e => e.ResourceId);
        b.Property(e => e.ResourceId).ValueGeneratedNever();
        b.Property(e => e.ResourceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ClassId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OwnerTeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Title).HasColumnType("nvarchar(200)");
        b.Property(e => e.Visibility).HasColumnType("nvarchar(24)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.Description).HasColumnType("nvarchar(500)");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
    }
}
