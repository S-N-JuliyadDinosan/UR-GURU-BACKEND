using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Modules.Classes.Infrastructure;

public sealed class TrialBookingConfiguration : IEntityTypeConfiguration<TrialBooking>
{
    public void Configure(EntityTypeBuilder<TrialBooking> builder)
    {
        builder.ToTable("TrialBookings", "classes");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(t => t.Note).HasMaxLength(500);
        builder.HasOne(t => t.Batch).WithMany().HasForeignKey(t => t.BatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.StudentId, t.Status });
        builder.HasIndex(t => new { t.LiveSessionId, t.StudentId });
    }
}
