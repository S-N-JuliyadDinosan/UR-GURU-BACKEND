using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.Support;

public sealed record CreateSupportCaseRequest(string CaseType, string Subject, string Description);
public sealed record MySupportCaseDto(Guid Id, string CaseType, string Subject, string Status,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc, DateTimeOffset? ResolvedAtUtc);
public sealed record AdminSupportCaseRow(Guid Id, string CaseType, string Priority, string Status, string Subject,
    Guid ReporterUserId, string ReporterName, Guid? AssignedAdminId, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);
public sealed record SupportCaseActionDto(Guid Id, Guid ActorUserId, string ActorName, string ActionType, string Notes,
    DateTimeOffset CreatedAtUtc);
public sealed record AdminSupportCaseDetail(Guid Id, string CaseType, string Priority, string Status, string Subject,
    string Description, Guid ReporterUserId, string ReporterName, string? ReporterEmail, Guid? AssignedAdminId,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc, DateTimeOffset? ResolvedAtUtc,
    IReadOnlyList<SupportCaseActionDto> Actions);
public sealed record SupportStatsResponse(int Total, int Open, int UnderReview, int Escalated, int Closed,
    int SafeguardingOpen);
public sealed record UpdateSupportCaseRequest(string? Status, string? Priority, Guid? AssignedAdminId, string Notes,
    string? ReporterMessage);

public static class SupportEndpoints
{
    private const int MaxCasesPerDay = 10;

    public static IEndpointRouteBuilder MapSupportEndpoints(this IEndpointRouteBuilder app)
    {
        var user = app.MapGroup("/api/v1/support").WithTags("Support Safety").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        user.MapPost("/cases", Create).Produces<MySupportCaseDto>(201).ProducesProblem(400).ProducesProblem(429)
            .WithSummary("Submit support or safeguarding case")
            .WithDescription("Safeguarding reports are prioritised High and restricted to admins.");
        user.MapGet("/me/cases", Mine).Produces<PagedResult<MySupportCaseDto>>(200).WithSummary("List my submitted cases");

        var admin = app.MapGroup("/api/v1/admin/support/cases").WithTags("Support Safety").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        admin.MapGet("/stats", AdminStats).Produces<SupportStatsResponse>(200).WithSummary("Support case counters");
        admin.MapGet("", AdminList).Produces<PagedResult<AdminSupportCaseRow>>(200).WithSummary("List admin support cases");
        admin.MapGet("/{caseId:guid}", AdminDetail).Produces<AdminSupportCaseDetail>(200).ProducesProblem(404)
            .WithSummary("Get support case detail");
        admin.MapPatch("/{caseId:guid}", AdminUpdate).Produces<AdminSupportCaseDetail>(200).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Update admin case")
            .WithDescription("Resolve/escalate/assign with an audited, mandatory note.");
        return app;
    }

    private static MySupportCaseDto ToMine(SupportCase c) => new(c.Id, c.CaseType.ToString(), c.Subject,
        c.Status.ToString(), c.CreatedAtUtc, c.UpdatedAtUtc, c.ResolvedAtUtc);

