using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class ClassOfferingConfiguration : IEntityTypeConfiguration<ClassOffering>
{
    public void Configure(EntityTypeBuilder<ClassOffering> b)
    {
        b.ToTable("ClassOffering", "classes");
        b.HasKey(e => e.ClassId);
        b.Property(e => e.ClassId).ValueGeneratedNever();
        b.Property(e => e.ClassId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SyllabusId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.Title).HasColumnType("nvarchar(200)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.DescriptionRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.TrialAvailable).HasColumnType("bit");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
    }
}
