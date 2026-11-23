using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class GuardianContactConfiguration : IEntityTypeConfiguration<GuardianContact>
{
    public void Configure(EntityTypeBuilder<GuardianContact> b)
    {
        b.ToTable("GuardianContact", "profiles");
        b.HasKey(e => e.GuardianId);
        b.Property(e => e.GuardianId).ValueGeneratedNever();
        b.Property(e => e.GuardianId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ContactMethod).HasColumnType("nvarchar(24)");
        b.Property(e => e.ContactValueEncrypted).HasColumnType("nvarchar(512)");
        b.Property(e => e.VerifiedAt).HasColumnType("datetime");
        b.Property(e => e.RelationshipCode).HasColumnType("nvarchar(24)");
        b.Property(e => e.FullNameEncrypted).HasColumnType("nvarchar(512)");
        b.Property(e => e.ConsentContactStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasOne<StudentProfile>().WithMany().HasForeignKey(e => e.StudentId).OnDelete(DeleteBehavior.NoAction);
    }
}
