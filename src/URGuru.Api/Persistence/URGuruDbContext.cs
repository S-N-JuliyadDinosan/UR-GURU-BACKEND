using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Assessment.Infrastructure;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Catalog.Infrastructure;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Classes.Infrastructure;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Commerce.Infrastructure;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Identity.Infrastructure;
using URGuru.Modules.LearningResources.Domain;
using URGuru.Modules.LearningResources.Infrastructure;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.LiveSessions.Infrastructure;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Media.Infrastructure;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Payouts.Infrastructure;
using URGuru.Modules.Profiles.Domain;
using URGuru.Modules.Profiles.Infrastructure;
using URGuru.Modules.QuestionBank.Domain;
using URGuru.Modules.QuestionBank.Infrastructure;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Notifications.Infrastructure;
using URGuru.Modules.Safeguarding.Domain;
using URGuru.Modules.Safeguarding.Infrastructure;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Community.Infrastructure;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.AuditReporting.Infrastructure;
using StreamEntity = URGuru.Modules.Catalog.Domain.Stream;

namespace URGuru.Api.Persistence;

public class URGuruDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>
{
    public URGuruDbContext(DbContextOptions<URGuruDbContext> options) : base(options)
    {
    }

    /// <summary>For provider-specific subclasses (e.g. <see cref="MySqlURGuruDbContext"/>) that keep their own migrations.</summary>
    protected URGuruDbContext(DbContextOptions options) : base(options)
    {
    }

    // Identity extra entities
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<EmailVerificationOtp> EmailVerificationOtps => Set<EmailVerificationOtp>();

    // Profiles entities
    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();
    public DbSet<TeacherProfile> TeacherProfiles => Set<TeacherProfile>();
    public DbSet<TeacherIdentityDocument> TeacherIdentityDocuments => Set<TeacherIdentityDocument>();
    public DbSet<TeacherVerificationReview> TeacherVerificationReviews => Set<TeacherVerificationReview>();
    public DbSet<TeacherApplicationSubject> TeacherApplicationSubjects => Set<TeacherApplicationSubject>();
    public DbSet<TeacherApplicationReview> TeacherApplicationReviews => Set<TeacherApplicationReview>();
    public DbSet<TeacherInterview> TeacherInterviews => Set<TeacherInterview>();
    public DbSet<TeacherFinalReview> TeacherFinalReviews => Set<TeacherFinalReview>();
    public DbSet<GuardianContact> GuardianContacts => Set<GuardianContact>();
    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();

    // Catalog entities
    public DbSet<StreamEntity> Streams => Set<StreamEntity>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<StreamSubject> StreamSubjects => Set<StreamSubject>();
    public DbSet<SyllabusVersion> SyllabusVersions => Set<SyllabusVersion>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<StudentSubject> StudentSubjects => Set<StudentSubject>();

    // Classes & Batches entities
    public DbSet<ClassOffering> ClassOfferings => Set<ClassOffering>();
    public DbSet<ClassSubject> ClassSubjects => Set<ClassSubject>();
    public DbSet<ClassBatch> ClassBatches => Set<ClassBatch>();
    public DbSet<BatchSchedule> BatchSchedules => Set<BatchSchedule>();
    public DbSet<BatchSeatReservation> BatchSeatReservations => Set<BatchSeatReservation>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();

    // Commerce entities
    public DbSet<PricingPolicy> PricingPolicies => Set<PricingPolicy>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<Refund> Refunds => Set<Refund>();

    // Payouts & Ledger entities
    public DbSet<TeacherEarning> TeacherEarnings => Set<TeacherEarning>();
    public DbSet<TeacherPayout> TeacherPayouts => Set<TeacherPayout>();
    public DbSet<FinancialLedgerEntry> FinancialLedgerEntries => Set<FinancialLedgerEntry>();

    // Media & LearningResources entities
    public DbSet<DemoVideo> DemoVideos => Set<DemoVideo>();
    public DbSet<LearningMaterial> LearningMaterials => Set<LearningMaterial>();

