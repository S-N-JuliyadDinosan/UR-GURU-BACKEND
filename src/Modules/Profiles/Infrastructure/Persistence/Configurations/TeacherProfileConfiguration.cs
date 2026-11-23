using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class TeacherProfileConfiguration : IEntityTypeConfiguration<TeacherProfile>
{
    public void Configure(EntityTypeBuilder<TeacherProfile> b)
    {
        b.ToTable("TeacherProfile", "profiles");
        b.HasKey(e => e.TeacherId);
        b.Property(e => e.TeacherId).ValueGeneratedNever();
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.HasIndex(e => e.UserId).IsUnique();
        b.Property(e => e.PublicName).HasColumnType("nvarchar(150)");
        b.Property(e => e.Bio).HasColumnType("nvarchar(max)");
        b.Property(e => e.ApprovalStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.Headline).HasColumnType("nvarchar(200)");
        b.Property(e => e.TeachingExperienceYears).HasColumnType("smallint");
        b.Property(e => e.PublicProfilePhotoRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.VerifiedAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
    }
}
