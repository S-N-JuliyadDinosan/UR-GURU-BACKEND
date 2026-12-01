using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.Support;

public sealed class SupportService(URGuruDbContext db, TimeProvider clock)
{
    private static Guid UserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    // Accept named values only: numeric enum strings are not part of the public contract.
    private static bool Parse<T>(string? value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, true, out parsed) && Enum.GetNames<T>().Any(n => n.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Invalid support case request", detail: detail);
    private static SupportCaseResponse Response(SupportCase c) => new(c.Id, c.CaseType.ToString(),
        c.Priority.ToString(), c.Subject, c.Description, c.Status.ToString(), c.CreatedAtUtc, c.UpdatedAtUtc, c.ResolvedAtUtc);
    private static AdminSupportCaseResponse AdminResponse(SupportCase c) => new(Response(c), c.ReporterUserId,
        c.AssignedAdminId, c.Actions.OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .Select(a => new SupportActionResponse(a.Id, a.ActorUserId, a.ActionType, a.Notes, a.CreatedAtUtc)).ToList());

    public async Task<IResult> CreateAsync(ClaimsPrincipal principal, CreateSupportCaseRequest request, CancellationToken ct)
    {
        var userId = UserId(principal);
        if (userId == Guid.Empty) return Results.Unauthorized();
        if (!Parse<SupportCaseType>(request.CaseType, out var type)) return Bad("CaseType must be HelpRequest, Complaint or Safeguarding.");
        var subject = request.Subject?.Trim();
        var description = request.Description?.Trim();
        if (string.IsNullOrEmpty(subject) || subject.Length > 300 || string.IsNullOrEmpty(description) || description.Length > 4000)
            return Bad("Subject (1–300 characters) and Description (1–4000 characters) are required.");
        var item = new SupportCase
        {
            Id = Guid.NewGuid(), ReporterUserId = userId, CaseType = type, Subject = subject,
            Description = description, CreatedAtUtc = clock.GetUtcNow(),
            Priority = type == SupportCaseType.Safeguarding ? SupportCasePriority.High : SupportCasePriority.Medium
        };
        db.SupportCases.Add(item);
        await db.SaveChangesAsync(ct);
        return Results.Created("/api/v1/support/me/cases", Response(item));
    }

    public async Task<IResult> ListAsync(ClaimsPrincipal principal, bool admin, int? page, int? pageSize,
        string? status, string? caseType, string? priority, CancellationToken ct)
    {
        var userId = UserId(principal);
        if (userId == Guid.Empty) return Results.Unauthorized();
        var p = page ?? 1;
        var size = pageSize ?? 20;
        if (p < 1 || size < 1 || size > 100 || (long)(p - 1) * size > int.MaxValue) return Bad("Invalid pagination; page starts at 1 and pageSize must be 1–100.");
        var query = db.SupportCases.AsNoTracking();
        if (!admin) query = query.Where(c => c.ReporterUserId == userId);
        if (status is not null)
        {
            if (!Parse<SupportCaseStatus>(status, out var filter)) return Bad("Invalid status.");
            query = query.Where(c => c.Status == filter);
        }
        if (caseType is not null)
        {
            if (!Parse<SupportCaseType>(caseType, out var filter)) return Bad("Invalid caseType.");
            query = query.Where(c => c.CaseType == filter);
        }
        if (priority is not null)
        {
            if (!Parse<SupportCasePriority>(priority, out var filter)) return Bad("Invalid priority.");
            query = query.Where(c => c.Priority == filter);
        }
        var total = await query.CountAsync(ct);
        // Priority is stored as text, so explicitly rank it instead of sorting alphabetically in SQL.
        var ordered = admin ? query.OrderByDescending(c => c.Priority == SupportCasePriority.Critical ? 3
                : c.Priority == SupportCasePriority.High ? 2 : c.Priority == SupportCasePriority.Medium ? 1 : 0)
            .ThenBy(c => c.CreatedAtUtc).ThenBy(c => c.Id)
            : query.OrderByDescending(c => c.CreatedAtUtc).ThenBy(c => c.Id);
        var paged = ordered.Skip((p - 1) * size).Take(size);
        var items = await (admin ? paged.Include(c => c.Actions) : paged).ToListAsync(ct);
        var pages = (int)Math.Ceiling(total / (double)size);
        return admin ? Results.Ok(new SupportPage<AdminSupportCaseResponse>(items.Select(AdminResponse).ToList(), p, size, total, pages))
            : Results.Ok(new SupportPage<SupportCaseResponse>(items.Select(Response).ToList(), p, size, total, pages));
    }

    public async Task<IResult> UpdateAsync(Guid caseId, ClaimsPrincipal principal, UpdateSupportCaseRequest request, CancellationToken ct)
    {
        var actor = UserId(principal);
        if (actor == Guid.Empty) return Results.Unauthorized();
        var notes = request.Notes?.Trim();
        if (string.IsNullOrEmpty(notes) || notes.Length > 2000) return Bad("Audit Notes (1–2000 characters) are required.");
        SupportCaseStatus? status = null;
        SupportCasePriority? priority = null;
        if (request.Status is not null)
        {
            if (!Parse<SupportCaseStatus>(request.Status, out var parsed)) return Bad("Invalid status.");
            status = parsed;
        }
        if (request.Priority is not null)
        {
            if (!Parse<SupportCasePriority>(request.Priority, out var parsed)) return Bad("Invalid priority.");
            priority = parsed;
        }
        if (status is null && priority is null && request.AssignedAdminId is null) return Bad("Supply a status, priority or assignedAdminId change.");
        if (request.AssignedAdminId is Guid assigned)
        {
            var valid = await (from u in db.Users join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where u.Id == assigned && u.IsActive && r.Name == UserRoles.Admin select u.Id).AnyAsync(ct);
            if (!valid) return Bad("AssignedAdminId must identify an active administrator.");
        }
        var item = await db.SupportCases.Include(c => c.Actions).SingleOrDefaultAsync(c => c.Id == caseId, ct);
        if (item is null) return Results.NotFound();
        if (item.Status == SupportCaseStatus.Closed) return Results.Problem(statusCode: 409, title: "Closed cases cannot be updated");
        if (status == SupportCaseStatus.Closed && item.Status != SupportCaseStatus.Resolved)
            return Results.Problem(statusCode: 409, title: "Resolve the case before closing it");
        if ((status is null || status == item.Status) && (priority is null || priority == item.Priority)
            && (request.AssignedAdminId is null || request.AssignedAdminId == item.AssignedAdminId)) return Bad("No case changes supplied.");
        var previousStatus = item.Status;
        var previousPriority = item.Priority;
        var assignmentChanged = request.AssignedAdminId is not null && request.AssignedAdminId != item.AssignedAdminId;
        var now = clock.GetUtcNow();
        if (status is not null && status != item.Status)
        {
            item.Status = status.Value;
            item.ResolvedAtUtc = status == SupportCaseStatus.Resolved ? now : status == SupportCaseStatus.Closed ? item.ResolvedAtUtc : null;
        }
        if (priority is not null) item.Priority = priority.Value;
        if (request.AssignedAdminId is not null) item.AssignedAdminId = request.AssignedAdminId;
        item.UpdatedAtUtc = now;
        var action = new SupportCaseAction { Id = Guid.NewGuid(), SupportCaseId = item.Id, ActorUserId = actor,
            ActionType = $"{previousStatus}->{item.Status};{previousPriority}->{item.Priority};Assigned={assignmentChanged}",
            Notes = notes, CreatedAtUtc = now };
        db.SupportCaseActions.Add(action);
        await db.SaveChangesAsync(ct);
        return Results.Ok(AdminResponse(item));
    }
}
