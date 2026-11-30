using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Modules.Profiles.Infrastructure;

public sealed class ProfilesEntityConfigurations :
    IEntityTypeConfiguration<StudentProfile>,
    IEntityTypeConfiguration<TeacherProfile>,
    IEntityTypeConfiguration<TeacherIdentityDocument>,
    IEntityTypeConfiguration<TeacherVerificationReview>
{
    public void Configure(EntityTypeBuilder<StudentProfile> builder)
    {
        builder.ToTable("StudentProfiles", "profiles");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.UserId).IsUnique();
        builder.Property(p => p.StudentCode).HasMaxLength(16).IsRequired();
        builder.HasIndex(p => p.StudentCode).IsUnique();
        builder.Property(p => p.Medium).HasMaxLength(20).IsRequired();
        builder.Property(p => p.School).HasMaxLength(200);
        builder.Property(p => p.District).HasMaxLength(100);
    }

    public void Configure(EntityTypeBuilder<TeacherProfile> builder)
    {
        builder.ToTable("TeacherProfiles", "profiles");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.UserId).IsUnique();
        builder.HasIndex(p => new { p.VerificationStatus, p.Id });
        builder.Property(p => p.IsPubliclyListed).HasDefaultValue(true);
        builder.Property(p => p.TeacherCode).HasMaxLength(16).IsRequired();
        builder.Property(p => p.ClosureReason).HasMaxLength(500);
        builder.HasIndex(p => p.TeacherCode).IsUnique();
        builder.Property(p => p.Headline).HasMaxLength(200);
        builder.Property(p => p.Bio).HasMaxLength(2000);
        builder.Property(p => p.NicNumber).HasMaxLength(20).IsRequired();
        builder.Property(p => p.ContactNumber).HasMaxLength(30);
        builder.Property(p => p.DistrictCity).HasMaxLength(100);
        builder.Property(p => p.NicCheckStatus).HasMaxLength(40);
        builder.Property(p => p.ApplicationStage).HasMaxLength(30);
        builder.Property(p => p.CurrentOccupation).HasMaxLength(200);
        builder.Property(p => p.TeachingMedium).HasMaxLength(20);
        builder.Property(p => p.InformationRequest).HasMaxLength(1000);
        builder.Property(p => p.ApplicationVersion).IsConcurrencyToken();
        builder.HasIndex(p => p.NicNumber);

        builder.HasMany(p => p.IdentityDocuments)
            .WithOne(d => d.TeacherProfile)
            .HasForeignKey(d => d.TeacherProfileId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.VerificationReviews)
            .WithOne(r => r.TeacherProfile)
            .HasForeignKey(r => r.TeacherProfileId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<TeacherIdentityDocument> builder)
    {
        builder.ToTable("TeacherIdentityDocuments", "profiles");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.DocumentType).HasMaxLength(50).IsRequired();
        builder.Property(d => d.SecureStorageKey).HasMaxLength(500).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
    }

    public void Configure(EntityTypeBuilder<TeacherVerificationReview> builder)
    {
        builder.ToTable("TeacherVerificationReviews", "profiles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.ReviewNotes).HasMaxLength(1000);
    }
}
