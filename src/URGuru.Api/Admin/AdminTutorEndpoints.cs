using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Identity;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed record AdminTutorRow(Guid TutorId, Guid UserId, string TutorCode, string FullName, string? Email,
    IReadOnlyList<string> Subjects, string TeachingMedium, string Status, string VerificationStage, bool Verified,
    bool PubliclyListed, int Students, int Classes, DateTimeOffset JoinedAtUtc, DateTimeOffset UpdatedAtUtc);
public sealed record AdminTutorStats(int Total, int Active, int PendingVerification, int Suspended, int Hidden,
    int NeedsAttention);
public sealed record TutorVerificationStats(int Total, int AwaitingPrecheck, int Interview, int AwaitingFinal,
    int WaitingOnTutor, int Rejected);
public sealed record CreateTutorRequest(string Email, string FullName, string NicNumber, DateOnly DateOfBirth,
    string ContactNumber, string DistrictCity, string TeachingMedium, IReadOnlyList<Guid>? SubjectIds,
    string? CurrentOccupation, int? ExperienceYears, string? Headline);
public sealed record UpdateTutorRequest(string? FullName, string? ContactNumber, string? DistrictCity, string? Headline,
    string? Bio, string? TeachingMedium, IReadOnlyList<Guid>? SubjectIds, string? CurrentOccupation, int? ExperienceYears,
    string? NicNumber, DateOnly? DateOfBirth, string Reason);
public sealed record TutorInvitationResponse(Guid TutorId, string Email, bool EmailSent, string NicCheckStatus,
    bool PossibleNicDuplicate, string Message);
public sealed record TutorClassSummary(Guid ClassId, string Title, string Status, int Batches, int ActiveStudents);
public sealed record AdminTutorDetail(AdminTutorRow Tutor, string NicMasked, string NicCheckStatus,
    bool PossibleNicDuplicate, string ContactNumber, string DistrictCity, string Headline, string Bio,
    string CurrentOccupation, int? ExperienceMonths, DateTimeOffset? ApplicationSubmittedAtUtc, string? InformationRequest,
    bool PasswordSet, DateTimeOffset? SuspendedAtUtc, string? SuspensionReason, IReadOnlyList<SubjectRef> SubjectDetails,
    IReadOnlyList<TutorClassSummary> ClassList, int DemosApproved, int DemosPending, EarningsSummaryResponse Earnings,
    IReadOnlyList<StudentHistoryEntry> History);

/// <summary>
/// Admin tutor management. Admin-added tutors are NOT pre-approved (decision A): they receive a set-password link,
/// complete the application (NIC images) and go through the existing pre-check → interview → final review workflow.
/// </summary>
public static partial class AdminTutorEndpoints
{
    private static readonly string[] Mediums = ["Tamil", "Sinhala", "English"];
    private static readonly string[] Statuses = ["Active", "Hidden", "Suspended", "PendingVerification", "InvitationPending", "Rejected", "Closed"];
    private static readonly string[] Sorts = ["name", "-name", "code", "-code", "updated", "-updated", "joined", "-joined"];

    [GeneratedRegex(@"\A\+?[0-9 ()-]{7,25}\z")]
    private static partial Regex PhonePattern();

    public static IEndpointRouteBuilder MapAdminTutorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/tutors").WithTags("Admin Tutors").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        group.MapGet("", List).Produces<PagedResult<AdminTutorRow>>(200).ProducesProblem(400)
            .WithSummary("List tutors (admin)")
            .WithDescription("status: Active|Hidden|Suspended|PendingVerification|InvitationPending|Rejected. sort: name|-name|code|-code|updated|-updated|joined|-joined.");
        group.MapGet("/stats", Stats).Produces<AdminTutorStats>(200).WithSummary("Tutor counters");
        group.MapGet("/export.csv", Export).Produces(200, contentType: "text/csv").WithSummary("Export tutors CSV");
        group.MapGet("/{tutorId:guid}", Detail).Produces<AdminTutorDetail>(200).ProducesProblem(404)
            .WithSummary("Tutor detail (admin)");
        group.MapPost("", Create).Produces<TutorInvitationResponse>(201).ProducesProblem(400).ProducesProblem(409)
            .ProducesProblem(503).WithSummary("Add tutor")
            .WithDescription("Creates a pending tutor with a pre-filled application and emails a set-password link. The tutor must upload NIC images and submit; verification (pre-check, interview, final review) is unchanged.");
        group.MapPatch("/{tutorId:guid}", Update).Produces<AdminTutorDetail>(200).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Edit tutor profile (audited)");
        group.MapPost("/{tutorId:guid}/invitation", ResendInvitation).Produces<TutorInvitationResponse>(202)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(503).WithSummary("Resend set-password invitation");
        group.MapPost("/{tutorId:guid}/password-reset", PasswordReset).Produces(202).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(503).WithSummary("Send password reset link (admin)");

