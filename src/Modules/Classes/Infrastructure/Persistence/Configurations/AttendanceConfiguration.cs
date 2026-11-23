using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class AttendanceConfiguration : IEntityTypeConfiguration<Attendance>
{
    public void Configure(EntityTypeBuilder<Attendance> b)
    {
        b.ToTable("Attendance", "classes");
        b.HasKey(e => e.AttendanceId);
        b.Property(e => e.AttendanceId).ValueGeneratedNever();
        b.Property(e => e.AttendanceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SessionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.StudentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.JoinedAt).HasColumnType("datetime");
        b.Property(e => e.LeftAt).HasColumnType("datetime");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.AttendanceSource).HasColumnType("nvarchar(24)");
        b.Property(e => e.CorrectedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CorrectionReason).HasColumnType("nvarchar(200)");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
    }
}
