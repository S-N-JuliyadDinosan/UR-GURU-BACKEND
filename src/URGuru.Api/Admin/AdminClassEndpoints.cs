using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed record AdminClassRow(Guid ClassId, string ClassCode, string Title, IReadOnlyList<string> Subjects, int Grade,
    string Medium, Guid TutorId, string TutorCode, string TutorName, bool TutorApproved, string Status, int Batches,
    int ActiveStudents, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
public sealed record AdminClassStats(int Total, int Draft, int Published, int Archived, int NeedsAttention);
public sealed record AdminBatchSummary(Guid BatchId, string BatchName, string Status, DateOnly StartsOn, DateOnly EndsOn,
    int Capacity, int OccupiedSeats, IReadOnlyList<string> Schedule, decimal BillableHours, decimal? CalculatedFee,
    int UpcomingSessions);
public sealed record AdminClassDetail(AdminClassRow Class, string Description, IReadOnlyList<AdminBatchSummary> BatchList,
    decimal? HourlyRate, int DemosApproved, int DemosPending, IReadOnlyList<string> PublishBlockers,
    IReadOnlyList<StudentHistoryEntry> History, string? ChangesRequested = null, DateTimeOffset? ChangesRequestedAtUtc = null);

/// <summary>Admin view of class offerings ("Subjects" screen). Publishing uses PATCH /admin/classes/{id}/publication.</summary>
public static class AdminClassEndpoints
{
    private static readonly string[] Sorts = ["name", "-name", "code", "-code", "updated", "-updated"];

    public static IEndpointRouteBuilder MapAdminClassEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/classes").WithTags("Admin Classes").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        group.MapGet("", List).Produces<PagedResult<AdminClassRow>>(200).ProducesProblem(400)
            .WithSummary("List class offerings (admin)").WithDescription("status: Draft|Published|Archived.");
        group.MapGet("/stats", Stats).Produces<AdminClassStats>(200).WithSummary("Class offering counters");
        group.MapGet("/export.csv", Export).Produces(200, contentType: "text/csv").WithSummary("Export class offerings CSV");
        group.MapGet("/{classId:guid}", Detail).Produces<AdminClassDetail>(200).ProducesProblem(404)
            .WithSummary("Class offering detail (admin)");
        return app;
    }

    private sealed class Row
    {
        public ClassOffering Class { get; init; } = null!;
        public TeacherProfile Tutor { get; init; } = null!;
        public string TutorName { get; init; } = string.Empty;
    }

    private static IQueryable<Row> Query(URGuruDbContext db, string? search, string? status, string? sort)
    {
        var q = from c in db.ClassOfferings.AsNoTracking()
                join t in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals t.Id
                join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                select new Row { Class = c, Tutor = t, TutorName = u.FullName };
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.Class.Title.Contains(s) || r.Class.ClassCode.Contains(s) || r.TutorName.Contains(s) ||
                r.Class.ClassSubjects.Any(cs => db.Subjects.Any(sub => sub.Id == cs.SubjectId && sub.Name.Contains(s))));
        if (ApiCommon.TryParseEnum<ClassStatus>(status, out var st) && st is not null) q = q.Where(r => r.Class.Status == st);
        return sort switch
        {
            "name" => q.OrderBy(r => r.Class.Title).ThenBy(r => r.Class.Id),
            "-name" => q.OrderByDescending(r => r.Class.Title).ThenBy(r => r.Class.Id),
            "code" => q.OrderBy(r => r.Class.ClassCode.Length).ThenBy(r => r.Class.ClassCode),
            "-code" => q.OrderByDescending(r => r.Class.ClassCode.Length).ThenByDescending(r => r.Class.ClassCode),
            "updated" => q.OrderBy(r => r.Class.UpdatedAtUtc ?? r.Class.CreatedAtUtc).ThenBy(r => r.Class.Id),
            _ => q.OrderByDescending(r => r.Class.UpdatedAtUtc ?? r.Class.CreatedAtUtc).ThenBy(r => r.Class.Id)
        };
    }

    private static async Task<List<AdminClassRow>> ToRowsAsync(URGuruDbContext db, List<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Class.Id).ToList();
        var subjects = await (from cs in db.ClassSubjects.AsNoTracking()
                              join s in db.Subjects.AsNoTracking() on cs.SubjectId equals s.Id
                              where ids.Contains(cs.ClassOfferingId)
                              select new { cs.ClassOfferingId, s.Name }).ToListAsync(ct);
        var batches = await db.ClassBatches.AsNoTracking().Where(b => ids.Contains(b.ClassOfferingId))
            .GroupBy(b => b.ClassOfferingId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var students = await db.Enrollments.AsNoTracking()
            .Where(e => e.Status == EnrollmentStatus.Active && ids.Contains(e.Batch.ClassOfferingId))
            .Select(e => new { e.Batch.ClassOfferingId, e.StudentId }).Distinct().ToListAsync(ct);
        return rows.Select(r => new AdminClassRow(r.Class.Id, r.Class.ClassCode, r.Class.Title,
            subjects.Where(x => x.ClassOfferingId == r.Class.Id).Select(x => x.Name).OrderBy(x => x).ToList(),
            r.Class.Grade, r.Class.Medium, r.Tutor.Id, r.Tutor.TeacherCode, r.TutorName,
            r.Tutor.VerificationStatus == VerificationStatus.Approved, r.Class.Status.ToString(),
            batches.FirstOrDefault(x => x.Key == r.Class.Id)?.Count ?? 0,
            students.Count(x => x.ClassOfferingId == r.Class.Id), r.Class.CreatedAtUtc,
            r.Class.UpdatedAtUtc ?? r.Class.CreatedAtUtc)).ToList();
    }

    private static async Task<IResult> List(int? page, int? pageSize, string? search, string? status, string? sort,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<ClassStatus>(status, out _) || (sort is not null && !Sorts.Contains(sort)) ||
            search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter");
        var query = Query(db, search, status, sort);
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminClassRow>(await ToRowsAsync(db, rows, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> Stats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.ClassOfferings.AsNoTracking()
            .Select(c => new { c.Status, HasBatch = c.ClassBatches.Any() }).ToListAsync(ct);
        return Results.Ok(new AdminClassStats(rows.Count, rows.Count(r => r.Status == ClassStatus.Draft),
            rows.Count(r => r.Status == ClassStatus.Published), rows.Count(r => r.Status == ClassStatus.Archived),
            rows.Count(r => r.Status == ClassStatus.Draft && r.HasBatch)));
    }

    private static string Csv(string? value)
    {
        value ??= "";
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\'')
            ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static async Task<IResult> Export(string? search, string? status, string? sort, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryParseEnum<ClassStatus>(status, out _) || (sort is not null && !Sorts.Contains(sort)))
            return ApiCommon.Problem(400, "Invalid filter");
        var rows = await ToRowsAsync(db, await Query(db, search, status, sort).Take(10_000).ToListAsync(ct), ct);
        var csv = new StringBuilder("Class code,Title,Subjects,Grade,Medium,Tutor,Status,Batches,Active students,Updated (UTC)\r\n");
        foreach (var r in rows)
            csv.AppendJoin(',', Csv(r.ClassCode), Csv(r.Title), Csv(string.Join("; ", r.Subjects)), r.Grade, Csv(r.Medium),
                Csv(r.TutorName), r.Status, r.Batches, r.ActiveStudents,
                r.UpdatedAtUtc.ToString("u", CultureInfo.InvariantCulture)).Append("\r\n");
        var now = time.GetUtcNow();
        db.Audit(principal.UserId(), "ClassesExported", "ClassOffering", "export", $"Exported {rows.Count} class records.", at: now);
        await db.SaveChangesAsync(ct);
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"classes-{now:yyyyMMdd-HHmm}.csv");
    }

    private static async Task<IResult> Detail(Guid classId, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var row = await Query(db, null, null, null).SingleOrDefaultAsync(r => r.Class.Id == classId, ct);
        if (row is null) return ApiCommon.NotFound("Class");
        var now = time.GetUtcNow();
        var summary = (await ToRowsAsync(db, [row], ct))[0];
        var policy = await PaymentEndpoints.ActivePolicyAsync(db, now, ct);
        var batchList = new List<AdminBatchSummary>();
        foreach (var b in await db.ClassBatches.AsNoTracking().Include(x => x.BatchSchedules)
                     .Where(x => x.ClassOfferingId == classId).OrderBy(x => x.StartsOn).ToListAsync(ct))
        {
            var hours = PaymentEndpoints.BillableHours(b, b.BatchSchedules);
            batchList.Add(new AdminBatchSummary(b.Id, b.BatchName, b.Status.ToString(), b.StartsOn, b.EndsOn, b.Capacity,
                await PaymentEndpoints.OccupiedSeatsAsync(db, b.Id, now, null, ct),
                b.BatchSchedules.OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
                    .Select(s => $"{s.DayOfWeek} {s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm}").ToList(),
                hours, policy is null ? null : Math.Round(policy.HourlyRate * hours, 2, MidpointRounding.AwayFromZero),
                await db.LiveSessions.CountAsync(s => s.BatchId == b.Id && s.Status == LiveSessionStatus.Scheduled &&
                    s.ScheduledStartAtUtc > now, ct)));
        }
        var demos = await db.DemoVideos.AsNoTracking().Where(d => d.ClassOfferingId == classId)
            .Select(d => d.ModerationStatus).ToListAsync(ct);
        // Same rules as PATCH /admin/classes/{id}/publication, shown up-front so admins know why publishing would fail.
        var blockers = new List<string>();
        if (!summary.TutorApproved) blockers.Add("The tutor is not approved yet.");
        if (summary.Subjects.Count == 0) blockers.Add("The class has no subject.");
        if (row.Class.Status == ClassStatus.Archived) blockers.Add("Archived classes cannot be published.");
        var history = await (from a in db.AuditLogs.AsNoTracking()
                             join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id into actors
                             from u in actors.DefaultIfEmpty()
                             where a.EntityId == classId.ToString()
                             orderby a.CreatedAtUtc descending
                             select new StudentHistoryEntry(a.CreatedAtUtc, a.ActionType, a.Description,
                                 u != null ? u.FullName : null)).Take(50).ToListAsync(ct);
        return Results.Ok(new AdminClassDetail(summary, row.Class.Description, batchList, policy?.HourlyRate,
            demos.Count(d => d == DemoVideoModerationStatus.Approved), demos.Count(d => d == DemoVideoModerationStatus.Pending),
            blockers, history, row.Class.ChangesRequested, row.Class.ChangesRequestedAtUtc));
    }
}
