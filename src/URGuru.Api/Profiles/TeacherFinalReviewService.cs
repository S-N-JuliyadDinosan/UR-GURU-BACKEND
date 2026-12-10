using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed record FinalDecisionRequest(string Decision, string Reason);
public sealed record FinalReviewItem(Guid TeacherProfileId, string FullName, string Stage,
    string NicCheckStatus, bool PossibleNicDuplicate, DateTimeOffset? SubmittedAtUtc);
public sealed record FinalReviewHistory(Guid Id, string Decision, string Reason,
    Guid ReviewedByAdminId, DateTimeOffset ReviewedAtUtc, string NotificationStatus);

public sealed class TeacherFinalReviewService(URGuruDbContext db, IEmailNotificationSender email)
{
    private static Guid? Actor(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    private static FinalReviewHistory View(TeacherFinalReview row) =>
        new(row.Id, row.Decision, row.Reason, row.ReviewedByAdminId,
            row.ReviewedAtUtc, row.NotificationStatus);

    public async Task<IResult> Queue(int? page, int? pageSize, CancellationToken ct)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50) return Results.BadRequest();
        var p = page ?? 1;
        var size = pageSize ?? 20;
        var rows = await db.TeacherProfiles.AsNoTracking()
            .Where(t => t.ApplicationStage == "InterviewPassed" ||
                t.ApplicationStage == "InterviewFailed" || t.ApplicationStage == "Rejected")
            .OrderBy(t => t.ApplicationSubmittedAtUtc).ThenBy(t => t.Id)
            .Skip((p - 1) * size).Take(size)
            .Select(t => new FinalReviewItem(t.Id,
                db.Users.Where(u => u.Id == t.UserId).Select(u => u.FullName).FirstOrDefault()!,
                t.ApplicationStage, t.NicCheckStatus, t.PossibleNicDuplicate,
                t.ApplicationSubmittedAtUtc)).ToArrayAsync(ct);
        return Results.Ok(rows);
    }

    public async Task<IResult> History(Guid teacherId, CancellationToken ct)
    {
        if (!await db.TeacherProfiles.AnyAsync(t => t.Id == teacherId, ct)) return Results.NotFound();
        var rows = await db.TeacherFinalReviews.AsNoTracking()
            .Where(x => x.TeacherProfileId == teacherId)
            .OrderBy(x => x.ReviewedAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);
        return Results.Ok(rows.Select(View).ToArray());
    }

    public async Task<IResult> TeacherHistory(ClaimsPrincipal principal, CancellationToken ct)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        var profileId = await db.TeacherProfiles.Where(x => x.UserId == actor)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (profileId is null) return Results.NotFound();
        var rows = await db.TeacherFinalReviews.AsNoTracking()
            .Where(x => x.TeacherProfileId == profileId)
            .OrderBy(x => x.ReviewedAtUtc).ThenBy(x => x.Id)
            .Select(x => new { x.Decision, x.Reason, x.ReviewedAtUtc }).ToArrayAsync(ct);
        return Results.Ok(rows);
    }

    public async Task<IResult> Decide(Guid teacherId, ClaimsPrincipal principal,
        FinalDecisionRequest request, CancellationToken ct, string? correlationId = null)
    {
        var actor = Actor(principal);
        if (actor is null) return Results.Unauthorized();
        if (request.Decision is not ("Approve" or "MoreInformation" or "Reject" or "Reopen") ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.BadRequest(new { error = "Decision and reason are required." });
        var profile = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == teacherId, ct);
        if (profile is null) return Results.NotFound();
        if (profile.UserId == actor) return Results.Forbid();
        var user = await db.Users.SingleAsync(x => x.Id == profile.UserId, ct);
        if (request.Decision == "Reopen")
        {
            if (profile.ApplicationStage != "Rejected" || profile.VerificationStatus != VerificationStatus.Rejected)
                return Results.Conflict();
        }
        else
        {
            var eligibleStage = request.Decision == "Approve"
                ? profile.ApplicationStage == "InterviewPassed"
                : profile.ApplicationStage is "InterviewPassed" or "InterviewFailed";
            if (!eligibleStage ||
                profile.VerificationStatus != VerificationStatus.Pending ||
                !user.EmailConfirmed || !user.IsActive || user.SuspendedAtUtc is not null ||
                profile.ApplicationSubmittedAtUtc is null)
                return Results.Conflict();
            var submittedAt = profile.ApplicationSubmittedAtUtc.Value;
            var precheck = await db.TeacherApplicationReviews.AsNoTracking()
                .Where(x => x.TeacherProfileId == teacherId && x.ReviewedAtUtc >= submittedAt)
                .OrderByDescending(x => x.ReviewedAtUtc).FirstOrDefaultAsync(ct);
            if (precheck?.Decision != "Prechecked") return Results.Conflict();
            var interview = await db.TeacherInterviews.AsNoTracking()
                .Where(x => x.TeacherProfileId == teacherId && x.ResultAtUtc >= precheck.ReviewedAtUtc)
                .OrderByDescending(x => x.ResultAtUtc).FirstOrDefaultAsync(ct);
            var expectedResult = profile.ApplicationStage == "InterviewPassed" ? "Passed" : "Failed";
            if (interview?.Result != expectedResult || !await Complete(profile, ct)) return Results.Conflict();
        }
        var beforeStage = profile.ApplicationStage;
        var beforeStatus = profile.VerificationStatus.ToString();
        var reason = request.Reason.Trim();
        profile.ApplicationStage = request.Decision switch
        {
            "Approve" => "Approved",
            "MoreInformation" => "FinalMoreInformation",
            "Reject" => "Rejected",
            _ => "Reopened"
        };
        profile.VerificationStatus = request.Decision switch
        {
            "Approve" => VerificationStatus.Approved,
            "Reject" => VerificationStatus.Rejected,
            _ => VerificationStatus.Pending
        };
        profile.InformationRequest = request.Decision is "MoreInformation" or "Reopen" ? reason : null;
        if (request.Decision == "Approve")
        {
            profile.VerifiedAtUtc = DateTimeOffset.UtcNow;
            profile.VerifiedByAdminId = actor;
        }
        else
        {
            profile.VerifiedAtUtc = null;
            profile.VerifiedByAdminId = null;
        }
        profile.ApplicationVersion++;
        var nowUtc = DateTimeOffset.UtcNow;
        var row = new TeacherFinalReview
        {
            Id = Guid.NewGuid(), TeacherProfileId = teacherId, ReviewedByAdminId = actor.Value,
            Decision = request.Decision, Reason = reason, ReviewedAtUtc = nowUtc
        };
        db.TeacherFinalReviews.Add(row);
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Value,
            ActionType = $"AdminTeacherDecision:{request.Decision}",
            EntityType = "TeacherProfile",
            EntityId = teacherId.ToString(),
            Description = $"Teacher final decision '{request.Decision}'. Reason: {reason}",
            BeforeData = JsonSerializer.Serialize(new { Stage = beforeStage, VerificationStatus = beforeStatus }),
            AfterData = JsonSerializer.Serialize(new { Stage = profile.ApplicationStage, VerificationStatus = profile.VerificationStatus.ToString(), Decision = request.Decision, Reason = reason }),
            CorrelationId = correlationId,
            CreatedAtUtc = nowUtc
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return await Notify(row, user.Email!, ct);
    }

    public async Task<IResult> RetryNotification(Guid teacherId, Guid reviewId,
        ClaimsPrincipal principal, CancellationToken ct)
    {
        if (Actor(principal) is null) return Results.Unauthorized();
        var row = await db.TeacherFinalReviews.SingleOrDefaultAsync(x =>
            x.Id == reviewId && x.TeacherProfileId == teacherId, ct);
        if (row is null) return Results.NotFound();
        var latest = await db.TeacherFinalReviews.AsNoTracking()
            .Where(x => x.TeacherProfileId == teacherId)
            .OrderByDescending(x => x.ReviewedAtUtc).ThenByDescending(x => x.Id)
            .Select(x => x.Id).FirstAsync(ct);
        if (row.NotificationStatus != "Failed" || latest != reviewId) return Results.Conflict();
        var address = await db.TeacherProfiles.Where(x => x.Id == teacherId)
            .Join(db.Users, x => x.UserId, x => x.Id, (_, u) => u.Email)
            .SingleAsync(ct);
        return await Notify(row, address!, ct);
    }

    private async Task<IResult> Notify(TeacherFinalReview row, string address, CancellationToken ct)
    {
        try
        {
            if (!email.IsAvailable) throw new InvalidOperationException("Email unavailable");
            await email.SendTeacherFinalDecisionAsync(address, row.Decision, row.Reason, ct);
            row.NotificationStatus = "Sent";
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            row.NotificationStatus = "Failed";
            await db.SaveChangesAsync(ct);
            return Results.Problem(statusCode: 503, title: "Decision saved; notification failed",
                detail: $"Retry notification for review {row.Id}.");
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(View(row));
    }

    private async Task<bool> Complete(TeacherProfile profile, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(profile.CurrentOccupation) || profile.ExperienceMonths is null ||
            string.IsNullOrWhiteSpace(profile.TeachingMedium)) return false;
        var subjects = await db.TeacherApplicationSubjects.AsNoTracking()
            .Where(x => x.TeacherProfileId == profile.Id).Select(x => x.SubjectId).ToArrayAsync(ct);
        if (subjects.Length == 0 || await db.Subjects.CountAsync(s => subjects.Contains(s.Id) && s.IsActive &&
            s.StreamSubjects.Any(link => link.Stream.IsActive &&
                (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct) != subjects.Length) return false;
        var docs = await db.TeacherIdentityDocuments.AsNoTracking()
            .Where(x => x.TeacherProfileId == profile.Id &&
                (x.ContentType == "image/png" || x.ContentType == "image/jpeg"))
            .Select(x => x.DocumentType).ToArrayAsync(ct);
        return new[] { "Application_NIC_Front", "Application_NIC_Back", "Application_Face" }
            .All(docs.Contains);
    }
}
