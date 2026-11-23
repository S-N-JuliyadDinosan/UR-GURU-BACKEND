using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain.Entities;

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class SyllabusVersionConfiguration : IEntityTypeConfiguration<SyllabusVersion>
{
    public void Configure(EntityTypeBuilder<SyllabusVersion> b)
    {
        b.ToTable("SyllabusVersion", "catalog");
        b.HasKey(e => e.SyllabusId);
        b.Property(e => e.SyllabusId).ValueGeneratedNever();
        b.Property(e => e.SyllabusId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VersionCode).HasColumnType("nvarchar(32)");
        b.Property(e => e.EffectiveYear).HasColumnType("int");
        b.Property(e => e.ApprovalStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.EffectiveUntilYear).HasColumnType("int");
        b.Property(e => e.IsCurrent).HasColumnType("bit");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
        b.HasOne<Subject>().WithMany().HasForeignKey(e => e.SubjectId).OnDelete(DeleteBehavior.NoAction);
    }
}
