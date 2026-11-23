using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence;

public sealed class ProfilesDbContext(DbContextOptions<ProfilesDbContext> options) : DbContext(options)
{
    public DbSet<StudentLearningPreference> StudentLearningPreference => Set<StudentLearningPreference>();
    public DbSet<VerificationEvidence> VerificationEvidence => Set<VerificationEvidence>();
    public DbSet<StudentProfile> StudentProfile => Set<StudentProfile>();
    public DbSet<GuardianContact> GuardianContact => Set<GuardianContact>();
    public DbSet<TeacherProfile> TeacherProfile => Set<TeacherProfile>();
    public DbSet<TeacherVerification> TeacherVerification => Set<TeacherVerification>();
    public DbSet<TeacherSubject> TeacherSubject => Set<TeacherSubject>();
    public DbSet<IdentityCheck> IdentityCheck => Set<IdentityCheck>();
    public DbSet<StudentSubject> StudentSubject => Set<StudentSubject>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("profiles");
        modelBuilder.ApplyConfiguration(new StudentLearningPreferenceConfiguration());
        modelBuilder.ApplyConfiguration(new VerificationEvidenceConfiguration());
        modelBuilder.ApplyConfiguration(new StudentProfileConfiguration());
        modelBuilder.ApplyConfiguration(new GuardianContactConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherProfileConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherVerificationConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherSubjectConfiguration());
        modelBuilder.ApplyConfiguration(new IdentityCheckConfiguration());
        modelBuilder.ApplyConfiguration(new StudentSubjectConfiguration());
    }
}
