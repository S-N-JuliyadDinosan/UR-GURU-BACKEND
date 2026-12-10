using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain;

namespace URGuru.Modules.Assessment.Infrastructure;

public sealed class AssessmentEntityConfigurations :
    IEntityTypeConfiguration<XactExam>,
    IEntityTypeConfiguration<XactExamQuestion>,
    IEntityTypeConfiguration<XactAttempt>,
    IEntityTypeConfiguration<XactAttemptAnswer>,
    IEntityTypeConfiguration<XactAssignment>,
    IEntityTypeConfiguration<XactAssignmentStudent>
{
    public void Configure(EntityTypeBuilder<XactExam> builder)
    {
        builder.ToTable("XactExams", "xact");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ExamType).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Medium).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Title).HasMaxLength(200).IsRequired();
        builder.Property(e => e.SourcePaperId).HasMaxLength(100);
        builder.Property(e => e.ScoringPolicyVersion).HasMaxLength(100).IsRequired();
        builder.Property(e => e.MarksPerCorrect).HasPrecision(6, 2);
        builder.Property(e => e.NegativeMarksPerIncorrect).HasPrecision(6, 2);
        builder.Property(e => e.MaxScore).HasPrecision(8, 2);
        builder.Property(e => e.RevealPolicy).HasMaxLength(60).IsRequired();
        builder.Property(e => e.RequestedDifficulty).HasMaxLength(30);
        builder.Property(e => e.ClientRequestId).HasMaxLength(100);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_XactExams_Duration", "[DurationMinutes] > 0");
            t.HasCheckConstraint("CK_XactExams_Questions", "[QuestionCount] >= 0");
        });

        builder.HasMany(e => e.Questions)
            .WithOne(q => q.Exam)
            .HasForeignKey(q => q.ExamId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(e => e.Attempts)
            .WithOne(a => a.Exam)
            .HasForeignKey(a => a.ExamId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.SubjectId, e.Status });
        builder.HasIndex(e => e.OwnerTeacherId);
        builder.HasIndex(e => new { e.OwnerStudentId, e.ClientRequestId })
            .IsUnique()
            .HasFilter("[OwnerStudentId] IS NOT NULL AND [ClientRequestId] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<XactExamQuestion> builder)
    {
        builder.ToTable("XactExamQuestions", "xact");
        builder.HasKey(q => q.Id);
        builder.Property(q => q.ExternalQuestionId).HasMaxLength(100).IsRequired();
        builder.Property(q => q.TranslationId).HasMaxLength(100).IsRequired();
        builder.Property(q => q.AnswerKeyVersionId).HasMaxLength(100).IsRequired();
        builder.Property(q => q.TopicId).HasMaxLength(100).IsRequired();
        builder.Property(q => q.TopicName).HasMaxLength(200).IsRequired();
        builder.Property(q => q.Difficulty).HasMaxLength(30);
        builder.Property(q => q.SourceAttribution).HasMaxLength(300).IsRequired();
        builder.Property(q => q.StemSnapshot).IsRequired();
        builder.Property(q => q.OptionsJsonSnapshot).IsRequired();
        builder.Property(q => q.CorrectOptionIdSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(q => q.PermittedSnapshotReference).HasMaxLength(500);

        builder.HasIndex(q => new { q.ExamId, q.Position }).IsUnique();
        builder.HasIndex(q => new { q.ExamId, q.ExternalQuestionId }).IsUnique();
        builder.HasIndex(q => new { q.ExamId, q.ExternalQuestionSourceId, q.ExternalQuestionId }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<XactAttempt> builder)
    {
        builder.ToTable("XactAttempts", "xact");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(a => a.Score).HasPrecision(8, 2);
        builder.Property(a => a.MaxScore).HasPrecision(8, 2);
        builder.Property(a => a.PolicyVersionSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(a => a.RowVersion).IsRowVersion();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_XactAttempts_Counts", "[CorrectCount] >= 0 AND [IncorrectCount] >= 0 AND [UnansweredCount] >= 0");
        });

        builder.HasMany(a => a.Answers)
            .WithOne(ans => ans.Attempt)
            .HasForeignKey(ans => ans.AttemptId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.ExamId, a.StudentId, a.Status });
        builder.HasIndex(a => a.StudentId);
    }

    public void Configure(EntityTypeBuilder<XactAttemptAnswer> builder)
    {
        builder.ToTable("XactAttemptAnswers", "xact");
        builder.HasKey(ans => ans.Id);
        builder.Property(ans => ans.SelectedOption).HasMaxLength(100);
        builder.Property(ans => ans.LastIdempotencyKey).HasMaxLength(100);

        builder.HasOne(ans => ans.ExamQuestion)
            .WithMany()
            .HasForeignKey(ans => ans.ExamQuestionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(ans => new { ans.AttemptId, ans.ExamQuestionId }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<XactAssignment> builder)
    {
        builder.ToTable("XactAssignments", "xact");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.HasOne(a => a.Exam)
            .WithMany()
            .HasForeignKey(a => a.ExamId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.AssignmentStudents)
            .WithOne(s => s.Assignment)
            .HasForeignKey(s => s.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.TeacherProfileId, a.ExamId });
        builder.HasIndex(a => a.BatchId);
    }

    public void Configure(EntityTypeBuilder<XactAssignmentStudent> builder)
    {
        builder.ToTable("XactAssignmentStudents", "xact");
        builder.HasKey(s => s.Id);

        builder.HasIndex(s => new { s.AssignmentId, s.StudentId }).IsUnique();
        builder.HasIndex(s => s.StudentId);
    }
}
