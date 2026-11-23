using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class ClassScheduleConfiguration : IEntityTypeConfiguration<ClassSchedule>
{
    public void Configure(EntityTypeBuilder<ClassSchedule> b)
    {
        b.ToTable("ClassSchedule", "classes");
        b.HasKey(e => e.ScheduleId);
        b.Property(e => e.ScheduleId).ValueGeneratedNever();
        b.Property(e => e.ScheduleId).HasColumnType("uniqueidentifier");
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Weekday).HasColumnType("tinyint");
        b.Property(e => e.LocalStart).HasColumnType("time");
        b.Property(e => e.Timezone).HasColumnType("nvarchar(64)");
        b.Property(e => e.LocalEnd).HasColumnType("time");
        b.Property(e => e.EffectiveFromDate).HasColumnType("date");
        b.Property(e => e.EffectiveToDate).HasColumnType("date");
        b.Property(e => e.IsActive).HasColumnType("bit");
        b.HasOne<ClassBatch>().WithMany().HasForeignKey(e => e.BatchId).OnDelete(DeleteBehavior.NoAction);
    }
}
