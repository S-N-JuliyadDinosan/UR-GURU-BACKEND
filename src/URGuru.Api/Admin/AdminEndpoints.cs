using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.Admin;

public sealed record PendingTeacherRow(Guid TeacherProfileId, Guid UserId, string FullName, string? Email,
    string ApplicationStage, string NicCheckStatus, bool PossibleNicDuplicate, DateTimeOffset? SubmittedAtUtc);
public sealed record TeacherPublicationRequest(bool IsPubliclyListed, string Reason);
public sealed record TeacherPublicationResponse(Guid TeacherProfileId, bool IsPubliclyListed, string VerificationStatus);
public sealed record ClassPublicationRequest(bool Published, string Reason);
public sealed record ClassPublicationResponse(Guid ClassId, string Status);
public sealed record PendingDemoRow(Guid Id, Guid ClassId, string ClassTitle, Guid TeacherProfileId, string TeacherName,
    string Title, string Description, int DurationSeconds, long FileSizeBytes, string ProcessingStatus,
    string RightsEvidence, DateTimeOffset CreatedAtUtc, DateTimeOffset? UploadedAtUtc);
public sealed record DemoDecisionRequest(string Decision, string Reason);
public sealed record DemoDecisionResponse(Guid Id, string ModerationStatus, string ProcessingStatus,
    DateTimeOffset? PublishedAtUtc, string? RejectionReason);
public sealed record BatchCapacityRequest(int Capacity, string Reason);
public sealed record BatchCapacityResponse(Guid BatchId, int Capacity, int OccupiedSeats, int AvailableSeats);
public sealed record UserStatusRequest(string Status, string Reason);
public sealed record AdminUserRow(Guid Id, string FullName, string? Email, IReadOnlyList<string> Roles, bool IsActive,
    bool EmailConfirmed, DateTimeOffset? SuspendedAtUtc, string? SuspensionReason, DateTimeOffset CreatedAtUtc);
public sealed record AuditLogRow(Guid Id, Guid? ActorUserId, string? ActorName, string ActionType, string EntityType,
    string EntityId, string Description, string? BeforeData, string? AfterData, DateTimeOffset CreatedAtUtc);
public sealed record AdminDashboardResponse(int Students, int Teachers, int PendingTeacherApplications,
    int PendingDemos, int PublishedClasses, int ActiveEnrollments, int OpenSupportCases, int OpenSafeguardingCases,
    int PendingRefunds, int PendingForumReports, decimal PaymentsLast30Days,
    IReadOnlyList<MonthlyCount>? EnrollmentTrend = null, IReadOnlyList<DashboardRefund>? LatestRefunds = null,
    IReadOnlyList<AuditLogRow>? RecentActivity = null);
public sealed record MonthlyCount(string Month, int Count);
public sealed record DashboardRefund(Guid Id, string StudentName, string ClassTitle, decimal Amount, string Reason,
    string Status, DateTimeOffset CreatedAtUtc);
public sealed record AuditStatsResponse(int Total, int Last24Hours, int Last7Days, int Actors, IReadOnlyList<string> EntityTypes);
public sealed record SystemStatusResponse(string PaymentGateway, string LiveClassroom, string QuestionSource, string Email,
    string FileStorage);

