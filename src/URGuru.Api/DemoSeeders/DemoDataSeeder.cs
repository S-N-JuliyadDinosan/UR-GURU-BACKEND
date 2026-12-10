using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class DemoDataSeeder(
    URGuruDbContext db,
    IHostEnvironment environment,
    IOptions<DemoSeedOptions> optionsAccessor,
    IClock clock,
    IPrivateStorageProvider storage,
    AdminDemoSeeder adminSeeder,
    TeacherDemoSeeder teacherSeeder,
    StudentDemoSeeder studentSeeder,
    ClassDemoSeeder classSeeder,
    BatchDemoSeeder batchSeeder,
    PaymentDemoSeeder paymentSeeder,
    EnrollmentDemoSeeder enrollmentSeeder,
    RefundDemoSeeder refundSeeder,
    EarningsDemoSeeder earningsSeeder,
    PayoutDemoSeeder payoutSeeder,
    LiveSessionDemoSeeder liveSessionSeeder,
    AttendanceDemoSeeder attendanceSeeder,
    ResourceDemoSeeder resourceSeeder,
    XactDemoSeeder xactSeeder,
    AssignmentDemoSeeder assignmentSeeder,
    NotificationDemoSeeder notificationSeeder,
    AuditDemoSeeder auditSeeder,
    ILogger<DemoDataSeeder> logger)
{
    public static readonly IReadOnlyList<string> UnsupportedModulesReport =
    [
        "Generic file-upload homework assignments and manual grading submissions do not exist; implemented via XactAssignment & XactAssignmentStudent.",
        "Standalone downloadable PastPaper PDF files do not exist; XactPastPaper models structured MCQ paper metadata and LearningMaterial models PDF downloads.",
        "LiveSession video recordings, teacher ratings/reviews, and direct 1-on-1 messaging entities do not exist in the current backend schema.",
        "External background worker / DemoVideo transcoder (URGuru.Worker) is a stub; demo videos are seeded directly in Ready/Approved state when appropriate without modifying API business rules."
    ];

    public async Task<DemoSeedResult> SeedAllAsync(
        bool resetPasswords = false,
        DateTimeOffset? referenceNowUtc = null,
        CancellationToken ct = default)
    {
        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: false);
        if (guardError is not null)
        {
            return FailureResult(guardError);
        }

        if (!opts.Enabled)
        {
            return FailureResult("DemoSeeder is disabled in configuration (DemoSeeder:Enabled = false).");
        }

        if (opts.AllowExternalServices)
        {
            return FailureResult("AllowExternalServices must remain false during demo seeding to prevent real payment, email, SMS, or LiveKit calls.");
        }

        var ctx = CreateContext(opts, referenceNowUtc, ct);
        var masterError = await adminSeeder.ValidateMasterCatalogueAsync(ctx);
        if (masterError is not null)
        {
            return FailureResult(masterError);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
                : null;

            await adminSeeder.SeedAsync(ctx, resetPasswords);
            await teacherSeeder.SeedAsync(ctx, resetPasswords);
            await studentSeeder.SeedAsync(ctx, resetPasswords);
            await classSeeder.SeedAsync(ctx);
            await batchSeeder.SeedAsync(ctx);
            await paymentSeeder.SeedAsync(ctx);
            await enrollmentSeeder.SeedAsync(ctx);
            await refundSeeder.SeedAsync(ctx);
            await earningsSeeder.SeedAsync(ctx);
            await payoutSeeder.SeedAsync(ctx);
            await liveSessionSeeder.SeedAsync(ctx);
            await attendanceSeeder.SeedAsync(ctx);
            await resourceSeeder.SeedAsync(ctx);
            await xactSeeder.SeedAsync(ctx);
            await assignmentSeeder.SeedAsync(ctx);
            await notificationSeeder.SeedAsync(ctx);
            await auditSeeder.SeedAsync(ctx);

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            logger.LogInformation(
                "UR-GURU DemoDataSeeder completed on database '{Database}'. Created={CreatedTotal}, TrackedDemoTotal={TrackedTotal}",
                GetDatabaseName(),
                ctx.CreatedCounts.Values.Sum(),
                ctx.TotalDemoCounts.Values.Sum());

            return new DemoSeedResult(
                ExitCode: 0,
                Message: $"Complete UR-GURU demo dataset ready on '{GetDatabaseName()}'.",
                CreatedCounts: ctx.CreatedCounts,
                TotalDemoCounts: ctx.TotalDemoCounts,
                Warnings: ctx.Warnings,
                UnsupportedFeatures: UnsupportedModulesReport);
        });
    }

    public async Task<DemoSeedResult> SeedXactOnlyAsync(bool resetPasswords = false, CancellationToken ct = default)
    {
        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: false);
        if (guardError is not null) return FailureResult(guardError);

        var ctx = CreateContext(opts, null, ct);
        var masterError = await adminSeeder.ValidateMasterCatalogueAsync(ctx);
        if (masterError is not null) return FailureResult(masterError);

        await adminSeeder.SeedAsync(ctx, resetPasswords);
        await teacherSeeder.SeedAsync(ctx, resetPasswords);
        await studentSeeder.SeedAsync(ctx, resetPasswords);
        await classSeeder.SeedAsync(ctx);
        await batchSeeder.SeedAsync(ctx);
        await enrollmentSeeder.SeedAsync(ctx);
        await xactSeeder.SeedAsync(ctx);
        await assignmentSeeder.SeedAsync(ctx);
        await auditSeeder.SeedAsync(ctx);

        return new DemoSeedResult(0, $"XACT demo data seeded on '{GetDatabaseName()}'.", ctx.CreatedCounts, ctx.TotalDemoCounts, ctx.Warnings, UnsupportedModulesReport);
    }

    public async Task<DemoSeedResult> SeedPaymentsOnlyAsync(bool resetPasswords = false, CancellationToken ct = default)
    {
        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: false);
        if (guardError is not null) return FailureResult(guardError);

        var ctx = CreateContext(opts, null, ct);
        var masterError = await adminSeeder.ValidateMasterCatalogueAsync(ctx);
        if (masterError is not null) return FailureResult(masterError);

        await adminSeeder.SeedAsync(ctx, resetPasswords);
        await teacherSeeder.SeedAsync(ctx, resetPasswords);
        await studentSeeder.SeedAsync(ctx, resetPasswords);
        await classSeeder.SeedAsync(ctx);
        await batchSeeder.SeedAsync(ctx);
        await paymentSeeder.SeedAsync(ctx);
        await enrollmentSeeder.SeedAsync(ctx);
        await refundSeeder.SeedAsync(ctx);
        await earningsSeeder.SeedAsync(ctx);
        await payoutSeeder.SeedAsync(ctx);
        await auditSeeder.SeedAsync(ctx);

        return new DemoSeedResult(0, $"Payments, refunds, earnings & payouts demo data seeded on '{GetDatabaseName()}'.", ctx.CreatedCounts, ctx.TotalDemoCounts, ctx.Warnings, UnsupportedModulesReport);
    }

    public async Task<(int ExitCode, string Message, Guid? UserId, Guid? ProfileId, Guid? ClassId, Guid? BatchId)> SeedSingleTeacherCommandAsync(
        string? email = null,
        string? fullName = null,
        string? password = null,
        bool resetPassword = false,
        CancellationToken ct = default)
    {
        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: false);
        if (guardError is not null) return (1, guardError, null, null, null, null);

        var ctx = CreateContext(opts, null, ct);
        var masterError = await adminSeeder.ValidateMasterCatalogueAsync(ctx);
        if (masterError is not null) return (1, masterError, null, null, null, null);

        await adminSeeder.SeedAsync(ctx, false);

        var targetEmail = string.IsNullOrWhiteSpace(email) ? DemoSeedConstants.TeacherDemoEmail : email.Trim();
        var targetName = string.IsNullOrWhiteSpace(fullName) ? "Dr. Aravindan Sivagnanam" : fullName.Trim();
        var targetPassword = string.IsNullOrWhiteSpace(password) ? opts.TeacherDemoPassword : password;

        var (user, profile, subjectIds) = await teacherSeeder.SeedSingleTeacherAsync(
            ctx,
            targetEmail,
            targetName,
            targetPassword,
            resetPassword);

        var offering = await db.ClassOfferings
            .Include(c => c.ClassBatches)
            .FirstOrDefaultAsync(c => c.TeacherProfileId == profile.Id && c.Status == ClassStatus.Published, ct);

        if (offering is null)
        {
            var offeringId = DemoSeedConstants.GuidFor($"single-teacher-class:{profile.Id:N}");
            var today = DateOnly.FromDateTime(ctx.ReferenceNowUtc.UtcDateTime);
            offering = new ClassOffering
            {
                Id = offeringId,
                TeacherProfileId = profile.Id,
                Title = "A/L Biology Theory - Live Cohort",
                Description = "Development teacher class seeded via seed-teacher command.",
                Grade = 12,
                Medium = profile.TeachingMedium,
                Status = ClassStatus.Published,
                CreatedAtUtc = ctx.ReferenceNowUtc
            };
            offering.ClassSubjects.Add(new ClassSubject
            {
                ClassOfferingId = offeringId,
                SubjectId = subjectIds.FirstOrDefault(DemoSeedConstants.BioSubjectId)
            });

            var batch = new ClassBatch
            {
                Id = DemoSeedConstants.GuidFor($"single-teacher-batch:{offeringId:N}"),
                ClassOfferingId = offeringId,
                BatchName = "2026 Live Cohort B1",
                Capacity = 20,
                Status = BatchStatus.Ongoing,
                StartsOn = today.AddDays(-7),
                EndsOn = today.AddDays(60),
                CreatedAtUtc = ctx.ReferenceNowUtc
            };
            batch.BatchSchedules.Add(new BatchSchedule
            {
                Id = DemoSeedConstants.GuidFor($"single-teacher-sched:{batch.Id:N}"),
                BatchId = batch.Id,
                DayOfWeek = DayOfWeek.Saturday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(11, 0),
                TimeZoneId = "Asia/Colombo",
                EffectiveFrom = batch.StartsOn,
                EffectiveTo = batch.EndsOn
            });
            offering.ClassBatches.Add(batch);
            db.ClassOfferings.Add(offering);
            await db.SaveChangesAsync(ct);

            ctx.Track("ClassOfferings", offering.Id, true);
            ctx.Track("ClassBatches", batch.Id, true);
        }

        var firstBatch = offering.ClassBatches.OrderBy(b => b.CreatedAtUtc).FirstOrDefault();
        await auditSeeder.SeedAsync(ctx);

        return (0,
            $"Teacher '{targetEmail}' ready. TeacherUserId={user.Id}, TeacherProfileId={profile.Id}, ClassId={offering.Id}, BatchId={firstBatch?.Id}",
            user.Id, profile.Id, offering.Id, firstBatch?.Id);
    }

    public async Task<(int ExitCode, string Message, Guid? UserId, Guid? ProfileId, Guid? BatchId, Guid? EnrollmentId)> SeedSingleStudentCommandAsync(
        string? email = null,
        string? fullName = null,
        string? password = null,
        Guid? batchId = null,
        bool resetPassword = false,
        CancellationToken ct = default)
    {
        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: false);
        if (guardError is not null) return (1, guardError, null, null, null, null);

        var ctx = CreateContext(opts, null, ct);
        var masterError = await adminSeeder.ValidateMasterCatalogueAsync(ctx);
        if (masterError is not null) return (1, masterError, null, null, null, null);

        var targetEmail = string.IsNullOrWhiteSpace(email) ? DemoSeedConstants.StudentDemoEmail : email.Trim();
        var targetName = string.IsNullOrWhiteSpace(fullName) ? "Tharshan Rajendran" : fullName.Trim();
        var targetPassword = string.IsNullOrWhiteSpace(password) ? opts.StudentDemoPassword : password;

        var (user, profile, _) = await studentSeeder.SeedSingleStudentAsync(
            ctx,
            targetEmail,
            targetName,
            targetPassword,
            resetPassword);

        ClassBatch? targetBatch;
        if (batchId.HasValue)
        {
            targetBatch = await db.ClassBatches
                .Include(b => b.ClassOffering)
                .FirstOrDefaultAsync(b => b.Id == batchId.Value, ct);
            if (targetBatch is null)
            {
                return (1, $"Batch '{batchId.Value}' was not found.", user.Id, profile.Id, null, null);
            }
        }
        else
        {
            targetBatch = await db.ClassBatches
                .Include(b => b.ClassOffering)
                .Where(b => b.ClassOffering.Status == ClassStatus.Published &&
                            (b.Status == BatchStatus.Ongoing || b.Status == BatchStatus.Scheduled))
                .OrderByDescending(b => b.Status == BatchStatus.Ongoing)
                .ThenBy(b => b.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);

            if (targetBatch is null)
            {
                var teacherRes = await SeedSingleTeacherCommandAsync(ct: ct);
                if (teacherRes.ExitCode != 0 || !teacherRes.BatchId.HasValue)
                {
                    return (1, $"No active batch exists and seeding default teacher failed: {teacherRes.Message}", user.Id, profile.Id, null, null);
                }
                targetBatch = await db.ClassBatches.Include(b => b.ClassOffering).FirstOrDefaultAsync(b => b.Id == teacherRes.BatchId.Value, ct);
            }
        }

        var enrollment = await db.Enrollments
            .FirstOrDefaultAsync(e => e.StudentId == profile.Id && e.BatchId == targetBatch!.Id, ct);

        if (enrollment is null)
        {
            enrollment = new Enrollment
            {
                Id = DemoSeedConstants.GuidFor($"single-enrollment:{profile.Id:N}:{targetBatch!.Id:N}"),
                StudentId = profile.Id,
                BatchId = targetBatch.Id,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = ctx.ReferenceNowUtc.AddDays(-1),
                AccessEndsAtUtc = ctx.ReferenceNowUtc.AddDays(60),
                EnrolledAtUtc = ctx.ReferenceNowUtc,
                UpdatedAtUtc = ctx.ReferenceNowUtc
            };
            db.Enrollments.Add(enrollment);
            await db.SaveChangesAsync(ct);
            ctx.Track("Enrollments", enrollment.Id, true);
        }

        await auditSeeder.SeedAsync(ctx);
        return (0,
            $"Student '{targetEmail}' ready and actively enrolled in batch '{targetBatch!.BatchName}' ({targetBatch.Id}).",
            user.Id, profile.Id, targetBatch.Id, enrollment.Id);
    }

    public async Task<DemoStatusReport> GetStatusAsync(CancellationToken ct = default)
    {
        if (!environment.IsDevelopment())
        {
            return new DemoStatusReport(1, GetDatabaseName(), false, null, new Dictionary<string, int>(), new Dictionary<string, int>(),
                "Demo status check is permitted only in the Development environment.");
        }

        var totals = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Users"] = await db.Users.CountAsync(ct),
            ["TeacherProfiles"] = await db.TeacherProfiles.CountAsync(ct),
            ["StudentProfiles"] = await db.StudentProfiles.CountAsync(ct),
            ["ClassOfferings"] = await db.ClassOfferings.CountAsync(ct),
            ["ClassBatches"] = await db.ClassBatches.CountAsync(ct),
            ["DemoVideos"] = await db.DemoVideos.CountAsync(ct),
            ["Enrollments"] = await db.Enrollments.CountAsync(ct),
            ["LiveSessions"] = await db.LiveSessions.CountAsync(ct),
            ["LiveAttendances"] = await db.LiveAttendances.CountAsync(ct),
            ["LearningMaterials"] = await db.LearningMaterials.CountAsync(ct),
            ["Orders"] = await db.Orders.CountAsync(ct),
            ["Payments"] = await db.Payments.CountAsync(ct),
            ["Refunds"] = await db.Refunds.CountAsync(ct),
            ["TeacherEarnings"] = await db.TeacherEarnings.CountAsync(ct),
            ["TeacherPayouts"] = await db.TeacherPayouts.CountAsync(ct),
            ["FinancialLedgerEntries"] = await db.FinancialLedgerEntries.CountAsync(ct),
            ["XactPastPapers"] = await db.XactPastPapers.CountAsync(ct),
            ["XactQuestionConcepts"] = await db.XactQuestionConcepts.CountAsync(ct),
            ["XactExams"] = await db.XactExams.CountAsync(ct),
            ["XactAttempts"] = await db.XactAttempts.CountAsync(ct),
            ["XactAssignments"] = await db.XactAssignments.CountAsync(ct),
            ["XactAssignmentStudents"] = await db.XactAssignmentStudents.CountAsync(ct),
            ["Notifications"] = await db.Notifications.CountAsync(ct),
            ["SupportCases"] = await db.SupportCases.CountAsync(ct),
            ["ForumPosts"] = await db.ForumPosts.CountAsync(ct),
            ["AuditLogs"] = await db.AuditLogs.CountAsync(ct)
        };

        var manifestLog = await db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(a =>
                a.EntityType == DemoSeedConstants.ManifestEntityType &&
                a.EntityId == DemoSeedConstants.ManifestEntityId, ct);

        var demoCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        DateTimeOffset? lastSeeded = null;
        if (manifestLog?.AfterData is not null)
        {
            var payload = JsonSerializer.Deserialize<DemoManifestPayload>(manifestLog.AfterData);
            if (payload is not null)
            {
                lastSeeded = payload.LastSeededAtUtc;
                foreach (var (k, v) in payload.IdsByEntity)
                {
                    demoCounts[k] = v.Count;
                }

                demoCounts["Users"] = demoCounts.GetValueOrDefault("Admins") +
                                      demoCounts.GetValueOrDefault("TeacherUsers") +
                                      demoCounts.GetValueOrDefault("StudentUsers");
                demoCounts["XactQuestionConcepts"] = demoCounts.GetValueOrDefault("XactMcqs");
            }
        }

        return new DemoStatusReport(
            ExitCode: 0,
            DatabaseName: GetDatabaseName(),
            HasManifest: manifestLog is not null,
            LastSeededAtUtc: lastSeeded,
            TotalTableCounts: totals,
            DemoOwnedCounts: demoCounts,
            Message: $"Inspected database '{GetDatabaseName()}'. ManifestPresent={manifestLog is not null}");
    }

    public async Task<(int ExitCode, string Message, int RemovedCount)> ResetDemoAsync(
        bool confirmed,
        bool allowCurrentDatabase = false,
        CancellationToken ct = default)
    {
        if (!confirmed)
        {
            return (1, "Refusing reset-demo without explicit confirmation flag (--confirm or --yes).", 0);
        }

        var opts = optionsAccessor.Value;
        var guardError = ValidateEnvironmentAndDatabase(opts, requireResetWhitelist: !allowCurrentDatabase);
        if (guardError is not null)
        {
            return (1, guardError, 0);
        }

        var manifestLog = await db.AuditLogs
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(a =>
                a.EntityType == DemoSeedConstants.ManifestEntityType &&
                a.EntityId == DemoSeedConstants.ManifestEntityId, ct);

        if (manifestLog is null || string.IsNullOrWhiteSpace(manifestLog.AfterData))
        {
            return (1, "No DemoSeederManifest record found in target database. Safe demo record ownership cannot be verified; reset aborted.", 0);
        }

        DemoManifestPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<DemoManifestPayload>(manifestLog.AfterData);
        }
        catch
        {
            return (1, "DemoSeederManifest payload is malformed; reset aborted.", 0);
        }

        if (payload is null || payload.IdsByEntity.Count == 0)
        {
            return (1, "DemoSeederManifest contains zero tracked IDs; reset aborted.", 0);
        }

        HashSet<Guid> Ids(string key) =>
            payload.IdsByEntity.TryGetValue(key, out var list) ? [.. list] : [];

        var removed = 0;
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
                : null;

            async Task<int> RemoveSetAsync<T>(IQueryable<T> query) where T : class
            {
                var items = await query.ToListAsync(ct);
                if (items.Count == 0) return 0;
                db.RemoveRange(items);
                await db.SaveChangesAsync(ct);
                return items.Count;
            }

            // Delete strictly in reverse foreign-key dependency order ONLY matching manifest IDs
            var auditIds = Ids("AuditLogs");
            auditIds.Add(manifestLog.Id);
            removed += await RemoveSetAsync(db.AuditLogs.Where(x => auditIds.Contains(x.Id)));

            var notifIds = Ids("Notifications");
            removed += await RemoveSetAsync(db.Notifications.Where(x => notifIds.Contains(x.Id)));

            var repIds = Ids("ForumReports");
            removed += await RemoveSetAsync(db.ForumReports.Where(x => repIds.Contains(x.Id)));
            var comIds = Ids("ForumComments");
            removed += await RemoveSetAsync(db.ForumComments.Where(x => comIds.Contains(x.Id)));
            var postIds = Ids("ForumPosts");
            removed += await RemoveSetAsync(db.ForumPosts.Where(x => postIds.Contains(x.Id)));

            var scActIds = Ids("SupportCaseActions");
            removed += await RemoveSetAsync(db.SupportCaseActions.Where(x => scActIds.Contains(x.Id)));
            var scIds = Ids("SupportCases");
            removed += await RemoveSetAsync(db.SupportCases.Where(x => scIds.Contains(x.Id)));

            var asStuIds = Ids("XactAssignmentStudents");
            removed += await RemoveSetAsync(db.XactAssignmentStudents.Where(x => asStuIds.Contains(x.Id)));
            var assignIds = Ids("XactAssignments");
            var assignExamsIds = await db.XactAssignments
                .Where(a => assignIds.Contains(a.Id))
                .Select(a => a.ExamId)
                .ToListAsync(ct);
            removed += await RemoveSetAsync(db.XactAssignments.Where(x => assignIds.Contains(x.Id)));

            var attemptIds = Ids("XactAttempts");
            removed += await RemoveSetAsync(db.XactAttemptAnswers.Where(x => attemptIds.Contains(x.AttemptId)));
            removed += await RemoveSetAsync(db.XactAttempts.Where(x => attemptIds.Contains(x.Id)));

            var examIds = Ids("XactExams");
            foreach (var eid in assignExamsIds) examIds.Add(eid);
            removed += await RemoveSetAsync(db.XactExamQuestions.Where(x => examIds.Contains(x.ExamId)));
            removed += await RemoveSetAsync(db.XactExams.Where(x => examIds.Contains(x.Id)));

            var mcqIds = Ids("XactMcqs");
            var trIds = await db.XactQuestionTranslations
                .Where(t => mcqIds.Contains(t.QuestionConceptId))
                .Select(t => t.Id)
                .ToListAsync(ct);
            removed += await RemoveSetAsync(db.XactAnswerKeyVersions.Where(x => trIds.Contains(x.QuestionTranslationId)));
            removed += await RemoveSetAsync(db.XactQuestionTranslations.Where(x => mcqIds.Contains(x.QuestionConceptId)));
            removed += await RemoveSetAsync(db.XactQuestionConcepts.Where(x => mcqIds.Contains(x.Id)));

            var paperIds = Ids("XactPastPapers");
            removed += await RemoveSetAsync(db.XactPastPapers.Where(x => paperIds.Contains(x.Id)));
            var srcIds = Ids("ExternalQuestionSources");
            removed += await RemoveSetAsync(db.ExternalQuestionSources.Where(x => srcIds.Contains(x.Id)));

            var matIds = Ids("LearningMaterials");
            removed += await RemoveSetAsync(db.LearningMaterials.Where(x => matIds.Contains(x.Id)));
            var demoIds = Ids("DemoVideos");
            removed += await RemoveSetAsync(db.DemoVideos.Where(x => demoIds.Contains(x.Id)));

            var attIds = Ids("LiveAttendances");
            removed += await RemoveSetAsync(db.LiveAttendances.Where(x => attIds.Contains(x.Id)));
            var chgIds = Ids("LiveSessionChangeLogs");
            removed += await RemoveSetAsync(db.LiveSessionChangeLogs.Where(x => chgIds.Contains(x.Id)));
            var sessIds = Ids("LiveSessions");
            removed += await RemoveSetAsync(db.LiveSessionParticipantStates.Where(x => sessIds.Contains(x.LiveSessionId)));
            removed += await RemoveSetAsync(db.LiveSessions.Where(x => sessIds.Contains(x.Id)));

            var ledgerIds = Ids("FinancialLedgerEntries");
            removed += await RemoveSetAsync(db.FinancialLedgerEntries.Where(x => ledgerIds.Contains(x.Id)));
            var payoutIds = Ids("TeacherPayouts");
            removed += await RemoveSetAsync(db.TeacherPayouts.Where(x => payoutIds.Contains(x.Id)));
            var earnIds = Ids("TeacherEarnings");
            removed += await RemoveSetAsync(db.TeacherEarnings.Where(x => earnIds.Contains(x.Id)));
            var refundIds = Ids("Refunds");
            removed += await RemoveSetAsync(db.Refunds.Where(x => refundIds.Contains(x.Id)));
            var payEvtIds = Ids("PaymentEvents");
            removed += await RemoveSetAsync(db.PaymentEvents.Where(x => payEvtIds.Contains(x.Id)));
            var payIds = Ids("Payments");
            removed += await RemoveSetAsync(db.Payments.Where(x => payIds.Contains(x.Id)));

            var enrollIds = Ids("Enrollments");
            removed += await RemoveSetAsync(db.Enrollments.Where(x => enrollIds.Contains(x.Id)));
            var resIds = Ids("BatchSeatReservations");
            removed += await RemoveSetAsync(db.BatchSeatReservations.Where(x => resIds.Contains(x.Id)));
            var orderIds = Ids("Orders");
            removed += await RemoveSetAsync(db.Orders.Where(x => orderIds.Contains(x.Id)));

            var policyIds = Ids("PricingPolicies");
            removed += await RemoveSetAsync(db.PricingPolicies.Where(x => policyIds.Contains(x.Id)));

            var batchIds = Ids("ClassBatches");
            removed += await RemoveSetAsync(db.BatchSchedules.Where(x => batchIds.Contains(x.BatchId)));
            removed += await RemoveSetAsync(db.ClassBatches.Where(x => batchIds.Contains(x.Id)));
            var offeringIds = Ids("ClassOfferings");
            removed += await RemoveSetAsync(db.ClassSubjects.Where(x => offeringIds.Contains(x.ClassOfferingId)));
            removed += await RemoveSetAsync(db.ClassOfferings.Where(x => offeringIds.Contains(x.Id)));

            var stSubIds = Ids("StudentSubjects");
            removed += await RemoveSetAsync(db.StudentSubjects.Where(x => stSubIds.Contains(x.Id)));
            var stProfIds = Ids("StudentProfiles");
            removed += await RemoveSetAsync(db.StudentProfiles.Where(x => stProfIds.Contains(x.Id)));

            var tProfIds = Ids("TeacherProfiles");
            removed += await RemoveSetAsync(db.TeacherVerificationReviews.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherFinalReviews.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherInterviews.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherApplicationReviews.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherApplicationSubjects.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherIdentityDocuments.Where(x => tProfIds.Contains(x.TeacherProfileId)));
            removed += await RemoveSetAsync(db.TeacherProfiles.Where(x => tProfIds.Contains(x.Id)));

            var topicIds = Ids("Topics");
            removed += await RemoveSetAsync(db.Topics.Where(x => topicIds.Contains(x.Id)));
            var svIds = Ids("SyllabusVersions");
            removed += await RemoveSetAsync(db.SyllabusVersions.Where(x => svIds.Contains(x.Id)));

            var allDemoUserIds = Ids("StudentUsers");
            foreach (var id in Ids("TeacherUsers")) allDemoUserIds.Add(id);
            foreach (var id in Ids("Admins")) allDemoUserIds.Add(id);

            removed += await RemoveSetAsync(
                db.AdminBootstrapStates.Where(x => x.CompletionSource == "DemoSeeder" && x.InitialAdminUserId != null && allDemoUserIds.Contains(x.InitialAdminUserId.Value)));

            removed += await RemoveSetAsync(db.UserSessions.Where(x => allDemoUserIds.Contains(x.UserId)));
            removed += await RemoveSetAsync(db.EmailVerificationOtps.Where(x => allDemoUserIds.Contains(x.UserId)));
            removed += await RemoveSetAsync(db.UserRoles.Where(x => allDemoUserIds.Contains(x.UserId)));
            removed += await RemoveSetAsync(db.Users.Where(x => allDemoUserIds.Contains(x.Id)));

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        });

        if (storage.IsAvailable)
        {
            foreach (var key in payload.StorageKeys)
            {
                await storage.DeleteAsync(key, ct);
            }
        }

        return (0, $"Safely removed {removed} demo-owned database records and {payload.StorageKeys.Count} demo storage files from '{GetDatabaseName()}'.", removed);
    }

    private DemoSeedContext CreateContext(DemoSeedOptions opts, DateTimeOffset? referenceOverride, CancellationToken ct)
    {
        var refNow = referenceOverride ?? opts.ReferenceDateUtc ?? clock.UtcNow;
        return new DemoSeedContext
        {
            Options = opts,
            ReferenceNowUtc = refNow,
            CancellationToken = ct
        };
    }

    private string? ValidateEnvironmentAndDatabase(DemoSeedOptions opts, bool requireResetWhitelist)
    {
        if (!environment.IsDevelopment())
        {
            return $"Demo seeder rejected: current environment is '{environment.EnvironmentName}', but execution is strictly permitted only in Development.";
        }

        if (db.Database.IsRelational())
        {
            var dbName = GetDatabaseName();
            if (string.IsNullOrWhiteSpace(dbName) ||
                dbName is "master" or "model" or "msdb" or "tempdb" ||
                dbName.Contains("prod", StringComparison.OrdinalIgnoreCase) ||
                dbName.Contains("staging", StringComparison.OrdinalIgnoreCase))
            {
                return $"Demo seeder rejected unsafe target database '{dbName}'.";
            }

            if (requireResetWhitelist &&
                !opts.AllowedResetDatabaseNames.Contains(dbName, StringComparer.OrdinalIgnoreCase))
            {
                return $"Refusing reset-demo on database '{dbName}'. Configure AllowedResetDatabaseNames or target '{opts.DemoDatabaseName}', or pass --allow-current-db on a local non-production dev DB.";
            }
        }

        return null;
    }

    private string GetDatabaseName()
    {
        if (!db.Database.IsRelational())
        {
            return "InMemory";
        }

        try
        {
            return db.Database.GetDbConnection().Database ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static DemoSeedResult FailureResult(string message) =>
        new(1, message, new Dictionary<string, int>(), new Dictionary<string, int>(), [], UnsupportedModulesReport);
}
