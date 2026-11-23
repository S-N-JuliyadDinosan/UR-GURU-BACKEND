using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class StudentProfileConfiguration : IEntityTypeConfiguration<StudentProfile>
{
    public void Configure(EntityTypeBuilder<StudentProfile> b)
    {
        b.ToTable("StudentProfile", "profiles");
        b.HasKey(e => e.StudentId);
        b.Property(e => e.StudentId).ValueGeneratedNever();
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.HasIndex(e => e.UserId).IsUnique();
        b.Property(e => e.Grade).HasColumnType("smallint");
        b.Property(e => e.StreamId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.BirthDate).HasColumnType("date");
        b.Property(e => e.ExpectedExamYear).HasColumnType("smallint");
        b.Property(e => e.ProfileStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.RegisteredAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
    }
}
