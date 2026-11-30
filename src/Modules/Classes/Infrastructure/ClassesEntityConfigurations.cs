using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Modules.Classes.Infrastructure;

public sealed class ClassesEntityConfigurations :
    IEntityTypeConfiguration<ClassOffering>,
    IEntityTypeConfiguration<ClassSubject>,
    IEntityTypeConfiguration<ClassBatch>,
    IEntityTypeConfiguration<BatchSchedule>,
    IEntityTypeConfiguration<BatchSeatReservation>,
    IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<ClassOffering> builder)
    {
        builder.ToTable("ClassOfferings", "classes");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.ClassCode).HasMaxLength(16).IsRequired();
        builder.HasIndex(c => c.ClassCode).IsUnique();
        builder.Property(c => c.Title).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(2000).IsRequired();
        builder.Property(c => c.Medium).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Grade).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(c => c.ChangesRequested).HasMaxLength(1000);

        builder.ToTable(t => t.HasCheckConstraint("CK_ClassOfferings_Grade", "[Grade] IN (12, 13)"));

        builder.HasMany(c => c.ClassSubjects)
            .WithOne(cs => cs.ClassOffering)
            .HasForeignKey(cs => cs.ClassOfferingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(c => c.ClassBatches)
            .WithOne(b => b.ClassOffering)
            .HasForeignKey(b => b.ClassOfferingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.TeacherProfileId);
        builder.HasIndex(c => new { c.TeacherProfileId, c.Status });
        builder.HasIndex(c => new { c.Status, c.Grade, c.Medium });
    }

    public void Configure(EntityTypeBuilder<ClassSubject> builder)
    {
        builder.ToTable("ClassSubjects", "classes");
        builder.HasKey(cs => new { cs.ClassOfferingId, cs.SubjectId });
        builder.HasIndex(cs => new { cs.SubjectId, cs.ClassOfferingId });
    }

    public void Configure(EntityTypeBuilder<ClassBatch> builder)
    {
        builder.ToTable("ClassBatches", "classes");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.BatchName).HasMaxLength(100).IsRequired();
        builder.Property(b => b.Capacity).IsRequired().HasDefaultValue(20);
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(b => b.RowVersion).IsRowVersion();

        builder.ToTable(t => t.HasCheckConstraint("CK_ClassBatches_Capacity", "[Capacity] BETWEEN 1 AND 20"));

        builder.HasMany(b => b.BatchSchedules)
            .WithOne(s => s.Batch)
            .HasForeignKey(s => s.BatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(b => b.Enrollments)
            .WithOne(e => e.Batch)
            .HasForeignKey(e => e.BatchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.SeatReservations)
            .WithOne(r => r.Batch)
            .HasForeignKey(r => r.BatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => new { b.ClassOfferingId, b.Status });
    }

    public void Configure(EntityTypeBuilder<BatchSchedule> builder)
    {
        builder.ToTable("BatchSchedules", "classes");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.DayOfWeek).IsRequired();
        builder.Property(s => s.StartTime).IsRequired();
        builder.Property(s => s.EndTime).IsRequired();
        builder.Property(s => s.TimeZoneId).HasMaxLength(50).IsRequired().HasDefaultValue("Asia/Colombo");

        builder.HasIndex(s => new { s.BatchId, s.DayOfWeek });
    }

    public void Configure(EntityTypeBuilder<BatchSeatReservation> builder)
    {
        builder.ToTable("BatchSeatReservations", "classes");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.HasIndex(r => new { r.BatchId, r.Status, r.ExpiresAtUtc });
        builder.HasIndex(r => r.StudentId);
    }

    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("Enrollments", "classes");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(e => e.HoldReason).HasMaxLength(500);

        builder.HasIndex(e => new { e.BatchId, e.StudentId, e.Status });
        builder.HasIndex(e => e.StudentId);
        builder.HasIndex(e => e.OrderId);
    }
}
