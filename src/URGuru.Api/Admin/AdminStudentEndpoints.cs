using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.Admin;

public sealed record AdminStudentRow(Guid StudentId, Guid UserId, string StudentCode, string FullName, string? Email,
    int Grade, string Medium, Guid StreamId, string StreamName, string School, string District, string Status,
    bool GuardianLinked, IReadOnlyList<string> Subjects, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
public sealed record AdminStudentStats(int Total, int Active, int Suspended, int InvitationPending,
    int NeedsAttention, int GuardianLinked);
public sealed record CreateStudentRequest(string Email, string FullName, int Grade, string Medium, Guid StreamId,
    string? School, string? District, IReadOnlyList<Guid>? SubjectIds);
public sealed record UpdateStudentRequest(string? FullName, int? Grade, string? Medium, Guid? StreamId,
    string? School, string? District, IReadOnlyList<Guid>? SubjectIds, string Reason);
public sealed record AdminPasswordResetRequest(string Reason, bool SignOutEverywhere = true);
public sealed record StudentInvitationResponse(Guid StudentId, string Email, bool EmailSent, string Message);
public sealed record StudentEnrollmentSummary(Guid EnrollmentId, Guid BatchId, string ClassTitle, string BatchName,
    string Status, DateTimeOffset EnrolledAtUtc);
public sealed record StudentPaymentSummary(Guid OrderId, decimal Amount, string Currency, string OrderStatus,
    DateTimeOffset CreatedAtUtc);
public sealed record StudentXactSummary(int Attempts, int Completed, decimal? AverageScore, DateTimeOffset? LastAttemptAtUtc);
public sealed record StudentHistoryEntry(DateTimeOffset AtUtc, string ActionType, string Description, string? ActorName);
public sealed record AdminStudentDetail(AdminStudentRow Student, bool EmailConfirmed, bool PasswordSet,
    DateTimeOffset? SuspendedAtUtc, string? SuspensionReason, IReadOnlyList<SubjectRef> SubjectDetails,
    IReadOnlyList<GuardianDto> Guardians, IReadOnlyList<StudentEnrollmentSummary> Enrollments,
    IReadOnlyList<StudentPaymentSummary> Payments, int PendingRefunds, int OpenSupportCases, StudentXactSummary Xact,
    IReadOnlyList<StudentHistoryEntry> History);
public sealed record SubjectRef(Guid Id, string Code, string Name);
public sealed record AdminSubjectOption(Guid Id, string Code, string Name, IReadOnlyList<Guid> StreamIds);

public static class AdminStudentEndpoints
{
    private static readonly string[] Mediums = ["Tamil", "Sinhala", "English"];

    public static IEndpointRouteBuilder MapAdminStudentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/students").WithTags("Admin Students").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        group.MapGet("", List).Produces<PagedResult<AdminStudentRow>>(200).ProducesProblem(400)
            .WithSummary("List students (admin)")
            .WithDescription("search: name/email/code/school/subject. status: Active|Suspended|InvitationPending. sort: name|-name|code|-code|updated|-updated|created|-created.");
        group.MapGet("/stats", Stats).Produces<AdminStudentStats>(200).WithSummary("Student counters");
        app.MapGet("/api/v1/admin/catalog/subjects", CatalogSubjects).WithTags("Admin Students")
            .RequireAuthorization(AuthorizationPolicies.AdminOnly).Produces<IReadOnlyList<AdminSubjectOption>>(200)
            .WithSummary("Active A/L subjects with their streams (admin forms)")
            .WithDescription("Unlike /curriculum/subjects this does not require a current syllabus version.");
        group.MapGet("/export.csv", Export).Produces(200, contentType: "text/csv").WithSummary("Export students CSV");
        group.MapGet("/{studentId:guid}", Detail).Produces<AdminStudentDetail>(200).ProducesProblem(404)
            .WithSummary("Student detail (admin)");
        group.MapPost("", Create).Produces<StudentInvitationResponse>(201).ProducesProblem(400).ProducesProblem(409)
            .ProducesProblem(503).WithSummary("Add student")
            .WithDescription("Creates the account and profile, then emails a link so the student sets their own password.");
        group.MapPatch("/{studentId:guid}", Update).Produces<AdminStudentDetail>(200).ProducesProblem(400)
            .ProducesProblem(404).WithSummary("Edit student profile (audited)");
        group.MapPost("/{studentId:guid}/invitation", ResendInvitation).Produces<StudentInvitationResponse>(202)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(503).WithSummary("Resend set-password invitation");
        group.MapPost("/{studentId:guid}/password-reset", PasswordReset).Produces<StudentInvitationResponse>(202)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503)
            .WithSummary("Send password reset link (admin)")
            .WithDescription("Emails a reset link to the student's address. The admin never sees or sets the password.");
        return app;
    }

    private static async Task<IResult> CatalogSubjects(URGuruDbContext db, CancellationToken ct)
    {
        var links = await db.StreamSubjects.AsNoTracking()
            .Where(l => l.Subject.IsActive && l.Stream.IsActive && (l.Stream.Code == "BIO" || l.Stream.Code == "MATHS"))
            .Select(l => new { l.SubjectId, l.Subject.Code, l.Subject.Name, l.StreamId }).ToListAsync(ct);
        return Results.Ok(links.GroupBy(l => l.SubjectId).Select(g => new AdminSubjectOption(g.Key, g.First().Code,
            g.First().Name, g.Select(x => x.StreamId).ToList())).OrderBy(s => s.Name).ToList());
    }

    internal static string StatusOf(ApplicationUser u) =>
        u.SuspendedAtUtc is not null || !u.IsActive ? "Suspended" : u.PasswordHash is null ? "InvitationPending" : "Active";

    private sealed class Row
    {
        public StudentProfile Profile { get; init; } = null!;
        public ApplicationUser User { get; init; } = null!;
        public string StreamName { get; init; } = string.Empty;
    }

    private static IQueryable<Row> Base(URGuruDbContext db) =>
        from s in db.StudentProfiles.AsNoTracking()
        join u in db.Users.AsNoTracking() on s.UserId equals u.Id
        join st in db.Streams.AsNoTracking() on s.StreamId equals st.Id
        select new Row { Profile = s, User = u, StreamName = st.Name };

    private static IQueryable<Row> Filter(URGuruDbContext db, IQueryable<Row> q, string? search, string? status,
        int? grade, string? medium, Guid? streamId, Guid? subjectId, bool? guardianLinked)
    {
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.User.FullName.Contains(s) || r.User.Email!.Contains(s) ||
                r.Profile.StudentCode.Contains(s) || r.Profile.School.Contains(s) ||
                db.StudentSubjects.Any(x => x.StudentProfileId == r.Profile.Id && x.Subject.Name.Contains(s)));
        q = status switch
        {
            "Suspended" => q.Where(r => r.User.SuspendedAtUtc != null || !r.User.IsActive),
            "InvitationPending" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash == null),
            "Active" => q.Where(r => r.User.SuspendedAtUtc == null && r.User.IsActive && r.User.PasswordHash != null),
            _ => q
        };
        if (grade is not null) q = q.Where(r => r.Profile.Grade == grade);
        if (ApiCommon.Clean(medium) is { } m) q = q.Where(r => r.Profile.Medium == m);
        if (streamId is not null) q = q.Where(r => r.Profile.StreamId == streamId);
        if (subjectId is not null)
            q = q.Where(r => db.StudentSubjects.Any(x => x.StudentProfileId == r.Profile.Id && x.SubjectId == subjectId));
        if (guardianLinked is not null)
            q = q.Where(r => db.GuardianContacts.Any(g => g.StudentProfileId == r.Profile.Id && g.RemovedAtUtc == null)
                == guardianLinked);
        return q;
    }

    private static IQueryable<Row> Sort(IQueryable<Row> q, string? sort) => sort switch
    {
        "name" => q.OrderBy(r => r.User.FullName).ThenBy(r => r.Profile.Id),
        "-name" => q.OrderByDescending(r => r.User.FullName).ThenBy(r => r.Profile.Id),
        "code" => q.OrderBy(r => r.Profile.StudentCode.Length).ThenBy(r => r.Profile.StudentCode),
        "-code" => q.OrderByDescending(r => r.Profile.StudentCode.Length).ThenByDescending(r => r.Profile.StudentCode),
        "updated" => q.OrderBy(r => r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        "created" => q.OrderBy(r => r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        "-created" => q.OrderByDescending(r => r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id),
        _ => q.OrderByDescending(r => r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc).ThenBy(r => r.Profile.Id)
    };

    private static readonly string[] Sorts = ["name", "-name", "code", "-code", "updated", "-updated", "created", "-created"];
    private static readonly string[] Statuses = ["Active", "Suspended", "InvitationPending"];

    private static async Task<List<AdminStudentRow>> ToRowsAsync(URGuruDbContext db, List<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Profile.Id).ToList();
        var subjects = await db.StudentSubjects.AsNoTracking().Where(x => ids.Contains(x.StudentProfileId))
            .Select(x => new { x.StudentProfileId, x.Subject.Name }).ToListAsync(ct);
        var guardians = await db.GuardianContacts.AsNoTracking()
            .Where(g => ids.Contains(g.StudentProfileId) && g.RemovedAtUtc == null)
            .Select(g => g.StudentProfileId).Distinct().ToListAsync(ct);
        return rows.Select(r => new AdminStudentRow(r.Profile.Id, r.User.Id, r.Profile.StudentCode, r.User.FullName,
            r.User.Email, r.Profile.Grade, r.Profile.Medium, r.Profile.StreamId, r.StreamName, r.Profile.School,
            r.Profile.District, StatusOf(r.User), guardians.Contains(r.Profile.Id),
            subjects.Where(x => x.StudentProfileId == r.Profile.Id).Select(x => x.Name).OrderBy(x => x).ToList(),
            r.Profile.CreatedAtUtc, r.Profile.UpdatedAtUtc ?? r.Profile.CreatedAtUtc)).ToList();
    }

    private static async Task<IResult> List(int? page, int? pageSize, string? search, string? status, int? grade,
        string? medium, Guid? streamId, Guid? subjectId, bool? guardianLinked, string? sort, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if ((status is not null && !Statuses.Contains(status)) || (sort is not null && !Sorts.Contains(sort)) ||
            search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter", "Check status, sort and search length (max 100).");
        var query = Sort(Filter(db, Base(db), search, status, grade, medium, streamId, subjectId, guardianLinked), sort);
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminStudentRow>(await ToRowsAsync(db, rows, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> Stats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await Base(db).Select(r => new
        {
            ProfileId = r.Profile.Id, UserId = r.User.Id, r.User.SuspendedAtUtc, r.User.IsActive,
            HasPassword = r.User.PasswordHash != null
        }).ToListAsync(ct);
        var openCases = await db.SupportCases.Where(c => c.Status != SupportCaseStatus.Resolved &&
            c.Status != SupportCaseStatus.Closed).Select(c => c.ReporterUserId).Distinct().ToListAsync(ct);
        var pendingRefunds = await db.Refunds.Where(r => r.Status == RefundStatus.Requested || r.Status == RefundStatus.InformationRequested ||
            r.Status == RefundStatus.Approved).Select(r => r.RequestedByUserId).Distinct().ToListAsync(ct);
        var guardians = await db.GuardianContacts.Where(g => g.RemovedAtUtc == null).Select(g => g.StudentProfileId)
            .Distinct().ToListAsync(ct);
        var suspended = rows.Count(r => r.SuspendedAtUtc != null || !r.IsActive);
        var pending = rows.Count(r => r.SuspendedAtUtc == null && r.IsActive && !r.HasPassword);
        var attention = rows.Count(r => r.SuspendedAtUtc != null || !r.IsActive || !r.HasPassword ||
            openCases.Contains(r.UserId) || pendingRefunds.Contains(r.UserId));
        return Results.Ok(new AdminStudentStats(rows.Count, rows.Count - suspended - pending, suspended, pending,
            attention, rows.Count(r => guardians.Contains(r.ProfileId))));
    }

    private static string Csv(string? value)
    {
        value ??= "";
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value; // CSV injection
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\'')
            ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static async Task<IResult> Export(string? search, string? status, int? grade, string? medium,
        Guid? streamId, Guid? subjectId, bool? guardianLinked, string? sort, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if ((status is not null && !Statuses.Contains(status)) || (sort is not null && !Sorts.Contains(sort)))
            return ApiCommon.Problem(400, "Invalid filter");
        var rows = await ToRowsAsync(db, await Sort(Filter(db, Base(db), search, status, grade, medium, streamId,
            subjectId, guardianLinked), sort).Take(10_000).ToListAsync(ct), ct);
        var csv = new StringBuilder("Student code,Full name,Email,Grade,Medium,Stream,School,District,Subjects,Status,Guardian linked,Created (UTC),Updated (UTC)\r\n");
        foreach (var r in rows)
            csv.AppendJoin(',', Csv(r.StudentCode), Csv(r.FullName), Csv(r.Email), r.Grade, Csv(r.Medium),
                Csv(r.StreamName), Csv(r.School), Csv(r.District), Csv(string.Join("; ", r.Subjects)), r.Status,
                r.GuardianLinked ? "Yes" : "No", r.CreatedAtUtc.ToString("u", CultureInfo.InvariantCulture),
                r.UpdatedAtUtc.ToString("u", CultureInfo.InvariantCulture)).Append("\r\n");
        var now = time.GetUtcNow();
        db.Audit(principal.UserId(), "StudentsExported", "StudentProfile", "export",
            $"Exported {rows.Count} student records.", at: now);
        await db.SaveChangesAsync(ct);
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"students-{now:yyyyMMdd-HHmm}.csv");
    }

    private static async Task<IResult> Detail(Guid studentId, URGuruDbContext db, IDataProtectionProvider protection,
        CancellationToken ct)
    {
        var detail = await DetailAsync(db, protection, studentId, ct);
        return detail is null ? ApiCommon.NotFound("Student") : Results.Ok(detail);
    }

    internal static async Task<AdminStudentDetail?> DetailAsync(URGuruDbContext db, IDataProtectionProvider protection,
        Guid studentId, CancellationToken ct)
    {
        var row = await Base(db).SingleOrDefaultAsync(r => r.Profile.Id == studentId, ct);
        if (row is null) return null;
        var summary = (await ToRowsAsync(db, [row], ct))[0];
        var subjects = await db.StudentSubjects.AsNoTracking().Where(x => x.StudentProfileId == studentId)
            .Select(x => new SubjectRef(x.SubjectId, x.Subject.Code, x.Subject.Name)).ToListAsync(ct);
        var guardians = await GuardianEndpoints.ForStudentAsync(db, protection, studentId, ct);
        var enrollments = await db.Enrollments.AsNoTracking().Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.EnrolledAtUtc)
            .Select(e => new StudentEnrollmentSummary(e.Id, e.BatchId, e.Batch.ClassOffering.Title, e.Batch.BatchName,
                e.Status.ToString(), e.EnrolledAtUtc)).Take(50).ToListAsync(ct);
        var payments = await db.Orders.AsNoTracking().Where(o => o.StudentId == studentId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .Select(o => new StudentPaymentSummary(o.Id, o.Amount, o.CurrencyCode, o.Status.ToString(), o.CreatedAtUtc))
            .Take(50).ToListAsync(ct);
        var userId = row.User.Id;
        var pendingRefunds = await db.Refunds.CountAsync(r => r.RequestedByUserId == userId &&
            (r.Status == RefundStatus.Requested || r.Status == RefundStatus.InformationRequested || r.Status == RefundStatus.Approved), ct);
        var openCases = await db.SupportCases.CountAsync(c => c.ReporterUserId == userId &&
            c.Status != SupportCaseStatus.Resolved && c.Status != SupportCaseStatus.Closed, ct);
        var attempts = await db.XactAttempts.AsNoTracking().Where(a => a.StudentId == studentId)
            .Select(a => new { a.Status, a.Score, a.StartedAtUtc }).ToListAsync(ct);
        var scored = attempts.Where(a => a.Score != null).Select(a => a.Score!.Value).ToList();
        var xact = new StudentXactSummary(attempts.Count,
            attempts.Count(a => a.Status is XactAttemptStatus.Submitted or XactAttemptStatus.TimedOut),
            scored.Count == 0 ? null : Math.Round(scored.Average(), 2),
            attempts.Count == 0 ? null : attempts.Max(a => a.StartedAtUtc));
        var keys = new[] { userId.ToString(), studentId.ToString() };
        var history = await (from a in db.AuditLogs.AsNoTracking()
                             join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id into actors
                             from u in actors.DefaultIfEmpty()
                             where keys.Contains(a.EntityId)
                             orderby a.CreatedAtUtc descending
                             select new StudentHistoryEntry(a.CreatedAtUtc, a.ActionType, a.Description,
                                 u != null ? u.FullName : null)).Take(50).ToListAsync(ct);
        return new AdminStudentDetail(summary, row.User.EmailConfirmed, row.User.PasswordHash != null,
            row.User.SuspendedAtUtc, row.User.SuspensionReason, subjects, guardians, enrollments, payments,
            pendingRefunds, openCases, xact, history);
    }

    /// <summary>Validates curriculum selection; returns an error message or null.</summary>
    private static async Task<string?> ValidateAcademicAsync(URGuruDbContext db, int grade, string medium, Guid streamId,
        IReadOnlyList<Guid>? subjectIds, CancellationToken ct)
    {
        if (grade is not (12 or 13)) return "Grade must be 12 or 13.";
        if (!Mediums.Contains(medium)) return "Medium must be Tamil, Sinhala or English.";
        if (!await db.Streams.AnyAsync(s => s.Id == streamId && s.IsActive, ct)) return "Unknown stream.";
        if (subjectIds is { Count: > 0 })
        {
            var allowed = await db.StreamSubjects.Where(x => x.StreamId == streamId).Select(x => x.SubjectId).ToListAsync(ct);
            if (subjectIds.Distinct().Count() != subjectIds.Count || subjectIds.Any(id => !allowed.Contains(id)))
                return "Subjects must be distinct and belong to the selected stream.";
        }
        return null;
    }

    private static void ReplaceSubjects(URGuruDbContext db, Guid studentId, IReadOnlyList<Guid> subjectIds,
        List<StudentSubject> existing, DateTimeOffset now)
    {
        db.StudentSubjects.RemoveRange(existing.Where(x => !subjectIds.Contains(x.SubjectId)));
        foreach (var id in subjectIds.Where(id => existing.All(x => x.SubjectId != id)))
            db.StudentSubjects.Add(new StudentSubject { Id = Guid.NewGuid(), StudentProfileId = studentId, SubjectId = id,
                EnrolledAtUtc = now });
    }

    internal static async Task<bool> SendLinkAsync(UserManager<ApplicationUser> users, IEmailNotificationSender email,
        ApplicationUser user, ILogger log, CancellationToken ct)
    {
        try
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            if (user.PasswordHash is null)
            {
                // Account created by an admin and never activated: send the welcome email.
                var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? "Student";
                await email.SendAccountInvitationAsync(user.Email!, user.FullName, role, token, ct);
            }
            else await email.SendPasswordResetAsync(user.Email!, token, ct);
            return true;
        }
        catch (Exception ex) when (ex is SmtpException or IOException or InvalidOperationException or TimeoutException)
        {
            log.LogWarning(ex, "Password link delivery failed for user {UserId}", user.Id);
            return false;
        }
    }

    private static async Task<IResult> Create(CreateStudentRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, UserManager<ApplicationUser> users, IEmailNotificationSender email,
        IDataProtectionProvider protection, TimeProvider time, ILoggerFactory loggers, CancellationToken ct)
    {
        var address = request.Email?.Trim() ?? "";
        var name = ApiCommon.Clean(request.FullName);
        var medium = request.Medium?.Trim() ?? "";
        if (!MailAddress.TryCreate(address, out var parsed) || parsed.Address != address || address.Length > 256 ||
            name is null || name.Length > 200 || request.School?.Length > 200 || request.District?.Length > 100)
            return ApiCommon.Problem(400, "Invalid student", "A valid email and full name (max 200) are required.");
        if (await ValidateAcademicAsync(db, request.Grade, medium, request.StreamId, request.SubjectIds, ct) is { } invalid)
            return ApiCommon.Problem(400, "Invalid academic profile", invalid);
        if (!email.IsAvailable)
            return ApiCommon.Problem(503, "Email unavailable", "Invitations need email delivery to be configured.");
        if (await users.FindByEmailAsync(address) is not null)
            return ApiCommon.Problem(409, "Email in use", "An account with this email already exists.");

        var now = time.GetUtcNow();
        // No password: the student sets one through the emailed link, which also proves email ownership.
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), Email = address, UserName = address, FullName = name, EmailConfirmed = true,
            IsActive = true, CreatedAtUtc = now
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
            return ApiCommon.Problem(409, "Could not create account", string.Join(" ", created.Errors.Select(e => e.Description)));
        if (!(await users.AddToRoleAsync(user, UserRoles.Student)).Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException("Student role is missing.");
        }
        var profile = new StudentProfile
        {
            Id = Guid.NewGuid(), UserId = user.Id, Grade = request.Grade, Medium = medium, StreamId = request.StreamId,
            School = request.School?.Trim() ?? "", District = request.District?.Trim() ?? "", CreatedAtUtc = now
        };
        db.StudentProfiles.Add(profile);
        if (request.SubjectIds is { Count: > 0 }) ReplaceSubjects(db, profile.Id, request.SubjectIds, [], now);
        db.Audit(principal.UserId(), "StudentCreatedByAdmin", "StudentProfile", profile.Id,
            "Student account created by admin; set-password invitation issued.", at: now);
        await db.SaveChangesAsync(ct);

        var sent = await SendLinkAsync(users, email, user, loggers.CreateLogger("AdminStudents"), ct);
        return Results.Created($"/api/v1/admin/students/{profile.Id}", new StudentInvitationResponse(profile.Id, address,
            sent, sent ? "Invitation sent. The student sets their password from the email link."
                : "Account created but the email could not be delivered. Use 'Resend invitation'."));
    }

    private static async Task<IResult> Update(Guid studentId, UpdateStudentRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, IDataProtectionProvider protection, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required for the audit trail.");
        var profile = await db.StudentProfiles.SingleOrDefaultAsync(s => s.Id == studentId, ct);
        if (profile is null) return ApiCommon.NotFound("Student");
        var user = await db.Users.SingleAsync(u => u.Id == profile.UserId, ct);
        var existing = await db.StudentSubjects.Where(x => x.StudentProfileId == studentId).ToListAsync(ct);
        var before = new { user.FullName, profile.Grade, profile.Medium, profile.StreamId, profile.School, profile.District,
            Subjects = existing.Select(x => x.SubjectId).ToList() };

        var grade = request.Grade ?? profile.Grade;
        var medium = request.Medium?.Trim() ?? profile.Medium;
        var stream = request.StreamId ?? profile.StreamId;
        var subjects = request.SubjectIds ?? (stream == profile.StreamId ? existing.Select(x => x.SubjectId).ToList() : []);
        if (await ValidateAcademicAsync(db, grade, medium, stream, subjects, ct) is { } invalid)
            return ApiCommon.Problem(400, "Invalid academic profile", invalid);
        if (request.FullName is not null && (ApiCommon.Clean(request.FullName) is not { Length: <= 200 } n))
            return ApiCommon.Problem(400, "Invalid name");
        if (request.School?.Length > 200 || request.District?.Length > 100)
            return ApiCommon.Problem(400, "Invalid school or district");

        var now = time.GetUtcNow();
        if (request.FullName is not null) user.FullName = request.FullName.Trim();
        profile.Grade = grade;
        profile.Medium = medium;
        profile.StreamId = stream;
        if (request.School is not null) profile.School = request.School.Trim();
        if (request.District is not null) profile.District = request.District.Trim();
        profile.UpdatedAtUtc = now;
        ReplaceSubjects(db, studentId, subjects, existing, now);
        db.Audit(principal.UserId(), "StudentUpdatedByAdmin", "StudentProfile", studentId, reason, before,
            new { user.FullName, profile.Grade, profile.Medium, profile.StreamId, profile.School, profile.District,
                Subjects = subjects }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailAsync(db, protection, studentId, ct));
    }

    private static async Task<IResult> ResendInvitation(Guid studentId, ClaimsPrincipal principal, URGuruDbContext db,
        UserManager<ApplicationUser> users, IEmailNotificationSender email, TimeProvider time, ILoggerFactory loggers,
        CancellationToken ct)
    {
        var profile = await db.StudentProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.Id == studentId, ct);
        if (profile is null) return ApiCommon.NotFound("Student");
        var user = await users.FindByIdAsync(profile.UserId.ToString());
        if (user is null) return ApiCommon.NotFound("Student");
        if (user.PasswordHash is not null)
            return ApiCommon.Problem(409, "Already activated", "The student has set a password; use password reset instead.");
        if (user.SuspendedAtUtc is not null) return ApiCommon.Problem(409, "Account suspended");
        if (!email.IsAvailable) return ApiCommon.Problem(503, "Email unavailable");
        var sent = await SendLinkAsync(users, email, user, loggers.CreateLogger("AdminStudents"), ct);
        db.Audit(principal.UserId(), "StudentInvitationResent", "StudentProfile", studentId,
            sent ? "Set-password invitation re-sent." : "Invitation re-send failed (delivery).", at: time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return sent ? Results.Accepted(value: new StudentInvitationResponse(studentId, user.Email!, true, "Invitation sent."))
            : ApiCommon.Problem(503, "Email delivery failed", "Try again later.");
    }

    private static async Task<IResult> PasswordReset(Guid studentId, AdminPasswordResetRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, UserManager<ApplicationUser> users, IEmailNotificationSender email,
        TimeProvider time, ILoggerFactory loggers, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required for the audit trail.");
        var profile = await db.StudentProfiles.AsNoTracking().SingleOrDefaultAsync(s => s.Id == studentId, ct);
        if (profile is null) return ApiCommon.NotFound("Student");
        var user = await users.FindByIdAsync(profile.UserId.ToString());
        if (user is null) return ApiCommon.NotFound("Student");
        if (user.SuspendedAtUtc is not null || !user.IsActive)
            return ApiCommon.Problem(409, "Account suspended", "Reactivate the account before resetting the password.");
        if (!email.IsAvailable) return ApiCommon.Problem(503, "Email unavailable");
        var now = time.GetUtcNow();
        if (request.SignOutEverywhere)
        {
            foreach (var session in await db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAtUtc == null)
                         .ToListAsync(ct))
                session.RevokedAtUtc = now;
            await db.SaveChangesAsync(ct);
            // Rotate the stamp BEFORE issuing the token: rotating afterwards would invalidate the emailed link.
            await users.UpdateSecurityStampAsync(user);
        }
        var sent = await SendLinkAsync(users, email, user, loggers.CreateLogger("AdminStudents"), ct);
        db.Audit(principal.UserId(), "StudentPasswordResetByAdmin", "StudentProfile", studentId,
            sent ? reason : $"{reason} (email delivery failed)",
            after: new { request.SignOutEverywhere, EmailSent = sent }, at: now);
        await db.SaveChangesAsync(ct);
        return sent ? Results.Accepted(value: new StudentInvitationResponse(studentId, user.Email!, true,
                "Password reset link sent to the student's email."))
            : ApiCommon.Problem(503, "Email delivery failed", "Try again later.");
    }
}
