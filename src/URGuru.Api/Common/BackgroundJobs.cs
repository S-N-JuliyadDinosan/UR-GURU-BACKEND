using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Api.Common;

public sealed class BackgroundJobOptions
{
    public const string SectionName = "BackgroundJobs";
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 5;
    /// <summary>How long before a live session the reminder is sent.</summary>
    public int ReminderLeadMinutes { get; set; } = 60;
}

public sealed record BackgroundJobRun(int ExpiredOrders, int ReleasedSeatHolds, int RemindersSent, int EmailsRetried,
    int EmailsStillFailing, int BatchesUpdated, DateTimeOffset RanAtUtc, int TrialsClosed = 0);

/// <summary>
/// Periodic housekeeping (hosted inside the API for this project; URGuru.Worker can host it later):
/// expire unpaid checkouts, send live-class reminders, retry failed identity/interview emails, batch date sweep.
/// Each step is idempotent, so running it more often than needed is harmless.
/// </summary>
public sealed class BackgroundJobs(URGuruDbContext db, IEmailNotificationSender email, BatchLifecycleService batches,
    TimeProvider time, Microsoft.Extensions.Options.IOptions<BackgroundJobOptions> options, ILogger<BackgroundJobs> logger)
{
    public async Task<BackgroundJobRun> RunAllAsync(CancellationToken ct)
    {
        var (orders, holds) = await ExpireCheckoutsAsync(ct);
        var reminders = await SendLiveRemindersAsync(ct);
        var (retried, failing) = await RetryEmailsAsync(ct);
        var swept = await batches.SweepAsync(ct);
        var trials = await CloseTrialsAsync(ct);
        return new BackgroundJobRun(orders, holds, reminders, retried, failing, swept, time.GetUtcNow(), trials);
    }

    /// <summary>
    /// Confirmed trials whose session finished become Completed; trials never confirmed before the session
    /// started (or whose session was cancelled) become Cancelled.
    /// </summary>
    public async Task<int> CloseTrialsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var open = await (from t in db.TrialBookings
                          join s in db.LiveSessions on t.LiveSessionId equals s.Id
                          where t.Status == TrialBookingStatus.Booked || t.Status == TrialBookingStatus.Confirmed
                          select new { Trial = t, s.Status, s.ScheduledStartAtUtc }).ToListAsync(ct);
        var changed = 0;
        foreach (var x in open)
        {
            TrialBookingStatus? target = x.Status == LiveSessionStatus.Cancelled ? TrialBookingStatus.Cancelled
                : x.Trial.Status == TrialBookingStatus.Booked && x.ScheduledStartAtUtc <= now ? TrialBookingStatus.Cancelled
                : x.Trial.Status == TrialBookingStatus.Confirmed && x.Status == LiveSessionStatus.Completed ? TrialBookingStatus.Completed
                : null;
            if (target is null) continue;
            x.Trial.Status = target.Value;
            x.Trial.Note ??= target == TrialBookingStatus.Completed ? "Session completed." : "Not confirmed before the session started.";
            x.Trial.UpdatedAtUtc = now;
            changed++;
        }
        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }

    /// <summary>Unpaid orders past their seat-hold expiry become Expired and release their holds.</summary>
    public async Task<(int Orders, int Holds)> ExpireCheckoutsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var orders = await db.Orders.Where(o => o.Status == OrderStatus.Pending && o.ExpiresAtUtc != null && o.ExpiresAtUtc < now &&
            !db.Payments.Any(p => p.OrderId == o.Id && p.Status == PaymentStatus.Completed)).ToListAsync(ct);
        foreach (var order in orders) order.Status = OrderStatus.Expired;
        var holds = await db.BatchSeatReservations.Where(r => r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc < now)
            .ToListAsync(ct);
        foreach (var hold in holds) hold.Status = SeatReservationStatus.Expired;
        if (orders.Count + holds.Count > 0) await db.SaveChangesAsync(ct);
        return (orders.Count, holds.Count);
    }

    /// <summary>One in-app reminder per participant for sessions starting within the lead time.</summary>
    public async Task<int> SendLiveRemindersAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var until = now.AddMinutes(Math.Clamp(options.Value.ReminderLeadMinutes, 5, 24 * 60));
        var sessions = await (from s in db.LiveSessions.AsNoTracking()
                              join b in db.ClassBatches.AsNoTracking() on s.BatchId equals b.Id
                              where s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartAtUtc > now &&
                                    s.ScheduledStartAtUtc <= until
                              select new { s.Id, s.Title, s.BatchId, s.ScheduledStartAtUtc, b.BatchName,
                                  ClassTitle = b.ClassOffering.Title, b.ClassOffering.TeacherProfileId })
            .ToListAsync(ct);
        var sent = 0;
        foreach (var s in sessions)
        {
            var recipients = await (from e in db.EntitledEnrollments(now)
                                    join sp in db.StudentProfiles on e.StudentId equals sp.Id
                                    where e.BatchId == s.BatchId
                                    select sp.UserId).Distinct().ToListAsync(ct);
            recipients.Add(await db.TeacherProfiles.Where(t => t.Id == s.TeacherProfileId).Select(t => t.UserId).SingleAsync(ct));
            recipients.AddRange(await (from t in db.TrialBookings
                                       join sp in db.StudentProfiles on t.StudentId equals sp.Id
                                       where t.LiveSessionId == s.Id && t.Status == TrialBookingStatus.Confirmed
                                       select sp.UserId).ToListAsync(ct));
            var already = await db.Notifications.Where(n => n.Type == "LiveSessionReminder" && n.RelatedEntityId == s.Id)
                .Select(n => n.UserId).ToListAsync(ct);
            foreach (var userId in recipients.Distinct().Except(already))
            {
                var minutes = Math.Max(1, (int)Math.Round((s.ScheduledStartAtUtc - now).TotalMinutes));
                db.Notify(userId, "LiveSessionReminder", $"Live class in {minutes} minutes: {s.Title}",
                    $"'{s.Title}' ({s.ClassTitle} – {s.BatchName}) starts at {s.ScheduledStartAtUtc:HH:mm} UTC. Join from your class page.",
                    "LiveSession", s.Id, now);
                sent++;
            }
        }
        if (sent > 0) await db.SaveChangesAsync(ct);
        return sent;
    }

    /// <summary>Re-sends interview appointments and final decisions whose delivery failed (same rules as the manual retry).</summary>
    public async Task<(int Retried, int StillFailing)> RetryEmailsAsync(CancellationToken ct)
    {
        if (!email.IsAvailable) return (0, 0);
        int retried = 0, failing = 0;
        var interviews = await (from i in db.TeacherInterviews
                                join t in db.TeacherProfiles on i.TeacherProfileId equals t.Id
                                join u in db.Users on t.UserId equals u.Id
                                where i.NotificationStatus == "Failed" && i.Result == "Scheduled" &&
                                      t.ApplicationStage == "InterviewScheduled"
                                select new { Interview = i, u.Email }).ToListAsync(ct);
        foreach (var row in interviews)
        {
            try
            {
                await email.SendTeacherInterviewAsync(row.Email!, row.Interview.ScheduledAtUtc, row.Interview.MeetLink, ct);
                row.Interview.NotificationStatus = "Sent";
                retried++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failing++;
                logger.LogWarning(ex, "Interview email retry failed for {InterviewId}", row.Interview.Id);
            }
        }
        var finals = await (from r in db.TeacherFinalReviews
                            join t in db.TeacherProfiles on r.TeacherProfileId equals t.Id
                            join u in db.Users on t.UserId equals u.Id
                            where r.NotificationStatus == "Failed" &&
                                  !db.TeacherFinalReviews.Any(x => x.TeacherProfileId == r.TeacherProfileId && x.ReviewedAtUtc > r.ReviewedAtUtc)
                            select new { Review = r, u.Email }).ToListAsync(ct);
        foreach (var row in finals)
        {
            try
            {
                await email.SendTeacherFinalDecisionAsync(row.Email!, row.Review.Decision, row.Review.Reason, ct);
                row.Review.NotificationStatus = "Sent";
                retried++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failing++;
                logger.LogWarning(ex, "Decision email retry failed for {ReviewId}", row.Review.Id);
            }
        }
        if (retried > 0) await db.SaveChangesAsync(ct);
        return (retried, failing);
    }
}

