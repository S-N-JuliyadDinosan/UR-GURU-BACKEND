using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class VerificationEvidenceConfiguration : IEntityTypeConfiguration<VerificationEvidence>
{
    public void Configure(EntityTypeBuilder<VerificationEvidence> b)
    {
        b.ToTable("VerificationEvidence", "profiles", table =>
            table.HasCheckConstraint("CK_VerificationEvidence_OneOwner",
                "([TeacherVerificationId] IS NOT NULL AND [IdentityCheckId] IS NULL) OR " +
                "([TeacherVerificationId] IS NULL AND [IdentityCheckId] IS NOT NULL)"));
        b.HasKey(x => x.EvidenceId);
        b.Property(x => x.EvidenceId).ValueGeneratedNever();
        b.HasIndex(x => x.UploadId).IsUnique();
        b.Property(x => x.EvidenceType).HasMaxLength(48).IsRequired();
        b.HasOne<TeacherVerification>().WithMany().HasForeignKey(x => x.TeacherVerificationId)
            .OnDelete(DeleteBehavior.NoAction);
        b.HasOne<IdentityCheck>().WithMany().HasForeignKey(x => x.IdentityCheckId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
