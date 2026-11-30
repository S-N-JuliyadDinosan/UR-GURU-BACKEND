using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Payouts.Domain;

namespace URGuru.Api.Classes;

public sealed record BatchStatusRequest(string Status, string Reason);
public sealed record BatchStatusResponse(Guid BatchId, string Status, int CancelledFutureSessions, int EarningsMadeEligible);

/// <summary>
/// Batch lifecycle: Draft → Scheduled → Ongoing → Completed. Completion makes the tutor's earnings for the batch
/// payout-eligible, cancels left-over future live sessions and expires unpaid seat holds.
/// Cancellation keeps its own rules in <see cref="ClassService"/> (PATCH /teacher/batches/{id}).
/// </summary>
public sealed class BatchLifecycleService(URGuruDbContext db, TimeProvider time, ILogger<BatchLifecycleService> logger)
{
    private static readonly Dictionary<BatchStatus, BatchStatus[]> Allowed = new()
    {
        [BatchStatus.Draft] = [BatchStatus.Scheduled],
        [BatchStatus.Scheduled] = [BatchStatus.Ongoing, BatchStatus.Completed],
        [BatchStatus.Ongoing] = [BatchStatus.Completed],
    };

    /// <summary>Applies a transition. Returns an error message, or null and the result on success.</summary>
    public async Task<(string? Error, int Status, BatchStatusResponse? Result)> ChangeAsync(Guid batchId, BatchStatus target,
        Guid? actor, string reason, bool adminOverride, CancellationToken ct)
    {
        var batch = await db.ClassBatches.Include(b => b.ClassOffering).Include(b => b.BatchSchedules)
            .SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return ("Batch not found.", 404, null);
        if (batch.Status == target) return (null, 200, new BatchStatusResponse(batch.Id, batch.Status.ToString(), 0, 0));
        if (!Allowed.TryGetValue(batch.Status, out var next) || !next.Contains(target))
            return ($"A {batch.Status} batch cannot move to {target}.", 409, null);
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (target == BatchStatus.Scheduled && batch.BatchSchedules.Count == 0)
            return ("Add at least one weekly schedule before scheduling the batch.", 409, null);
        if (target == BatchStatus.Completed && !adminOverride && batch.EndsOn > today)
            return ($"The batch ends on {batch.EndsOn:yyyy-MM-dd}; it can be completed on or after that date.", 409, null);
        if (target == BatchStatus.Ongoing && !adminOverride && batch.StartsOn > today)
            return ($"The batch starts on {batch.StartsOn:yyyy-MM-dd}.", 409, null);

        var before = batch.Status;
        batch.Status = target;
        batch.UpdatedAtUtc = now;
        int cancelled = 0, eligible = 0;
        if (target == BatchStatus.Completed)
            (cancelled, eligible) = await CompleteAsync(batch, now, ct);

        db.Audit(actor, $"Batch{target}", "ClassBatch", batch.Id, reason,
            new { Status = before.ToString() }, new { Status = target.ToString(), CancelledFutureSessions = cancelled,
                EarningsMadeEligible = eligible }, now);
        var teacherUser = await db.TeacherProfiles.Where(t => t.Id == batch.ClassOffering.TeacherProfileId)
            .Select(t => t.UserId).SingleAsync(ct);
        db.Notify(teacherUser, $"Batch{target}", $"Batch {target.ToString().ToLowerInvariant()}: {batch.BatchName}",
            target == BatchStatus.Completed
                ? $"'{batch.ClassOffering.Title} – {batch.BatchName}' is completed. Your earnings for it are now eligible for payout."
                : $"'{batch.ClassOffering.Title} – {batch.BatchName}' is now {target.ToString().ToLowerInvariant()}.",
            "ClassBatch", batch.Id, now);
        if (target == BatchStatus.Completed)
            foreach (var studentUser in await (from e in db.Enrollments
                                               join sp in db.StudentProfiles on e.StudentId equals sp.Id
                                               where e.BatchId == batch.Id && e.Status == EnrollmentStatus.Active
                                               select sp.UserId).Distinct().ToListAsync(ct))
                db.Notify(studentUser, "BatchCompleted", $"Class completed: {batch.ClassOffering.Title}",
                    $"'{batch.BatchName}' has finished. Your learning materials stay available.", "ClassBatch", batch.Id, now);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ("The batch changed at the same time. Please retry.", 409, null); }
        return (null, 200, new BatchStatusResponse(batch.Id, target.ToString(), cancelled, eligible));
    }

    private async Task<(int Cancelled, int Eligible)> CompleteAsync(ClassBatch batch, DateTimeOffset now, CancellationToken ct)
    {
        var future = await db.LiveSessions.Where(s => s.BatchId == batch.Id && s.Status == LiveSessionStatus.Scheduled &&
            s.ScheduledStartAtUtc > now).ToListAsync(ct);
        foreach (var s in future)
        {
            s.Status = LiveSessionStatus.Cancelled;
            s.CancelledAtUtc = now;
            s.CancellationReason = "Batch completed";
            s.UpdatedAtUtc = now;
        }
        foreach (var hold in await db.BatchSeatReservations.Where(r => r.BatchId == batch.Id &&
                     r.Status == SeatReservationStatus.Pending).ToListAsync(ct))
            hold.Status = SeatReservationStatus.Expired;
        var earnings = await db.TeacherEarnings.Where(e => e.BatchId == batch.Id &&
            e.Status == TeacherEarningStatus.Accrued).ToListAsync(ct);
        foreach (var e in earnings) e.Status = TeacherEarningStatus.EligibleForPayout;
        return (future.Count, earnings.Count);
    }

    /// <summary>Date-driven transitions: Scheduled → Ongoing on the start date, → Completed after the end date.</summary>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var due = await db.ClassBatches.AsNoTracking()
            .Where(b => (b.Status == BatchStatus.Scheduled || b.Status == BatchStatus.Ongoing) && b.EndsOn < today ||
                        b.Status == BatchStatus.Scheduled && b.StartsOn <= today)
            .Select(b => new { b.Id, b.Status, b.EndsOn }).ToListAsync(ct);
        var changed = 0;
        foreach (var b in due)
        {
            var target = b.EndsOn < today ? BatchStatus.Completed : BatchStatus.Ongoing;
            var (error, _, _) = await ChangeAsync(b.Id, target, null,
                target == BatchStatus.Completed ? "Batch end date passed (automatic)." : "Batch start date reached (automatic).",
                adminOverride: false, ct);
            if (error is null) changed++;
            else logger.LogWarning("Batch {BatchId} lifecycle sweep skipped: {Error}", b.Id, error);
            db.ChangeTracker.Clear();
        }
        return changed;
    }
}