    private static async Task<IResult> Create(CreateSupportCaseRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        if (!ApiCommon.TryParseEnum<SupportCaseType>(request.CaseType, out var type) || type is null)
            return ApiCommon.Problem(400, "Invalid case type", "Use HelpRequest, Complaint or Safeguarding.");
        var subject = ApiCommon.Clean(request.Subject);
        var description = ApiCommon.Clean(request.Description);
        if (subject is null || subject.Length > 200 || description is null || description.Length > 4000)
            return ApiCommon.Problem(400, "Invalid case", "Subject (max 200) and description (max 4000) are required.");
        var now = time.GetUtcNow();
        if (await db.SupportCases.CountAsync(c => c.ReporterUserId == userId && c.CreatedAtUtc > now.AddDays(-1), ct)
            >= MaxCasesPerDay)
            return ApiCommon.Problem(429, "Too many cases", "Daily case limit reached. Please try again later.");

        var supportCase = new SupportCase
        {
            Id = Guid.NewGuid(), ReporterUserId = userId, CaseType = type.Value,
            Priority = type == SupportCaseType.Safeguarding ? SupportCasePriority.High : SupportCasePriority.Medium,
            Subject = subject, Description = description, Status = SupportCaseStatus.Open, CreatedAtUtc = now
        };
        db.SupportCases.Add(supportCase);
        db.SupportCaseActions.Add(new SupportCaseAction
        {
            Id = Guid.NewGuid(), SupportCaseId = supportCase.Id, ActorUserId = userId, ActionType = "Submitted",
            Notes = "Case submitted by reporter.", CreatedAtUtc = now
        });
        var adminIds = await (from u in db.Users
                              join ur in db.UserRoles on u.Id equals ur.UserId
                              join r in db.Roles on ur.RoleId equals r.Id
                              where r.Name == UserRoles.Admin && u.IsActive && u.SuspendedAtUtc == null
                              select u.Id).Distinct().ToListAsync(ct);
        foreach (var adminId in adminIds)
            db.Notify(adminId, type == SupportCaseType.Safeguarding ? "SafeguardingCaseOpened" : "SupportCaseOpened",
                type == SupportCaseType.Safeguarding ? "New safeguarding report" : "New support case",
                type == SupportCaseType.Safeguarding ? "A confidential safeguarding report requires review."
                    : $"New {type} case: {subject}", "SupportCase", supportCase.Id, now);
        db.Notify(userId, "SupportCaseReceived", "We received your report",
            "Your case was submitted. Our team will review it.", "SupportCase", supportCase.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/support/me/cases", ToMine(supportCase));
    }

    private static async Task<IResult> Mine(int? page, int? pageSize, ClaimsPrincipal principal, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var userId = principal.UserId() ?? Guid.Empty;
        var rows = await db.SupportCases.AsNoTracking().Where(c => c.ReporterUserId == userId)
            .OrderByDescending(c => c.CreatedAtUtc).ThenBy(c => c.Id).ToPagedAsync(p, size, ct);
        return Results.Ok(new PagedResult<MySupportCaseDto>(rows.Items.Select(ToMine).ToList(), rows.Page,
            rows.PageSize, rows.TotalCount, rows.TotalPages));
    }

    private static async Task<IResult> AdminStats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.SupportCases.AsNoTracking().Select(c => new { c.Status, c.CaseType }).ToListAsync(ct);
        bool Open(SupportCaseStatus s) => s is not (SupportCaseStatus.Resolved or SupportCaseStatus.Closed);
        return Results.Ok(new SupportStatsResponse(rows.Count, rows.Count(r => r.Status == SupportCaseStatus.Open),
            rows.Count(r => r.Status == SupportCaseStatus.UnderReview), rows.Count(r => r.Status == SupportCaseStatus.Escalated),
            rows.Count(r => !Open(r.Status)), rows.Count(r => r.CaseType == SupportCaseType.Safeguarding && Open(r.Status))));
    }

    private static async Task<IResult> AdminList(int? page, int? pageSize, string? caseType, string? status,
        string? priority, string? search, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<SupportCaseType>(caseType, out var t) ||
            !ApiCommon.TryParseEnum<SupportCaseStatus>(status, out var s) ||
            !ApiCommon.TryParseEnum<SupportCasePriority>(priority, out var pr))
            return ApiCommon.Problem(400, "Invalid filter");
        var term = ApiCommon.Clean(search);
        var query = from c in db.SupportCases.AsNoTracking()
                    join u in db.Users.AsNoTracking() on c.ReporterUserId equals u.Id
                    where (t == null || c.CaseType == t) && (s == null || c.Status == s) && (pr == null || c.Priority == pr) &&
                          (term == null || c.Subject.Contains(term) || u.FullName.Contains(term))
                    orderby c.Priority descending, c.CreatedAtUtc
                    select new AdminSupportCaseRow(c.Id, c.CaseType.ToString(), c.Priority.ToString(),
                        c.Status.ToString(), c.Subject, c.ReporterUserId, u.FullName, c.AssignedAdminId,
                        c.CreatedAtUtc, c.UpdatedAtUtc);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<AdminSupportCaseDetail?> DetailAsync(URGuruDbContext db, Guid caseId, CancellationToken ct)
    {
        var c = await db.SupportCases.AsNoTracking().SingleOrDefaultAsync(x => x.Id == caseId, ct);
        if (c is null) return null;
        var reporter = await db.Users.AsNoTracking().Where(u => u.Id == c.ReporterUserId)
            .Select(u => new { u.FullName, u.Email }).SingleAsync(ct);
        var actions = await (from a in db.SupportCaseActions.AsNoTracking()
                             join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id
                             where a.SupportCaseId == caseId
                             orderby a.CreatedAtUtc
                             select new SupportCaseActionDto(a.Id, a.ActorUserId, u.FullName, a.ActionType, a.Notes,
                                 a.CreatedAtUtc)).ToListAsync(ct);
        return new AdminSupportCaseDetail(c.Id, c.CaseType.ToString(), c.Priority.ToString(), c.Status.ToString(),
            c.Subject, c.Description, c.ReporterUserId, reporter.FullName, reporter.Email, c.AssignedAdminId,
            c.CreatedAtUtc, c.UpdatedAtUtc, c.ResolvedAtUtc, actions);
    }

