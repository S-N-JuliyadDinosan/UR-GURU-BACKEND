using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Safeguarding.Domain.Entities;

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence.Configurations;

internal sealed class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> b)
    {
        b.ToTable("ConsentRecord", "safeguarding");
        b.HasKey(e => e.ConsentId);
        b.Property(e => e.ConsentId).ValueGeneratedNever();
        b.Property(e => e.ConsentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.UserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.GuardianId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PolicyVersion).HasColumnType("nvarchar(32)");
        b.Property(e => e.PurposeCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.EvidenceRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.GrantedAt).HasColumnType("datetime");
        b.Property(e => e.RevokedAt).HasColumnType("datetime");
        b.Property(e => e.LegalBasisCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.ConsentStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.CapturedByMethod).HasColumnType("nvarchar(24)");
        b.Property(e => e.VerifiedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
    }
}
