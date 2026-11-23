using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class StudentSubjectConfiguration : IEntityTypeConfiguration<StudentSubject>
{
    public void Configure(EntityTypeBuilder<StudentSubject> b)
    {
        b.ToTable("StudentSubject", "profiles");
        b.HasKey(e => e.StudentSubjectId);
        b.Property(e => e.StudentSubjectId).ValueGeneratedNever();
        b.Property(e => e.StudentSubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AcademicYear).HasColumnType("smallint");
        b.Property(e => e.SelectedAt).HasColumnType("datetime");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasOne<StudentProfile>().WithMany().HasForeignKey(e => e.StudentId).OnDelete(DeleteBehavior.NoAction);
    }
}