    private static async Task<IResult> AdminDetail(Guid caseId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var detail = await DetailAsync(db, caseId, ct);
        if (detail is null) return ApiCommon.NotFound("Case");
        if (detail.CaseType == nameof(SupportCaseType.Safeguarding))
        {
            // Access to sensitive safeguarding details is itself audited.
            db.Audit(principal.UserId(), "SafeguardingCaseViewed", "SupportCase", caseId, "Safeguarding case opened.",
                at: time.GetUtcNow());
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(detail);
    }

    private static async Task<IResult> AdminUpdate(Guid caseId, UpdateSupportCaseRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var notes = ApiCommon.Clean(request.Notes);
        if (notes is null || notes.Length > 2000 || request.ReporterMessage?.Length > 1000)
            return ApiCommon.Problem(400, "Notes required", "Internal notes (max 2000) are required for every change.");
        if (!ApiCommon.TryParseEnum<SupportCaseStatus>(request.Status, out var status) ||
            !ApiCommon.TryParseEnum<SupportCasePriority>(request.Priority, out var priority))
            return ApiCommon.Problem(400, "Invalid status or priority");
        var c = await db.SupportCases.SingleOrDefaultAsync(x => x.Id == caseId, ct);
        if (c is null) return ApiCommon.NotFound("Case");
        if (c.Status == SupportCaseStatus.Closed && status is not null && status != SupportCaseStatus.Closed)
            return ApiCommon.Problem(409, "Case closed", "Closed cases cannot be reopened; open a new case.");
        if (request.AssignedAdminId is { } assignee && !await (from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                where ur.UserId == assignee && r.Name == UserRoles.Admin select ur).AnyAsync(ct))
            return ApiCommon.Problem(400, "Invalid assignee", "Cases can only be assigned to admins.");
        if (c.CaseType == SupportCaseType.Safeguarding && priority is SupportCasePriority.Low)
            return ApiCommon.Problem(400, "Invalid priority", "Safeguarding cases cannot be downgraded to Low.");

        var now = time.GetUtcNow();
        var actor = principal.UserId() ?? Guid.Empty;
        var before = new { Status = c.Status.ToString(), Priority = c.Priority.ToString(), c.AssignedAdminId };
        var changes = new List<string>();
        if (status is not null && status != c.Status)
        {
            changes.Add($"Status {c.Status}→{status}");
            c.Status = status.Value;
            c.ResolvedAtUtc = status is SupportCaseStatus.Resolved or SupportCaseStatus.Closed ? now : null;
        }
        if (priority is not null && priority != c.Priority)
        {
            changes.Add($"Priority {c.Priority}→{priority}");
            c.Priority = priority.Value;
        }
        if (request.AssignedAdminId is not null && request.AssignedAdminId != c.AssignedAdminId)
        {
            changes.Add("Reassigned");
            c.AssignedAdminId = request.AssignedAdminId;
        }
        c.UpdatedAtUtc = now;
        var actionType = status switch
        {
            SupportCaseStatus.Escalated => "Escalated", SupportCaseStatus.Resolved => "Resolved",
            SupportCaseStatus.Closed => "Closed", _ => changes.Count == 0 ? "NoteAdded" : "Updated"
        };
        db.SupportCaseActions.Add(new SupportCaseAction
        {
            Id = Guid.NewGuid(), SupportCaseId = c.Id, ActorUserId = actor, ActionType = actionType,
            Notes = changes.Count == 0 ? notes : $"{string.Join("; ", changes)}. {notes}", CreatedAtUtc = now
        });
        if (ApiCommon.Clean(request.ReporterMessage) is { } message || (status is not null && changes.Count > 0))
            db.Notify(c.ReporterUserId, "SupportCaseUpdated", $"Update on your case: {c.Subject}",
                ApiCommon.Clean(request.ReporterMessage) ?? $"Your case status is now {c.Status}.", "SupportCase", c.Id, now);
        db.Audit(actor, $"SupportCase{actionType}", "SupportCase", c.Id,
            c.CaseType == SupportCaseType.Safeguarding ? "Safeguarding case updated." : notes, before,
            new { Status = c.Status.ToString(), Priority = c.Priority.ToString(), c.AssignedAdminId }, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await DetailAsync(db, caseId, ct));
    }
}
