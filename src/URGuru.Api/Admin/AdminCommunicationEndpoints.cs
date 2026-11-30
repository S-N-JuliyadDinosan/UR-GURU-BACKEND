using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Notifications.Domain;

namespace URGuru.Api.Admin;

public sealed record AnnouncementRequest(string? Title, string? Body, string? Audience);
public sealed record AnnouncementRow(Guid Id, string Title, string Body, string Audience, string Status, string CreatedBy,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc, DateTimeOffset? PublishedAtUtc, int RecipientCount);
public sealed record AnnouncementStats(int Total, int Draft, int Published, int Archived, int RecipientsReached);
public sealed record PublishedAnnouncement(Guid Id, string Title, string Body, DateTimeOffset PublishedAtUtc);

public sealed record TutorThreadRow(Guid TutorId, string TutorCode, string TutorName, string? LastMessage, bool LastFromAdmin,
    DateTimeOffset? LastAtUtc, int Unread, int Total);
public sealed record TutorThreadStats(int Threads, int UnreadThreads, int UnreadMessages, int MessagesLast7Days);
public sealed record TutorMessageDto(Guid Id, bool FromAdmin, string SenderName, string Body, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc);
public sealed record TutorThread(Guid TutorId, string TutorCode, string TutorName, IReadOnlyList<TutorMessageDto> Messages);
public sealed record SendMessageRequest(string? Body);

public sealed record StaffRow(Guid UserId, string FullName, string Email, IReadOnlyList<string> Roles, string Status,
    DateTimeOffset CreatedAtUtc);
public sealed record StaffStats(int Total, int Admins, int Hr, int Suspended, int InvitationPending);
public sealed record CreateStaffRequest(string? FullName, string? Email, IReadOnlyList<string>? Roles);
public sealed record StaffRolesRequest(IReadOnlyList<string>? Roles, string? Reason);
public sealed record RolePermissions(string Role, string Description, IReadOnlyList<string> Permissions);

public sealed record PlatformSettingsDto(int TrialAllowance, string DefaultLanguage, string? MaintenanceNotice,
    DateTimeOffset? UpdatedAtUtc);
public sealed record PublicPlatformNotice(string DefaultLanguage, string? MaintenanceNotice);

public sealed record ReportDay(DateOnly Date, decimal Revenue, int Enrollments, int SessionsDelivered);
public sealed record ReportTopClass(Guid ClassId, string ClassCode, string Title, string TutorName, int Enrollments, decimal Revenue);
public sealed record ReportSummary(DateTimeOffset FromUtc, DateTimeOffset ToUtc, decimal Revenue, decimal RefundsPaid,
    decimal NetRevenue, int Payments, int NewEnrollments, int NewStudents, int TutorsApproved, int SessionsDelivered,
    int SessionsCancelled, decimal AttendanceRate, int TrialsBooked, int TrialsCompleted, int SupportCasesOpened,
    decimal PayoutsProcessed, IReadOnlyList<ReportDay> Daily, IReadOnlyList<ReportTopClass> TopClasses);

public sealed record AdminPaperRow(Guid Id, string Title, string SubjectName, string Medium, Guid? TutorId, string TutorCode,
    string TutorName, int QuestionCount, int DurationMinutes, string Status, DateTimeOffset CreatedAtUtc, int AssignedStudents,
    int SubmittedAttempts, decimal? AverageScore);
public sealed record AdminPaperStats(int Total, int Published, int CorrectionsRequested, int Archived, int AssignedStudents);
public sealed record PaperStatusRequest(string? Status, string? Reason);

public sealed record TrialRow(Guid Id, Guid StudentId, string StudentCode, string StudentName, Guid ClassId, string ClassCode,
    string ClassTitle, Guid BatchId, string BatchName, Guid LiveSessionId, string SessionTitle, DateTimeOffset SessionStartAtUtc,
    string TutorName, string Status, string? Note, DateTimeOffset CreatedAtUtc);
public sealed record TrialStats(int Total, int Booked, int Confirmed, int Completed, int Cancelled, int Allowance);
public sealed record BookTrialRequest(Guid LiveSessionId);
public sealed record AdminBookTrialRequest(Guid StudentId, Guid LiveSessionId);
public sealed record TrialStatusRequest(string? Status, string? Note);

public static class PlatformSettingKeys
{
    public const string TrialAllowance = "trials.allowancePerStudent";
    public const string DefaultLanguage = "platform.defaultLanguage";
    public const string MaintenanceNotice = "platform.maintenanceNotice";
    public const int DefaultTrialAllowance = 1;
    public const int MaxTrialBookingsPerSession = 5;
    public static readonly string[] Languages = ["English", "Tamil", "Sinhala"];

    public static async Task<string?> GetAsync(this URGuruDbContext db, string key, CancellationToken ct) =>
        await db.PlatformSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).SingleOrDefaultAsync(ct);

    public static async Task<int> TrialAllowanceAsync(this URGuruDbContext db, CancellationToken ct) =>
        int.TryParse(await db.GetAsync(TrialAllowance, ct), out var v) ? v : DefaultTrialAllowance;
}

/// <summary>Announcements, tutor messaging, staff roles, settings, reports, assessment review and free trials.</summary>
public static class AdminCommunicationEndpoints
{
    private static readonly string[] Audiences = ["All", "Students", "Tutors"];
    private static readonly string[] StaffRoles = [UserRoles.Admin, UserRoles.Hr];

    public static IEndpointRouteBuilder MapAdminCommunicationEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin Communication").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);

        admin.MapGet("/announcements", Announcements).Produces<PagedResult<AnnouncementRow>>(200)
            .WithDescription("status: Draft|Published|Archived.");
        admin.MapGet("/announcements/stats", AnnouncementCounters).Produces<AnnouncementStats>(200);
        admin.MapPost("/announcements", CreateAnnouncement).Produces<AnnouncementRow>(201).ProducesProblem(400);
        admin.MapPatch("/announcements/{id:guid}", UpdateAnnouncement).Produces<AnnouncementRow>(200).ProducesProblem(409);
        admin.MapPost("/announcements/{id:guid}/publish", PublishAnnouncement).Produces<AnnouncementRow>(200)
            .WithSummary("Publish an announcement (sends in-app notifications to the audience)");
        admin.MapPost("/announcements/{id:guid}/archive", ArchiveAnnouncement).Produces<AnnouncementRow>(200);
        app.MapGroup("/api/v1/announcements").WithTags("Announcements").NoStore().MapGet("", MyAnnouncements)
            .RequireAuthorization(AuthorizationPolicies.ActiveUser).Produces<IReadOnlyList<PublishedAnnouncement>>(200)
            .WithSummary("Published announcements for the signed-in user's role");

        admin.MapGet("/tutor-messages", Threads).Produces<PagedResult<TutorThreadRow>>(200)
            .WithDescription("status: Unread to show only threads with unread tutor messages.");
        admin.MapGet("/tutor-messages/stats", ThreadCounters).Produces<TutorThreadStats>(200);
        admin.MapGet("/tutor-messages/{tutorId:guid}", AdminThread).Produces<TutorThread>(200).ProducesProblem(404);
        admin.MapPost("/tutor-messages/{tutorId:guid}", AdminSend).Produces<TutorMessageDto>(201).ProducesProblem(400);
        var teacher = app.MapGroup("/api/v1/teacher/messages").WithTags("Tutor Messages").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        teacher.MapGet("", TeacherThread).Produces<TutorThread>(200).WithSummary("My conversation with UR GURU admins");
        teacher.MapPost("", TeacherSend).Produces<TutorMessageDto>(201).WithSummary("Message UR GURU admins");