/// <summary>Runs <see cref="BackgroundJobs"/> on an interval (BackgroundJobs:IntervalMinutes, default 5).</summary>
public sealed class BackgroundJobsHostedService(IServiceProvider services,
    Microsoft.Extensions.Options.IOptions<BackgroundJobOptions> options, ILogger<BackgroundJobsHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); // let startup (restore/seed) finish
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(options.Value.IntervalMinutes, 1, 60)));
        do
        {
            try
            {
                using var scope = services.CreateScope();
                var run = await scope.ServiceProvider.GetRequiredService<BackgroundJobs>().RunAllAsync(stoppingToken);
                if (run.ExpiredOrders + run.ReleasedSeatHolds + run.RemindersSent + run.EmailsRetried + run.BatchesUpdated > 0)
                    logger.LogInformation("Background jobs: {Run}", run);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Background jobs run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public static class BackgroundJobEndpoints
{
    public static IEndpointRouteBuilder MapBackgroundJobEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/admin/system/run-jobs", async (BackgroundJobs jobs, System.Security.Claims.ClaimsPrincipal principal,
                URGuruDbContext db, CancellationToken ct) =>
            {
                var run = await jobs.RunAllAsync(ct);
                db.Audit(principal.UserId(), "BackgroundJobsRun", "System", "jobs", $"Manual run: {run}", at: run.RanAtUtc);
                await db.SaveChangesAsync(ct);
                return Results.Ok(run);
            })
            .WithTags("Admin").RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<BackgroundJobRun>(200).WithSummary("Run background jobs now")
            .WithDescription("Expire unpaid checkouts, send live-class reminders, retry failed emails and apply batch date changes.");
        return app;
    }
}
