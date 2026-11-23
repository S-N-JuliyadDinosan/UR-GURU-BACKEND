using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Classes.Domain.Entities;
using URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Classes.Infrastructure.Persistence;

public sealed class ClassesDbContext(DbContextOptions<ClassesDbContext> options) : DbContext(options)
{
    public DbSet<ClassOffering> ClassOffering => Set<ClassOffering>();
    public DbSet<ClassBatch> ClassBatch => Set<ClassBatch>();
    public DbSet<ClassSchedule> ClassSchedule => Set<ClassSchedule>();
    public DbSet<SeatHold> SeatHold => Set<SeatHold>();
    public DbSet<Enrollment> Enrollment => Set<Enrollment>();
    public DbSet<Attendance> Attendance => Set<Attendance>();
    public DbSet<DemoVideo> DemoVideo => Set<DemoVideo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("classes");
        modelBuilder.ApplyConfiguration(new ClassOfferingConfiguration());
        modelBuilder.ApplyConfiguration(new ClassBatchConfiguration());
        modelBuilder.ApplyConfiguration(new ClassScheduleConfiguration());
        modelBuilder.ApplyConfiguration(new SeatHoldConfiguration());
        modelBuilder.ApplyConfiguration(new EnrollmentConfiguration());
        modelBuilder.ApplyConfiguration(new AttendanceConfiguration());
        modelBuilder.ApplyConfiguration(new DemoVideoConfiguration());
    }
}
