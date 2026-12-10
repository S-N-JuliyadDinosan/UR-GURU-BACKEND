using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record ScheduleInterviewRequest(DateTimeOffset ScheduledAtUtc, string MeetLink);
public sealed record InterviewOutcomeRequest(string Outcome, string Reason);
public sealed record InterviewQueueItem(Guid TeacherProfileId, string FullName, string Stage,
    string NicCheckStatus, bool PossibleNicDuplicate);
public sealed record StaffInterview(Guid Id, DateTimeOffset ScheduledAtUtc, string MeetLink,
    string Result, string Reason, Guid ScheduledByHrId, DateTimeOffset CreatedAtUtc,
    Guid? ResultByHrId, DateTimeOffset? ResultAtUtc, string NotificationStatus, string TimeZoneId);
public sealed record TeacherInterviewView(Guid Id, DateTimeOffset ScheduledAtUtc,
    string? MeetLink, string Result, string TimeZoneId);

public sealed class TeacherInterviewService(URGuruDbContext db, IEmailNotificationSender email)
{
    private static Guid? Actor(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    private static StaffInterview View(TeacherInterview row) => new(row.Id, row.ScheduledAtUtc,
        row.MeetLink, row.Result, row.Reason, row.ScheduledByHrId, row.CreatedAtUtc,
        row.ResultByHrId, row.ResultAtUtc, row.NotificationStatus, "Asia/Colombo");

    public async Task<IResult> Queue(int? page, int? pageSize, CancellationToken ct)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50) return Results.BadRequest();
        var p = page ?? 1;
        var size = pageSize ?? 20;
        var rows = await db.TeacherProfiles.AsNoTracking()
            .Where(t => t.ApplicationStage == "Prechecked" || t.ApplicationStage == "InterviewScheduled" ||
                t.ApplicationStage == "InterviewMoreInformation")
            .OrderBy(t => t.ApplicationSubmittedAtUtc).ThenBy(t => t.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(t => new InterviewQueueItem(t.Id,
                db.Users.Where(u => u.Id == t.UserId).Select(u => u.FullName).FirstOrDefault()!,
                t.ApplicationStage, t.NicCheckStatus, t.PossibleNicDuplicate)).ToArrayAsync(ct);
        return Results.Ok(rows);
    }

