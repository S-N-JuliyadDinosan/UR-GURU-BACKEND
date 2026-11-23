using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Catalog.Domain;
using StreamEntity = URGuru.Modules.Catalog.Domain.Stream;

namespace URGuru.Modules.Catalog.Infrastructure;

public sealed class CatalogEntityConfigurations :
    IEntityTypeConfiguration<StreamEntity>,
    IEntityTypeConfiguration<Subject>,
    IEntityTypeConfiguration<StreamSubject>,
    IEntityTypeConfiguration<SyllabusVersion>,
    IEntityTypeConfiguration<Topic>,
    IEntityTypeConfiguration<StudentSubject>
{
    public void Configure(EntityTypeBuilder<StreamEntity> builder)
    {
        builder.ToTable("Streams", "catalog");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(s => s.Code).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(500);
    }

    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("Subjects", "catalog");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(s => s.Code).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();

        builder.HasMany(s => s.SyllabusVersions)
            .WithOne(v => v.Subject)
            .HasForeignKey(v => v.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.StudentSubjects)
            .WithOne(ss => ss.Subject)
            .HasForeignKey(ss => ss.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<StreamSubject> builder)
    {
        builder.ToTable("StreamSubjects", "catalog");
        builder.HasKey(ss => new { ss.StreamId, ss.SubjectId });

        builder.HasOne(ss => ss.Stream)
            .WithMany(s => s.StreamSubjects)
            .HasForeignKey(ss => ss.StreamId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ss => ss.Subject)
            .WithMany(s => s.StreamSubjects)
            .HasForeignKey(ss => ss.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<SyllabusVersion> builder)
    {
        builder.ToTable("SyllabusVersions", "catalog");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.VersionName).HasMaxLength(100).IsRequired();

        builder.HasMany(v => v.Topics)
            .WithOne(t => t.SyllabusVersion)
            .HasForeignKey(t => t.SyllabusVersionId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<Topic> builder)
    {
        builder.ToTable("Topics", "catalog");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();
    }

    public void Configure(EntityTypeBuilder<StudentSubject> builder)
    {
        builder.ToTable("StudentSubjects", "catalog");
        builder.HasKey(ss => ss.Id);
        builder.HasIndex(ss => new { ss.StudentProfileId, ss.SubjectId }).IsUnique();
    }
}
