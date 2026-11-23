using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class DemoVideoConfiguration : IEntityTypeConfiguration<DemoVideo>
{
    public void Configure(EntityTypeBuilder<DemoVideo> b)
    {
        b.ToTable("DemoVideo", "classes");
        b.HasKey(e => e.DemoVideoId);
        b.Property(e => e.DemoVideoId).ValueGeneratedNever();
        b.Property(e => e.DemoVideoId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ClassId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediaAssetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReviewerUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Title).HasColumnType("nvarchar(200)");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.ReviewStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.DurationSeconds).HasColumnType("int");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
        b.HasOne<ClassOffering>().WithMany().HasForeignKey(e => e.ClassId).OnDelete(DeleteBehavior.NoAction);
    }
}
