using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Profiles.Domain.Entities;

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Configurations;

internal sealed class StudentLearningPreferenceConfiguration : IEntityTypeConfiguration<StudentLearningPreference>
{
    public void Configure(EntityTypeBuilder<StudentLearningPreference> b)
    {
        b.ToTable("StudentLearningPreference", "profiles");
        b.HasKey(x => x.StudentId);
        b.Property(x => x.StudentId).ValueGeneratedNever();
        b.Property(x => x.PreferredMediumCode).HasMaxLength(8);
        b.HasOne<StudentProfile>().WithOne().HasForeignKey<StudentLearningPreference>(x => x.StudentId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