        // Unified view over the existing review workflow (pre-check → interview → final review). Decisions are
        // still made through /admin/teacher-applications and /hr/teacher-applications.
        var verification = app.MapGroup("/api/v1/admin/tutor-verification").WithTags("Admin Tutors").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        verification.MapGet("", VerificationList).Produces<PagedResult<AdminTutorRow>>(200).ProducesProblem(400)
            .WithSummary("Tutor verification queue (all stages)")
            .WithDescription("status: AwaitingPrecheck|Interview|AwaitingFinal|WaitingOnTutor|Rejected.");
        verification.MapGet("/stats", VerificationStats).Produces<TutorVerificationStats>(200)
            .WithSummary("Tutor verification counters");
        verification.MapGet("/export.csv", VerificationExport).Produces(200, contentType: "text/csv")
            .WithSummary("Export verification queue CSV");
        return app;
    }

    private static readonly Dictionary<string, string[]> StageGroups = new()
    {
        ["AwaitingPrecheck"] = ["Submitted"],
        ["Interview"] = ["Prechecked", "InterviewScheduled", "InterviewMoreInformation"],
        ["AwaitingFinal"] = ["InterviewPassed", "InterviewFailed"],
        ["WaitingOnTutor"] = ["Incomplete", "Draft", "MoreInformation", "FinalMoreInformation", "Reopened"],
        ["Rejected"] = ["Rejected"],
    };

    /// <summary>Tutors not yet approved (excluding suspended accounts), optionally narrowed to a stage group.</summary>
    private static IQueryable<Row> VerificationQuery(URGuruDbContext db, string? search, string? group)
    {
        var q = Filter(db, Base(db), search, null, null, null)
            .Where(r => r.Profile.VerificationStatus != VerificationStatus.Approved &&
                        r.User.SuspendedAtUtc == null && r.User.IsActive);
        if (group is not null)
        {
            var stages = StageGroups[group];
            q = q.Where(r => stages.Contains(r.Profile.ApplicationStage));
        }
        return q;
    }

    private static async Task<IResult> VerificationList(int? page, int? pageSize, string? search, string? status,
        string? sort, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if ((status is not null && !StageGroups.ContainsKey(status)) || (sort is not null && !Sorts.Contains(sort)) ||
            search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter");
        // Oldest submissions first by default: the queue is worked in order.
        var query = sort is null
            ? VerificationQuery(db, search, status).OrderBy(r => r.Profile.ApplicationSubmittedAtUtc ?? r.Profile.CreatedAtUtc)
                .ThenBy(r => r.Profile.Id)
            : Sort(VerificationQuery(db, search, status), sort);
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminTutorRow>(await ToRowsAsync(db, rows, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> VerificationStats(URGuruDbContext db, CancellationToken ct)
    {
        var stages = await VerificationQuery(db, null, null).Select(r => r.Profile.ApplicationStage).ToListAsync(ct);
        int Count(string group) => stages.Count(s => StageGroups[group].Contains(s));
        return Results.Ok(new TutorVerificationStats(stages.Count, Count("AwaitingPrecheck"), Count("Interview"),
            Count("AwaitingFinal"), Count("WaitingOnTutor"), Count("Rejected")));
    }

    private static async Task<IResult> VerificationExport(string? search, string? status, string? sort,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if ((status is not null && !StageGroups.ContainsKey(status)) || (sort is not null && !Sorts.Contains(sort)))
            return ApiCommon.Problem(400, "Invalid filter");
        var rows = await ToRowsAsync(db, await Sort(VerificationQuery(db, search, status), sort).Take(10_000).ToListAsync(ct), ct);
        var csv = new StringBuilder("Tutor code,Full name,Email,Subjects,Medium,Stage,Status\r\n");
        foreach (var r in rows)
            csv.AppendJoin(',', Csv(r.TutorCode), Csv(r.FullName), Csv(r.Email), Csv(string.Join("; ", r.Subjects)),
                Csv(r.TeachingMedium), Csv(r.VerificationStage), r.Status).Append("\r\n");
        var now = time.GetUtcNow();
        db.Audit(principal.UserId(), "TutorVerificationExported", "TeacherProfile", "export",
            $"Exported {rows.Count} verification records.", at: now);
        await db.SaveChangesAsync(ct);
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"tutor-verification-{now:yyyyMMdd-HHmm}.csv");
    }

    internal static string StatusOf(ApplicationUser u, TeacherProfile t) =>
        t.ClosedAtUtc is not null ? "Closed"
        : u.SuspendedAtUtc is not null || !u.IsActive ? "Suspended"
        : u.PasswordHash is null ? "InvitationPending"
        : t.VerificationStatus == VerificationStatus.Rejected ? "Rejected"
        : t.VerificationStatus == VerificationStatus.Pending ? "PendingVerification"
        : t.IsPubliclyListed ? "Active" : "Hidden";

    private sealed class Row
    {
        public TeacherProfile Profile { get; init; } = null!;
        public ApplicationUser User { get; init; } = null!;
    }

    private static IQueryable<Row> Base(URGuruDbContext db) =>
        from t in db.TeacherProfiles.AsNoTracking()
        join u in db.Users.AsNoTracking() on t.UserId equals u.Id
        select new Row { Profile = t, User = u };

    private static IQueryable<Row> Filter(URGuruDbContext db, IQueryable<Row> q, string? search, string? status,
        string? medium, Guid? subjectId)
    {
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.User.FullName.Contains(s) || r.User.Email!.Contains(s) || r.Profile.TeacherCode.Contains(s) ||
                r.Profile.DistrictCity.Contains(s) ||
                db.TeacherApplicationSubjects.Any(x => x.TeacherProfileId == r.Profile.Id &&
                    db.Subjects.Any(sub => sub.Id == x.SubjectId && sub.Name.Contains(s))));
        q = status switch
        {
            "Closed" => q.Where(r => r.Profile.ClosedAtUtc != null),
            "Suspended" => q.Where(r => r.Profile.ClosedAtUtc == null && (r.User.SuspendedAtUtc != null || !r.User.IsActive)),
            "InvitationPending" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash == null),
            "Rejected" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash != null &&
                r.Profile.VerificationStatus == VerificationStatus.Rejected),
            "PendingVerification" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash != null &&
                r.Profile.VerificationStatus == VerificationStatus.Pending),
            "Active" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash != null &&
                r.Profile.VerificationStatus == VerificationStatus.Approved && r.Profile.IsPubliclyListed),
            "Hidden" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash != null &&
                r.Profile.VerificationStatus == VerificationStatus.Approved && !r.Profile.IsPubliclyListed),
            _ => q
        };
        if (ApiCommon.Clean(medium) is { } m) q = q.Where(r => r.Profile.TeachingMedium == m);
        if (subjectId is not null)
            q = q.Where(r => db.TeacherApplicationSubjects.Any(x => x.TeacherProfileId == r.Profile.Id && x.SubjectId == subjectId));
        return q;
    }

    private static IQueryable<Row> Sort(IQueryable<Row> q, string? sort) => sort switch
    {
        "name" => q.OrderBy(r => r.User.FullName).ThenBy(r => r.Profile.Id),
        "-name" => q.OrderByDescending(r => r.User.FullName).ThenBy(r => r.Profile.Id),
        "code" => q.OrderBy(r => r.Profile.TeacherCode.Length).ThenBy(r => r.Profile.TeacherCode),
        "-code" => q.OrderByDescending(r => r.Profile.TeacherCode.Length).ThenByDescending(r => r.Profile.TeacherCode),
        "joined" => q.OrderBy(r => r.Profile.VerifiedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        "-joined" => q.OrderByDescending(r => r.Profile.VerifiedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        "updated" => q.OrderBy(r => r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        _ => q.OrderByDescending(r => r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id)
    };

    private static async Task<List<AdminTutorRow>> ToRowsAsync(URGuruDbContext db, List<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Profile.Id).ToList();
        var subjects = await (from x in db.TeacherApplicationSubjects.AsNoTracking()
                              join s in db.Subjects.AsNoTracking() on x.SubjectId equals s.Id
                              where ids.Contains(x.TeacherProfileId)
                              select new { x.TeacherProfileId, s.Name }).ToListAsync(ct);
        var classes = await db.ClassOfferings.AsNoTracking().Where(c => ids.Contains(c.TeacherProfileId) &&
            c.Status != ClassStatus.Archived).GroupBy(c => c.TeacherProfileId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var students = await db.Enrollments.AsNoTracking()
            .Where(e => e.Status == EnrollmentStatus.Active && ids.Contains(e.Batch.ClassOffering.TeacherProfileId))
            .Select(e => new { e.Batch.ClassOffering.TeacherProfileId, e.StudentId }).Distinct().ToListAsync(ct);
        return rows.Select(r => new AdminTutorRow(r.Profile.Id, r.User.Id, r.Profile.TeacherCode, r.User.FullName,
            r.User.Email, subjects.Where(x => x.TeacherProfileId == r.Profile.Id).Select(x => x.Name).OrderBy(x => x).ToList(),
            r.Profile.TeachingMedium, StatusOf(r.User, r.Profile), r.Profile.ApplicationStage,
            r.Profile.VerificationStatus == VerificationStatus.Approved, r.Profile.IsPubliclyListed,
            students.Count(x => x.TeacherProfileId == r.Profile.Id),
            classes.FirstOrDefault(x => x.Key == r.Profile.Id)?.Count ?? 0,
            r.Profile.VerifiedAtUtc ?? r.Profile.CreatedAtUtc, r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc)).ToList();
    }

    private static async Task<IResult> List(int? page, int? pageSize, string? search, string? status, string? medium,
        Guid? subjectId, string? sort, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if ((status is not null && !Statuses.Contains(status)) || (sort is not null && !Sorts.Contains(sort)) ||
            search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter", "Check status, sort and search length (max 100).");
        var query = Sort(Filter(db, Base(db), search, status, medium, subjectId), sort);
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminTutorRow>(await ToRowsAsync(db, rows, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> Stats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await Base(db).ToListAsync(ct);
        var statuses = rows.Select(r => (Status: StatusOf(r.User, r.Profile), r.Profile)).ToList();
        int Count(string s) => statuses.Count(x => x.Status == s);
        var attention = statuses.Count(x => x.Status is "Suspended" or "InvitationPending" ||
            x.Profile.PossibleNicDuplicate || x.Status == "PendingVerification" && x.Profile.ApplicationStage == "Submitted");
        return Results.Ok(new AdminTutorStats(rows.Count, Count("Active"),
            Count("PendingVerification") + Count("InvitationPending"), Count("Suspended"), Count("Hidden"), attention));
    }

    private static string Csv(string? value)
    {
        value ??= "";
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\'')
            ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static async Task<IResult> Export(string? search, string? status, string? medium, Guid? subjectId,
        string? sort, ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if ((status is not null && !Statuses.Contains(status)) || (sort is not null && !Sorts.Contains(sort)))
            return ApiCommon.Problem(400, "Invalid filter");
        var rows = await ToRowsAsync(db, await Sort(Filter(db, Base(db), search, status, medium, subjectId), sort)
            .Take(10_000).ToListAsync(ct), ct);
        var csv = new StringBuilder("Tutor code,Full name,Email,Subjects,Medium,Status,Verification stage,Publicly listed,Active students,Classes,Joined (UTC),Updated (UTC)\r\n");
        foreach (var r in rows)
            csv.AppendJoin(',', Csv(r.TutorCode), Csv(r.FullName), Csv(r.Email), Csv(string.Join("; ", r.Subjects)),
                Csv(r.TeachingMedium), r.Status, Csv(r.VerificationStage), r.PubliclyListed ? "Yes" : "No", r.Students,
                r.Classes, r.JoinedAtUtc.ToString("u", CultureInfo.InvariantCulture),
                r.UpdatedAtUtc.ToString("u", CultureInfo.InvariantCulture)).Append("\r\n");
        var now = time.GetUtcNow();
        db.Audit(principal.UserId(), "TutorsExported", "TeacherProfile", "export", $"Exported {rows.Count} tutor records.", at: now);
        await db.SaveChangesAsync(ct);
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"tutors-{now:yyyyMMdd-HHmm}.csv");
    }

    private static string Mask(string nic) => nic.Length <= 4 ? new string('•', nic.Length)
        : new string('•', nic.Length - 4) + nic[^4..];

    private static async Task<IResult> Detail(Guid tutorId, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var detail = await DetailAsync(db, tutorId, time.GetUtcNow(), ct);
        return detail is null ? ApiCommon.NotFound("Tutor") : Results.Ok(detail);
    }

    private static async Task<AdminTutorDetail?> DetailAsync(URGuruDbContext db, Guid tutorId, DateTimeOffset now,
        CancellationToken ct)
    {
        var row = await Base(db).SingleOrDefaultAsync(r => r.Profile.Id == tutorId, ct);
        if (row is null) return null;
        var t = row.Profile;
        var summary = (await ToRowsAsync(db, [row], ct))[0];
        var subjects = await (from x in db.TeacherApplicationSubjects.AsNoTracking()
                              join s in db.Subjects.AsNoTracking() on x.SubjectId equals s.Id
                              where x.TeacherProfileId == tutorId
                              select new SubjectRef(s.Id, s.Code, s.Name)).ToListAsync(ct);
        var classes = await db.ClassOfferings.AsNoTracking().Where(c => c.TeacherProfileId == tutorId)
            .OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new TutorClassSummary(c.Id, c.Title, c.Status.ToString(), c.ClassBatches.Count,
                c.ClassBatches.SelectMany(b => b.Enrollments).Where(e => e.Status == EnrollmentStatus.Active)
                    .Select(e => e.StudentId).Distinct().Count()))
            .Take(50).ToListAsync(ct);
        var demos = await db.DemoVideos.AsNoTracking().Where(d => d.TeacherProfileId == tutorId)
            .Select(d => d.ModerationStatus).ToListAsync(ct);
        var keys = new[] { row.User.Id.ToString(), tutorId.ToString() };
        var history = await (from a in db.AuditLogs.AsNoTracking()
                             join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id into actors
                             from u in actors.DefaultIfEmpty()
                             where keys.Contains(a.EntityId)
                             orderby a.CreatedAtUtc descending
                             select new StudentHistoryEntry(a.CreatedAtUtc, a.ActionType, a.Description,
                                 u != null ? u.FullName : null)).Take(50).ToListAsync(ct);
        return new AdminTutorDetail(summary, Mask(t.NicNumber), t.NicCheckStatus, t.PossibleNicDuplicate, t.ContactNumber,
            t.DistrictCity, t.Headline, t.Bio, t.CurrentOccupation, t.ExperienceMonths, t.ApplicationSubmittedAtUtc,
            t.InformationRequest, row.User.PasswordHash != null, row.User.SuspendedAtUtc, row.User.SuspensionReason,
            subjects, classes, demos.Count(d => d == DemoVideoModerationStatus.Approved),
            demos.Count(d => d == DemoVideoModerationStatus.Pending),
            await PaymentEndpoints.EarningsForAsync(db, tutorId, now, ct), history);
    }

    private static async Task<string?> ValidateSubjectsAsync(URGuruDbContext db, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0) return null;
        if (ids.Count > 20 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Count) return "Invalid subject list.";
        var valid = await db.Subjects.CountAsync(s => ids.Contains(s.Id) && s.IsActive &&
            s.StreamSubjects.Any(l => l.Stream.IsActive && (l.Stream.Code == "BIO" || l.Stream.Code == "MATHS")), ct);
        return valid == ids.Count ? null : "Subjects must be active A/L catalogue subjects.";
    }

    private static async Task ReplaceSubjectsAsync(URGuruDbContext db, Guid tutorId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        db.TeacherApplicationSubjects.RemoveRange(await db.TeacherApplicationSubjects
            .Where(x => x.TeacherProfileId == tutorId).ToListAsync(ct));
        db.TeacherApplicationSubjects.AddRange(ids.Select(id => new TeacherApplicationSubject { TeacherProfileId = tutorId, SubjectId = id }));
    }

    private static async Task<IResult> Create(CreateTutorRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        UserManager<ApplicationUser> users, IEmailNotificationSender email, TimeProvider time, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var address = request.Email?.Trim() ?? "";
        var name = ApiCommon.Clean(request.FullName);
        var nic = request.NicNumber?.Trim() ?? "";
        var phone = request.ContactNumber?.Trim() ?? "";
        var district = ApiCommon.Clean(request.DistrictCity);
        var now = time.GetUtcNow();
        if (!MailAddress.TryCreate(address, out var parsed) || parsed.Address != address || address.Length > 256 ||
            name is null || name.Length > 200)
            return ApiCommon.Problem(400, "Invalid tutor", "A valid email and full name (max 200) are required.");
        if (nic.Length is 0 or > 20 || request.DateOfBirth == default ||
            request.DateOfBirth > DateOnly.FromDateTime(now.UtcDateTime).AddYears(-18))
            return ApiCommon.Problem(400, "Invalid identity", "NIC number and a date of birth (18+) are required.");
        if (!PhonePattern().IsMatch(phone) || district is null || district.Length > 100)
            return ApiCommon.Problem(400, "Invalid contact", "A valid phone number and district/city are required.");
        if (!Mediums.Contains(request.TeachingMedium))
            return ApiCommon.Problem(400, "Invalid medium", "Teaching medium must be Tamil, Sinhala or English.");
        if (request.CurrentOccupation?.Length > 200 || request.Headline?.Length > 200 || request.ExperienceYears is < 0 or > 60)
            return ApiCommon.Problem(400, "Invalid profile details");
        if (await ValidateSubjectsAsync(db, request.SubjectIds, ct) is { } bad) return ApiCommon.Problem(400, "Invalid subjects", bad);
        if (!email.IsAvailable)
            return ApiCommon.Problem(503, "Email unavailable", "Invitations need email delivery to be configured.");
        if (await users.FindByEmailAsync(address) is not null)
            return ApiCommon.Problem(409, "Email in use", "An account with this email already exists.");

        var nicStatus = NicCheck.Evaluate(nic, request.DateOfBirth);
        var duplicate = (await db.TeacherProfiles.AsNoTracking().Select(p => p.NicNumber).ToListAsync(ct))
            .Any(n => NicCheck.PossibleEquivalent(n, nic));
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), Email = address, UserName = address, FullName = name, EmailConfirmed = true,
            IsActive = true, CreatedAtUtc = now
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
            return ApiCommon.Problem(409, "Could not create account", string.Join(" ", created.Errors.Select(e => e.Description)));
        if (!(await users.AddToRoleAsync(user, UserRoles.Teacher)).Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException("Teacher role is missing.");
        }
        // Pending, pre-filled draft application: the tutor still uploads NIC images and submits for review.
        var profile = new TeacherProfile
        {
            Id = Guid.NewGuid(), UserId = user.Id, NicNumber = nic, DateOfBirth = request.DateOfBirth,
            ContactNumber = phone, DistrictCity = district, NicCheckStatus = nicStatus, PossibleNicDuplicate = duplicate,
            TeachingMedium = request.TeachingMedium, CurrentOccupation = request.CurrentOccupation?.Trim() ?? "",
            ExperienceMonths = request.ExperienceYears is null ? null : request.ExperienceYears * 12,
            Headline = request.Headline?.Trim() ?? "", ApplicationStage = "Draft",
            VerificationStatus = VerificationStatus.Pending, CreatedAtUtc = now
        };
        db.TeacherProfiles.Add(profile);
        if (request.SubjectIds is { Count: > 0 }) await ReplaceSubjectsAsync(db, profile.Id, request.SubjectIds, ct);
        db.Audit(principal.UserId(), "TutorCreatedByAdmin", "TeacherProfile", profile.Id,
            "Tutor account created by admin (pending verification); set-password invitation issued.",
            after: new { nicStatus, PossibleNicDuplicate = duplicate }, at: now);
        await db.SaveChangesAsync(ct);

        var sent = await AdminStudentEndpoints.SendLinkAsync(users, email, user, loggers.CreateLogger("AdminTutors"), ct);
        return Results.Created($"/api/v1/admin/tutors/{profile.Id}", new TutorInvitationResponse(profile.Id, address, sent,
            nicStatus, duplicate, sent
                ? "Invitation sent. The tutor sets a password, uploads NIC images and submits the application for verification."
                : "Account created but the email could not be delivered. Use 'Resend invitation'."));
    }

    private static async Task<IResult> Update(Guid tutorId, UpdateTutorRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required for the audit trail.");
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == tutorId, ct);
        if (profile is null) return ApiCommon.NotFound("Tutor");
        var user = await db.Users.SingleAsync(u => u.Id == profile.UserId, ct);
        if (request.FullName is not null && ApiCommon.Clean(request.FullName) is not { Length: <= 200 })
            return ApiCommon.Problem(400, "Invalid name");
        if (request.ContactNumber is not null && !PhonePattern().IsMatch(request.ContactNumber.Trim()))
            return ApiCommon.Problem(400, "Invalid phone number");
        if (request.DistrictCity is not null && ApiCommon.Clean(request.DistrictCity) is not { Length: <= 100 })
            return ApiCommon.Problem(400, "Invalid district/city");
        if (request.TeachingMedium is not null && !Mediums.Contains(request.TeachingMedium))
            return ApiCommon.Problem(400, "Invalid medium");
        if (request.Headline?.Length > 200 || request.Bio?.Length > 2000 || request.CurrentOccupation?.Length > 200 ||
            request.ExperienceYears is < 0 or > 60)
            return ApiCommon.Problem(400, "Invalid profile details");
        if (await ValidateSubjectsAsync(db, request.SubjectIds, ct) is { } bad) return ApiCommon.Problem(400, "Invalid subjects", bad);
        var identityChange = request.NicNumber is not null || request.DateOfBirth is not null;
        if (identityChange && profile.VerificationStatus == VerificationStatus.Approved)
            return ApiCommon.Problem(409, "Identity locked", "NIC and date of birth cannot change after verification.");

        var now = time.GetUtcNow();
        var before = new { user.FullName, profile.ContactNumber, profile.DistrictCity, profile.TeachingMedium,
            profile.Headline, NicMasked = Mask(profile.NicNumber), profile.DateOfBirth };
        if (request.FullName is not null) user.FullName = request.FullName.Trim();
        if (request.ContactNumber is not null) profile.ContactNumber = request.ContactNumber.Trim();
        if (request.DistrictCity is not null) profile.DistrictCity = request.DistrictCity.Trim();
        if (request.TeachingMedium is not null) profile.TeachingMedium = request.TeachingMedium;
        if (request.Headline is not null) profile.Headline = request.Headline.Trim();
        if (request.Bio is not null) profile.Bio = request.Bio.Trim();
        if (request.CurrentOccupation is not null) profile.CurrentOccupation = request.CurrentOccupation.Trim();
        if (request.ExperienceYears is not null) profile.ExperienceMonths = request.ExperienceYears * 12;
        if (identityChange)
        {
            var nic = request.NicNumber?.Trim() ?? profile.NicNumber;
            var dob = request.DateOfBirth ?? profile.DateOfBirth ?? default;
            if (nic.Length is 0 or > 20 || dob == default) return ApiCommon.Problem(400, "Invalid identity");
            profile.NicNumber = nic;
            profile.DateOfBirth = dob;
            profile.NicCheckStatus = NicCheck.Evaluate(nic, dob);
            profile.PossibleNicDuplicate = (await db.TeacherProfiles.AsNoTracking().Where(p => p.Id != tutorId)
                .Select(p => p.NicNumber).ToListAsync(ct)).Any(n => NicCheck.PossibleEquivalent(n, nic));
        }
        if (request.SubjectIds is not null) await ReplaceSubjectsAsync(db, tutorId, request.SubjectIds, ct);
        profile.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "TutorUpdatedByAdmin", "TeacherProfile", tutorId, reason, before,
            new { user.FullName, profile.ContactNumber, profile.DistrictCity, profile.TeachingMedium, profile.Headline,
                NicMasked = Mask(profile.NicNumber), profile.DateOfBirth, SubjectsChanged = request.SubjectIds is not null }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailAsync(db, tutorId, now, ct));
    }

    private static async Task<(TeacherProfile? Profile, ApplicationUser? User)> LoadAsync(URGuruDbContext db,
        UserManager<ApplicationUser> users, Guid tutorId, CancellationToken ct)
    {
        var profile = await db.TeacherProfiles.AsNoTracking().SingleOrDefaultAsync(t => t.Id == tutorId, ct);
        return profile is null ? (null, null) : (profile, await users.FindByIdAsync(profile.UserId.ToString()));
    }

    private static async Task<IResult> ResendInvitation(Guid tutorId, ClaimsPrincipal principal, URGuruDbContext db,
        UserManager<ApplicationUser> users, IEmailNotificationSender email, TimeProvider time, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var (profile, user) = await LoadAsync(db, users, tutorId, ct);
        if (profile is null || user is null) return ApiCommon.NotFound("Tutor");
        if (user.PasswordHash is not null)
            return ApiCommon.Problem(409, "Already activated", "The tutor has set a password; use password reset instead.");
        if (user.SuspendedAtUtc is not null) return ApiCommon.Problem(409, "Account suspended");
        if (!email.IsAvailable) return ApiCommon.Problem(503, "Email unavailable");
        var sent = await AdminStudentEndpoints.SendLinkAsync(users, email, user, loggers.CreateLogger("AdminTutors"), ct);
        db.Audit(principal.UserId(), "TutorInvitationResent", "TeacherProfile", tutorId,
            sent ? "Set-password invitation re-sent." : "Invitation re-send failed (delivery).", at: time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return sent ? Results.Accepted(value: new TutorInvitationResponse(tutorId, user.Email!, true, profile.NicCheckStatus,
                profile.PossibleNicDuplicate, "Invitation sent."))
            : ApiCommon.Problem(503, "Email delivery failed", "Try again later.");
    }

    private static async Task<IResult> PasswordReset(Guid tutorId, AdminPasswordResetRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, UserManager<ApplicationUser> users, IEmailNotificationSender email,
        TimeProvider time, ILoggerFactory loggers, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required for the audit trail.");
        var (profile, user) = await LoadAsync(db, users, tutorId, ct);
        if (profile is null || user is null) return ApiCommon.NotFound("Tutor");
        if (user.SuspendedAtUtc is not null || !user.IsActive)
            return ApiCommon.Problem(409, "Account suspended", "Reactivate the account before resetting the password.");
        if (!email.IsAvailable) return ApiCommon.Problem(503, "Email unavailable");
        var now = time.GetUtcNow();
        if (request.SignOutEverywhere)
        {
            foreach (var session in await db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAtUtc == null).ToListAsync(ct))
                session.RevokedAtUtc = now;
            await db.SaveChangesAsync(ct);
            await users.UpdateSecurityStampAsync(user); // before issuing the token, or the link would be invalid
        }
        var sent = await AdminStudentEndpoints.SendLinkAsync(users, email, user, loggers.CreateLogger("AdminTutors"), ct);
        db.Audit(principal.UserId(), "TutorPasswordResetByAdmin", "TeacherProfile", tutorId,
            sent ? reason : $"{reason} (email delivery failed)", after: new { request.SignOutEverywhere, EmailSent = sent }, at: now);
        await db.SaveChangesAsync(ct);
        return sent ? Results.Accepted(value: new { tutorId, user.Email, emailSent = true, message = "Password reset link sent." })
            : ApiCommon.Problem(503, "Email delivery failed", "Try again later.");
    }
}