    public async Task<IResult> StaffHistory(Guid teacherId, CancellationToken ct)
    {
        if (!await db.TeacherProfiles.AnyAsync(t => t.Id == teacherId &&
            (t.ApplicationStage == "Prechecked" || t.ApplicationStage.StartsWith("Interview")), ct))
            return Results.NotFound();
        var rows = await db.TeacherInterviews.AsNoTracking().Where(x => x.TeacherProfileId == teacherId)
            .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);
        return Results.Ok(rows.Select(View).ToArray());
    }

    public async Task<IResult> TeacherHistory(ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = Actor(principal);
        if (userId is null) return Results.Unauthorized();
        var profile = await db.TeacherProfiles.AsNoTracking()
            .SingleOrDefaultAsync(t => t.UserId == userId, ct);
        if (profile is null) return Results.NotFound();
        var rows = await db.TeacherInterviews.AsNoTracking().Where(x => x.TeacherProfileId == profile.Id)
            .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);
        return Results.Ok(rows.Select(x => new TeacherInterviewView(x.Id, x.ScheduledAtUtc,
            x.Result == "Scheduled" && profile.ApplicationStage == "InterviewScheduled" ? x.MeetLink : null,
            x.Result, "Asia/Colombo")).ToArray());
    }

    public async Task<IResult> Schedule(Guid teacherId, ClaimsPrincipal principal,
        ScheduleInterviewRequest request, CancellationToken ct)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        if (request.ScheduledAtUtc.Offset != TimeSpan.Zero ||
            request.ScheduledAtUtc <= DateTimeOffset.UtcNow.AddMinutes(30) ||
            request.ScheduledAtUtc > DateTimeOffset.UtcNow.AddMonths(6) ||
            !ValidMeetLink(request.MeetLink)) return Results.BadRequest(new { error = "UTC appointment and Google Meet link required." });
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null) return Results.NotFound();
        if (profile.UserId == actor) return Results.Forbid();
        if (profile.VerificationStatus != VerificationStatus.Pending ||
            profile.ApplicationStage is not ("Prechecked" or "InterviewScheduled" or "InterviewMoreInformation"))
            return Results.Conflict();
        if (!email.IsAvailable) return Results.Problem(statusCode: 503, title: "Appointment email unavailable");
        var user = await db.Users.SingleAsync(u => u.Id == profile.UserId, ct);
        var previous = await db.TeacherInterviews.Where(x => x.TeacherProfileId == teacherId && x.Result == "Scheduled")
            .OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(ct);
        if (previous is not null)
        {
            previous.Result = "Rescheduled";
            previous.Reason = "Rescheduled by HR";
            previous.ResultByHrId = actor;
            previous.ResultAtUtc = DateTimeOffset.UtcNow;
        }
        var row = new TeacherInterview
        {
            Id = Guid.NewGuid(), TeacherProfileId = teacherId, ScheduledByHrId = actor.Value,
            ScheduledAtUtc = request.ScheduledAtUtc, MeetLink = request.MeetLink.Trim(),
            NotificationStatus = "Pending"
        };
        db.TeacherInterviews.Add(row);
        profile.ApplicationStage = "InterviewScheduled";
        profile.InformationRequest = null;
        profile.ApplicationVersion++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        try
        {
            await email.SendTeacherInterviewAsync(user.Email!, row.ScheduledAtUtc, row.MeetLink, ct);
            row.NotificationStatus = "Sent";
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            row.NotificationStatus = "Failed";
            await db.SaveChangesAsync(ct);
            return Results.Problem(statusCode: 503, title: "Appointment saved; email delivery failed",
                detail: "HR must retry notification before the interview.");
        }
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/hr/teacher-applications/{teacherId}/interviews/{row.Id}", View(row));
    }

    public async Task<IResult> Outcome(Guid teacherId, Guid interviewId, ClaimsPrincipal principal,
        InterviewOutcomeRequest request, CancellationToken ct)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        if (request.Outcome is not ("Passed" or "Failed" or "MoreInformation") ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.BadRequest(new { error = "Outcome and reason are required." });
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null) return Results.NotFound();
        if (profile.UserId == actor) return Results.Forbid();
        var row = await db.TeacherInterviews.SingleOrDefaultAsync(x => x.Id == interviewId &&
            x.TeacherProfileId == teacherId, ct);
        if (row is null) return Results.NotFound();
        if (profile.ApplicationStage != "InterviewScheduled" || row.Result != "Scheduled" ||
            profile.VerificationStatus != VerificationStatus.Pending) return Results.Conflict();
        row.Result = request.Outcome;
        row.Reason = request.Reason.Trim();
        row.ResultByHrId = actor;
        row.ResultAtUtc = DateTimeOffset.UtcNow;
        profile.ApplicationStage = request.Outcome switch
        {
            "Passed" => "InterviewPassed",
            "Failed" => "InterviewFailed",
            _ => "InterviewMoreInformation"
        };
        profile.InformationRequest = request.Outcome == "MoreInformation" ? request.Reason.Trim() : null;
        profile.ApplicationVersion++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(View(row));
    }

    public async Task<IResult> RetryNotification(Guid teacherId, Guid interviewId, ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null) return Results.NotFound();
        if (profile.UserId == actor) return Results.Forbid();
        var row = await db.TeacherInterviews.SingleOrDefaultAsync(x => x.Id == interviewId &&
            x.TeacherProfileId == teacherId, ct);
        if (row is null) return Results.NotFound();
        if (profile.ApplicationStage != "InterviewScheduled" || row.Result != "Scheduled" ||
            row.NotificationStatus != "Failed") return Results.Conflict();
        if (!email.IsAvailable) return Results.Problem(statusCode: 503, title: "Appointment email unavailable");
        var address = await db.Users.Where(u => u.Id == profile.UserId).Select(u => u.Email).SingleAsync(ct);
        try { await email.SendTeacherInterviewAsync(address!, row.ScheduledAtUtc, row.MeetLink, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        { return Results.Problem(statusCode: 503, title: "Appointment email delivery failed"); }
        row.NotificationStatus = "Sent";
        await db.SaveChangesAsync(ct);
        return Results.Ok(View(row));
    }

    private static bool ValidMeetLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("meet.google.com", StringComparison.OrdinalIgnoreCase) && uri.Port == 443 &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
        Regex.IsMatch(uri.AbsolutePath, @"\A/[a-z]{3}-[a-z]{4}-[a-z]{3}\z");
}