        admin.MapGet("/staff", Staff).Produces<PagedResult<StaffRow>>(200).WithDescription("status: Admin|HR|Suspended|InvitationPending.");
        admin.MapGet("/staff/stats", StaffCounters).Produces<StaffStats>(200);
        admin.MapGet("/roles", Roles).Produces<IReadOnlyList<RolePermissions>>(200).WithSummary("Staff roles and what they allow");
        admin.MapPost("/staff", CreateStaff).Produces<StaffRow>(201).ProducesProblem(409)
            .WithSummary("Invite a staff member (Admin and/or HR)");
        admin.MapPut("/staff/{userId:guid}/roles", SetStaffRoles).Produces<StaffRow>(200).ProducesProblem(409)
            .WithSummary("Change a staff member's roles (signs them out)");

        admin.MapGet("/settings", GetSettings).Produces<PlatformSettingsDto>(200);
        admin.MapPut("/settings", PutSettings).Produces<PlatformSettingsDto>(200).ProducesProblem(400);
        app.MapGet("/api/v1/platform/notice", PublicNotice).WithTags("Platform").AllowAnonymous()
            .Produces<PublicPlatformNotice>(200).WithSummary("Maintenance notice and default language");

        admin.MapGet("/reports/summary", Report).Produces<ReportSummary>(200).ProducesProblem(400)
            .WithSummary("Platform report for the last N days (default 30, max 366)");

        admin.MapGet("/assessments", Papers).Produces<PagedResult<AdminPaperRow>>(200)
            .WithDescription("Tutor-authored XACT papers. status: Published|Draft (corrections requested)|Archived.");
        admin.MapGet("/assessments/stats", PaperCounters).Produces<AdminPaperStats>(200);
        admin.MapGet("/assessments/{paperId:guid}", PaperDetail).ProducesProblem(404).WithSummary("Paper with questions");
        admin.MapPost("/assessments/{paperId:guid}/status", PaperStatus).Produces<AdminPaperRow>(200).ProducesProblem(400)
            .WithSummary("Approve (Published), request corrections (Draft) or withdraw (Archived) a paper");

