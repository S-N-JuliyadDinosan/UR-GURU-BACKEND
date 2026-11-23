using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class TeacherSubjectConfiguration : IEntityTypeConfiguration<TeacherSubject>
{
    public void Configure(EntityTypeBuilder<TeacherSubject> b)
    {
        b.ToTable("TeacherSubject", "profiles");
        b.HasKey(e => e.TeacherSubjectId);
        b.Property(e => e.TeacherSubjectId).ValueGeneratedNever();
        b.Property(e => e.TeacherSubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.ApprovalStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.QualificationEvidenceRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.VerifiedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.TeacherId, e.SubjectId, e.MediumCode }).IsUnique();
        b.HasOne<TeacherProfile>().WithMany().HasForeignKey(e => e.TeacherId).OnDelete(DeleteBehavior.NoAction);
    }
}