    // LiveSessions entities
    public DbSet<LiveSession> LiveSessions => Set<LiveSession>();
    public DbSet<LiveAttendance> LiveAttendances => Set<LiveAttendance>();

    // QuestionBank entities
    public DbSet<ExternalQuestionSource> ExternalQuestionSources => Set<ExternalQuestionSource>();

    // Assessment entities
    public DbSet<XactExam> XactExams => Set<XactExam>();
    public DbSet<XactExamQuestion> XactExamQuestions => Set<XactExamQuestion>();
    public DbSet<XactAttempt> XactAttempts => Set<XactAttempt>();
    public DbSet<XactAttemptAnswer> XactAttemptAnswers => Set<XactAttemptAnswer>();
    public DbSet<XactAssignment> XactAssignments => Set<XactAssignment>();
    public DbSet<XactAssignmentStudent> XactAssignmentStudents => Set<XactAssignmentStudent>();

    // Notifications entities
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<TutorMessage> TutorMessages => Set<TutorMessage>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<TrialBooking> TrialBookings => Set<TrialBooking>();

    // Safeguarding entities
    public DbSet<SupportCase> SupportCases => Set<SupportCase>();
    public DbSet<SupportCaseAction> SupportCaseActions => Set<SupportCaseAction>();

    // Community entities
    public DbSet<ForumPost> ForumPosts => Set<ForumPost>();
    public DbSet<ForumComment> ForumComments => Set<ForumComment>();
    public DbSet<ForumReport> ForumReports => Set<ForumReport>();

    // Audit entities
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Map Identity tables to "identity" schema
        builder.Entity<ApplicationUser>(b => b.ToTable("Users", "identity"));
        builder.Entity<ApplicationRole>(b => b.ToTable("Roles", "identity"));
        builder.Entity<IdentityUserRole<Guid>>(b => b.ToTable("UserRoles", "identity"));
        builder.Entity<IdentityUserClaim<Guid>>(b => b.ToTable("UserClaims", "identity"));
        builder.Entity<IdentityUserLogin<Guid>>(b => b.ToTable("UserLogins", "identity"));
        builder.Entity<IdentityRoleClaim<Guid>>(b => b.ToTable("RoleClaims", "identity"));
        builder.Entity<IdentityUserToken<Guid>>(b => b.ToTable("UserTokens", "identity"));

