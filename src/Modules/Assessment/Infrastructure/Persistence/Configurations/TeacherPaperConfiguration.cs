using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class TeacherPaperConfiguration : IEntityTypeConfiguration<TeacherPaper>
{
    public void Configure(EntityTypeBuilder<TeacherPaper> b)
    {
        b.ToTable("TeacherPaper", "assessment");
        b.HasKey(e => e.TeacherPaperId);
        b.Property(e => e.TeacherPaperId).ValueGeneratedNever();
        b.Property(e => e.TeacherPaperId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.Title).HasColumnType("nvarchar(220)");
        b.Property(e => e.Description).HasColumnType("nvarchar(500)");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
        b.Property(e => e.ArchivedAt).HasColumnType("datetime");
    }
}
