using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Assessment.Domain.Entities;
using URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence;

public sealed class AssessmentDbContext(DbContextOptions<AssessmentDbContext> options) : DbContext(options)
{
    public DbSet<MockPreset> MockPreset => Set<MockPreset>();
    public DbSet<MockExam> MockExam => Set<MockExam>();
    public DbSet<MockExamTopic> MockExamTopic => Set<MockExamTopic>();
    public DbSet<MockExamItem> MockExamItem => Set<MockExamItem>();
    public DbSet<ExamAttempt> ExamAttempt => Set<ExamAttempt>();
    public DbSet<AttemptAnswer> AttemptAnswer => Set<AttemptAnswer>();
    public DbSet<ExamResult> ExamResult => Set<ExamResult>();
    public DbSet<TeacherPaper> TeacherPaper => Set<TeacherPaper>();
    public DbSet<TeacherPaperVersion> TeacherPaperVersion => Set<TeacherPaperVersion>();
    public DbSet<TeacherPaperItem> TeacherPaperItem => Set<TeacherPaperItem>();
    public DbSet<Assignment> Assignment => Set<Assignment>();
    public DbSet<AssignmentRecipient> AssignmentRecipient => Set<AssignmentRecipient>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("assessment");
        modelBuilder.ApplyConfiguration(new MockPresetConfiguration());
        modelBuilder.ApplyConfiguration(new MockExamConfiguration());
        modelBuilder.ApplyConfiguration(new MockExamTopicConfiguration());
        modelBuilder.ApplyConfiguration(new MockExamItemConfiguration());
        modelBuilder.ApplyConfiguration(new ExamAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new AttemptAnswerConfiguration());
        modelBuilder.ApplyConfiguration(new ExamResultConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherPaperConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherPaperVersionConfiguration());
        modelBuilder.ApplyConfiguration(new TeacherPaperItemConfiguration());
        modelBuilder.ApplyConfiguration(new AssignmentConfiguration());
        modelBuilder.ApplyConfiguration(new AssignmentRecipientConfiguration());
    }
}