        // Module Configurations
        builder.ApplyConfigurationsFromAssembly(typeof(IdentityEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(ProfilesEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(CatalogEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(ClassesEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(CommerceEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(PayoutsEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(MediaEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(LearningResourcesEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(LiveSessionsEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(QuestionBankEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(AssessmentEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(NotificationsEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(SafeguardingEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(CommunityEntityConfigurations).Assembly);
        builder.ApplyConfigurationsFromAssembly(typeof(AuditReportingEntityConfigurations).Assembly);

        // Cross-Module Foreign Key Relationships
        builder.Entity<StudentProfile>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<StreamEntity>()
                .WithMany()
                .HasForeignKey(p => p.StreamId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeacherProfile>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.VerifiedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeacherVerificationReview>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TeacherApplicationSubject>(b =>
        {
            b.ToTable("TeacherApplicationSubjects", "profiles");
            b.HasKey(x => new { x.TeacherProfileId, x.SubjectId });
            b.HasOne<TeacherProfile>().WithMany().HasForeignKey(x => x.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TeacherApplicationReview>(b =>
        {
            b.ToTable("TeacherApplicationReviews", "profiles");
            b.HasKey(x => x.Id);
            b.Property(x => x.Decision).HasMaxLength(30);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.HasIndex(x => new { x.TeacherProfileId, x.ReviewedAtUtc });
            b.HasOne<TeacherProfile>().WithMany().HasForeignKey(x => x.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedByAdminId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TeacherInterview>(b =>
        {
            b.ToTable("TeacherInterviews", "profiles");
            b.HasKey(x => x.Id);
            b.Property(x => x.MeetLink).HasMaxLength(500);
            b.Property(x => x.Result).HasMaxLength(40);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.NotificationStatus).HasMaxLength(20);
            b.HasIndex(x => new { x.TeacherProfileId, x.CreatedAtUtc });
            b.HasOne<TeacherProfile>().WithMany().HasForeignKey(x => x.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ScheduledByHrId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ResultByHrId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TeacherFinalReview>(b =>
        {
            b.ToTable("TeacherFinalReviews", "profiles");
            b.HasKey(x => x.Id);
            b.Property(x => x.Decision).HasMaxLength(40);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.NotificationStatus).HasMaxLength(20);
            b.HasIndex(x => new { x.TeacherProfileId, x.ReviewedAtUtc });
            b.HasOne<TeacherProfile>().WithMany().HasForeignKey(x => x.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedByAdminId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConsentRecord>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(c => c.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentSubject>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(ss => ss.StudentProfileId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Classes Module Cross-FKs
        builder.Entity<ClassOffering>(b =>
        {
            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(c => c.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ClassSubject>(b =>
        {
            b.HasOne<Subject>()
                .WithMany()
                .HasForeignKey(cs => cs.SubjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Enrollment>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(e => e.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<Order>()
                .WithMany()
                .HasForeignKey(e => e.OrderId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<BatchSeatReservation>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(r => r.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<Order>()
                .WithMany()
                .HasForeignKey(r => r.OrderId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<PricingPolicy>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.CreatedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Commerce Cross-FKs
        builder.Entity<Order>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(o => o.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ClassBatch>()
                .WithMany()
                .HasForeignKey(o => o.BatchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Refund>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.RequestedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Payouts Cross-FKs
        builder.Entity<TeacherEarning>(b =>
        {
            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(e => e.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ClassBatch>()
                .WithMany()
                .HasForeignKey(e => e.BatchId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<Order>()
                .WithMany()
                .HasForeignKey(e => e.OrderId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TeacherPayout>(b =>
        {
            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(p => p.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.ApprovedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.ProcessedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Media & LearningResources Cross-FKs
        builder.Entity<DemoVideo>(b =>
        {
            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(v => v.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ClassOffering>()
                .WithMany()
                .HasForeignKey(v => v.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(v => v.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LearningMaterial>(b =>
        {
            b.HasOne<ClassOffering>()
                .WithMany()
                .HasForeignKey(m => m.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ClassBatch>()
                .WithMany()
                .HasForeignKey(m => m.BatchId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(m => m.UploadedByTeacherId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // LiveSessions Cross-FKs
        builder.Entity<LiveSession>(b =>
        {
            b.HasOne<ClassBatch>()
                .WithMany()
                .HasForeignKey(s => s.BatchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LiveAttendance>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(a => a.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Assessment / XACT Cross-FKs
        builder.Entity<XactExam>(b =>
        {
            b.HasOne<Subject>()
                .WithMany()
                .HasForeignKey(e => e.SubjectId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(e => e.OwnerTeacherId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(e => e.OwnerStudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<XactExamQuestion>(b =>
        {
            b.HasOne<ExternalQuestionSource>()
                .WithMany()
                .HasForeignKey(q => q.ExternalQuestionSourceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<XactAttempt>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(a => a.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // XACT Assignment Cross-FKs
        builder.Entity<XactAssignment>(b =>
        {
            b.HasOne<TeacherProfile>()
                .WithMany()
                .HasForeignKey(a => a.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ClassBatch>()
                .WithMany()
                .HasForeignKey(a => a.BatchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<XactAssignmentStudent>(b =>
        {
            b.HasOne<StudentProfile>()
                .WithMany()
                .HasForeignKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<XactAttempt>()
                .WithMany()
                .HasForeignKey(s => s.AttemptId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // Notifications Cross-FKs
        builder.Entity<Notification>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Safeguarding Cross-FKs
        builder.Entity<SupportCase>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(c => c.ReporterUserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(c => c.AssignedAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SupportCaseAction>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(a => a.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Community Cross-FKs
        builder.Entity<ForumPost>(b =>
        {
            b.HasOne<Subject>()
                .WithMany()
                .HasForeignKey(p => p.SubjectId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.AuthorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ForumComment>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(c => c.AuthorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ForumReport>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.ReportedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(r => r.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // AuditLog Cross-FKs (nullable actor — no cascade)
        builder.Entity<AuditLog>(b =>
        {
            b.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(a => a.ActorUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // Confirmed Seed Data
        SeedInitialReferenceData(builder);
    }

    public const string StudentCodePrefix = "ST-";
    public const string TeacherCodePrefix = "TE-";
    public const string ClassCodePrefix = "CO-";

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (students, teachers, classes) = PendingCodes();
            if (students.Count > 0) AssignCodes(students, StudentCodePrefix, Highest(StudentCodes().FirstOrDefault()));
            if (teachers.Count > 0) AssignCodes(teachers, TeacherCodePrefix, Highest(TeacherCodes().FirstOrDefault()));
            if (classes.Count > 0) AssignCodes(classes, ClassCodePrefix, Highest(ClassCodes().FirstOrDefault()));
            try { return base.SaveChanges(acceptAllChangesOnSuccess); }
            catch (DbUpdateException) when (students.Count + teachers.Count + classes.Count > 0 && attempt < 4) { ResetCodes(students, teachers, classes); }
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (students, teachers, classes) = PendingCodes();
            if (students.Count > 0)
                AssignCodes(students, StudentCodePrefix, Highest(await StudentCodes().FirstOrDefaultAsync(cancellationToken)));
            if (teachers.Count > 0)
                AssignCodes(teachers, TeacherCodePrefix, Highest(await TeacherCodes().FirstOrDefaultAsync(cancellationToken)));
            if (classes.Count > 0)
                AssignCodes(classes, ClassCodePrefix, Highest(await ClassCodes().FirstOrDefaultAsync(cancellationToken)));
            try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
            // A concurrent registration may take the same code; recompute and retry a few times.
            catch (DbUpdateException) when (students.Count + teachers.Count + classes.Count > 0 && attempt < 4) { ResetCodes(students, teachers, classes); }
        }
    }

    /// <summary>Profiles added without a readable code (ST-0001 / TE-0001); codes are assigned at save time.</summary>
    private (List<Action<string>> Students, List<Action<string>> Teachers, List<Action<string>> Classes) PendingCodes() => (
        ChangeTracker.Entries<StudentProfile>().Where(e => e.State == EntityState.Added && string.IsNullOrEmpty(e.Entity.StudentCode))
            .Select(e => (Action<string>)(code => e.Entity.StudentCode = code)).ToList(),
        ChangeTracker.Entries<TeacherProfile>().Where(e => e.State == EntityState.Added && string.IsNullOrEmpty(e.Entity.TeacherCode))
            .Select(e => (Action<string>)(code => e.Entity.TeacherCode = code)).ToList(),
        ChangeTracker.Entries<ClassOffering>().Where(e => e.State == EntityState.Added && string.IsNullOrEmpty(e.Entity.ClassCode))
            .Select(e => (Action<string>)(code => e.Entity.ClassCode = code)).ToList());

    private IQueryable<string> StudentCodes() => StudentProfiles.AsNoTracking()
        .Where(p => p.StudentCode.StartsWith(StudentCodePrefix))
        .OrderByDescending(p => p.StudentCode.Length).ThenByDescending(p => p.StudentCode).Select(p => p.StudentCode);

    private IQueryable<string> TeacherCodes() => TeacherProfiles.AsNoTracking()
        .Where(p => p.TeacherCode.StartsWith(TeacherCodePrefix))
        .OrderByDescending(p => p.TeacherCode.Length).ThenByDescending(p => p.TeacherCode).Select(p => p.TeacherCode);

    private IQueryable<string> ClassCodes() => ClassOfferings.AsNoTracking()
        .Where(p => p.ClassCode.StartsWith(ClassCodePrefix))
        .OrderByDescending(p => p.ClassCode.Length).ThenByDescending(p => p.ClassCode).Select(p => p.ClassCode);

    private static int Highest(string? code) =>
        code is { Length: > 3 } && int.TryParse(code.AsSpan(3), out var n) ? n : 0;

    private static void AssignCodes(List<Action<string>> pending, string prefix, int highest)
    {
        foreach (var assign in pending) assign($"{prefix}{++highest:0000}");
    }

    private static void ResetCodes(params List<Action<string>>[] groups)
    {
        foreach (var reset in groups.SelectMany(g => g)) reset(string.Empty);
    }

    private static void SeedInitialReferenceData(ModelBuilder builder)
    {
        // Static Seed IDs
        var roleStudentId = new Guid("11111111-1111-1111-1111-111111111111");
        var roleTeacherId = new Guid("22222222-2222-2222-2222-222222222222");
        var roleAdminId = new Guid("33333333-3333-3333-3333-333333333333");
        var roleHrId = new Guid("99999999-9999-9999-9999-999999999999");

        builder.Entity<ApplicationRole>().HasData(
            new ApplicationRole { Id = roleStudentId, Name = URGuru.Modules.Identity.Domain.UserRoles.Student, NormalizedName = "STUDENT", ConcurrencyStamp = "4ecc58c2-3ab8-448a-80e4-fa63a600d51a", Description = "Student account" },
            new ApplicationRole { Id = roleTeacherId, Name = URGuru.Modules.Identity.Domain.UserRoles.Teacher, NormalizedName = "TEACHER", ConcurrencyStamp = "209da09a-1302-402e-b652-9d59adf0c214", Description = "Teacher account" },
            new ApplicationRole { Id = roleAdminId, Name = URGuru.Modules.Identity.Domain.UserRoles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "48a21aa6-f49f-4139-8e53-1a3d5a949754", Description = "Platform Administrator" },
            new ApplicationRole { Id = roleHrId, Name = URGuru.Modules.Identity.Domain.UserRoles.Hr, NormalizedName = "HR", ConcurrencyStamp = "f02f2e3f-4367-4166-8824-7000b786859e", Description = "Teacher interview staff" }
        );

        // Curriculum Streams
        var bioStreamId = new Guid("44444444-4444-4444-4444-444444444444");
        var mathsStreamId = new Guid("55555555-5555-5555-5555-555555555555");

        builder.Entity<StreamEntity>().HasData(
            new StreamEntity { Id = bioStreamId, Code = "BIO", Name = "Biological Science", Description = "Biology, Chemistry, Physics", IsActive = true },
            new StreamEntity { Id = mathsStreamId, Code = "MATHS", Name = "Physical Science / Maths", Description = "Combined Mathematics, Chemistry, Physics", IsActive = true }
        );

        // Core Curriculum Subjects
        var subBioId = new Guid("66666666-6666-6666-6666-666666666661");
        var subChemId = new Guid("66666666-6666-6666-6666-666666666662");
        var subPhysId = new Guid("66666666-6666-6666-6666-666666666663");
        var subCmathId = new Guid("66666666-6666-6666-6666-666666666664");

        builder.Entity<Subject>().HasData(
            new Subject { Id = subBioId, Code = "BIO", Name = "Biology", IsActive = true },
            new Subject { Id = subChemId, Code = "CHEM", Name = "Chemistry", IsActive = true },
            new Subject { Id = subPhysId, Code = "PHYS", Name = "Physics", IsActive = true },
            new Subject { Id = subCmathId, Code = "CMATH", Name = "Combined Mathematics", IsActive = true }
        );

        // Stream - Subject Mappings
        builder.Entity<StreamSubject>().HasData(
            new StreamSubject { StreamId = bioStreamId, SubjectId = subBioId, IsMandatory = true },
            new StreamSubject { StreamId = bioStreamId, SubjectId = subChemId, IsMandatory = true },
            new StreamSubject { StreamId = bioStreamId, SubjectId = subPhysId, IsMandatory = true },
            new StreamSubject { StreamId = mathsStreamId, SubjectId = subCmathId, IsMandatory = true },
            new StreamSubject { StreamId = mathsStreamId, SubjectId = subChemId, IsMandatory = true },
            new StreamSubject { StreamId = mathsStreamId, SubjectId = subPhysId, IsMandatory = true }
        );
    }
}