public static class AdminEndpoints
{
    private static readonly string[] ReviewStages =
        ["Submitted", "Prechecked", "InterviewScheduled", "InterviewMoreInformation", "InterviewPassed", "InterviewFailed"];

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);

        admin.MapGet("/teachers/pending", PendingTeachers).Produces<PagedResult<PendingTeacherRow>>(200)
            .WithSummary("List pending teacher verifications")
            .WithDescription("All teachers in the review pipeline (submitted → interview). Stage-specific queues remain under /admin/teacher-applications.");
        admin.MapGet("/teachers/{teacherId:guid}/verification", (Guid teacherId, TeacherPrecheckService service,
                CancellationToken ct) => service.Detail(teacherId, ct))
            .Produces(200).Produces(404).WithSummary("Get teacher verification evidence")
            .WithDescription("Delegates to the teacher application review detail (restricted NIC evidence).");
        admin.MapPost("/teachers/{teacherId:guid}/decision", (Guid teacherId, ClaimsPrincipal principal,
                FinalDecisionRequest request, TeacherFinalReviewService service, CancellationToken ct) =>
                service.Decide(teacherId, principal, request, ct))
            .Accepts<FinalDecisionRequest>("application/json").Produces<FinalReviewHistory>(200)
            .Produces(400).Produces(404).Produces(409).WithSummary("Approve or reject teacher")
            .WithDescription("Final decision (Approve | Reject | MoreInformation | Reopen) after interview; audited by the review workflow.");
        admin.MapPatch("/teachers/{teacherId:guid}/publication", TeacherPublication)
            .Produces<TeacherPublicationResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Set teacher publication status");
        admin.MapPatch("/classes/{classId:guid}/publication", ClassPublication)
            .Produces<ClassPublicationResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Set class publication status");
        admin.MapGet("/demos/pending", PendingDemos).Produces<PagedResult<PendingDemoRow>>(200)
            .WithSummary("List pending demos");
        admin.MapGet("/demos/{demoId:guid}/preview", PreviewDemo).Produces(200).ProducesProblem(404)
            .ProducesProblem(503).WithSummary("Stream a pending demo for moderation");
        admin.MapPost("/demos/{demoId:guid}/decision", DemoDecision).Produces<DemoDecisionResponse>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Approve or reject demo");
        admin.MapPatch("/batches/{batchId:guid}/capacity", BatchCapacity).Produces<BatchCapacityResponse>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Adjust batch capacity")
            .WithDescription("Platform hard maximum 20; never below currently occupied seats.");
        admin.MapPatch("/users/{userId:guid}/status", UserStatus).Produces<AdminUserRow>(200).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Change user account status")
            .WithDescription("Suspend or reactivate. Suspension revokes all sessions immediately.");
        admin.MapGet("/users", Users).Produces<PagedResult<AdminUserRow>>(200).WithSummary("List users (admin)");
        admin.MapGet("/audit-logs/stats", AuditStats).Produces<AuditStatsResponse>(200).WithSummary("Audit log counters");
        admin.MapGet("/system/status", SystemStatus).Produces<SystemStatusResponse>(200)
            .WithSummary("Integration and policy status for Platform Settings");
        admin.MapGet("/audit-logs", AuditLogs).Produces<PagedResult<AuditLogRow>>(200).WithSummary("Search audit logs");
        admin.MapGet("/dashboard/summary", Dashboard).Produces<AdminDashboardResponse>(200)
            .WithSummary("Admin dashboard counters");
        return app;
    }

    private static async Task<IResult> PendingTeachers(int? page, int? pageSize, string? stage, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var stages = ApiCommon.Clean(stage) is { } s ? [s] : ReviewStages;
        var query = from t in db.TeacherProfiles.AsNoTracking()
                    join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                    where t.VerificationStatus == VerificationStatus.Pending && t.ApplicationSubmittedAtUtc != null &&
                          stages.Contains(t.ApplicationStage)
                    orderby t.ApplicationSubmittedAtUtc, t.Id
                    select new PendingTeacherRow(t.Id, u.Id, u.FullName, u.Email, t.ApplicationStage, t.NicCheckStatus,
                        t.PossibleNicDuplicate, t.ApplicationSubmittedAtUtc);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> TeacherPublication(Guid teacherId, TeacherPublicationRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 1000) return ApiCommon.Problem(400, "Reason required (max 1000).");
        var teacher = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher");
        if (request.IsPubliclyListed && teacher.VerificationStatus != VerificationStatus.Approved)
            return ApiCommon.Problem(409, "Teacher not approved", "Only approved teachers can be shown publicly.");
        var now = time.GetUtcNow();
        if (teacher.IsPubliclyListed != request.IsPubliclyListed)
        {
            var before = new { teacher.IsPubliclyListed };
            teacher.IsPubliclyListed = request.IsPubliclyListed;
            teacher.UpdatedAtUtc = now;
            db.Notify(teacher.UserId, "TeacherPublicationChanged",
                request.IsPubliclyListed ? "Your profile is visible again" : "Your profile was hidden",
                request.IsPubliclyListed ? "Your public profile and classes are visible to students."
                    : $"Your public profile is hidden from discovery. Reason: {reason}", "TeacherProfile", teacher.Id, now);
            db.Audit(principal.UserId(), request.IsPubliclyListed ? "TeacherShown" : "TeacherHidden", "TeacherProfile",
                teacher.Id, reason, before, new { teacher.IsPubliclyListed }, now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new TeacherPublicationResponse(teacher.Id, teacher.IsPubliclyListed,
            teacher.VerificationStatus.ToString()));
    }

    private static async Task<IResult> ClassPublication(Guid classId, ClassPublicationRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 1000) return ApiCommon.Problem(400, "Reason required (max 1000).");
        var cls = await db.ClassOfferings.Include(c => c.ClassSubjects).SingleOrDefaultAsync(c => c.Id == classId, ct);
        if (cls is null) return ApiCommon.NotFound("Class");
        if (cls.Status == ClassStatus.Archived)
            return ApiCommon.Problem(409, "Class archived", "Archived classes cannot be published.");
        var now = time.GetUtcNow();
        var target = request.Published ? ClassStatus.Published : ClassStatus.Draft;
        if (request.Published)
        {
            var teacher = await db.TeacherProfiles.AsNoTracking().SingleAsync(t => t.Id == cls.TeacherProfileId, ct);
            if (teacher.VerificationStatus != VerificationStatus.Approved)
                return ApiCommon.Problem(409, "Teacher not approved", "Classes of unapproved teachers cannot be published.");
            if (cls.ClassSubjects.Count == 0 || string.IsNullOrWhiteSpace(cls.Title))
                return ApiCommon.Problem(409, "Class incomplete", "A class needs a title and at least one subject.");
        }
        // Hiding a class only stops new discovery/checkout; paid students keep their entitlements.
        if (cls.Status != target)
        {
            var before = new { Status = cls.Status.ToString() };
            cls.Status = target;
            cls.UpdatedAtUtc = now;
            if (request.Published) { cls.ChangesRequested = null; cls.ChangesRequestedAtUtc = null; }
            var teacherUser = await db.TeacherProfiles.Where(t => t.Id == cls.TeacherProfileId).Select(t => t.UserId)
                .SingleAsync(ct);
            db.Notify(teacherUser, request.Published ? "ClassPublished" : "ClassUnpublished",
                request.Published ? $"Class published: {cls.Title}" : $"Class hidden: {cls.Title}",
                request.Published ? "Your class is now visible to students." : $"Your class was hidden. Reason: {reason}",
                "ClassOffering", cls.Id, now);
            db.Audit(principal.UserId(), request.Published ? "ClassPublished" : "ClassUnpublished", "ClassOffering",
                cls.Id, reason, before, new { Status = cls.Status.ToString() }, now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new ClassPublicationResponse(cls.Id, cls.Status.ToString()));
    }

    private static async Task<IResult> PendingDemos(int? page, int? pageSize, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var query = from d in db.DemoVideos.AsNoTracking()
                    join c in db.ClassOfferings.AsNoTracking() on d.ClassOfferingId equals c.Id
                    join t in db.TeacherProfiles.AsNoTracking() on d.TeacherProfileId equals t.Id
                    join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                    where d.ModerationStatus == DemoVideoModerationStatus.Pending &&
                          d.ProcessingStatus == DemoVideoProcessingStatus.Processing && d.UploadedAtUtc != null
                    orderby d.UploadedAtUtc, d.Id
                    select new PendingDemoRow(d.Id, c.Id, c.Title, t.Id, u.FullName, d.Title, d.Description,
                        d.DurationSeconds, d.FileSizeBytes, d.ProcessingStatus.ToString(), d.RightsEvidence ?? "",
                        d.CreatedAtUtc, d.UploadedAtUtc);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> PreviewDemo(Guid demoId, URGuruDbContext db, IPrivateStorageProvider storage,
        CancellationToken ct)
    {
        var demo = await db.DemoVideos.AsNoTracking().SingleOrDefaultAsync(d => d.Id == demoId && d.UploadedAtUtc != null, ct);
        if (demo is null) return ApiCommon.NotFound("Demo");
        if (!storage.IsAvailable) return ApiCommon.Problem(503, "Demo storage unavailable");
        var stream = await storage.OpenReadAsync(demo.SecureStorageKey, ct);
        return stream is null ? ApiCommon.NotFound("Demo file")
            : Results.File(stream, demo.ContentType, enableRangeProcessing: true);
    }

    private static async Task<IResult> DemoDecision(Guid demoId, DemoDecisionRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (request.Decision is not ("Approve" or "Reject") || reason is null || reason.Length > 1000)
            return ApiCommon.Problem(400, "Invalid decision", "Decision Approve|Reject and a reason (max 1000) are required.");
        var demo = await db.DemoVideos.SingleOrDefaultAsync(d => d.Id == demoId, ct);
        if (demo is null) return ApiCommon.NotFound("Demo");
        if (demo.ModerationStatus != DemoVideoModerationStatus.Pending)
            return ApiCommon.Problem(409, "Already moderated", $"Demo is {demo.ModerationStatus}.");
        if (demo.ProcessingStatus != DemoVideoProcessingStatus.Processing || demo.UploadedAtUtc is null)
            return ApiCommon.Problem(409, "Upload incomplete", "Only uploaded demos awaiting review can be moderated.");
        var now = time.GetUtcNow();
        var before = new { Moderation = demo.ModerationStatus.ToString(), Processing = demo.ProcessingStatus.ToString() };
        demo.ReviewedByAdminId = principal.UserId();
        demo.ReviewedAtUtc = now;
        if (request.Decision == "Approve")
        {
            // Manual admin review stands in for automated scanning/transcoding until a media provider is procured.
            demo.ProcessingStatus = DemoVideoProcessingStatus.Ready;
            demo.ModerationStatus = DemoVideoModerationStatus.Approved;
            demo.PublishedAtUtc = now;
            demo.RejectionReason = null;
        }
        else
        {
            demo.ModerationStatus = DemoVideoModerationStatus.Rejected;
            demo.RejectionReason = reason;
        }
        var teacherUser = await db.TeacherProfiles.Where(t => t.Id == demo.TeacherProfileId).Select(t => t.UserId)
            .SingleAsync(ct);
        db.Notify(teacherUser, request.Decision == "Approve" ? "DemoApproved" : "DemoRejected",
            request.Decision == "Approve" ? $"Demo approved: {demo.Title}" : $"Demo rejected: {demo.Title}",
            request.Decision == "Approve" ? "Your demo video is now public." : $"Reason: {reason}", "DemoVideo", demo.Id, now);
        db.Audit(principal.UserId(), request.Decision == "Approve" ? "DemoApproved" : "DemoRejected", "DemoVideo",
            demo.Id, reason, before, new { Moderation = demo.ModerationStatus.ToString(),
                Processing = demo.ProcessingStatus.ToString() }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new DemoDecisionResponse(demo.Id, demo.ModerationStatus.ToString(),
            demo.ProcessingStatus.ToString(), demo.PublishedAtUtc, demo.RejectionReason));
    }

    private static async Task<IResult> BatchCapacity(Guid batchId, BatchCapacityRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 1000) return ApiCommon.Problem(400, "Reason required (max 1000).");
        var now = time.GetUtcNow();
        var policy = await PaymentEndpoints.ActivePolicyAsync(db, now, ct);
        var max = Math.Min(20, policy?.MaximumBatchCapacity ?? 20);
        if (request.Capacity < 1 || request.Capacity > max)
            return ApiCommon.Problem(400, "Invalid capacity", $"Capacity must be between 1 and {max}.");
        var batch = await db.ClassBatches.SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return ApiCommon.NotFound("Batch");
        if (batch.Status is BatchStatus.Cancelled or BatchStatus.Completed)
            return ApiCommon.Problem(409, "Batch closed", $"Batch is {batch.Status}.");
        var occupied = await PaymentEndpoints.OccupiedSeatsAsync(db, batchId, now, null, ct);
        if (request.Capacity < occupied)
            return ApiCommon.Problem(409, "Below occupied seats",
                $"{occupied} seats are confirmed or held; capacity cannot go below that.");
        var before = new { batch.Capacity };
        batch.Capacity = request.Capacity;
        batch.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "BatchCapacityChanged", "ClassBatch", batch.Id, reason, before,
            new { batch.Capacity, OccupiedSeats = occupied }, now);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            return ApiCommon.Problem(409, "Concurrent change", "Seats changed while updating. Please retry.");
        }
        return Results.Ok(new BatchCapacityResponse(batch.Id, batch.Capacity, occupied, batch.Capacity - occupied));
    }

    private static async Task<AdminUserRow> UserRowAsync(URGuruDbContext db, ApplicationUser u, CancellationToken ct)
    {
        var roles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                           where ur.UserId == u.Id select r.Name!).ToListAsync(ct);
        return new AdminUserRow(u.Id, u.FullName, u.Email, roles, u.IsActive, u.EmailConfirmed, u.SuspendedAtUtc,
            u.SuspensionReason, u.CreatedAtUtc);
    }

    private static async Task<IResult> UserStatus(Guid userId, UserStatusRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, UserManager<ApplicationUser> users, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (request.Status is not ("Active" or "Suspended") || reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Invalid status", "Status Active|Suspended and a reason of 10–500 characters are required.");
        var actor = principal.UserId();
        if (actor == userId) return ApiCommon.Problem(409, "Cannot change own status");
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return ApiCommon.NotFound("User");
        var now = time.GetUtcNow();
        var before = new { user.IsActive, user.SuspendedAtUtc, user.SuspensionReason };
        if (request.Status == "Suspended")
        {
            if (user.SuspendedAtUtc is not null) return Results.Ok(await UserRowAsync(db, user, ct));
            user.SuspendedAtUtc = now;
            user.SuspensionReason = reason;
            foreach (var session in await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null)
                         .ToListAsync(ct))
                session.RevokedAtUtc = now;
        }
        else
        {
            if (user.SuspendedAtUtc is null && user.IsActive) return Results.Ok(await UserRowAsync(db, user, ct));
            if (await db.TeacherProfiles.AnyAsync(t => t.UserId == userId && t.ClosedAtUtc != null, ct))
                return ApiCommon.Problem(409, "Account closed", "Closed tutor accounts cannot be reactivated.");
            user.SuspendedAtUtc = null;
            user.SuspensionReason = null;
            user.IsActive = true;
        }
        db.Audit(actor, request.Status == "Suspended" ? "UserSuspended" : "UserReactivated", "User", user.Id, reason,
            before, new { user.IsActive, user.SuspendedAtUtc, user.SuspensionReason }, now);
        await db.SaveChangesAsync(ct);
        // Rotating the security stamp invalidates any outstanding access tokens on the next request.
        await users.UpdateSecurityStampAsync(user);
        return Results.Ok(await UserRowAsync(db, user, ct));
    }

    private static async Task<IResult> Users(int? page, int? pageSize, string? search, string? role, string? status,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var query = db.Users.AsNoTracking().AsQueryable();
        if (ApiCommon.Clean(search) is { } s)
        {
            if (s.Length > 100) return ApiCommon.Problem(400, "Search too long");
            query = query.Where(u => u.FullName.Contains(s) || u.Email!.Contains(s));
        }
        if (ApiCommon.Clean(role) is { } r)
            query = query.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id &&
                db.Roles.Any(x => x.Id == ur.RoleId && x.Name == r)));
        query = status switch
        {
            null or "" => query,
            "Suspended" => query.Where(u => u.SuspendedAtUtc != null),
            "Active" => query.Where(u => u.SuspendedAtUtc == null && u.IsActive),
            _ => query.Where(_ => false)
        };
        var paged = await query.OrderByDescending(u => u.CreatedAtUtc).ThenBy(u => u.Id).ToPagedAsync(p, size, ct);
        var rows = new List<AdminUserRow>();
        foreach (var u in paged.Items) rows.Add(await UserRowAsync(db, u, ct));
        return Results.Ok(new PagedResult<AdminUserRow>(rows, paged.Page, paged.PageSize, paged.TotalCount, paged.TotalPages));
    }

    private static async Task<IResult> AuditStats(URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rows = await db.AuditLogs.AsNoTracking().Select(a => new { a.CreatedAtUtc, a.ActorUserId, a.EntityType }).ToListAsync(ct);
        return Results.Ok(new AuditStatsResponse(rows.Count, rows.Count(r => r.CreatedAtUtc >= now.AddDays(-1)),
            rows.Count(r => r.CreatedAtUtc >= now.AddDays(-7)), rows.Where(r => r.ActorUserId != null).Select(r => r.ActorUserId).Distinct().Count(),
            rows.Select(r => r.EntityType).Distinct().OrderBy(x => x).ToList()));
    }

    private static IResult SystemStatus(IPaymentGateway payments, ILiveVideoProvider live, IXactQuestionSource questions,
        IEmailNotificationSender email, IPrivateStorageProvider storage) =>
        Results.Ok(new SystemStatusResponse(
            payments.IsAvailable ? payments.ProviderName : "Not connected",
            live.IsAvailable ? live.ProviderName : "Not connected",
            questions.IsAvailable ? questions.ProviderCode : "Not connected",
            email.IsAvailable ? (email.GetType().Name.Contains("Development") ? "Development mailbox" : "SMTP") : "Not connected",
            storage.IsAvailable ? (storage.GetType().Name.Contains("Local") ? "Local disk (development)" : "Configured") : "Not connected"));

    private static async Task<IResult> AuditLogs(int? page, int? pageSize, string? entityType, string? entityId,
        string? actionType, Guid? actorUserId, DateTimeOffset? from, DateTimeOffset? to, string? search, string? status,
        URGuruDbContext db, CancellationToken ct)
    {
        entityType ??= status; // generic list screens filter by "status"
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var query = from a in db.AuditLogs.AsNoTracking()
                    join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id into actors
                    from u in actors.DefaultIfEmpty()
                    select new { a, Name = u != null ? u.FullName : null };
        if (ApiCommon.Clean(entityType) is { } et) query = query.Where(x => x.a.EntityType == et);
        if (ApiCommon.Clean(search) is { } term)
            query = query.Where(x => x.a.Description.Contains(term) || x.a.ActionType.Contains(term) ||
                x.a.EntityId.Contains(term) || (x.Name != null && x.Name.Contains(term)));
        if (ApiCommon.Clean(entityId) is { } eid) query = query.Where(x => x.a.EntityId == eid);
        if (ApiCommon.Clean(actionType) is { } at) query = query.Where(x => x.a.ActionType == at);
        if (actorUserId is not null) query = query.Where(x => x.a.ActorUserId == actorUserId);
        if (from is not null) query = query.Where(x => x.a.CreatedAtUtc >= from);
        if (to is not null) query = query.Where(x => x.a.CreatedAtUtc < to);
        return Results.Ok(await query.OrderByDescending(x => x.a.CreatedAtUtc).ThenBy(x => x.a.Id)
            .Select(x => new AuditLogRow(x.a.Id, x.a.ActorUserId, x.Name, x.a.ActionType, x.a.EntityType, x.a.EntityId,
                x.a.Description, x.a.BeforeData, x.a.AfterData, x.a.CreatedAtUtc)).ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Dashboard(URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var since = time.GetUtcNow().AddDays(-30);
        var payments = await db.Payments.Where(x => x.Status == PaymentStatus.Completed && x.VerifiedAtUtc >= since)
            .Select(x => x.Amount).ToListAsync(ct);
        return Results.Ok(new AdminDashboardResponse(
            await db.StudentProfiles.CountAsync(ct),
            await db.TeacherProfiles.CountAsync(t => t.VerificationStatus == VerificationStatus.Approved, ct),
            await db.TeacherProfiles.CountAsync(t => t.VerificationStatus == VerificationStatus.Pending &&
                t.ApplicationSubmittedAtUtc != null && ReviewStages.Contains(t.ApplicationStage), ct),
            await db.DemoVideos.CountAsync(d => d.ModerationStatus == DemoVideoModerationStatus.Pending &&
                d.ProcessingStatus == DemoVideoProcessingStatus.Processing, ct),
            await db.ClassOfferings.CountAsync(c => c.Status == ClassStatus.Published, ct),
            await db.Enrollments.CountAsync(e => e.Status == EnrollmentStatus.Active, ct),
            await db.SupportCases.CountAsync(c => c.Status != SupportCaseStatus.Resolved &&
                c.Status != SupportCaseStatus.Closed, ct),
            await db.SupportCases.CountAsync(c => c.CaseType == SupportCaseType.Safeguarding &&
                c.Status != SupportCaseStatus.Resolved && c.Status != SupportCaseStatus.Closed, ct),
            await db.Refunds.CountAsync(r => r.Status == RefundStatus.Requested || r.Status == RefundStatus.InformationRequested || r.Status == RefundStatus.Approved, ct),
            await db.ForumReports.CountAsync(r => r.Status == Modules.Community.Domain.ForumReportStatus.Pending, ct),
            payments.Sum(), await EnrollmentTrendAsync(db, time.GetUtcNow(), ct),
            await (from r in db.Refunds.AsNoTracking()
                   join o in db.Orders.AsNoTracking() on r.OrderId equals o.Id
                   join b in db.ClassBatches.AsNoTracking() on o.BatchId equals b.Id
                   join u in db.Users.AsNoTracking() on r.RequestedByUserId equals u.Id
                   where r.Status == RefundStatus.Requested || r.Status == RefundStatus.InformationRequested || r.Status == RefundStatus.Approved
                   orderby r.CreatedAtUtc descending
                   select new DashboardRefund(r.Id, u.FullName, b.ClassOffering.Title, r.Amount, r.Reason,
                       r.Status.ToString(), r.CreatedAtUtc)).Take(3).ToListAsync(ct),
            await (from a in db.AuditLogs.AsNoTracking()
                   join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id into actors
                   from u in actors.DefaultIfEmpty()
                   orderby a.CreatedAtUtc descending
                   select new AuditLogRow(a.Id, a.ActorUserId, u != null ? u.FullName : null, a.ActionType, a.EntityType,
                       a.EntityId, a.Description, null, null, a.CreatedAtUtc)).Take(5).ToListAsync(ct)));
    }

    /// <summary>New enrollments per month for the last six calendar months (including the current one).</summary>
    private static async Task<List<MonthlyCount>> EnrollmentTrendAsync(URGuruDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var start = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(-5);
        var dates = await db.Enrollments.AsNoTracking().Where(e => e.EnrolledAtUtc >= start).Select(e => e.EnrolledAtUtc).ToListAsync(ct);
        return Enumerable.Range(0, 6).Select(i => start.AddMonths(i)).Select(m => new MonthlyCount(
            m.ToString("MMM", System.Globalization.CultureInfo.InvariantCulture),
            dates.Count(d => d.Year == m.Year && d.Month == m.Month))).ToList();
    }
}