public static class BatchLifecycleEndpoints
{
    public static IEndpointRouteBuilder MapBatchLifecycleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPatch("/api/v1/admin/batches/{batchId:guid}/status", AdminChange).WithTags("Batches").NoStoreEndpoint()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<BatchStatusResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Change batch status (admin)")
            .WithDescription("Scheduled | Ongoing | Completed. Admins may start or complete early (audited override). " +
                "Completing makes tutor earnings payout-eligible and cancels remaining future live sessions.");
        app.MapPost("/api/v1/teacher/batches/{batchId:guid}/complete", TeacherComplete).WithTags("Batches").NoStoreEndpoint()
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<BatchStatusResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Complete my batch").WithDescription("Allowed on or after the batch end date.");
        return app;
    }

    private static RouteHandlerBuilder NoStoreEndpoint(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

    private static IResult ToResult((string? Error, int Status, BatchStatusResponse? Result) outcome) =>
        outcome.Error is null ? Results.Ok(outcome.Result) : ApiCommon.Problem(outcome.Status, "Batch status not changed", outcome.Error);

    private static async Task<IResult> AdminChange(Guid batchId, BatchStatusRequest request, ClaimsPrincipal principal,
        BatchLifecycleService lifecycle, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        if (request.Status is not ("Scheduled" or "Ongoing" or "Completed"))
            return ApiCommon.Problem(400, "Invalid status", "Use Scheduled, Ongoing or Completed (cancel via the tutor batch update).");
        return ToResult(await lifecycle.ChangeAsync(batchId, Enum.Parse<BatchStatus>(request.Status), principal.UserId(), reason,
            adminOverride: true, ct));
    }

    private static async Task<IResult> TeacherComplete(Guid batchId, BatchStatusRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, BatchLifecycleService lifecycle, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason) ?? "Batch completed by tutor.";
        if (reason.Length > 500) return ApiCommon.Problem(400, "Reason too long");
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null || !await db.TeacherOwnsBatchAsync(teacher.Id, batchId, ct)) return ApiCommon.NotFound("Batch");
        return ToResult(await lifecycle.ChangeAsync(batchId, BatchStatus.Completed, principal.UserId(), reason,
            adminOverride: false, ct));
    }
}

/// <summary>Runs the date-driven batch sweep at startup and then hourly.</summary>
public sealed class BatchLifecycleHostedService(IServiceProvider services, ILogger<BatchLifecycleHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); // let startup (seed/restore) finish
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = services.CreateScope();
                var changed = await scope.ServiceProvider.GetRequiredService<BatchLifecycleService>().SweepAsync(stoppingToken);
                if (changed > 0) logger.LogInformation("Batch lifecycle sweep updated {Count} batches.", changed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Batch lifecycle sweep failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