        admin.MapGet("/trials", Trials).Produces<PagedResult<TrialRow>>(200).WithDescription("status: Booked|Confirmed|Completed|Cancelled|Upcoming.");
        admin.MapGet("/trials/stats", TrialCounters).Produces<TrialStats>(200);
        admin.MapPost("/trials", AdminBookTrial).Produces<TrialRow>(201).ProducesProblem(409).WithSummary("Book a free trial for a student");
        admin.MapPatch("/trials/{trialId:guid}", SetTrialStatus).Produces<TrialRow>(200).ProducesProblem(409);
        var trials = app.MapGroup("/api/v1/trials").WithTags("Free Trials").NoStore()
            .RequireAuthorization(AuthorizationPolicies.StudentOnly);
        trials.MapPost("", StudentBookTrial).Produces<TrialRow>(201).ProducesProblem(409).WithSummary("Book a free trial live session");
        trials.MapGet("/me", MyTrials).Produces<IReadOnlyList<TrialRow>>(200);
        trials.MapPost("/{trialId:guid}/cancel", StudentCancelTrial).Produces<TrialRow>(200);
        return app;
    }

    private static string? Text(string? value, int min, int max) =>
        ApiCommon.Clean(value) is { } v && v.Length >= min && v.Length <= max ? v : null;

    // =========================================================================================== announcements

    private static IQueryable<AnnouncementRow> AnnouncementQuery(URGuruDbContext db, IQueryable<Announcement> source) =>
        from a in source
        join u in db.Users.AsNoTracking() on a.CreatedByUserId equals u.Id into creators
        from u in creators.DefaultIfEmpty()
        select new AnnouncementRow(a.Id, a.Title, a.Body, a.Audience, a.Status.ToString(), u != null ? u.FullName : "System",
            a.CreatedAtUtc, a.UpdatedAtUtc, a.PublishedAtUtc, a.RecipientCount);

    private static async Task<AnnouncementRow> AnnouncementRowAsync(URGuruDbContext db, Guid id, CancellationToken ct) =>
        await AnnouncementQuery(db, db.Announcements.AsNoTracking().Where(a => a.Id == id)).SingleAsync(ct);

    private static async Task<IResult> Announcements(int? page, int? pageSize, string? search, string? status,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<AnnouncementStatus>(status, out var filter)) return ApiCommon.Problem(400, "Invalid status");
        var q = db.Announcements.AsNoTracking();
        if (filter is not null) q = q.Where(a => a.Status == filter);
        if (ApiCommon.Clean(search) is { } s) q = q.Where(a => a.Title.Contains(s) || a.Body.Contains(s));
        q = q.OrderByDescending(a => a.PublishedAtUtc ?? a.UpdatedAtUtc ?? a.CreatedAtUtc).ThenBy(a => a.Id);
        var total = await q.CountAsync(ct);
        var ids = await q.Skip((p - 1) * size).Take(size).Select(a => a.Id).ToListAsync(ct);
        var rows = await AnnouncementQuery(db, db.Announcements.AsNoTracking().Where(a => ids.Contains(a.Id))).ToListAsync(ct);
        return Results.Ok(new PagedResult<AnnouncementRow>(ids.Select(id => rows.Single(r => r.Id == id)).ToList(), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> AnnouncementCounters(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.Announcements.AsNoTracking().Select(a => new { a.Status, a.RecipientCount }).ToListAsync(ct);
        return Results.Ok(new AnnouncementStats(rows.Count, rows.Count(r => r.Status == AnnouncementStatus.Draft),
            rows.Count(r => r.Status == AnnouncementStatus.Published), rows.Count(r => r.Status == AnnouncementStatus.Archived),
            rows.Sum(r => r.RecipientCount)));
    }

    private static IResult? ValidateAnnouncement(AnnouncementRequest request, out string title, out string body, out string audience)
    {
        title = Text(request.Title, 3, 200) ?? "";
        body = Text(request.Body, 10, 4000) ?? "";
        audience = Audiences.FirstOrDefault(a => string.Equals(a, request.Audience?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";
        return title == "" || body == "" || audience == ""
            ? ApiCommon.Problem(400, "Invalid announcement", "Title (3–200), message (10–4000) and audience All|Students|Tutors are required.")
            : null;
    }

    private static async Task<IResult> CreateAnnouncement(AnnouncementRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (ValidateAnnouncement(request, out var title, out var body, out var audience) is { } invalid) return invalid;
        var now = time.GetUtcNow();
        var a = new Announcement
        {
            Id = Guid.NewGuid(), Title = title, Body = body, Audience = audience, Status = AnnouncementStatus.Draft,
            CreatedByUserId = principal.UserId()!.Value, CreatedAtUtc = now
        };
        db.Announcements.Add(a);
        db.Audit(principal.UserId(), "AnnouncementDrafted", "Announcement", a.Id, title, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/announcements/{a.Id}", await AnnouncementRowAsync(db, a.Id, ct));
    }

    private static async Task<IResult> UpdateAnnouncement(Guid id, AnnouncementRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (ValidateAnnouncement(request, out var title, out var body, out var audience) is { } invalid) return invalid;
        var a = await db.Announcements.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ApiCommon.NotFound("Announcement");
        if (a.Status != AnnouncementStatus.Draft)
            return ApiCommon.Problem(409, "Announcement already published", "Only drafts can be edited.");
        var now = time.GetUtcNow();
        a.Title = title;
        a.Body = body;
        a.Audience = audience;
        a.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "AnnouncementEdited", "Announcement", a.Id, title, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await AnnouncementRowAsync(db, a.Id, ct));
    }

    private static IQueryable<Guid> AudienceUsers(URGuruDbContext db, string audience)
    {
        var roles = audience switch
        {
            "Students" => new[] { UserRoles.Student },
            "Tutors" => new[] { UserRoles.Teacher },
            _ => new[] { UserRoles.Student, UserRoles.Teacher }
        };
        return (from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                join u in db.Users on ur.UserId equals u.Id
                where roles.Contains(r.Name!) && u.IsActive && u.SuspendedAtUtc == null
                select u.Id).Distinct();
    }

    private static async Task<IResult> PublishAnnouncement(Guid id, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var a = await db.Announcements.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ApiCommon.NotFound("Announcement");
        if (a.Status != AnnouncementStatus.Draft)
            return ApiCommon.Problem(409, "Not a draft", $"Announcement is {a.Status}.");
        var now = time.GetUtcNow();
        var recipients = await AudienceUsers(db, a.Audience).ToListAsync(ct);
        foreach (var user in recipients)
            db.Notify(user, "Announcement", a.Title, a.Body, "Announcement", a.Id, now);
        a.Status = AnnouncementStatus.Published;
        a.PublishedAtUtc = now;
        a.UpdatedAtUtc = now;
        a.RecipientCount = recipients.Count;
        db.Audit(principal.UserId(), "AnnouncementPublished", "Announcement", a.Id,
            $"{a.Title} → {a.Audience} ({recipients.Count} recipients)", at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await AnnouncementRowAsync(db, a.Id, ct));
    }

    private static async Task<IResult> ArchiveAnnouncement(Guid id, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var a = await db.Announcements.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ApiCommon.NotFound("Announcement");
        if (a.Status != AnnouncementStatus.Archived)
        {
            var now = time.GetUtcNow();
            a.Status = AnnouncementStatus.Archived;
            a.UpdatedAtUtc = now;
            db.Audit(principal.UserId(), "AnnouncementArchived", "Announcement", a.Id, a.Title, at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(await AnnouncementRowAsync(db, a.Id, ct));
    }

    private static async Task<IResult> MyAnnouncements(ClaimsPrincipal principal, URGuruDbContext db, CancellationToken ct)
    {
        var audiences = new List<string>();
        if (principal.IsInRole(UserRoles.Student)) audiences.Add("Students");
        if (principal.IsInRole(UserRoles.Teacher)) audiences.Add("Tutors");
        if (audiences.Count > 0 || principal.IsAdmin()) audiences.Add("All");
        if (principal.IsAdmin()) audiences.AddRange(["Students", "Tutors"]);
        return Results.Ok(await db.Announcements.AsNoTracking()
            .Where(a => a.Status == AnnouncementStatus.Published && audiences.Contains(a.Audience))
            .OrderByDescending(a => a.PublishedAtUtc).Take(50)
            .Select(a => new PublishedAnnouncement(a.Id, a.Title, a.Body, a.PublishedAtUtc!.Value)).ToListAsync(ct));
    }

    // =========================================================================================== tutor messages

    private static async Task<IResult> Threads(int? page, int? pageSize, string? search, string? status,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (status is not (null or "" or "Unread")) return ApiCommon.Problem(400, "Invalid status");
        var messages = await db.TutorMessages.AsNoTracking()
            .Select(m => new { m.TeacherProfileId, m.Body, m.FromAdmin, m.CreatedAtUtc, m.ReadAtUtc }).ToListAsync(ct);
        var tutorIds = messages.Select(m => m.TeacherProfileId).Distinct().ToList();
        var tutors = await (from t in db.TeacherProfiles.AsNoTracking()
                            join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                            where tutorIds.Contains(t.Id)
                            select new { t.Id, t.TeacherCode, u.FullName }).ToListAsync(ct);
        var rows = messages.GroupBy(m => m.TeacherProfileId).Select(g =>
        {
            var last = g.OrderByDescending(m => m.CreatedAtUtc).First();
            var t = tutors.Single(x => x.Id == g.Key);
            return new TutorThreadRow(g.Key, t.TeacherCode, t.FullName, ApiCommon.Truncate(last.Body, 160), last.FromAdmin,
                last.CreatedAtUtc, g.Count(m => !m.FromAdmin && m.ReadAtUtc == null), g.Count());
        });
        if (ApiCommon.Clean(search) is { } s)
            rows = rows.Where(r => r.TutorName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                r.TutorCode.Contains(s, StringComparison.OrdinalIgnoreCase));
        if (status == "Unread") rows = rows.Where(r => r.Unread > 0);
        var list = rows.OrderByDescending(r => r.Unread > 0).ThenByDescending(r => r.LastAtUtc).ToList();
        return Results.Ok(new PagedResult<TutorThreadRow>(list.Skip((p - 1) * size).Take(size).ToList(), p, size, list.Count,
            (int)Math.Ceiling(list.Count / (double)size)));
    }

    private static async Task<IResult> ThreadCounters(URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var since = time.GetUtcNow().AddDays(-7);
        var rows = await db.TutorMessages.AsNoTracking()
            .Select(m => new { m.TeacherProfileId, Unread = !m.FromAdmin && m.ReadAtUtc == null, m.CreatedAtUtc }).ToListAsync(ct);
        return Results.Ok(new TutorThreadStats(rows.Select(r => r.TeacherProfileId).Distinct().Count(),
            rows.Where(r => r.Unread).Select(r => r.TeacherProfileId).Distinct().Count(), rows.Count(r => r.Unread),
            rows.Count(r => r.CreatedAtUtc >= since)));
    }

    private static async Task<TutorThread?> ThreadAsync(URGuruDbContext db, Guid tutorId, bool readerIsAdmin, DateTimeOffset now,
        CancellationToken ct)
    {
        var tutor = await (from t in db.TeacherProfiles.AsNoTracking()
                           join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                           where t.Id == tutorId
                           select new { t.Id, t.TeacherCode, u.FullName }).SingleOrDefaultAsync(ct);
        if (tutor is null) return null;
        // Opening the thread marks the other side's messages as read.
        var unread = await db.TutorMessages.Where(m => m.TeacherProfileId == tutorId && m.FromAdmin != readerIsAdmin &&
            m.ReadAtUtc == null).ToListAsync(ct);
        foreach (var m in unread) m.ReadAtUtc = now;
        if (unread.Count > 0) await db.SaveChangesAsync(ct);
        var messages = await (from m in db.TutorMessages.AsNoTracking()
                              join u in db.Users.AsNoTracking() on m.SenderUserId equals u.Id
                              where m.TeacherProfileId == tutorId
                              orderby m.CreatedAtUtc
                              select new TutorMessageDto(m.Id, m.FromAdmin, m.FromAdmin ? "UR GURU · " + u.FullName : u.FullName,
                                  m.Body, m.CreatedAtUtc, m.ReadAtUtc)).ToListAsync(ct);
        return new TutorThread(tutor.Id, tutor.TeacherCode, tutor.FullName, messages.TakeLast(200).ToList());
    }

    private static async Task<IResult> AdminThread(Guid tutorId, URGuruDbContext db, TimeProvider time, CancellationToken ct) =>
        await ThreadAsync(db, tutorId, true, time.GetUtcNow(), ct) is { } thread ? Results.Ok(thread) : ApiCommon.NotFound("Tutor");

    private static async Task<IResult> AdminSend(Guid tutorId, SendMessageRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Text(request.Body, 1, 4000) is not { } body) return ApiCommon.Problem(400, "Message required", "1–4000 characters.");
        var tutor = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.Id == tutorId, ct);
        if (tutor is null) return ApiCommon.NotFound("Tutor");
        var now = time.GetUtcNow();
        var message = new TutorMessage
        {
            Id = Guid.NewGuid(), TeacherProfileId = tutorId, SenderUserId = principal.UserId()!.Value, FromAdmin = true,
            Body = body, CreatedAtUtc = now
        };
        db.TutorMessages.Add(message);
        db.Notify(tutor.UserId, "TutorMessage", "New message from UR GURU", ApiCommon.Truncate(body, 300), "TutorMessage", message.Id, now);
        await db.SaveChangesAsync(ct);
        var sender = await db.Users.AsNoTracking().Where(u => u.Id == message.SenderUserId).Select(u => u.FullName).SingleAsync(ct);
        return Results.Created($"/api/v1/admin/tutor-messages/{tutorId}",
            new TutorMessageDto(message.Id, true, "UR GURU · " + sender, body, now, null));
    }

    private static async Task<IResult> TeacherThread(ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        var tutor = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == principal.UserId(), ct);
        if (tutor is null) return ApiCommon.NotFound("Tutor profile");
        return Results.Ok(await ThreadAsync(db, tutor.Id, false, time.GetUtcNow(), ct));
    }

    private static async Task<IResult> TeacherSend(SendMessageRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        if (Text(request.Body, 1, 4000) is not { } body) return ApiCommon.Problem(400, "Message required", "1–4000 characters.");
        var userId = principal.UserId()!.Value;
        var tutor = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == userId, ct);
        if (tutor is null) return ApiCommon.NotFound("Tutor profile");
        var now = time.GetUtcNow();
        var message = new TutorMessage
        {
            Id = Guid.NewGuid(), TeacherProfileId = tutor.Id, SenderUserId = userId, FromAdmin = false, Body = body, CreatedAtUtc = now
        };
        db.TutorMessages.Add(message);
        var name = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).SingleAsync(ct);
        foreach (var adminUser in await (from ur in db.UserRoles
                                         join r in db.Roles on ur.RoleId equals r.Id
                                         where r.Name == UserRoles.Admin
                                         select ur.UserId).Distinct().ToListAsync(ct))
            db.Notify(adminUser, "TutorMessage", $"Message from {name} ({tutor.TeacherCode})", ApiCommon.Truncate(body, 300),
                "TeacherProfile", tutor.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Created("/api/v1/teacher/messages", new TutorMessageDto(message.Id, false, name, body, now, null));
    }

    // =========================================================================================== staff & roles

    private static async Task<List<StaffRow>> StaffRowsAsync(URGuruDbContext db, Guid? only, CancellationToken ct)
    {
        var links = await (from ur in db.UserRoles.AsNoTracking()
                           join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where r.Name == UserRoles.Admin || r.Name == UserRoles.Hr
                           where only == null || ur.UserId == only
                           select new { ur.UserId, Role = r.Name! }).ToListAsync(ct);
        var ids = links.Select(l => l.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(ct);
        return users.Select(u => new StaffRow(u.Id, u.FullName, u.Email ?? "",
                links.Where(l => l.UserId == u.Id).Select(l => l.Role).OrderBy(r => r).ToList(),
                u.SuspendedAtUtc is not null || !u.IsActive ? "Suspended" : u.PasswordHash is null ? "InvitationPending" : "Active",
                u.CreatedAtUtc))
            .OrderBy(r => r.FullName).ToList();
    }

    private static async Task<IResult> Staff(int? page, int? pageSize, string? search, string? status, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        IEnumerable<StaffRow> rows = await StaffRowsAsync(db, null, ct);
        if (ApiCommon.Clean(search) is { } s)
            rows = rows.Where(r => r.FullName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                r.Email.Contains(s, StringComparison.OrdinalIgnoreCase));
        rows = status switch
        {
            null or "" => rows,
            "Admin" or "HR" => rows.Where(r => r.Roles.Contains(status)),
            "Suspended" or "InvitationPending" or "Active" => rows.Where(r => r.Status == status),
            _ => rows.Take(0)
        };
        var list = rows.ToList();
        return Results.Ok(new PagedResult<StaffRow>(list.Skip((p - 1) * size).Take(size).ToList(), p, size, list.Count,
            (int)Math.Ceiling(list.Count / (double)size)));
    }

    private static async Task<IResult> StaffCounters(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await StaffRowsAsync(db, null, ct);
        return Results.Ok(new StaffStats(rows.Count, rows.Count(r => r.Roles.Contains(UserRoles.Admin)),
            rows.Count(r => r.Roles.Contains(UserRoles.Hr)), rows.Count(r => r.Status == "Suspended"),
            rows.Count(r => r.Status == "InvitationPending")));
    }

    private static IResult Roles() => Results.Ok(new[]
    {
        new RolePermissions(UserRoles.Admin, "Full operations access", [
            "Students, tutors, guardians and staff accounts", "Tutor verification final decisions",
            "Courses, batches, live classes and publishing", "Payments, refunds, payouts and pricing",
            "Support, safeguarding and content moderation", "Announcements, settings, reports and audit logs"]),
        new RolePermissions(UserRoles.Hr, "Tutor recruitment", [
            "Schedule tutor interviews", "Record interview outcomes", "View tutor applications in the interview stage"])
    });

    private static List<string>? ParseRoles(IReadOnlyList<string>? roles)
    {
        var parsed = (roles ?? []).Select(r => StaffRoles.FirstOrDefault(s => string.Equals(s, r?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return parsed.Count == 0 || parsed.Any(r => r is null) ? null : parsed.Distinct().ToList()!;
    }

    private static async Task<IResult> CreateStaff(CreateStaffRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        UserManager<ApplicationUser> users, IEmailNotificationSender email, TimeProvider time, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var address = request.Email?.Trim() ?? "";
        var name = Text(request.FullName, 2, 200);
        if (!MailAddress.TryCreate(address, out var parsedAddress) || parsedAddress.Address != address || address.Length > 256 ||
            name is null)
            return ApiCommon.Problem(400, "Invalid staff member", "A valid email and full name are required.");
        if (ParseRoles(request.Roles) is not { } roles)
            return ApiCommon.Problem(400, "Invalid roles", "Choose Admin and/or HR.");
        if (!email.IsAvailable)
            return ApiCommon.Problem(503, "Email unavailable", "Invitations need email delivery to be configured.");
        if (await users.FindByEmailAsync(address) is not null)
            return ApiCommon.Problem(409, "Email in use", "An account with this email already exists.");
        var now = time.GetUtcNow();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), Email = address, UserName = address, FullName = name, EmailConfirmed = true,
            IsActive = true, CreatedAtUtc = now
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
            return ApiCommon.Problem(409, "Could not create account", string.Join(" ", created.Errors.Select(e => e.Description)));
        if (!(await users.AddToRolesAsync(user, roles)).Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException("Staff roles are missing.");
        }
        db.Audit(principal.UserId(), "StaffCreated", "User", user.Id, $"Staff account created with roles {string.Join(", ", roles)}.",
            at: now);
        await db.SaveChangesAsync(ct);
        await AdminStudentEndpoints.SendLinkAsync(users, email, user, loggers.CreateLogger("AdminStaff"), ct);
        return Results.Created($"/api/v1/admin/staff/{user.Id}", (await StaffRowsAsync(db, user.Id, ct))[0]);
    }

    private static async Task<IResult> SetStaffRoles(Guid userId, StaffRolesRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, UserManager<ApplicationUser> users, TimeProvider time, CancellationToken ct)
    {
        if (ParseRoles(request.Roles) is not { } roles) return ApiCommon.Problem(400, "Invalid roles", "Choose Admin and/or HR.");
        if (AdminOperationsEndpoints.Reason(request.Reason) is not { } reason)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return ApiCommon.NotFound("User");
        var current = (await users.GetRolesAsync(user)).Where(r => StaffRoles.Contains(r)).ToList();
        if (current.Count == 0) return ApiCommon.NotFound("Staff member");
        var removing = current.Except(roles).ToList();
        var adding = roles.Except(current).ToList();
        if (removing.Contains(UserRoles.Admin))
        {
            if (userId == principal.UserId())
                return ApiCommon.Problem(409, "Cannot remove own admin role", "Ask another admin to change your roles.");
            var otherAdmins = (await users.GetUsersInRoleAsync(UserRoles.Admin))
                .Count(u => u.Id != userId && u.IsActive && u.SuspendedAtUtc == null);
            if (otherAdmins == 0) return ApiCommon.Problem(409, "Last admin", "At least one active admin must remain.");
        }
        if (removing.Count == 0 && adding.Count == 0) return Results.Ok((await StaffRowsAsync(db, userId, ct))[0]);
        if (removing.Count > 0 && !(await users.RemoveFromRolesAsync(user, removing)).Succeeded)
            return ApiCommon.Problem(409, "Could not change roles");
        if (adding.Count > 0 && !(await users.AddToRolesAsync(user, adding)).Succeeded)
            return ApiCommon.Problem(409, "Could not change roles");
        var now = time.GetUtcNow();
        foreach (var session in await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null).ToListAsync(ct))
            session.RevokedAtUtc = now;
        db.Audit(principal.UserId(), "StaffRolesChanged", "User", userId, reason, new { Roles = current }, new { Roles = roles }, now);
        await db.SaveChangesAsync(ct);
        await users.UpdateSecurityStampAsync(user);
        return Results.Ok((await StaffRowsAsync(db, userId, ct))[0]);
    }

    // =========================================================================================== settings

    private static async Task<PlatformSettingsDto> SettingsAsync(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.PlatformSettings.AsNoTracking().ToListAsync(ct);
        string? Get(string key) => rows.FirstOrDefault(r => r.Key == key)?.Value;
        return new PlatformSettingsDto(
            int.TryParse(Get(PlatformSettingKeys.TrialAllowance), out var allowance) ? allowance : PlatformSettingKeys.DefaultTrialAllowance,
            Get(PlatformSettingKeys.DefaultLanguage) ?? "English",
            string.IsNullOrEmpty(Get(PlatformSettingKeys.MaintenanceNotice)) ? null : Get(PlatformSettingKeys.MaintenanceNotice),
            rows.Count == 0 ? null : rows.Max(r => r.UpdatedAtUtc));
    }

    private static async Task<IResult> GetSettings(URGuruDbContext db, CancellationToken ct) => Results.Ok(await SettingsAsync(db, ct));

    private static async Task<IResult> PutSettings(PlatformSettingsDto request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var language = PlatformSettingKeys.Languages.FirstOrDefault(l => string.Equals(l, request.DefaultLanguage?.Trim(),
            StringComparison.OrdinalIgnoreCase));
        var notice = ApiCommon.Clean(request.MaintenanceNotice);
        if (request.TrialAllowance is < 0 or > 5 || language is null || notice?.Length > 500)
            return ApiCommon.Problem(400, "Invalid settings",
                "Trial allowance 0–5, default language English|Tamil|Sinhala, maintenance notice max 500 characters.");
        var before = await SettingsAsync(db, ct);
        var now = time.GetUtcNow();
        var actor = principal.UserId();
        async Task Set(string key, string value)
        {
            var row = await db.PlatformSettings.SingleOrDefaultAsync(s => s.Key == key, ct);
            if (row is null) db.PlatformSettings.Add(new PlatformSetting { Key = key, Value = value, UpdatedByUserId = actor, UpdatedAtUtc = now });
            else if (row.Value != value) { row.Value = value; row.UpdatedByUserId = actor; row.UpdatedAtUtc = now; }
        }
        await Set(PlatformSettingKeys.TrialAllowance, request.TrialAllowance.ToString());
        await Set(PlatformSettingKeys.DefaultLanguage, language);
        await Set(PlatformSettingKeys.MaintenanceNotice, notice ?? "");
        db.Audit(actor, "PlatformSettingsChanged", "PlatformSetting", "platform", "Platform settings updated.", before,
            new { request.TrialAllowance, DefaultLanguage = language, MaintenanceNotice = notice }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await SettingsAsync(db, ct));
    }

    private static async Task<IResult> PublicNotice(URGuruDbContext db, CancellationToken ct)
    {
        var s = await SettingsAsync(db, ct);
        return Results.Ok(new PublicPlatformNotice(s.DefaultLanguage, s.MaintenanceNotice));
    }

    // =========================================================================================== reports

    private static async Task<IResult> Report(int? days, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var span = days ?? 30;
        if (span is < 1 or > 366) return ApiCommon.Problem(400, "Invalid range", "days must be 1–366.");
        var toUtc = time.GetUtcNow();
        var fromUtc = toUtc.AddDays(-span);
        var payments = await (from p in db.Payments.AsNoTracking()
                              join o in db.Orders.AsNoTracking() on p.OrderId equals o.Id
                              where (p.Status == PaymentStatus.Completed || p.Status == PaymentStatus.Refunded) &&
                                    p.VerifiedAtUtc >= fromUtc && p.VerifiedAtUtc <= toUtc
                              select new { p.Amount, At = p.VerifiedAtUtc!.Value, o.BatchId }).ToListAsync(ct);
        var refunds = await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Processed && r.ProcessedAtUtc >= fromUtc && r.ProcessedAtUtc <= toUtc)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0;
        var enrollments = await db.Enrollments.AsNoTracking().Where(e => e.EnrolledAtUtc >= fromUtc && e.EnrolledAtUtc <= toUtc)
            .Select(e => new { e.BatchId, e.EnrolledAtUtc }).ToListAsync(ct);
        var sessions = await db.LiveSessions.AsNoTracking()
            .Where(s => s.ScheduledStartAtUtc >= fromUtc && s.ScheduledStartAtUtc <= toUtc &&
                        (s.Status == LiveSessionStatus.Completed || s.Status == LiveSessionStatus.Cancelled))
            .Select(s => new { s.Id, s.BatchId, s.Status, s.ScheduledStartAtUtc }).ToListAsync(ct);
        var completedIds = sessions.Where(s => s.Status == LiveSessionStatus.Completed).Select(s => s.Id).ToList();
        var attended = await db.LiveAttendances.AsNoTracking().Where(a => completedIds.Contains(a.LiveSessionId))
            .Select(a => new { a.LiveSessionId, a.StudentId }).Distinct().CountAsync(ct);
        var completedBatches = sessions.Where(s => s.Status == LiveSessionStatus.Completed).Select(s => s.BatchId).ToList();
        var enrolledPerBatch = await db.Enrollments.AsNoTracking()
            .Where(e => completedBatches.Contains(e.BatchId) && e.Status != EnrollmentStatus.Pending && e.Status != EnrollmentStatus.Cancelled)
            .GroupBy(e => e.BatchId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var expected = completedBatches.Sum(b => enrolledPerBatch.FirstOrDefault(x => x.Key == b)?.Count ?? 0);
        var newStudents = await db.StudentProfiles.AsNoTracking().CountAsync(s => s.CreatedAtUtc >= fromUtc && s.CreatedAtUtc <= toUtc, ct);
        var approved = await db.AuditLogs.AsNoTracking().CountAsync(a => a.CreatedAtUtc >= fromUtc && a.CreatedAtUtc <= toUtc &&
            a.EntityType == "TeacherProfile" && a.ActionType.Contains("Approved"), ct);
        var trials = await db.TrialBookings.AsNoTracking().Where(t => t.CreatedAtUtc >= fromUtc && t.CreatedAtUtc <= toUtc)
            .Select(t => t.Status).ToListAsync(ct);
        var cases = await db.SupportCases.AsNoTracking().CountAsync(c => c.CreatedAtUtc >= fromUtc && c.CreatedAtUtc <= toUtc, ct);
        var payouts = await db.TeacherPayouts.AsNoTracking()
            .Where(p => p.ProcessedAtUtc >= fromUtc && p.ProcessedAtUtc <= toUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;

        var daily = Enumerable.Range(0, Math.Min(span, 92) + 1).Select(i => DateOnly.FromDateTime(toUtc.UtcDateTime.Date.AddDays(-i)))
            .Reverse().Select(d => new ReportDay(d,
                payments.Where(p => DateOnly.FromDateTime(p.At.UtcDateTime) == d).Sum(p => p.Amount),
                enrollments.Count(e => DateOnly.FromDateTime(e.EnrolledAtUtc.UtcDateTime) == d),
                sessions.Count(s => s.Status == LiveSessionStatus.Completed && DateOnly.FromDateTime(s.ScheduledStartAtUtc.UtcDateTime) == d)))
            .ToList();

        var batchIds = payments.Select(p => p.BatchId).Concat(enrollments.Select(e => e.BatchId)).Distinct().ToList();
        var classes = await (from b in db.ClassBatches.AsNoTracking()
                             join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
                             join t in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals t.Id
                             join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                             where batchIds.Contains(b.Id)
                             select new { BatchId = b.Id, c.Id, c.ClassCode, c.Title, u.FullName }).ToListAsync(ct);
        var top = classes.GroupBy(c => c.Id).Select(g =>
            {
                var batches = g.Select(x => x.BatchId).ToHashSet();
                var first = g.First();
                return new ReportTopClass(first.Id, first.ClassCode, first.Title, first.FullName,
                    enrollments.Count(e => batches.Contains(e.BatchId)), payments.Where(p => batches.Contains(p.BatchId)).Sum(p => p.Amount));
            })
            .OrderByDescending(c => c.Revenue).ThenByDescending(c => c.Enrollments).Take(10).ToList();

        var revenue = payments.Sum(p => p.Amount);
        return Results.Ok(new ReportSummary(fromUtc, toUtc, revenue, refunds, revenue - refunds, payments.Count, enrollments.Count,
            newStudents, approved, completedIds.Count, sessions.Count(s => s.Status == LiveSessionStatus.Cancelled),
            expected == 0 ? 0 : Math.Round(attended * 100m / expected, 1), trials.Count,
            trials.Count(t => t == TrialBookingStatus.Completed), cases, payouts, daily, top));
    }

    // =========================================================================================== assessments (tutor papers)

    private const string TeacherPaper = "TeacherPaper";

    private static async Task<List<AdminPaperRow>> PaperRowsAsync(URGuruDbContext db, IQueryable<XactExam> source, CancellationToken ct)
    {
        var papers = await (from e in source
                            join s in db.Subjects.AsNoTracking() on e.SubjectId equals s.Id into subjects
                            from s in subjects.DefaultIfEmpty()
                            join t in db.TeacherProfiles.AsNoTracking() on e.OwnerTeacherId equals t.Id into tutors
                            from t in tutors.DefaultIfEmpty()
                            join u in db.Users.AsNoTracking() on t.UserId equals u.Id into owners
                            from u in owners.DefaultIfEmpty()
                            select new
                            {
                                e.Id, e.Title, Subject = s != null ? s.Name : "", e.Medium, e.OwnerTeacherId,
                                Code = t != null ? t.TeacherCode : "", Name = u != null ? u.FullName : "",
                                e.QuestionCount, e.DurationMinutes, e.Status, e.CreatedAtUtc
                            }).ToListAsync(ct);
        var ids = papers.Select(p => p.Id).ToList();
        var assigned = await db.XactAssignmentStudents.AsNoTracking().Where(a => ids.Contains(a.Assignment.ExamId))
            .GroupBy(a => a.Assignment.ExamId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var attempts = await db.XactAttempts.AsNoTracking()
            .Where(a => ids.Contains(a.ExamId) && (a.Status == XactAttemptStatus.Submitted || a.Status == XactAttemptStatus.TimedOut))
            .Select(a => new { a.ExamId, a.Score }).ToListAsync(ct);
        return papers.Select(p =>
        {
            var scores = attempts.Where(a => a.ExamId == p.Id).ToList();
            var graded = scores.Where(a => a.Score != null).Select(a => a.Score!.Value).ToList();
            return new AdminPaperRow(p.Id, p.Title, p.Subject, p.Medium, p.OwnerTeacherId, p.Code, p.Name, p.QuestionCount,
                p.DurationMinutes, p.Status.ToString(), p.CreatedAtUtc, assigned.FirstOrDefault(a => a.Key == p.Id)?.Count ?? 0,
                scores.Count, graded.Count == 0 ? null : Math.Round(graded.Average(), 1));
        }).ToList();
    }

    private static async Task<IResult> Papers(int? page, int? pageSize, string? search, string? status, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<XactExamStatus>(status, out var filter)) return ApiCommon.Problem(400, "Invalid status");
        var q = db.XactExams.AsNoTracking().Where(e => e.ExamType == TeacherPaper);
        if (filter is not null) q = q.Where(e => e.Status == filter);
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(e => e.Title.Contains(s) || db.TeacherProfiles.Any(t => t.Id == e.OwnerTeacherId &&
                (t.TeacherCode.Contains(s) || db.Users.Any(u => u.Id == t.UserId && u.FullName.Contains(s)))));
        q = q.OrderByDescending(e => e.CreatedAtUtc).ThenBy(e => e.Id);
        var total = await q.CountAsync(ct);
        var ids = await q.Skip((p - 1) * size).Take(size).Select(e => e.Id).ToListAsync(ct);
        var rows = await PaperRowsAsync(db, db.XactExams.AsNoTracking().Where(e => ids.Contains(e.Id)), ct);
        return Results.Ok(new PagedResult<AdminPaperRow>(ids.Select(id => rows.Single(r => r.Id == id)).ToList(), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> PaperCounters(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.XactExams.AsNoTracking().Where(e => e.ExamType == TeacherPaper).Select(e => e.Status).ToListAsync(ct);
        var assigned = await db.XactAssignmentStudents.AsNoTracking().CountAsync(a => a.Assignment.Exam.ExamType == TeacherPaper, ct);
        return Results.Ok(new AdminPaperStats(rows.Count, rows.Count(r => r == XactExamStatus.Published),
            rows.Count(r => r == XactExamStatus.Draft), rows.Count(r => r == XactExamStatus.Archived), assigned));
    }

    private static async Task<IResult> PaperDetail(Guid paperId, URGuruDbContext db, IXactQuestionSource source, CancellationToken ct)
    {
        var paper = await db.XactExams.AsNoTracking().Include(e => e.Questions)
            .SingleOrDefaultAsync(e => e.Id == paperId && e.ExamType == TeacherPaper, ct);
        return paper is null ? ApiCommon.NotFound("Paper") : await XactTeacherEndpoints.BuildPaperAsync(paper, source, ct);
    }

    private static async Task<IResult> PaperStatus(Guid paperId, PaperStatusRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryParseEnum<XactExamStatus>(request.Status, out var target) || target is null)
            return ApiCommon.Problem(400, "Invalid status", "Status must be Published, Draft or Archived.");
        if (AdminOperationsEndpoints.Reason(request.Reason) is not { } reason)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        var paper = await db.XactExams.SingleOrDefaultAsync(e => e.Id == paperId && e.ExamType == TeacherPaper, ct);
        if (paper is null) return ApiCommon.NotFound("Paper");
        if (paper.Status != target)
        {
            var now = time.GetUtcNow();
            var before = paper.Status.ToString();
            paper.Status = target.Value;
            var closed = 0;
            if (target == XactExamStatus.Archived)
                foreach (var a in await db.XactAssignments.Where(a => a.ExamId == paper.Id && a.Status == XactAssignmentStatus.Active)
                             .ToListAsync(ct))
                {
                    a.Status = XactAssignmentStatus.Cancelled;
                    closed++;
                }
            if (paper.OwnerTeacherId is { } owner &&
                await db.TeacherProfiles.Where(t => t.Id == owner).Select(t => (Guid?)t.UserId).SingleOrDefaultAsync(ct) is { } tutorUser)
                db.Notify(tutorUser, $"XactPaper{target}", target switch
                {
                    XactExamStatus.Draft => $"Corrections requested: {paper.Title}",
                    XactExamStatus.Archived => $"Paper withdrawn: {paper.Title}",
                    _ => $"Paper approved: {paper.Title}"
                }, target switch
                {
                    XactExamStatus.Draft => $"UR GURU reviewed your XACT paper. It can't be assigned until these are fixed: {reason}",
                    XactExamStatus.Archived => $"Your XACT paper was withdrawn and its open assignments closed. Reason: {reason}",
                    _ => "Your XACT paper is available to assign again."
                }, "XactExam", paper.Id, now);
            db.Audit(principal.UserId(), target switch
            {
                XactExamStatus.Draft => "XactPaperCorrectionsRequested",
                XactExamStatus.Archived => "XactPaperWithdrawn",
                _ => "XactPaperApproved"
            }, "XactExam", paper.Id, reason, new { Status = before }, new { Status = target.ToString(), ClosedAssignments = closed }, now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok((await PaperRowsAsync(db, db.XactExams.AsNoTracking().Where(e => e.Id == paperId), ct))[0]);
    }

    // =========================================================================================== free trials

    private sealed class TrialJoin
    {
        public TrialBooking Trial { get; init; } = null!;
        public LiveSession Session { get; init; } = null!;
        public ClassBatch Batch { get; init; } = null!;
        public ClassOffering Class { get; init; } = null!;
        public string StudentCode { get; init; } = "";
        public string StudentName { get; init; } = "";
        public string TutorName { get; init; } = "";
    }

    private static IQueryable<TrialJoin> TrialQuery(URGuruDbContext db) =>
        from t in db.TrialBookings.AsNoTracking()
        join s in db.LiveSessions.AsNoTracking() on t.LiveSessionId equals s.Id
        join b in db.ClassBatches.AsNoTracking() on t.BatchId equals b.Id
        join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
        join tp in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals tp.Id
        join tu in db.Users.AsNoTracking() on tp.UserId equals tu.Id
        join sp in db.StudentProfiles.AsNoTracking() on t.StudentId equals sp.Id
        join su in db.Users.AsNoTracking() on sp.UserId equals su.Id
        select new TrialJoin
        {
            Trial = t, Session = s, Batch = b, Class = c, StudentCode = sp.StudentCode, StudentName = su.FullName, TutorName = tu.FullName
        };

    private static TrialRow ToRow(TrialJoin r) => new(r.Trial.Id, r.Trial.StudentId, r.StudentCode, r.StudentName, r.Class.Id,
        r.Class.ClassCode, r.Class.Title, r.Batch.Id, r.Batch.BatchName, r.Session.Id, r.Session.Title, r.Session.ScheduledStartAtUtc,
        r.TutorName, r.Trial.Status.ToString(), r.Trial.Note, r.Trial.CreatedAtUtc);

    private static async Task<TrialRow> TrialRowAsync(URGuruDbContext db, Guid id, CancellationToken ct) =>
        ToRow(await TrialQuery(db).SingleAsync(r => r.Trial.Id == id, ct));

    private static async Task<IResult> Trials(int? page, int? pageSize, string? search, string? status, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var now = time.GetUtcNow();
        var upcoming = status == "Upcoming";
        if (!upcoming && !ApiCommon.TryParseEnum<TrialBookingStatus>(status, out _)) return ApiCommon.Problem(400, "Invalid status");
        ApiCommon.TryParseEnum<TrialBookingStatus>(upcoming ? null : status, out var filter);
        var q = TrialQuery(db);
        if (filter is not null) q = q.Where(r => r.Trial.Status == filter);
        if (upcoming)
            q = q.Where(r => (r.Trial.Status == TrialBookingStatus.Booked || r.Trial.Status == TrialBookingStatus.Confirmed) &&
                r.Session.ScheduledStartAtUtc >= now);
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.StudentName.Contains(s) || r.StudentCode.Contains(s) || r.Class.Title.Contains(s) ||
                r.Class.ClassCode.Contains(s) || r.TutorName.Contains(s));
        q = q.OrderByDescending(r => r.Trial.CreatedAtUtc).ThenBy(r => r.Trial.Id);
        var total = await q.CountAsync(ct);
        var rows = await q.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<TrialRow>(rows.Select(ToRow).ToList(), p, size, total, (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> TrialCounters(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.TrialBookings.AsNoTracking().Select(t => t.Status).ToListAsync(ct);
        return Results.Ok(new TrialStats(rows.Count, rows.Count(s => s == TrialBookingStatus.Booked),
            rows.Count(s => s == TrialBookingStatus.Confirmed), rows.Count(s => s == TrialBookingStatus.Completed),
            rows.Count(s => s == TrialBookingStatus.Cancelled), await db.TrialAllowanceAsync(ct)));
    }

    /// <summary>Shared booking rules for students and admins.</summary>
    private static async Task<(IResult? Problem, TrialBooking? Trial)> BookAsync(URGuruDbContext db, Guid studentId, Guid sessionId,
        Guid actor, bool byAdmin, DateTimeOffset now, CancellationToken ct)
    {
        var session = await (from s in db.LiveSessions
                             join b in db.ClassBatches on s.BatchId equals b.Id
                             join c in db.ClassOfferings on b.ClassOfferingId equals c.Id
                             where s.Id == sessionId
                             select new { Session = s, Batch = b, ClassStatus = c.Status, c.Title }).SingleOrDefaultAsync(ct);
        if (session is null) return (ApiCommon.NotFound("Live session"), null);
        if (session.Session.Status != LiveSessionStatus.Scheduled || session.Session.ScheduledStartAtUtc <= now)
            return (ApiCommon.Problem(409, "Session not bookable", "Only upcoming scheduled sessions can be booked as a trial."), null);
        if (session.ClassStatus != ClassStatus.Published ||
            session.Batch.Status is not (BatchStatus.Scheduled or BatchStatus.Ongoing))
            return (ApiCommon.Problem(409, "Class not open", "Trials are only available for published classes with an open batch."), null);
        if (await db.IsEntitledAsync(studentId, session.Batch.Id, now, ct))
            return (ApiCommon.Problem(409, "Already enrolled", "The student is already enrolled in this batch."), null);
        var mine = await db.TrialBookings.Where(t => t.StudentId == studentId && t.Status != TrialBookingStatus.Cancelled)
            .Select(t => t.LiveSessionId).ToListAsync(ct);
        if (mine.Contains(sessionId)) return (ApiCommon.Problem(409, "Already booked", "This trial is already booked."), null);
        var allowance = await db.TrialAllowanceAsync(ct);
        if (mine.Count >= allowance)
            return (ApiCommon.Problem(409, "Trial allowance used",
                allowance == 0 ? "Free trials are currently turned off." : $"Each student can book {allowance} free trial session(s)."), null);
        if (await db.TrialBookings.CountAsync(t => t.LiveSessionId == sessionId && t.Status != TrialBookingStatus.Cancelled, ct)
            >= PlatformSettingKeys.MaxTrialBookingsPerSession)
            return (ApiCommon.Problem(409, "Trial seats full", "This session has no free trial seats left."), null);
        var trial = new TrialBooking
        {
            Id = Guid.NewGuid(), StudentId = studentId, BatchId = session.Batch.Id, LiveSessionId = sessionId,
            Status = byAdmin ? TrialBookingStatus.Confirmed : TrialBookingStatus.Booked, CreatedAtUtc = now
        };
        db.TrialBookings.Add(trial);
        db.Audit(actor, byAdmin ? "TrialBookedByAdmin" : "TrialBooked", "TrialBooking", trial.Id,
            $"Free trial for '{session.Session.Title}' ({session.Title}).", at: now);
        return (null, trial);
    }

    private static async Task<IResult> AdminBookTrial(AdminBookTrialRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var student = await db.StudentProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.StudentId, ct);
        if (student is null) return ApiCommon.NotFound("Student");
        var now = time.GetUtcNow();
        var (problem, trial) = await BookAsync(db, student.Id, request.LiveSessionId, principal.UserId()!.Value, true, now, ct);
        if (problem is not null) return problem;
        db.Notify(student.UserId, "TrialConfirmed", "Free trial class booked",
            "UR GURU booked a free trial live class for you. You can join it from your classes when it starts.", "TrialBooking", trial!.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/trials/{trial.Id}", await TrialRowAsync(db, trial.Id, ct));
    }

    private static async Task<IResult> StudentBookTrial(BookTrialRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var userId = principal.UserId()!.Value;
        var student = await db.StudentProfileAsync(userId, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        var (problem, trial) = await BookAsync(db, student.Id, request.LiveSessionId, userId, false, time.GetUtcNow(), ct);
        if (problem is not null) return problem;
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/trials/{trial!.Id}", await TrialRowAsync(db, trial.Id, ct));
    }

    private static async Task<IResult> MyTrials(ClaimsPrincipal principal, URGuruDbContext db, CancellationToken ct)
    {
        var student = await db.StudentProfileAsync(principal.UserId()!.Value, ct);
        if (student is null) return Results.Ok(Array.Empty<TrialRow>());
        var rows = await TrialQuery(db).Where(r => r.Trial.StudentId == student.Id).OrderByDescending(r => r.Trial.CreatedAtUtc)
            .ToListAsync(ct);
        return Results.Ok(rows.Select(ToRow).ToList());
    }

    private static async Task<IResult> StudentCancelTrial(Guid trialId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var userId = principal.UserId()!.Value;
        var student = await db.StudentProfileAsync(userId, ct);
        var trial = student is null ? null : await db.TrialBookings.SingleOrDefaultAsync(t => t.Id == trialId && t.StudentId == student.Id, ct);
        if (trial is null) return ApiCommon.NotFound("Trial");
        if (trial.Status is TrialBookingStatus.Completed) return ApiCommon.Problem(409, "Trial already completed");
        if (trial.Status != TrialBookingStatus.Cancelled)
        {
            var now = time.GetUtcNow();
            trial.Status = TrialBookingStatus.Cancelled;
            trial.Note = "Cancelled by the student.";
            trial.UpdatedAtUtc = now;
            db.Audit(userId, "TrialCancelled", "TrialBooking", trial.Id, "Cancelled by the student.", at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(await TrialRowAsync(db, trial.Id, ct));
    }

    private static async Task<IResult> SetTrialStatus(Guid trialId, TrialStatusRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryParseEnum<TrialBookingStatus>(request.Status, out var target) || target is null or TrialBookingStatus.Booked)
            return ApiCommon.Problem(400, "Invalid status", "Status must be Confirmed, Completed or Cancelled.");
        var note = ApiCommon.Clean(request.Note);
        if (note?.Length > 500) return ApiCommon.Problem(400, "Note too long", "Max 500 characters.");
        if (target == TrialBookingStatus.Cancelled && (note is null || note.Length < 10))
            return ApiCommon.Problem(400, "Reason required", "Cancelling a trial needs a reason of 10–500 characters.");
        var trial = await db.TrialBookings.SingleOrDefaultAsync(t => t.Id == trialId, ct);
        if (trial is null) return ApiCommon.NotFound("Trial");
        var allowed = (trial.Status, target) switch
        {
            (TrialBookingStatus.Booked, TrialBookingStatus.Confirmed or TrialBookingStatus.Cancelled) => true,
            (TrialBookingStatus.Confirmed, TrialBookingStatus.Completed or TrialBookingStatus.Cancelled) => true,
            _ => trial.Status == target
        };
        if (!allowed) return ApiCommon.Problem(409, "Invalid transition", $"A {trial.Status} trial cannot become {target}.");
        if (trial.Status != target)
        {
            var now = time.GetUtcNow();
            trial.Status = target.Value;
            trial.Note = note ?? trial.Note;
            trial.UpdatedAtUtc = now;
            var studentUser = await db.StudentProfiles.Where(s => s.Id == trial.StudentId).Select(s => s.UserId).SingleAsync(ct);
            if (target != TrialBookingStatus.Completed)
                db.Notify(studentUser, $"Trial{target}", target == TrialBookingStatus.Confirmed ? "Free trial confirmed" : "Free trial cancelled",
                    target == TrialBookingStatus.Confirmed
                        ? "Your free trial live class is confirmed. Join it from your classes when it starts."
                        : $"Your free trial booking was cancelled. Reason: {note}", "TrialBooking", trial.Id, now);
            db.Audit(principal.UserId(), $"Trial{target}", "TrialBooking", trial.Id, note ?? $"Trial {target}.", at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(await TrialRowAsync(db, trial.Id, ct));
    }
}
