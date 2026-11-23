using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> b)
    {
        b.ToTable("Enrollment", "classes");
        b.HasKey(e => e.EnrollmentId);
        b.Property(e => e.EnrollmentId).ValueGeneratedNever();
        b.Property(e => e.EnrollmentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.EntitlementId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.ActivatedAt).HasColumnType("datetime");
        b.Property(e => e.AccessEndsAt).HasColumnType("datetime");
        b.Property(e => e.CancelledAt).HasColumnType("datetime");
        b.Property(e => e.CancellationReasonCode).HasColumnType("nvarchar(48)");
        b.HasOne<ClassBatch>().WithMany().HasForeignKey(e => e.BatchId).OnDelete(DeleteBehavior.NoAction);
    }
}
