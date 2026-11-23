using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class TeacherVerificationConfiguration : IEntityTypeConfiguration<TeacherVerification>
{
    public void Configure(EntityTypeBuilder<TeacherVerification> b)
    {
        b.ToTable("TeacherVerification", "profiles");
        b.HasKey(e => e.VerificationId);
        b.Property(e => e.VerificationId).ValueGeneratedNever();
        b.Property(e => e.VerificationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ReviewerUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Status).HasColumnType("nvarchar(32)");
        b.Property(e => e.EvidenceRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.ReviewedAt).HasColumnType("datetime");
        b.Property(e => e.SubmittedAt).HasColumnType("datetime");
        b.Property(e => e.EvidenceType).HasColumnType("nvarchar(40)");
        b.Property(e => e.DecisionReasonRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.ExpiresAt).HasColumnType("datetime");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasOne<TeacherProfile>().WithMany().HasForeignKey(e => e.TeacherId).OnDelete(DeleteBehavior.NoAction);
    }
}
