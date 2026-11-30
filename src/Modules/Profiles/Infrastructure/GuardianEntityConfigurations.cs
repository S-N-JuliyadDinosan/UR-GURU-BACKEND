using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Modules.Profiles.Infrastructure;

public sealed class GuardianEntityConfigurations :
    IEntityTypeConfiguration<GuardianContact>,
    IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<GuardianContact> builder)
    {
        builder.ToTable("GuardianContacts", "profiles");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.FullNameEncrypted).HasMaxLength(1024).IsRequired();
        builder.Property(g => g.RelationshipCode).HasMaxLength(24).IsRequired();
        builder.Property(g => g.PhoneEncrypted).HasMaxLength(1024);
        builder.Property(g => g.EmailEncrypted).HasMaxLength(1024);
        builder.Property(g => g.PreferredContactMethod).HasMaxLength(24).IsRequired();
        builder.Property(g => g.ConsentContactStatus).HasMaxLength(24).IsRequired();
        builder.Property(g => g.SuspensionReason).HasMaxLength(500);
        builder.HasOne<StudentProfile>().WithMany().HasForeignKey(g => g.StudentProfileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(g => g.Consents).WithOne(c => c.GuardianContact).HasForeignKey(c => c.GuardianContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(g => new { g.StudentProfileId, g.RemovedAtUtc });
    }

    public void Configure(EntityTypeBuilder<ConsentRecord> builder)
    {
        builder.ToTable("ConsentRecords", "profiles");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.PurposeCode).HasMaxLength(48).IsRequired();
        builder.Property(c => c.PolicyVersion).HasMaxLength(32).IsRequired();
        builder.Property(c => c.CapturedByMethod).HasMaxLength(24).IsRequired();
        builder.Property(c => c.EvidenceRef).HasMaxLength(256);
        builder.Property(c => c.ConsentStatus).HasMaxLength(24).IsRequired();
        builder.Property(c => c.RevocationReason).HasMaxLength(500);
        builder.HasOne<StudentProfile>().WithMany().HasForeignKey(c => c.StudentProfileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.GuardianContactId, c.PurposeCode, c.ConsentStatus });
    }
}
